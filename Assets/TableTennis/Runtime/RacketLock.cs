using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.Input;
using Oculus.Interaction.Input.Visuals;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// The racket lock from the midterm: tap B (right controller) while holding the racket with a
    /// controller, and it stays in that hand without the grip button. Tap B again to let it go.
    /// Holding B together with X still switches rooms; that is not a tap (<see cref="ButtonTap"/>).
    ///
    /// How it works with the Interaction SDK: a Grabbable is held for as long as some pointer has it
    /// selected. Locking adds a pointer of this component's own to the racket's Grabbable and then
    /// switches the racket's grab interactables off, so the hand's own grab ends and no hand can
    /// take the racket meanwhile. To everything else (HeldState, RacketRest, PhysicalHold, the hidden
    /// controller model) the racket is simply still held, by the same hand.
    /// While locked, this component moves its pointer with the controller and tells PhysicalHold
    /// where the racket sits, every frame.
    ///
    /// With empty hands the same tap takes a racket: the one nearest the right controller comes
    /// into the right hand (the hand of the B button) and is locked there. So a player who cannot
    /// reach the rackets on the table can still play: sitting down, with a real desk in the way,
    /// or lifted by the height setting. (Seen in a headset log: a seated player whom the height
    /// setting had raised by 0.6 m had the rackets that far below his hands.)
    ///
    /// The lock is dropped when the app is paused or loses focus, like in the midterm, so a racket
    /// is never stuck to a hand after taking the headset off.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Grabbable), typeof(ControllerAlignedGrip), typeof(PhysicalHold))]
    public sealed class RacketLock : MonoBehaviour
    {
        const float LockPulse = .2f, LockPulseSeconds = .035f;      // the buzz that says "locked"; the midterm's values
        // After a racket is let go, a tap does not take one for this long: the tap that let it go
        // must not be answered by another racket in the same moment.
        const float NoTakingAfterLettingGo = .3f;
        const Handedness TakingHand = Handedness.Right;             // B is on the right controller

        // Every racket with a lock that is switched on, so that a tap with empty hands is answered by one of them only.
        static readonly List<RacketLock> rackets = new List<RacketLock>();
        static float letGoAt = float.NegativeInfinity;              // Time.unscaledTime

        public bool IsLocked { get; private set; }

        Grabbable grabbable;
        ControllerAlignedGrip grip;
        PhysicalHold hold;
        HeldState held;
        ButtonTap lockButton;
        int lockPointer;            // identifies this component's own pointer on the Grabbable
        object holderData;          // what the hand's grab passes along with its pointer events: its interactor. HeldState reads the hand from it.
        Handedness lockedHand;

        void Awake()
        {
            grabbable = GetComponent<Grabbable>();
            grip = GetComponent<ControllerAlignedGrip>();
            hold = GetComponent<PhysicalHold>();
            held = HeldState.For(gameObject);
            // Any number that no other pointer uses. The SDK's own identifiers are generated differently.
            lockPointer = unchecked(GetInstanceID() * 397) ^ 0x4C4F434B;
        }

        void OnEnable()
        {
            grabbable.WhenPointerEventRaised += RememberHolder;
            rackets.Add(this);
        }

        void OnDisable()
        {
            grabbable.WhenPointerEventRaised -= RememberHolder;
            rackets.Remove(this);
            Unlock();
        }

        void OnApplicationPause(bool paused) { if (paused) Unlock(); }
        void OnApplicationFocus(bool focused) { if (!focused) Unlock(); }

        void RememberHolder(PointerEvent pointer)
        {
            if (pointer.Type == PointerEventType.Select && pointer.Identifier != lockPointer) holderData = pointer.Data;
        }

        void Update()
        {
            if (lockButton.Tapped(OVRInput.RawButton.B, OVRInput.RawButton.X))
            {
                if (IsLocked) Unlock();
                else if (held.IsHeld && held.ControllerInHand) LockInto(held.Hand);
                else if (IsTheOneToTake()) TakeIntoHand();
            }
            if (IsLocked) KeepInHand();
        }

        // ---- Taking a racket with empty hands ----

        // True for the free racket nearest the taking hand, while no racket is held and none was just let go.
        bool IsTheOneToTake()
        {
            if (Time.unscaledTime - letGoAt < NoTakingAfterLettingGo) return false;
            if (!ControllerAlignedGrip.TryGetControllerPose(TakingHand, out Pose controller)) return false;
            float mine = (transform.position - controller.position).sqrMagnitude;
            foreach (RacketLock other in rackets)
            {
                if (other.IsLocked || other.held.IsHeld) return false;
                if (other != this && (other.transform.position - controller.position).sqrMagnitude < mine) return false;
            }
            return true;
        }

        void TakeIntoHand()
        {
            // HeldState reads the holding hand from what comes along with the pointer events: for a
            // grab that is the hand's interactor. Here the controller itself stands in for it.
            holderData = ControllerOf(TakingHand);
            LockInto(TakingHand);
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
                "[MetaTT] {0} taken into the {1} hand with B (locked: {2}).", name, TakingHand, IsLocked);
        }

        // The rig's own object for that hand's controller, as the controller's model knows it. Null when there is none.
        static Component ControllerOf(Handedness hand)
        {
            foreach (ControllerVisual visual in FindObjectsByType<ControllerVisual>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (visual.Controller != null && visual.Controller.Handedness == hand) return visual.Controller as Component;
            return null;
        }

        // ---- Locking ----

        void LockInto(Handedness hand)
        {
            lockedHand = hand;
            if (!ControllerAlignedGrip.TryGetControllerPose(lockedHand, out Pose controller)) return;
            // A pointer has to hover before it can select, and only a hovering pointer can be moved.
            Send(PointerEventType.Hover, controller);
            Send(PointerEventType.Select, controller);
            SetHandGrabs(false);
            IsLocked = true;
            ControllerHaptics.Pulse(lockedHand, LockPulse, LockPulseSeconds);
        }

        /// <summary>Lets the racket go if it is locked. It drops, and RacketRest brings it back to the table.</summary>
        public void Unlock()
        {
            if (!IsLocked) return;
            IsLocked = false;
            letGoAt = Time.unscaledTime;
            SetHandGrabs(true);
            ControllerAlignedGrip.TryGetControllerPose(lockedHand, out Pose controller);
            Send(PointerEventType.Unselect, controller);
            Send(PointerEventType.Unhover, controller);
        }

        void KeepInHand()
        {
            if (!ControllerAlignedGrip.TryGetControllerPose(lockedHand, out Pose controller)) return;
            Send(PointerEventType.Move, controller);
            // The SDK stops asking the grip for a pose when the hand's own grab is cancelled, so the
            // racket's place is passed on from here. Twice in a frame does no harm.
            if (grip.TryGetSeatedPose(lockedHand, out Pose seated)) hold.Follow(seated);
        }

        void Send(PointerEventType type, Pose pose)
            => grabbable.ProcessPointerEvent(new PointerEvent(lockPointer, type, pose, holderData));

        // Switching the interactables off refuses new grabs and cancels the one in progress (as AssemblyPiece does).
        void SetHandGrabs(bool allowed)
        {
            foreach (var grab in GetComponentsInChildren<GrabInteractable>(true)) grab.enabled = allowed;
            foreach (var grab in GetComponentsInChildren<HandGrabInteractable>(true)) grab.enabled = allowed;
        }
    }
}
