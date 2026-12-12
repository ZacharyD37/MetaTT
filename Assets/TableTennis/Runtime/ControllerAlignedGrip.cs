using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using Oculus.Interaction.Input.Visuals;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Seats a hand tool in a Touch controller the way it would sit in the hand: grabbed with a controller,
    /// the tool takes a fixed place and angle in it and stays there while held. A knife lies along the
    /// direction the controller points; a bottle stands upright in the fist.
    /// Without this, a grabbed tool keeps whatever angle it happened to be picked up at.
    ///
    /// How it works: the Interaction SDK's <see cref="Grabbable"/> asks a "transformer" where a held object
    /// should be. This component registers itself as that transformer. With a controller in the hand it
    /// places the tool from the controller's pose; with a bare tracked hand it moves the tool exactly as
    /// the hand carries it (the SDK's normal free grab).
    ///
    /// Setup: put it on the tool next to its Grabbable and give it <see cref="gripPose"/>.
    /// Tune <see cref="offsetInController"/> and <see cref="turnInController"/> per tool in the Inspector.
    ///
    /// Reference for the numbers: the controller's z axis is the way it points. The fist that holds it
    /// closes around an axis tipped about 60 degrees up from that (thumb end up), so a turn of
    /// (-60, 0, 0) stands a tool's front upright in the fist.
    /// </summary>
    [RequireComponent(typeof(Grabbable))]
    public sealed class ControllerAlignedGrip : MonoBehaviour, ITransformer
    {
        [Tooltip("A child of the tool, on its handle. Before the extra turn below, its forward (blue) axis ends up pointing where the controller points and its up (green) axis along the controller's up.")]
        public Transform gripPose;
        [Tooltip("Where the grip pose sits, measured from the controller in metres: x right, y up, z forward. Given for the right hand; mirrored for the left.")]
        public Vector3 offsetInController;
        [Tooltip("Extra turn of the tool in the controller, in degrees: x tips its front down, y turns it right, z rolls it. Given for the right hand; mirrored for the left.")]
        public Vector3 turnInController;
        [Tooltip("Seconds the tool takes to settle into the controller after it is grabbed.")]
        public float settleSeconds = .12f;
        [Tooltip("Hide the controller's own model while the tool sits in it, so that the tool is what you see in your hand.")]
        public bool hideController = true;
        [Tooltip("Seat the tool from the controller's aim pose (the pose the midterm's rig used, see ControllerAim) instead of OVRInput's controller pose. Offset and turn are then measured from that pose.")]
        public bool seatFromAimPose;
        [Tooltip("Mirror the offset's x and the turn's y and z for the left hand. Off: both hands use the same numbers, as the midterm did.")]
        public bool mirrorForLeftHand = true;
        [Tooltip("Optional. Moves the held tool through the physics engine, so that it strikes things with the speed of the hand (the racket). Without it the tool is simply put where the hand is.")]
        public PhysicalHold physicalHold;

        HeldState held;
        IGrabbable grabbed;             // the Grabbable, as the SDK hands it to a transformer
        Pose toolInGrabPoint;           // the tool's pose relative to the grabbing hand, taken at the grab
        float grabbedAt;
        static Transform trackingSpace; // controller poses from OVRInput are relative to this
        readonly List<ControllerVisual> hiddenControllers = new List<ControllerVisual>();   // models this tool has hidden
        Handedness hiddenHand;

        void Awake()
        {
            held = HeldState.For(gameObject);
            var grabbable = GetComponent<Grabbable>();
            grabbable.InjectOptionalOneGrabTransformer(this);
            // One hand decides the pose. A second hand that grabs takes the tool over instead of stretching it.
            grabbable.MaxGrabPoints = 1;
        }

        void OnEnable() => held.Released += ShowController;

        void OnDisable()
        {
            held.Released -= ShowController;
            ShowController();
        }

        // ---- ITransformer: called by the Grabbable ----

        public void Initialize(IGrabbable grabbable) => grabbed = grabbable;

        public void BeginTransform()
        {
            Pose hand = NewestGrabPoint();
            Transform tool = grabbed.Transform;
            Quaternion toHand = Quaternion.Inverse(hand.rotation);
            toolInGrabPoint = new Pose(toHand * (tool.position - hand.position), toHand * tool.rotation);
            grabbedAt = Time.time;
        }

        public void UpdateTransform()
        {
            Pose pose = CarriedPose();
            if (gripPose != null && held.ControllerInHand && TryGetSeatSource(held.Hand, out Pose controller))
            {
                if (hideController) HideController(held.Hand);
                Pose seated = SeatedPose(controller, held.Hand);
                float settled = settleSeconds <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, (Time.time - grabbedAt) / settleSeconds);
                pose = new Pose(Vector3.Lerp(pose.position, seated.position, settled),
                                Quaternion.Slerp(pose.rotation, seated.rotation, settled));
            }
            if (physicalHold != null && physicalHold.isActiveAndEnabled) physicalHold.Follow(pose);
            else grabbed.Transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        public void EndTransform() { }

        // ---- Poses ----

        // HeldState reports the hand that grabbed last, so follow that hand's grab point too.
        Pose NewestGrabPoint() => grabbed.GrabPoints[grabbed.GrabPoints.Count - 1];

        // Where the tool is if it simply moves with the hand, keeping the pose it was picked up in.
        Pose CarriedPose()
        {
            Pose hand = NewestGrabPoint();
            return new Pose(hand.position + hand.rotation * toolInGrabPoint.position, hand.rotation * toolInGrabPoint.rotation);
        }

        // Where the tool is when its grip pose sits in the controller.
        // The pose the offset and turn are measured from.
        bool TryGetSeatSource(Handedness hand, out Pose source)
            => seatFromAimPose ? ControllerAim.TryGetPose(hand, out source) : TryGetControllerPose(hand, out source);

        Pose SeatedPose(Pose controller, Handedness hand)
        {
            float side = mirrorForLeftHand && hand == Handedness.Left ? -1f : 1f;
            var offset = new Vector3(offsetInController.x * side, offsetInController.y, offsetInController.z);
            Quaternion turn = Quaternion.Euler(turnInController.x, turnInController.y * side, turnInController.z * side);
            Quaternion gripRotation = controller.rotation * turn;
            Vector3 gripPosition = controller.position + controller.rotation * offset;

            // The grip pose is fixed inside the tool, so work back from it to the tool's own pose.
            Transform tool = grabbed.Transform;
            Quaternion gripInTool = Quaternion.Inverse(tool.rotation) * gripPose.rotation;
            Vector3 gripOffsetInTool = Vector3.Scale(tool.InverseTransformPoint(gripPose.position), tool.lossyScale);
            Quaternion toolRotation = gripRotation * Quaternion.Inverse(gripInTool);
            return new Pose(gripPosition - toolRotation * gripOffsetInTool, toolRotation);
        }

        /// <summary>
        /// Where the tool sits when it is seated in that hand's controller now. False without a grip
        /// pose, before the tool's Grabbable has started, or when there is no camera rig.
        /// </summary>
        public bool TryGetSeatedPose(Handedness hand, out Pose pose)
        {
            pose = default;
            if (gripPose == null || grabbed == null || !TryGetSeatSource(hand, out Pose controller)) return false;
            pose = SeatedPose(controller, hand);
            return true;
        }

        // ---- The controller's own model ----

        // Hides the model of the controller in this hand. The rig draws it again when ForceOffVisibility is cleared.
        void HideController(Handedness hand)
        {
            if (hiddenControllers.Count > 0 && hiddenHand == hand) return;
            ShowController();       // the tool changed hands: give the other hand its controller back
            hiddenHand = hand;
            foreach (ControllerVisual visual in FindObjectsByType<ControllerVisual>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (visual.Controller == null || visual.Controller.Handedness != hand) continue;
                visual.ForceOffVisibility = true;
                hiddenControllers.Add(visual);
            }
        }

        void ShowController()
        {
            foreach (ControllerVisual visual in hiddenControllers)
                if (visual != null) visual.ForceOffVisibility = false;
            hiddenControllers.Clear();
        }

        // ---- The controller's pose ----

        /// <summary>The pose of that hand's controller in the world. Its forward (z) axis is the direction it points.</summary>
        internal static bool TryGetControllerPose(Handedness hand, out Pose pose)
        {
            pose = default;
            if (trackingSpace == null)
            {
                OVRCameraRig rig = FindAnyObjectByType<OVRCameraRig>();
                if (rig == null) return false;
                trackingSpace = rig.trackingSpace;
            }
            OVRInput.Controller controller = ControllerHaptics.ControllerOf(hand);
            pose = new Pose(trackingSpace.TransformPoint(OVRInput.GetLocalControllerPosition(controller)),
                            trackingSpace.rotation * OVRInput.GetLocalControllerRotation(controller));
            return true;
        }
    }
}
