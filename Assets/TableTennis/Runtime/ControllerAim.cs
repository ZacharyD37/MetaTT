using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using XRController = UnityEngine.InputSystem.XR.XRController;

namespace TableTennis
{
    /// <summary>
    /// The pose a controller points with (OpenXR calls it the aim or pointer pose): at the front of
    /// the controller, looking along the pointing direction.
    ///
    /// The midterm project's rig moved its controller objects with this pose, and the racket's place
    /// in the hand was measured from it. To hold the racket the same way here, the same pose is needed.
    ///
    /// Two ways to get it:
    ///  1. From the Input System's XR controller device ("pointerPosition", "pointerRotation"): the
    ///     very same value the midterm's rig read. Used when the device is there and its pose lies
    ///     where the controller is (a pose from a different tracking space would not).
    ///  2. Otherwise from OVRInput's controller pose. Both poses are fixed to the same controller, so
    ///     the first always sits at the same place seen from the second; that place is learnt while
    ///     the first is available and the hand is calm, and used here. A racket then stays where it
    ///     is in the hand when the source changes for a frame (seen in headset logs during play).
    ///     Until it has been learnt: the pointer offset that Meta's Interaction SDK itself uses for
    ///     the Touch Plus controller (FromOVRControllerDataSource, TOUCHPLUS_POINTERS).
    /// The log says which of them is in use whenever that changes.
    /// </summary>
    public static class ControllerAim
    {
        // Meta's pointer pose inside OVRInput's controller pose, for the right hand; the left is the mirror image.
        static readonly Vector3 PointerPlace = new Vector3(-.008f, .00014f, .03f);
        const float PointerTurn = -5f;                  // degrees about the controller's up axis
        const float FurthestFromController = .15f;      // metres: an aim pose further from the controller than this is not this controller's

        // ---- Learning where the aim pose sits in OVRInput's controller pose ----
        // Only while the controller moves slowly: the two sources may look ahead in time by different
        // amounts, which shifts one against the other in a swing.
        const float LearnBelowSpeed = .5f;              // m/s
        const float LearnShare = .05f;                  // each calm frame moves the learnt place this far towards the measured one
        const int FramesToLearn = 40;
        static readonly Pose[] learntPlace = new Pose[2];
        static readonly int[] framesLearnt = new int[2];

        static Transform trackingSpace;
        static readonly string[] sourceInUse = new string[2];

        /// <summary>The aim pose of that hand's controller in the world. False when there is no camera rig.</summary>
        public static bool TryGetPose(Handedness hand, out Pose pose)
        {
            pose = default;
            if (!ControllerAlignedGrip.TryGetControllerPose(hand, out Pose controller)) return false;
            int index = hand == Handedness.Left ? 0 : 1;
            if (TryFromInputSystem(hand, controller, out pose))
            {
                Learn(index, hand, controller, pose);
                Report(hand, "the Input System's pointer pose (as in the midterm)");
                return true;
            }
            if (framesLearnt[index] >= FramesToLearn)
            {
                pose = new Pose(controller.position + controller.rotation * learntPlace[index].position,
                                controller.rotation * learntPlace[index].rotation);
                Report(hand, "OVRInput's controller pose with the place learnt from the Input System");
                return true;
            }
            float side = hand == Handedness.Left ? -1f : 1f;
            var place = new Vector3(PointerPlace.x * side, PointerPlace.y, PointerPlace.z);
            pose = new Pose(controller.position + controller.rotation * place,
                            controller.rotation * Quaternion.AngleAxis(PointerTurn * side, Vector3.up));
            Report(hand, "OVRInput's controller pose with Meta's pointer offset");
            return true;
        }

        // Takes one more calm frame into the learnt place of the aim pose inside the controller pose.
        static void Learn(int index, Handedness hand, Pose controller, Pose aim)
        {
            if (OVRInput.GetLocalControllerVelocity(ControllerHaptics.ControllerOf(hand)).magnitude > LearnBelowSpeed) return;
            Quaternion toController = Quaternion.Inverse(controller.rotation);
            var measured = new Pose(toController * (aim.position - controller.position), toController * aim.rotation);
            learntPlace[index] = framesLearnt[index] == 0 ? measured
                : new Pose(Vector3.Lerp(learntPlace[index].position, measured.position, LearnShare),
                           Quaternion.Slerp(learntPlace[index].rotation, measured.rotation, LearnShare));
            if (++framesLearnt[index] != FramesToLearn) return;
            Vector3 mm = learntPlace[index].position * 1000f, turn = learntPlace[index].rotation.eulerAngles;
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null,
                "[MetaTT] Aim pose of the {0} controller sits at ({1:0.0}, {2:0.0}, {3:0.0}) mm, turned ({4:0.0}, {5:0.0}, {6:0.0}) degrees, in OVRInput's controller pose.",
                hand, mm.x, mm.y, mm.z, turn.x, turn.y, turn.z);
        }

        static bool TryFromInputSystem(Handedness hand, Pose controller, out Pose pose)
        {
            pose = default;
            XRController device = hand == Handedness.Left ? XRController.leftHand : XRController.rightHand;
            if (device == null || !device.added) return false;
            var place = device.TryGetChildControl<Vector3Control>("pointerPosition");
            var turn = device.TryGetChildControl<QuaternionControl>("pointerRotation");
            if (place == null || turn == null) return false;
            Quaternion rotation = turn.ReadValue();
            // A device that has not been tracked yet reports an all-zero rotation.
            if (rotation.x == 0f && rotation.y == 0f && rotation.z == 0f && rotation.w == 0f) return false;

            if (trackingSpace == null)
            {
                OVRCameraRig rig = Object.FindAnyObjectByType<OVRCameraRig>();
                if (rig == null) return false;
                trackingSpace = rig.trackingSpace;
            }
            pose = new Pose(trackingSpace.TransformPoint(place.ReadValue()), trackingSpace.rotation * rotation);
            return Vector3.Distance(pose.position, controller.position) <= FurthestFromController;
        }

        static void Report(Handedness hand, string source)
        {
            int index = hand == Handedness.Left ? 0 : 1;
            if (sourceInUse[index] == source) return;
            sourceInUse[index] = source;
            Debug.Log($"[MetaTT] Aim pose of the {hand} controller comes from {source}.");
        }
    }
}
