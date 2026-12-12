using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// How the opponent's racket moves for one stroke, so that the stroke can be read before the
    /// ball is struck: a backswing, a forward swing on an arc about the shoulder that arrives at the
    /// contact at its fastest, a follow-through, and the way back.
    ///
    /// Plain arithmetic, no scene access. The racket's place is given as an offset from the point
    /// where the ball is met; the caller adds it to that point.
    ///
    /// What the stroke shows is worked out from the ball the opponent sends (<see cref="For"/>):
    ///  - The racket travels, at the contact, the way the rubber has to brush the ball to give it
    ///    its spin: upwards for topspin, forwards and down for backspin, across for sidespin, and
    ///    any mixture of these. A ball without spin gets a racket that goes straight through.
    ///  - The face leans away from that brush: closed over the ball for topspin, open under it for
    ///    backspin, turned to the side for sidespin. More spin, more lean.
    ///  - More spin is a faster brush, more pace a faster push through the ball: a faster, longer swing.
    /// That is what coaches tell a receiver to watch: which way the racket is moving in the moment of
    /// the contact gives the kind of spin, how much faster than the ball it moves gives the amount,
    /// and an open face means backspin.
    ///
    /// NOTE: a brush upwards or sideways is drawn larger than the rubber model needs
    /// (<see cref="BrushShown"/>). The opponent's topspin and sidespin are light off the racket, and
    /// the racket motion that makes exactly that is too small to be read across a table. A brush
    /// downwards is drawn nearly true (<see cref="BackspinBrushShown"/>): its backspin is a
    /// player's. The direction of the brush and the order of the strokes by spin are true.
    ///
    /// Why this timing: studies of players judging an opponent's stroke find that the information is
    /// picked up from the arm and racket in the moments just before the contact, and measurements
    /// of forehand topspin strokes put the racket's top speed at the contact. So the racket speeds
    /// up steadily through the forward swing, is fastest at the contact, and slows down after it.
    /// The times are shorter than a top player's full stroke (about 0.4 s back and 0.5 s forward with
    /// the body) because the whole swing has to fit into the ball's flight to the opponent.
    /// </summary>
    public struct OpponentSwing
    {
        // ---- Timing, seconds ----
        public const float BackswingSeconds = .3f;
        public const float ForwardSeconds = .16f;
        public const float FollowSeconds = .22f;
        public const float ReturnSeconds = .3f;
        /// <summary>From the start of the backswing to the contact.</summary>
        public const float SecondsBeforeContact = BackswingSeconds + ForwardSeconds;

        // ---- The stroke that is shown for a ball ----
        const float BallRadius = TableTennisBall.DiameterMetres * .5f;
        // The rubber's speed across the ball, as a multiple of the ball's surface speed from its spin:
        // for a brush upwards or sideways, and for a brush straight down (in between for a slanting one).
        const float BrushShown = 3.5f, BackspinBrushShown = 1.3f;
        const float SpinWorthShowing = .05f;        // m/s of surface speed (2.5 rad/s) below which the ball counts as without spin
        const float MostClosed = 60f, MostOpen = 85f;   // degrees the face can lean from square: over the ball, and under it
        const float HalfLeanAt = 1.2f;              // m/s of surface speed (60 rad/s) at which the face leans half of that
        const float Rebound = .85f;                 // share of the closing speed the ball keeps off the rubber; only to size the push
        const float LeastPush = .2f;                // m/s: the racket never backs away from the ball
        const float HardlyMoving = .2f;             // m/s: below this the racket only blocks

        // ---- The arc ----
        // The racket head travels on a circle about a point near the shoulder. The limits keep the
        // curve gentle for a ball close to the body and inside the arm's length for one far from it.
        const float SmallestArc = .6f, LargestArc = .9f;        // radius, metres
        // A racket that speeds up steadily to the contact speed covers speed * time / 2. The limits
        // keep a very slow stroke visible and a very fast one near the figure.
        const float ShortestSwing = .12f, LongestBackswing = .6f, LongestFollow = .6f;     // metres along the arc
        const float FaceTurnsWithArm = .6f;         // share of the arm's turn the racket makes with it; the wrist takes up the rest

        /// <summary>At the contact: out of the rubber, towards the ball. Unit length.</summary>
        public Vector3 faceNormal;
        /// <summary>The way the racket travels at the contact. Unit length.</summary>
        public Vector3 direction;
        /// <summary>The racket's speed at the contact, m/s. Zero: no swing is planned.</summary>
        public float speed;
        /// <summary>From the centre of the arc to the ball at the contact. Unit length, at right angles to <see cref="direction"/>.</summary>
        public Vector3 armWay;
        float radius;       // of the arc, metres

        public bool IsPlanned => speed > 0f;

        /// <summary>
        /// The swing that is shown for a stroke. All in table space.
        /// </summary>
        /// <param name="incoming">The ball's velocity before the stroke, m/s.</param>
        /// <param name="outgoing">The ball's velocity after it, m/s.</param>
        /// <param name="outgoingSpin">The ball's spin after it, rad/s.</param>
        /// <param name="pivotToBall">From the point the arm swings about (the shoulder, or the elbow on a backhand) to the ball at the contact, metres.</param>
        public static OpponentSwing For(Vector3 incoming, Vector3 outgoing, Vector3 outgoingSpin, Vector3 pivotToBall)
        {
            var level = new Vector3(outgoing.x, 0f, outgoing.z);
            Vector3 forward = level.sqrMagnitude > .01f ? level.normalized : Vector3.back;

            // The racket is behind the ball. The spin moves the ball's rear surface this way, so the
            // rubber has to travel this way across it to make that spin.
            Vector3 rearSurface = -BallRadius * Vector3.Cross(outgoingSpin, forward);
            float surfaceSpeed = rearSurface.magnitude;
            bool spins = surfaceSpeed > SpinWorthShowing;
            Vector3 brushWay = spins ? rearSurface / surfaceSpeed : Vector3.zero;

            // The face leans away from the brush. Under the ball it can lean further than over it.
            float most = brushWay.y < 0f ? Mathf.Lerp(MostClosed, MostOpen, -brushWay.y) : MostClosed;
            float lean = spins ? most * surfaceSpeed / (surfaceSpeed + HalfLeanAt) * Mathf.Deg2Rad : 0f;
            Vector3 normal = (Mathf.Cos(lean) * forward - Mathf.Sin(lean) * brushWay).normalized;
            Vector3 alongFace = brushWay - Vector3.Dot(brushWay, normal) * normal;
            if (spins) alongFace = alongFace.normalized;

            // Into the ball the racket moves as fast as it takes to turn the incoming ball round.
            float push = Vector3.Dot(outgoing - incoming, normal) / (1f + Rebound) + Vector3.Dot(incoming, normal);
            float brushShown = Mathf.Lerp(BrushShown, BackspinBrushShown, Mathf.Clamp01(-brushWay.y));
            Vector3 velocity = brushShown * surfaceSpeed * alongFace + Mathf.Max(push, LeastPush) * normal;

            float speed = velocity.magnitude;
            var swing = new OpponentSwing
            {
                faceNormal = normal,
                direction = speed > HardlyMoving ? velocity / speed : normal,
                speed = Mathf.Max(speed, HardlyMoving)
            };
            swing.SetArc(pivotToBall);
            return swing;
        }

        // The arc touches the racket's line of travel at the contact, with its centre on the side
        // of the shoulder.
        void SetArc(Vector3 pivotToBall)
        {
            Vector3 reach = pivotToBall - Vector3.Dot(pivotToBall, direction) * direction;
            if (reach.sqrMagnitude < .0025f) reach = Vector3.down - Vector3.Dot(Vector3.down, direction) * direction;  // swinging straight at or away from the shoulder
            if (reach.sqrMagnitude < .0025f) reach = Vector3.left - Vector3.Dot(Vector3.left, direction) * direction;
            radius = Mathf.Clamp(reach.magnitude, SmallestArc, LargestArc);
            armWay = reach.normalized;
        }

        /// <summary>
        /// Where the middle of the racket's blade is, as an offset from the point of contact.
        /// </summary>
        /// <param name="secondsToContact">Above zero before the contact, below zero after it.</param>
        public Vector3 OffsetAt(float secondsToContact)
        {
            if (!IsPlanned) return Vector3.zero;
            float angle = AngleAt(secondsToContact);
            return radius * ((Mathf.Cos(angle) - 1f) * armWay + Mathf.Sin(angle) * direction);
        }

        /// <summary>
        /// How far round the arc the arm is, in radians: zero at the contact and in the ready
        /// position, below zero in the backswing and the forward swing, above zero after the contact.
        /// </summary>
        public float AngleAt(float secondsToContact) => IsPlanned ? AlongArcAt(secondsToContact) / radius : 0f;

        /// <summary>The face's normal at that moment: it turns with the arm, so it is the planned one only at the contact.</summary>
        public Vector3 FaceNormalAt(float secondsToContact) => TurnedWithArm(faceNormal, secondsToContact);

        /// <summary>A direction fixed to the racket (its blade), given as it is at the contact, at that moment.</summary>
        public Vector3 TurnedWithArm(Vector3 atContact, float secondsToContact)
        {
            if (!IsPlanned) return atContact;
            float angle = FaceTurnsWithArm * AngleAt(secondsToContact);
            // Turning about the arc's axis (armWay x direction), by Rodrigues' formula.
            Vector3 axis = Vector3.Cross(armWay, direction);
            return Mathf.Cos(angle) * atContact + Mathf.Sin(angle) * Vector3.Cross(axis, atContact)
                   + (1f - Mathf.Cos(angle)) * Vector3.Dot(axis, atContact) * axis;
        }

        /// <summary>
        /// How much the racket's face is this stroke's face: 0 is the ready position's, 1 the stroke's.
        /// The face is set during the backswing and kept through the contact and the follow-through.
        /// </summary>
        public float FaceShareAt(float secondsToContact)
        {
            if (!IsPlanned || secondsToContact >= SecondsBeforeContact) return 0f;
            if (secondsToContact >= ForwardSeconds) return Smooth(1f - (secondsToContact - ForwardSeconds) / BackswingSeconds);
            if (secondsToContact >= -FollowSeconds) return 1f;
            return 1f - Smooth((-secondsToContact - FollowSeconds) / ReturnSeconds);
        }

        // Metres along the arc from the contact: below zero before it, above zero after it.
        float AlongArcAt(float secondsToContact)
        {
            float back = Mathf.Clamp(speed * ForwardSeconds * .5f, ShortestSwing, LongestBackswing);
            float follow = Mathf.Clamp(speed * FollowSeconds * .5f, ShortestSwing, LongestFollow);
            if (secondsToContact >= SecondsBeforeContact) return 0f;

            if (secondsToContact >= ForwardSeconds)
            {
                // Backswing: drawn back to the start of the forward swing, gently at both ends.
                float done = 1f - (secondsToContact - ForwardSeconds) / BackswingSeconds;
                return -back * Smooth(done);
            }
            if (secondsToContact >= 0f)
            {
                // Forward swing: steady speeding-up from rest, so the distance covered grows with the
                // square of the time gone, and the racket is at its fastest when it arrives.
                float gone = 1f - secondsToContact / ForwardSeconds;
                return -back * (1f - gone * gone);
            }
            float since = -secondsToContact;
            if (since <= FollowSeconds)
            {
                // Follow-through: steady slowing-down from the contact speed to rest.
                float left = 1f - since / FollowSeconds;
                return follow * (1f - left * left);
            }
            float returned = (since - FollowSeconds) / ReturnSeconds;
            return follow * (1f - Smooth(returned));
        }

        // 0 to 1 with no speed at either end.
        static float Smooth(float share)
        {
            share = Mathf.Clamp01(share);
            return share * share * (3f - 2f * share);
        }
    }
}
