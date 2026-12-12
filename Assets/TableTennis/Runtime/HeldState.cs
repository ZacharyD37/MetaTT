using System;
using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Answers, for a Meta Interaction SDK <see cref="Grabbable"/>, the questions the midterm asked
    /// XR Interaction Toolkit: is this object held, by which hand, and is that hand's trigger down?
    /// It listens to the Grabbable's pointer events, so it works for controller grabs and hand grabs alike.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeldState : MonoBehaviour
    {
        /// <summary>True while at least one hand or controller is grabbing the object.</summary>
        public bool IsHeld => holders.Count > 0;
        /// <summary>False until the first grab whose hand could be identified.</summary>
        public bool HasHand { get; private set; }
        /// <summary>
        /// The hand that holds the object; with two hands on it, the one that grabbed last.
        /// Stays valid after release, for release feedback.
        /// </summary>
        public Handedness Hand { get; private set; }
        public event Action Grabbed;
        public event Action Released;

        Grabbable grabbable;
        readonly List<Holder> holders = new List<Holder>();     // in the order they grabbed

        struct Holder
        {
            public int pointer;         // identifier of the grabbing interactor's pointer
            public bool hasHand;
            public Handedness hand;
        }

        /// <summary>The object's HeldState, added on first use so scenes do not have to carry one.</summary>
        public static HeldState For(GameObject target)
            => target.TryGetComponent(out HeldState state) ? state : target.AddComponent<HeldState>();

        void Awake() => grabbable = GetComponent<Grabbable>();

        void OnEnable()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            if (grabbable != null) grabbable.WhenPointerEventRaised += OnPointerEvent;
        }

        void OnDisable()
        {
            if (grabbable != null) grabbable.WhenPointerEventRaised -= OnPointerEvent;
            // No Released event here: this also runs while a scene unloads, when listeners are being destroyed.
            holders.Clear();
        }

        void OnPointerEvent(PointerEvent pointer)
        {
            switch (pointer.Type)
            {
                case PointerEventType.Select:
                    bool first = holders.Count == 0;
                    Forget(pointer.Identifier);
                    // An interactor passes itself as the event data unless a project overrides it.
                    bool hasHand = TryGetHand(pointer.Data as Component, out Handedness hand);
                    holders.Add(new Holder { pointer = pointer.Identifier, hasHand = hasHand, hand = hand });
                    UseNewestHand();
                    if (first) Grabbed?.Invoke();
                    break;
                case PointerEventType.Unselect:
                case PointerEventType.Cancel:
                    if (!Forget(pointer.Identifier)) break;
                    if (holders.Count == 0) Released?.Invoke();
                    else UseNewestHand();       // the other hand still holds it
                    break;
            }
        }

        bool Forget(int pointer) => holders.RemoveAll(holder => holder.pointer == pointer) > 0;

        void UseNewestHand()
        {
            for (int i = holders.Count - 1; i >= 0; i--)
            {
                if (!holders[i].hasHand) continue;
                Hand = holders[i].hand;
                HasHand = true;
                return;
            }
        }

        // Hand interactors sit under an IHand, controller interactors under an IController.
        static bool TryGetHand(Component interactor, out Handedness hand)
        {
            hand = Handedness.Right;
            if (interactor == null) return false;
            IHand trackedHand = interactor.GetComponentInParent<IHand>();
            if (trackedHand != null) { hand = trackedHand.Handedness; return true; }
            IController controller = interactor.GetComponentInParent<IController>();
            if (controller != null) { hand = controller.Handedness; return true; }
            return false;
        }

        /// <summary>True when the holding hand has a Touch controller in it (not a tracked bare hand).</summary>
        public bool ControllerInHand
            => HasHand && (OVRInput.GetActiveController() & ControllerHaptics.ControllerOf(Hand)) != 0;

        /// <summary>Index trigger of the holding hand's controller, 0 to 1. Zero for a bare hand.</summary>
        public float TriggerValue => !IsHeld || !HasHand ? 0f
            : OVRInput.Get(Hand == Handedness.Left ? OVRInput.RawAxis1D.LIndexTrigger : OVRInput.RawAxis1D.RIndexTrigger);

        public bool TriggerHeld => TriggerValue > .5f;

        /// <summary>Vibrates the controller of the hand that holds, or last held, this object.</summary>
        public void Pulse(float amplitude, float seconds)
        {
            if (HasHand) ControllerHaptics.Pulse(Hand, amplitude, seconds);
        }
    }
}
