using Oculus.Interaction;
using UnityEngine;

namespace TableTennis
{
    /// <summary>A short controller pulse when an object is picked up, and a lighter one when it is let go.</summary>
    public sealed class InteractionFeedback : MonoBehaviour
    {
        HeldState held;

        void Awake()
        {
            // Objects that are not grabbable (a mounted joint, a push button) have nothing to report yet.
            if (GetComponent<Grabbable>() != null) held = HeldState.For(gameObject);
        }

        void OnEnable()
        {
            if (held == null) return;
            held.Grabbed += OnGrabbed;
            held.Released += OnReleased;
        }

        void OnDisable()
        {
            if (held == null) return;
            held.Grabbed -= OnGrabbed;
            held.Released -= OnReleased;
        }

        void OnGrabbed() => held.Pulse(.18f, .03f);
        void OnReleased() => held.Pulse(.09f, .02f);
    }
}
