using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Midterm: an XR Interaction Toolkit grab transformer that lined the handle up with the visible
    /// controller and corrected velocity tracking for the racket's centre of mass.
    /// Meta SDK port: NOT REBUILT YET. A racket or tool is held with the Interaction SDK's default grab,
    /// which keeps the pose it was picked up in and moves it kinematically. The measured grip trim is
    /// kept on the component so the alignment can be rebuilt on Meta's controller pose and checked on
    /// the headset. The old controller references point at the removed XR Origin and are empty.
    /// </summary>
    public sealed class RacketControllerGrip : MonoBehaviour
    {
        public Transform leftController, rightController;
        public Transform leftGripPose, rightGripPose;
        public Vector3 positionTrim;
        public Vector3 rotationTrim;

        /// <summary>
        /// PhysX integrates linear velocity at the centre of mass, so a wrist rotation of a
        /// velocity-tracked body needs this offset. Kept for the physically driven hold.
        /// </summary>
        internal static void CompensateTrackedCentreOfMass(Rigidbody body, float dt)
        {
            if (dt <= 0f) return;
            Vector3 angular = Vector3.ClampMagnitude(body.angularVelocity, body.maxAngularVelocity);
            float speed = angular.magnitude;
            if (speed < .0001f) return;
            Vector3 offset = body.worldCenterOfMass - body.position;
            Quaternion step = Quaternion.AngleAxis(speed * dt * Mathf.Rad2Deg, angular / speed);
            body.linearVelocity += (step * offset - offset) / dt;
        }
    }
}
