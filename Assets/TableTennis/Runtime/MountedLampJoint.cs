using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace TableTennis
{
    /// <summary>
    /// A mounted lamp joint. Midterm: a custom XR Interaction Toolkit interactable let a hand rotate
    /// the segment without detaching it.
    /// Meta SDK port: NOT REBUILT YET, so the lamp keeps the pose it was saved in. The joint's
    /// limits and references are kept here so the interaction can be rebuilt on an Interaction SDK grab.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MountedLampJoint : MonoBehaviour
    {
        public bool wristHinge;
        public Vector3 hingeAxis = Vector3.right;
        public float angularLimit = 45f;
        public Quaternion restRotation = Quaternion.identity;
        public Transform lampBase;
        public Transform head;
        public float minimumHeadHeight = .12f;
        public float reachDistance = .12f;
        public float releaseDistance = .30f;
        [Tooltip("The visible segment a hand reaches for.")]
        [FormerlySerializedAs("m_Colliders")] public List<Collider> colliders = new List<Collider>();
    }
}
