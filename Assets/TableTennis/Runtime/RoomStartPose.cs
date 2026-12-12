using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Locomotion;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Puts the player and the room in the right relation when a room starts.
    /// VR room: the camera rig is moved so the player's head is over the stand point, facing its forward.
    /// MR room: virtual things must not slide against the real room, so the rig stays where it is
    /// and the virtual content is placed instead: on a real table if RealTableStation finds one,
    /// otherwise in front of the player.
    /// Both rooms are played standing in one place, so this also keeps the Interaction SDK rig's
    /// thumbstick locomotion (and its comfort vignette) switched off.
    ///
    /// VR room: the rig's own locomotor (Meta's FirstPersonLocomotor) is switched off as well. It
    /// keeps a capsule for the player on the ground with gravity and, at the end of every frame,
    /// puts the rig at the height of that capsule's feet. PlayerHeight raises or lowers the rig for
    /// the player's height, so the two wrote the rig's height in turn, every frame: lifted by 40 to
    /// 60 cm the capsule fell, faster and faster, and everything worked out before the lift was put
    /// back (where the racket is, where a hand grabs) was that much lower than what was drawn. The
    /// racket sank and jumped in the hand and could only be taken with the hand above or below it.
    /// With lifts of a few centimetres the capsule counted as standing, which hid this for weeks.
    /// Nobody walks in this room, so the locomotor has no work to do here.
    ///
    /// VR room: when the player re-centres the headset (holds the Meta button), the rig is placed
    /// again, so that re-centring means "put me back at the table, facing it". Without that the
    /// headset's new origin leaves the player as far from the stand point as they happened to be
    /// from the old origin when the room started.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomStartPose : MonoBehaviour
    {
        public enum Mode { MoveRigToStandPoint, MoveContentToPlayer }

        public Mode mode = Mode.MoveRigToStandPoint;
        [Tooltip("Where the player stands: on the floor, facing along its blue (forward) axis.")]
        public Transform standPoint;
        [Tooltip("MR only. The root that is moved to the player. The stand point must be inside it.")]
        public Transform content;
        [Tooltip("MR only. Tried first: puts the content on a real table from the room scan.")]
        public RealTableStation realTable;
        public bool disableRigLocomotion = true;

        /// <summary>False until the room has been placed. The fade-in waits for it.</summary>
        public bool IsPlaced { get; private set; }

        // Seconds. The play room is the first room of the app now: on a cold start the headset may
        // take longer to give a head pose than between two rooms, and placing the rig from a pose
        // of zero would stand the player wherever the headset's origin happens to be. (Was 1.5.)
        const float LongestWaitForHeadPose = 4f;

        readonly List<GameObject> locomotionGroups = new List<GameObject>();
        readonly List<FirstPersonLocomotor> locomotors = new List<FirstPersonLocomotor>();     // VR room only
        OVRDisplay listeningTo;         // the display whose re-centring this room answers

        IEnumerator Start()
        {
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (disableRigLocomotion) FindRigLocomotion();
            if (rig == null || standPoint == null)
            {
                IsPlaced = true;
                yield break;
            }
            // For the first frames after a scene loads the head pose is still zero. Wait for a real
            // one, but not for ever: in the Editor without a headset there never is one.
            float giveUpAt = Time.unscaledTime + LongestWaitForHeadPose;
            while (OVRManager.isHmdPresent && rig.centerEyeAnchor.localPosition.sqrMagnitude < 1e-6f
                   && Time.unscaledTime < giveUpAt)
                yield return null;
#if UNITY_EDITOR
            // Editor Play mode without a headset: stand the camera up, or the room is seen from the floor.
            if (!OVRManager.isHmdPresent) rig.trackingSpace.localPosition = new Vector3(0f, 1.65f, 0f);
#endif
            if (mode == Mode.MoveContentToPlayer && realTable != null)
            {
                yield return realTable.PlaceWhenRoomIsKnown(rig);
                if (!realTable.OnRealTable) Place(rig);
            }
            else Place(rig);
            IsPlaced = true;
            Debug.Log($"[MetaTT] {gameObject.scene.name} placed ({mode}). Head at {rig.centerEyeAnchor.position}, "
                      + $"headset present: {OVRManager.isHmdPresent}, contact offset {Physics.defaultContactOffset}");
            if (mode == Mode.MoveRigToStandPoint && OVRManager.display != null)
            {
                listeningTo = OVRManager.display;
                listeningTo.RecenteredPose += PlaceAgainSoon;
            }
        }

        void OnDestroy()
        {
            if (listeningTo != null) listeningTo.RecenteredPose -= PlaceAgainSoon;
        }

        void PlaceAgainSoon()
        {
            if (isActiveAndEnabled) StartCoroutine(PlaceAgain());
        }

        // The head pose in the headset's new origin arrives with the next frames, not with the event.
        IEnumerator PlaceAgain()
        {
            yield return null;
            yield return null;
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (rig == null) yield break;
            Place(rig);
            Debug.Log($"[MetaTT] Headset re-centred: {gameObject.scene.name} placed again. Head at {rig.centerEyeAnchor.position}");
        }

        /// <summary>Applies the start pose now. Can be called again later to re-centre the room.</summary>
        public void Place(OVRCameraRig rig)
        {
            Transform head = rig.centerEyeAnchor;
            float headYaw = head.eulerAngles.y;
            if (mode == Mode.MoveRigToStandPoint)
            {
                Transform root = rig.transform;
                root.RotateAround(head.position, Vector3.up, standPoint.eulerAngles.y - headYaw);
                Vector3 shift = standPoint.position - head.position;
                shift.y = standPoint.position.y - root.position.y;   // floor to floor: the head keeps its real height
                root.position += shift;
            }
            else if (content != null)
            {
                content.RotateAround(standPoint.position, Vector3.up, headYaw - standPoint.eulerAngles.y);
                Vector3 shift = head.position - standPoint.position;
                shift.y = rig.transform.position.y - standPoint.position.y;   // the rig origin is the real floor
                content.position += shift;
            }
        }

        // The Interaction SDK rig moves and turns the player with the thumbsticks and darkens the
        // edge of the view while it does. Same switches as in the HW11 drone scene.
        void FindRigLocomotion()
        {
            foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name.Contains("Locomotion") && t.name.Contains("InteractorGroup")) locomotionGroups.Add(t.gameObject);
            foreach (var tunneling in FindObjectsByType<LocomotionTunneling>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                tunneling.enabled = false;
            foreach (var tunneling in FindObjectsByType<WallPenetrationTunneling>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                tunneling.enabled = false;
            foreach (var effect in FindObjectsByType<TunnelingEffect>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                effect.gameObject.SetActive(false);
            // The rig's height belongs to this component and PlayerHeight alone (see the class comment).
            // The mixed-reality room is left as it was: its rig is never lifted.
            if (mode != Mode.MoveRigToStandPoint) return;
            foreach (var locomotor in FindObjectsByType<FirstPersonLocomotor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                locomotor.enabled = false;
                locomotors.Add(locomotor);
            }
            Debug.Log($"[MetaTT] {gameObject.scene.name}: the rig's locomotor is switched off ({locomotors.Count} found).");
        }

        // The rig can switch a group back on by itself, for example when the controllers connect
        // after Start, so check every frame. It is a handful of objects.
        void LateUpdate()
        {
            for (int i = 0; i < locomotionGroups.Count; i++)
                if (locomotionGroups[i] != null && locomotionGroups[i].activeSelf) locomotionGroups[i].SetActive(false);
            for (int i = 0; i < locomotors.Count; i++)
                if (locomotors[i] != null && locomotors[i].enabled) locomotors[i].enabled = false;
        }
    }
}
