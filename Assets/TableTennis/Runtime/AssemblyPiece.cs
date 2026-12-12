using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;
using UnityEngine.Serialization;

namespace TableTennis
{
    /// <summary>
    /// A workbench part that is carried to a socket: the blade or a rubber sheet.
    /// The station locks a part once it is seated, so it cannot be pulled out in the middle of a step.
    /// </summary>
    public sealed class AssemblyPiece : MonoBehaviour
    {
        [Tooltip("The point on this part that lines up with a socket's attach pose.")]
        [FormerlySerializedAs("m_AttachTransform")] public Transform attachTransform;
        [SerializeField, HideInInspector, FormerlySerializedAs("locked")] bool isLocked;
        HeldState held;

        public bool IsHeld => held != null && held.IsHeld;

        /// <summary>A locked part cannot be grabbed by a hand or a controller.</summary>
        public bool Locked
        {
            get => isLocked;
            set { isLocked = value; ApplyLock(); }
        }

        void Awake()
        {
            held = HeldState.For(gameObject);
            ApplyLock();
        }

        // Switching the interactables off is what refuses the grab; one that is in progress is cancelled.
        void ApplyLock()
        {
            foreach (var grab in GetComponentsInChildren<GrabInteractable>(true)) grab.enabled = !isLocked;
            foreach (var grab in GetComponentsInChildren<HandGrabInteractable>(true)) grab.enabled = !isLocked;
        }
    }
}
