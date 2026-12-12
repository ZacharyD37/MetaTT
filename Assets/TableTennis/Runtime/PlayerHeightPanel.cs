using Oculus.Interaction.Input;
using TMPro;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// The panel for <see cref="PlayerHeight"/> and the controller buttons that work it:
    ///
    ///     Y (left controller)        open or close the panel
    ///     A (right controller)       stand straight, look ahead: measures the standing eye height
    ///     left thumbstick up/down    fine-tune the eye level, 0.5 cm a step
    ///     right thumbstick, pressed  back to the real height
    ///
    /// A held thumbstick repeats (<see cref="StickRepeat"/>), so a large change does not need many flicks. The thumbsticks are free
    /// for this because walking with them is switched off in both rooms.
    /// The panel is worked with buttons because the room's panels cannot be pointed at yet.
    /// It opens about a metre in front of the player and stays there, so it is straight ahead while
    /// the player looks ahead to be measured.
    ///
    /// Setup: on an object that is always active (the panel itself is switched off while closed).
    /// The panel and its texts are made by the Editor menu MetaTT > Setup > Set Up Play Room.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHeightPanel : MonoBehaviour
    {
        // ---- Steps ----
        const float EyeTrimStep = .005f;        // metres
        const float TickStrength = .2f, TickSeconds = .02f;     // the tap felt for each step or press

        // ---- Where the panel opens ----
        const float PanelDistance = 1f;         // metres in front of the player
        const float PanelBelowEyes = .12f;      // its centre is this far below eye level

        // Same colours as the glue guide: amber = something to do, teal = busy, green = done.
        static readonly Color ToDo = new Color(1f, .78f, .25f);
        static readonly Color Busy = new Color(.2f, .82f, .83f);
        static readonly Color Done = new Color(.45f, .9f, .5f);

        public PlayerHeight height;
        [Tooltip("The panel's root object. Switched off while the panel is closed.")]
        public GameObject panel;
        public TMP_Text eyeTrimText, statusText;
        [Tooltip("While this object is showing (the welcome panel), the buttons are left alone: A belongs to that panel.")]
        public GameObject waitsFor;

        StickRepeat eyeTrimStick;
        Transform head;

        // ---- Start-up ----

        void Start()
        {
            OVRCameraRig rig = FindAnyObjectByType<OVRCameraRig>();
            if (rig != null) head = rig.centerEyeAnchor;
            if (panel != null) panel.SetActive(false);
        }

        void OnEnable()
        {
            if (height != null) height.Changed += ShowValues;
        }

        void OnDisable()
        {
            if (height != null) height.Changed -= ShowValues;
        }

        // ---- Buttons ----

        void Update()
        {
            if (height == null || panel == null) return;
            if (waitsFor != null && waitsFor.activeInHierarchy) return;

            if (OVRInput.GetDown(OVRInput.RawButton.Y)) SetOpen(!panel.activeSelf);
            if (!panel.activeSelf) return;

            int trimSteps = eyeTrimStick.StepsFor(OVRInput.Get(OVRInput.RawAxis2D.LThumbstick).y, StickRepeat.Fast);
            if (trimSteps != 0)
            {
                height.StepEyeTrim(trimSteps, EyeTrimStep);
                Tick(Handedness.Left);
            }

            if (OVRInput.GetDown(OVRInput.RawButton.A))
            {
                height.Measure();
                Tick(Handedness.Right);
            }
            if (OVRInput.GetDown(OVRInput.RawButton.RThumbstick))
            {
                height.UseRealHeight();
                Tick(Handedness.Right);
            }
        }

        // A short tap in the hand that pressed: on a panel worked by buttons, it confirms the press.
        static void Tick(Handedness hand) => ControllerHaptics.Pulse(hand, TickStrength, TickSeconds);

        void SetOpen(bool open)
        {
            panel.SetActive(open);
            if (open)
            {
                PutInFrontOfPlayer();
                ShowValues();
            }
            else height.Save();
        }

        // Upright, facing the player, at the place the player is looking towards now.
        void PutInFrontOfPlayer()
        {
            if (head == null) return;
            Vector3 ahead = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            // Looking straight up or down gives no direction: use where the head's top or the room points.
            if (ahead.sqrMagnitude < 1e-4f) ahead = Vector3.ProjectOnPlane(head.up, Vector3.up);
            if (ahead.sqrMagnitude < 1e-4f) ahead = Vector3.forward;
            ahead.Normalize();
            Vector3 centre = head.position + ahead * PanelDistance + Vector3.down * PanelBelowEyes;
            // A world-space canvas is read from behind its forward axis, so it faces the same way the player does.
            panel.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(ahead, Vector3.up));
        }

        // ---- Texts ----

        void ShowValues()
        {
            if (panel == null || !panel.activeSelf) return;
            if (eyeTrimText != null) eyeTrimText.text = Centimetres(height.EyeTrim, "+0.0;-0.0;0.0") + " cm";
            if (statusText == null) return;
            statusText.text = StatusWords();
            statusText.color = StatusColour();
        }

        string StatusWords()
        {
            if (height.IsMeasuring) return "Measuring. Keep looking ahead.";
            if (height.MeasureFailed) return "Not measured. Stand straight, press A.";
            if (!height.IsMeasured) return "Stand straight. Look ahead. Press A.";
            return "SET. Your eyes are at " + Centimetres(height.StandingEyesInRoom, "0.0") + " cm.";
        }

        Color StatusColour()
        {
            if (height.IsMeasuring) return Busy;
            return height.IsMeasured && !height.MeasureFailed ? Done : ToDo;
        }

        static string Centimetres(float metres, string format)
            => (metres * 100f).ToString(format, System.Globalization.CultureInfo.InvariantCulture);
    }
}
