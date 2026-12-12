using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// The rackets that lie ready at the player's end of the table.
    ///
    /// The player stands in one place in this room, so a racket must never end up out of reach, and
    /// a spare racket must not lie where balls land. Two rules do that:
    ///  1. A racket that is let go goes back to its place: as soon as it reaches the floor, otherwise
    ///     after <see cref="ReturnAfterSeconds"/> seconds.
    ///  2. While one racket is in the hand, the others are put away. They are back on the table the
    ///     moment the hand is empty.
    /// To change rackets: let go of one, pick up the other.
    ///
    /// A racket in its place is kinematic: it lies exactly as it was put, does not settle, rock or
    /// tremble on the table, and a ball cannot knock it off. Only a racket that was let go is an
    /// ordinary falling body, until it is put back.
    ///
    /// Setup: on the parent of the rackets, with <see cref="rackets"/> filled. Each racket's place is
    /// where it is when the scene starts, kept relative to this object. On each racket's Grabbable
    /// "Force Kinematic Disabled" must be on, so that a racket taken from its place (kinematic) falls
    /// when it is let go instead of hanging in the air.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RacketRest : MonoBehaviour
    {
        // Short, so a racket that was put down or thrown is not missing for long. Passing it from hand
        // to hand does not need the time: the second hand takes the racket straight out of the first.
        const float ReturnAfterSeconds = 1.5f;
        const float FloorBand = .25f;           // metres above the floor that count as "dropped"; same as WorkbenchReturn

        [Tooltip("The rackets to look after. Each needs a Rigidbody and a Grabbable.")]
        public Rigidbody[] rackets;
        [Tooltip("A point on the floor. Leave empty when the floor is at height 0.")]
        public Transform floor;

        // One entry per racket, in the order of the rackets array.
        struct Place
        {
            public Vector3 position;        // relative to this object
            public Quaternion rotation;
            public HeldState held;
            public bool isAway;             // let go somewhere else and not back yet
            public float letGoAt;
        }
        Place[] places;

        // ---- Start-up ----

        void Start()
        {
            places = new Place[rackets.Length];
            for (int i = 0; i < rackets.Length; i++)
            {
                Transform racket = rackets[i].transform;
                places[i] = new Place
                {
                    position = transform.InverseTransformPoint(racket.position),
                    rotation = Quaternion.Inverse(transform.rotation) * racket.rotation,
                    held = HeldState.For(racket.gameObject)
                };
                rackets[i].isKinematic = true;      // it starts in its place
            }
        }

        // ---- Every frame ----

        void Update()
        {
            bool anyHeld = false;
            for (int i = 0; i < rackets.Length; i++) anyHeld |= places[i].held.IsHeld;

            for (int i = 0; i < rackets.Length; i++)
            {
                if (places[i].held.IsHeld)
                {
                    // Whenever it is let go next, it will be somewhere else.
                    places[i].isAway = true;
                    places[i].letGoAt = Time.time;
                    continue;
                }
                ShowSpare(i, !anyHeld);
                if (rackets[i].gameObject.activeSelf && ShouldGoBack(i)) PutBack(i);
            }
        }

        // A racket nobody holds is on the table only while every hand is empty.
        void ShowSpare(int i, bool show)
        {
            GameObject racket = rackets[i].gameObject;
            if (racket.activeSelf == show) return;
            racket.SetActive(show);
            if (show) PutBack(i);
        }

        bool ShouldGoBack(int i)
        {
            float floorHeight = floor != null ? floor.position.y : 0f;
            // The floor check is not limited to rackets that were held: one knocked off the table returns too.
            if (rackets[i].position.y < floorHeight + FloorBand) return true;
            return places[i].isAway && Time.time - places[i].letGoAt >= ReturnAfterSeconds;
        }

        void PutBack(int i)
        {
            Rigidbody racket = rackets[i];
            Vector3 position = transform.TransformPoint(places[i].position);
            Quaternion rotation = transform.rotation * places[i].rotation;
            if (!racket.isKinematic)
            {
                racket.linearVelocity = Vector3.zero;
                racket.angularVelocity = Vector3.zero;
            }
            // Both the body and the transform, so that neither physics nor rendering shows the old place for a frame.
            racket.isKinematic = true;      // in its place it lies still
            racket.position = position;
            racket.rotation = rotation;
            racket.transform.SetPositionAndRotation(position, rotation);
            places[i].isAway = false;
        }
    }
}
