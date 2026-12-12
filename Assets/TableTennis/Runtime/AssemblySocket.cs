using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace TableTennis
{
    /// <summary>
    /// A snap zone that only accepts the part the station is waiting for. When that part is let go
    /// inside this trigger volume it is seated at the attach pose and held there, which also carries
    /// the blade along while the jig turns it over.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class AssemblySocket : MonoBehaviour
    {
        public AssemblyStation station;
        public bool bladeSlot;
        [Tooltip("Where the part's attach point ends up. This object's own pose if empty.")]
        [FormerlySerializedAs("m_AttachTransform")] public Transform attachTransform;
        [SerializeField, FormerlySerializedAs("m_SocketActive")] bool active = true;

        public AssemblyPiece Seated { get; private set; }
        /// <summary>Raised once, when an accepted part is seated.</summary>
        public event Action<AssemblyPiece> PieceSeated;

        Rigidbody seatedBody;
        bool seatedBodyWasKinematic;

        /// <summary>Switching the socket off lets go of the seated part.</summary>
        public bool socketActive
        {
            get => active;
            set { active = value; if (!value) Release(); }
        }

        void OnTriggerStay(Collider other)
        {
            if (!active || Seated != null || station == null) return;
            var piece = other.GetComponentInParent<AssemblyPiece>();
            // A part still in the hand only hovers. It is seated when the hand lets go.
            if (piece == null || piece.IsHeld || !station.Accepts(piece.transform, bladeSlot)) return;
            Seat(piece);
        }

        void Seat(AssemblyPiece piece)
        {
            Seated = piece;
            seatedBody = piece.GetComponent<Rigidbody>();
            if (seatedBody != null)
            {
                seatedBodyWasKinematic = seatedBody.isKinematic;
                if (!seatedBody.isKinematic)
                {
                    seatedBody.linearVelocity = Vector3.zero;
                    seatedBody.angularVelocity = Vector3.zero;
                }
                seatedBody.isKinematic = true;
            }
            Align();
            PieceSeated?.Invoke(piece);
        }

        void LateUpdate()
        {
            if (Seated == null) return;
            if (!Seated.gameObject.activeInHierarchy || Seated.IsHeld) { Release(); return; }
            Align();
        }

        // Move the part so that its attach point coincides with this socket's attach pose.
        void Align()
        {
            Transform part = Seated.transform;
            Transform partAttach = Seated.attachTransform != null ? Seated.attachTransform : part;
            Transform target = attachTransform != null ? attachTransform : transform;
            Quaternion attachInPart = Quaternion.Inverse(part.rotation) * partAttach.rotation;
            Vector3 offsetInPart = Quaternion.Inverse(part.rotation) * (partAttach.position - part.position);
            Quaternion rotation = target.rotation * Quaternion.Inverse(attachInPart);
            part.SetPositionAndRotation(target.position - rotation * offsetInPart, rotation);
        }

        void Release()
        {
            if (seatedBody != null) seatedBody.isKinematic = seatedBodyWasKinematic;
            seatedBody = null;
            Seated = null;
        }

        void OnDisable() => Release();
    }
}
