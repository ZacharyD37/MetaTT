using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Keeps a hand that holds a racket from pointing at the panels.
    ///
    /// The Meta rig has a pointer on each controller and each tracked hand (Interaction SDK
    /// RayInteractor): aim at a panel, and the trigger (or a pinch) presses what is under the dot.
    /// A racket hand turns with every stroke, so its pointer would sweep over the panels during
    /// play, show its ray, and a trigger squeezed in a stroke could press a button there.
    /// So while a hand holds a racket, that hand's pointers are switched off and the free hand
    /// does the pointing. They come back when the racket is let go.
    ///
    /// Setup: on an object that is always active (Room control). The Editor menu
    /// MetaTT > Setup > Set Up Panel Pointing adds it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FreeHandPointing : MonoBehaviour
    {
        sealed class Pointer
        {
            public GameObject root;         // the RayInteractor's own object; its ray and dot are children of it
            public bool sideKnown;
            public Handedness side;
        }

        readonly List<Pointer> pointers = new List<Pointer>();
        readonly List<HeldState> rackets = new List<HeldState>();

        void Start()
        {
            foreach (RayInteractor ray in FindObjectsByType<RayInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                pointers.Add(new Pointer { root = ray.gameObject });
            foreach (TableTennisRacket racket in FindObjectsByType<TableTennisRacket>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                rackets.Add(HeldState.For(racket.gameObject));
            Debug.Log($"[MetaTT] {gameObject.scene.name}: {pointers.Count} panel pointers on the rig, {rackets.Count} rackets. A hand that holds a racket does not point.");
        }

        void Update()
        {
            bool racketInLeft = HoldsRacket(Handedness.Left), racketInRight = HoldsRacket(Handedness.Right);
            foreach (Pointer pointer in pointers)
            {
                if (pointer.root == null || !TryGetSide(pointer)) continue;
                bool free = !(pointer.side == Handedness.Left ? racketInLeft : racketInRight);
                if (pointer.root.activeSelf == free) continue;
                pointer.root.SetActive(free);
                Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
                    "[MetaTT] Panel pointer '{0}' of the {1} hand switched {2}.", pointer.root.name, pointer.side, free ? "on" : "off (racket in that hand)");
            }
        }

        // Held by the grip button or locked in the hand with B: both count (see RacketLock).
        bool HoldsRacket(Handedness side)
        {
            foreach (HeldState racket in rackets)
                if (racket != null && racket.IsHeld && racket.HasHand && racket.Hand == side) return true;
            return false;
        }

        // A pointer carries a reference to its controller (ControllerRef) or tracked hand (HandRef),
        // and that knows the side. The reference is filled in when the rig first switches the
        // pointer on, and it has data only while the controller or hand is tracked: asked earlier,
        // it has no side to give. So this asks again every frame until it gets an answer.
        static bool TryGetSide(Pointer pointer)
        {
            if (pointer.sideKnown) return true;
            if (!pointer.root.activeInHierarchy) return false;
            if (pointer.root.TryGetComponent(out IController controller))
            {
                if (!controller.IsConnected) return false;
                pointer.side = controller.Handedness;
            }
            else if (pointer.root.TryGetComponent(out IHand hand))
            {
                if (!hand.IsConnected) return false;
                pointer.side = hand.Handedness;
            }
            else return false;      // a pointer of some other kind: left alone
            pointer.sideKnown = true;
            return true;
        }
    }
}
