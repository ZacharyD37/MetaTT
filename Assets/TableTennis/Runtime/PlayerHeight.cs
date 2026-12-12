using System;
using System.Collections;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Sets how high the player's eyes are in a virtual room: every player looks out from the same
    /// standard height, plus a small correction of their own.
    ///
    /// The headset already tracks how high the eyes really are above the real floor. This component
    /// raises or lowers the whole camera rig by a fixed amount, the lift, so that a player who stands
    /// straight has the eyes at the standard height:
    ///
    ///     lift = StandardEyes + eye trim - standing eye height (measured once)
    ///
    /// The standing eye height is measured while the player stands straight and looks ahead
    /// (<see cref="Measure"/>). The eye trim is the player's own correction, up or down.
    /// Until a measurement has been made only the trim lifts the view, so the room starts at the
    /// player's real height.
    /// The lift stays the same while playing, so bending and crouching work as they do in real life.
    ///
    /// The two numbers are kept between runs in PlayerPrefs. The measurement stays right as long as
    /// the headset's floor level does; measuring again takes two seconds.
    ///
    /// The headset's floor level does not always stay: seen in headset logs, the same standing player
    /// read 1.75 m and, six seconds later, after re-centring the headset, 1.2 m. With the saved
    /// measurement the table then stood 55 cm too high for his hands. So when the room starts and
    /// after every re-centring this component looks at the eye height by itself for a moment, and
    /// when it is further from the measurement in use than a posture explains, it measures anew
    /// (<see cref="CheckFloorReference"/>). The same check sets the height for another person who
    /// puts the headset on.
    ///
    /// Setup: one in a virtual room, with <see cref="floor"/> set to a point on that room's floor.
    /// Not for the mixed-reality room: there the view must stay on the real floor.
    /// The numbers are changed through <see cref="PlayerHeightPanel"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHeight : MonoBehaviour
    {
        // ---- Heights, in metres ----
        /// <summary>
        /// Where a measured player's eyes are put: the eye height of a person 1.70 m tall, taking the
        /// eyes 11.5 cm below the top of the head (a typical adult value).
        /// </summary>
        public const float StandardEyes = 1.585f;
        public const float LargestEyeTrim = .25f;
        const float LargestLift = .6f;                  // a wrong measurement must not put the player in the ceiling
        const float MeasureSeconds = 1.5f;
        // The check of the floor reference waits this long first, for the head pose of the new
        // room or of the re-centred headset to arrive.
        const float SettleSeconds = .5f;
        // Standing a little bent or looking down lowers the eyes by a few centimetres. A difference
        // larger than this from the measurement in use is the headset's floor (or the person) having changed.
        const float ReferenceMovedBy = .10f;
        // A standing adult's or child's eyes are between these heights. Anything else is not a person
        // standing on a floor the headset knows (headset in the hand, floor level not set).
        const float LowestStandingEyes = .9f, HighestStandingEyes = 2.2f;
        const float RigHeightTolerance = .0005f;

        // ---- Saved settings ----
        // Up to build 12 the player entered a body height, saved under this key. It is turned into eye trim once.
        const string OldBodyKey = "MetaTT.PlayerHeight.Body";
        const float OldDefaultBody = 1.70f;
        const string EyeTrimKey = "MetaTT.PlayerHeight.EyeTrim";
        const string StandingEyesKey = "MetaTT.PlayerHeight.StandingEyes";
        // Up to build 19 the rig's own locomotor undid the lift at the end of every frame (see
        // RoomStartPose). The trim and the measurement saved in that time were set by a player
        // correcting a height that was wrong for another reason, so they are dropped once. This key
        // marks that it has been done.
        const string SavedWithLiftAloneKey = "MetaTT.PlayerHeight.SavedWithLiftAlone";

        [Tooltip("A point on the virtual floor, for example the room's stand point. The camera rig is kept at this height plus the lift.")]
        public Transform floor;

        /// <summary>The player's own correction of the eye height, in metres. Positive raises the view.</summary>
        public float EyeTrim { get; private set; }
        /// <summary>Real height of the eyes above the real floor when standing straight. Zero until measured.</summary>
        public float StandingEyes { get; private set; }
        public bool IsMeasured => StandingEyes > 0f;
        public bool IsMeasuring { get; private set; }
        /// <summary>True when the last measurement did not find a standing person.</summary>
        public bool MeasureFailed { get; private set; }
        /// <summary>Height of the eyes above the virtual floor when the player stands straight. Only meaningful once measured.</summary>
        public float StandingEyesInRoom => StandingEyes + Lift;
        /// <summary>How far the camera rig is raised above the virtual floor, in metres. Negative lowers it.</summary>
        public float Lift => LiftFor(EyeTrim, StandingEyes);
        /// <summary>Raised after any of the values above has changed.</summary>
        public event Action Changed;

        OVRCameraRig rig;
        OVRDisplay listeningTo;         // the display whose re-centring is answered with a check
        Coroutine check;                // the check of the floor reference that is running, if any

        // ---- The numbers ----

        /// <summary>
        /// The lift for the given settings, in metres. <paramref name="standingEyes"/> of zero means
        /// "not measured": then only the trim applies.
        /// </summary>
        public static float LiftFor(float eyeTrim, float standingEyes)
        {
            float lift = standingEyes > 0f ? StandardEyes + eyeTrim - standingEyes : eyeTrim;
            return Mathf.Clamp(lift, -LargestLift, LargestLift);
        }

        /// <summary>The value moved to the nearest whole step, so repeated small changes do not drift.</summary>
        public static float Snap(float value, float step) => Mathf.Round(value / step) * step;

        // ---- Start-up ----

        void Awake()
        {
            rig = FindAnyObjectByType<OVRCameraRig>();
            Load();
        }

        void Start()
        {
            if (OVRManager.display != null)
            {
                listeningTo = OVRManager.display;
                listeningTo.RecenteredPose += CheckAfterRecentring;
            }
            check = StartCoroutine(CheckFloorReference("when the room started"));
        }

        void OnDestroy()
        {
            if (listeningTo != null) listeningTo.RecenteredPose -= CheckAfterRecentring;
        }

        void CheckAfterRecentring()
        {
            if (!isActiveAndEnabled) return;
            // Re-centred again while a check was looking: what it saw so far belongs to the old
            // reference, so it starts over.
            if (check != null) StopCoroutine(check);
            check = StartCoroutine(CheckFloorReference("after re-centring"));
        }

        void Load()
        {
            DropNumbersSavedBeforeLiftStoodAlone();
            float trim = PlayerPrefs.GetFloat(EyeTrimKey, 0f);
            // A body height entered in an earlier build moved the eyes by its difference from 1.70 m.
            // Keep the view where the player had it.
            bool hasOldBody = PlayerPrefs.HasKey(OldBodyKey);
            if (hasOldBody) trim += PlayerPrefs.GetFloat(OldBodyKey, OldDefaultBody) - OldDefaultBody;
            EyeTrim = Mathf.Clamp(trim, -LargestEyeTrim, LargestEyeTrim);
            float saved = PlayerPrefs.GetFloat(StandingEyesKey, 0f);
            StandingEyes = IsStandingEyeHeight(saved) ? saved : 0f;
            if (!hasOldBody) return;
            PlayerPrefs.DeleteKey(OldBodyKey);
            Save();
        }

        // Runs once per installation. Without a measurement the room measures by itself when it
        // starts (CheckFloorReference), and the trim starts at zero again.
        void DropNumbersSavedBeforeLiftStoodAlone()
        {
            if (PlayerPrefs.HasKey(SavedWithLiftAloneKey)) return;
            float trim = PlayerPrefs.GetFloat(EyeTrimKey, 0f), eyes = PlayerPrefs.GetFloat(StandingEyesKey, 0f);
            PlayerPrefs.DeleteKey(EyeTrimKey);
            PlayerPrefs.DeleteKey(StandingEyesKey);
            PlayerPrefs.DeleteKey(OldBodyKey);
            PlayerPrefs.SetInt(SavedWithLiftAloneKey, 1);
            PlayerPrefs.Save();
            Debug.Log($"[MetaTT] Player height: numbers saved by earlier builds dropped once (trim {trim:+0.000;-0.000} m, "
                      + $"standing eyes {eyes:0.000} m). The room measures again by itself.");
        }

        /// <summary>Writes the settings to PlayerPrefs. Called when the panel closes and after a measurement.</summary>
        public void Save()
        {
            PlayerPrefs.SetFloat(EyeTrimKey, EyeTrim);
            PlayerPrefs.SetFloat(StandingEyesKey, StandingEyes);
            PlayerPrefs.Save();
        }

        // ---- Changing the settings ----

        /// <summary>Changes the eye trim by a number of steps of <paramref name="step"/> metres.</summary>
        public void StepEyeTrim(int steps, float step)
        {
            EyeTrim = Mathf.Clamp(Snap(EyeTrim + steps * step, step), -LargestEyeTrim, LargestEyeTrim);
            Changed?.Invoke();
        }

        /// <summary>
        /// Measures the standing eye height over the next <see cref="MeasureSeconds"/> seconds.
        /// The player should stand straight and look ahead while it runs.
        /// </summary>
        public void Measure()
        {
            if (IsMeasuring || rig == null) return;
            StartCoroutine(MeasureStandingEyes());
        }

        /// <summary>Forgets the measurement and the trim: the player is at the real height again.</summary>
        public void UseRealHeight()
        {
            StandingEyes = 0f;
            EyeTrim = 0f;
            MeasureFailed = false;
            Save();
            Changed?.Invoke();
        }

        IEnumerator MeasureStandingEyes()
        {
            IsMeasuring = true;
            MeasureFailed = false;
            Changed?.Invoke();

            // The highest point of the head in the time window: looking down or bending only lowers it,
            // so the highest value is the one closest to standing straight.
            float highest = 0f;
            float until = Time.unscaledTime + MeasureSeconds;
            while (Time.unscaledTime < until)
            {
                highest = Mathf.Max(highest, EyesAboveRealFloor());
                yield return null;
            }

            IsMeasuring = false;
            MeasureFailed = !IsStandingEyeHeight(highest);
            if (!MeasureFailed)
            {
                StandingEyes = highest;
                Save();
                Debug.Log($"[MetaTT] Player height: standing eyes measured at {StandingEyes:0.000} m, "
                          + $"trim {EyeTrim:+0.000;-0.000} m, lift {Lift:+0.000;-0.000} m");
            }
            Changed?.Invoke();
        }

        /// <summary>
        /// Looks at the eye height for a moment, without being asked, and takes it as the standing
        /// eye height when there is no measurement yet or the one in use is more than
        /// <see cref="ReferenceMovedBy"/> away from it. A measurement the player asks for
        /// (<see cref="Measure"/>) always goes first.
        /// </summary>
        IEnumerator CheckFloorReference(string when)
        {
            if (rig == null) yield break;
            yield return new WaitForSecondsRealtime(SettleSeconds);
            float highest = 0f;
            float until = Time.unscaledTime + MeasureSeconds;
            while (Time.unscaledTime < until)
            {
                highest = Mathf.Max(highest, EyesAboveRealFloor());
                yield return null;
            }
            check = null;
            if (IsMeasuring || !IsStandingEyeHeight(highest)) yield break;
            if (IsMeasured && Mathf.Abs(highest - StandingEyes) <= ReferenceMovedBy) yield break;

            float before = StandingEyes;
            StandingEyes = highest;
            MeasureFailed = false;
            Save();
            Debug.Log($"[MetaTT] Player height: measured by itself {when}: standing eyes {StandingEyes:0.000} m "
                      + $"(was {before:0.000} m), trim {EyeTrim:+0.000;-0.000} m, lift {Lift:+0.000;-0.000} m");
            Changed?.Invoke();
        }

        static bool IsStandingEyeHeight(float metres) => metres >= LowestStandingEyes && metres <= HighestStandingEyes;

        // The rig's origin is the real floor (tracking origin "floor level"), and the lift moves the whole
        // rig, so this is the real eye height whatever the lift is.
        float EyesAboveRealFloor() => rig.transform.InverseTransformPoint(rig.centerEyeAnchor.position).y;

        // ---- Applying the lift ----

        // Checked every frame instead of only when a value changes: RoomStartPose puts the rig on the
        // floor when the room starts (and whenever the room is re-centred), which would undo the lift.
        void LateUpdate()
        {
            if (rig == null || floor == null) return;
            Transform root = rig.transform;
            float wanted = floor.position.y + Lift;
            if (Mathf.Abs(root.position.y - wanted) < RigHeightTolerance) return;
            root.position = new Vector3(root.position.x, wanted, root.position.z);
        }
    }
}
