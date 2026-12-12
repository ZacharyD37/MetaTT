using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// What a ball does when it hits the rubber of a racket: its velocity and spin after the hit,
    /// worked out from its velocity and spin before it. Plain arithmetic with no engine objects,
    /// so the same code runs in the game and in tests outside Unity.
    ///
    /// The model is the impulse model that table tennis robots are tuned with. Along the rubber's
    /// normal the ball bounces back, less lively the harder it hits. Along the surface the rubber
    /// is stretched and springs back, so the point of the ball that touches it does not merely stop
    /// sliding: its sideways speed is reversed. That spring is what turns a brushing stroke into
    /// spin, and incoming spin into a kick off the racket.
    ///
    /// The numbers are the fit for an inverted rubber in "Physics Models for Sim-to-Real Transfer in
    /// Professional-Level Robot Table Tennis", arXiv 2606.28805, section III-D, table IV.
    /// How the grip gives way on a thin contact (GripLimit, FullGripUpTo) is not from that paper;
    /// see their comments.
    /// </summary>
    public static class RubberImpact
    {
        // ---- Measured fit (arXiv 2606.28805, table IV) ----
        // Bounce along the normal: e_n = 0.878 - 0.020 * approach speed.
        const float NormalRestitutionAtRest = .878f;
        const float NormalRestitutionLossPerSpeed = .020f;
        // Spring along the surface: e_t = 0.819 - 0.010 * slip speed.
        const float TangentialRestitutionAtRest = .819f;
        const float TangentialRestitutionLossPerSpeed = .010f;
        // Share of the spin about the normal (a ball spinning like a top on the rubber) that survives.
        const float SpinKeptAboutNormal = .805f;

        // ---- Not measured ----
        // The fit is a straight line; this keeps it from running out to a dead rubber at speeds past its data.
        const float LowestNormalRestitution = .5f;
        // Rubber cannot pull sideways harder than this multiple of how hard the ball presses into it.
        // The paper's model has no such limit, but without one a ball that barely grazes the rubber
        // would take the full spin. NOTE: chosen, not measured. A heavy serve needs about 1.35 or more
        // (its sideways push is that multiple of its push into the rubber).
        // History: 1.5 in builds 14 and 15; 2.5 in build 16, which made the rubber hold on to every
        // push and chop, so that the ball answered its own spin and hardly the stroke ("too sticky"
        // in play: a push against backspin left the racket flat or downward at any racket angle).
        public const float GripLimit = 1.5f;
        // Up to this share of the limit the rubber grips fully, as measured. Beyond it parts of the
        // contact begin to slip: the sideways push grows more and more slowly and comes up to the
        // limit without a corner. NOTE: chosen, not measured. With a hard corner at the limit a
        // stroke gave the full spring of the rubber right up to it and then suddenly a slide; with
        // this, opening the racket a little more gives a little less bite, the way a push is aimed.
        const float FullGripUpTo = .5f;
        // A slower approach than this is a ball resting or rolling on the rubber, not a hit. Kept above
        // the physics engine's own bounce threshold (0.1 m/s), so every hit handled here was also bounced there.
        public const float GentlestHit = .15f;

        // ---- The ball ----
        const float Radius = TableTennisBall.DiameterMetres * .5f;
        // r^2 m / I for a thin hollow shell (I = 2/3 m r^2): how much more easily a push at the
        // surface turns the ball than it moves it.
        const float ShellTurnFactor = 1.5f;

        /// <summary>The ball after a hit, and what kind of hit it was.</summary>
        public struct Rebound
        {
            public Vector3 velocity;        // m/s, world
            public Vector3 spin;            // angular velocity, rad/s, world
            public float approachSpeed;     // m/s into the rubber, before the hit
            public float slipSpeed;         // m/s of the touching point across the rubber, before the hit
            public bool slid;               // full grip would have needed more than the grip limit
            public float gripKept;          // the sideways push as a share of what full grip gives (1: gripped throughout)
        }

        /// <summary>How much of its approach speed the ball keeps along the normal (0..1).</summary>
        public static float NormalRestitution(float approachSpeed)
            => Mathf.Max(LowestNormalRestitution,
                NormalRestitutionAtRest - NormalRestitutionLossPerSpeed * Mathf.Abs(approachSpeed));

        /// <summary>How much of the slip speed the rubber's sideways spring gives back, reversed (0..1).</summary>
        public static float TangentialRestitution(float slipSpeed)
            => Mathf.Clamp01(TangentialRestitutionAtRest - TangentialRestitutionLossPerSpeed * Mathf.Abs(slipSpeed));

        /// <summary>
        /// The ball's velocity and spin after hitting rubber. The racket is taken as immovable: it is
        /// some sixty times heavier than the ball, or held.
        /// </summary>
        /// <param name="velocity">Ball velocity before the hit, m/s.</param>
        /// <param name="spin">Ball angular velocity before the hit, rad/s.</param>
        /// <param name="surfaceVelocity">Velocity of the rubber at the point of contact, m/s.</param>
        /// <param name="normal">Unit vector out of the rubber, toward the ball.</param>
        /// <returns>False when the ball is not moving into the rubber fast enough to count as a hit.</returns>
        public static bool TryRebound(Vector3 velocity, Vector3 spin, Vector3 surfaceVelocity, Vector3 normal,
            out Rebound after)
        {
            after = default;
            Vector3 relative = velocity - surfaceVelocity;
            float approach = -Vector3.Dot(relative, normal);
            if (approach < GentlestHit) return false;

            Vector3 along = relative + approach * normal;                         // the part along the surface
            Vector3 slip = along + Vector3.Cross(spin, -Radius * normal);          // of the ball's touching point
            float bounce = NormalRestitution(approach);
            Vector3 push = SidewaysPush(slip, approach, bounce, out bool slid, out float gripKept);    // change of velocity, m/s

            after.velocity = surfaceVelocity + along + push + bounce * approach * normal;
            // The push acts at the ball's surface, so it also turns the ball.
            Vector3 turned = spin + ShellTurnFactor / Radius * Vector3.Cross(push, normal);
            after.spin = turned - (1f - SpinKeptAboutNormal) * Vector3.Dot(turned, normal) * normal;
            after.approachSpeed = approach;
            after.slipSpeed = slip.magnitude;
            after.slid = slid;
            after.gripKept = gripKept;
            return true;
        }

        // The thinnest contact TryFindRacket will answer with: the sideways part of the racket's push on
        // the ball as a share of the whole push. Kept inside what the rubber can give (GripLimit):
        // at 0.8 the sideways push is 1.33 times the push into the rubber.
        const float ThinnestFound = .8f;
        const int Refinements = 8;

        /// <summary>
        /// The other way round: the racket that turns one ball into another. From the ball before and
        /// after a hit it finds the rubber's normal and the rubber's velocity at the contact for which
        /// <see cref="TryRebound"/> gives that result. The opponent's racket is shown moving like this,
        /// so what the player sees is the stroke that makes the ball that comes.
        ///
        /// Exact when one touch can make the asked change (the spin change is at right angles to the
        /// velocity change, and the contact is not thinner than the rubber can grip). Otherwise the
        /// answer gives the asked velocity and as much of the asked spin as one touch can.
        /// </summary>
        /// <returns>False when the ball's velocity hardly changes: there is no stroke to find.</returns>
        public static bool TryFindRacket(Vector3 velocity, Vector3 spin, Vector3 velocityAfter, Vector3 spinAfter,
            out Vector3 normal, out Vector3 surfaceVelocity)
        {
            normal = surfaceVelocity = default;
            Vector3 push = velocityAfter - velocity;        // what the racket adds to the ball's velocity
            float pushSquared = push.sqrMagnitude;
            if (pushSquared < .0001f) return false;
            float pushSize = Mathf.Sqrt(pushSquared);

            // A push at the ball's surface also turns the ball: spin change = (k/r) push x normal. Read
            // backwards, the spin change tells which part of the push ran along the rubber:
            //     normal x push = -(r/k) spin change.
            // Only the spin change across the rubber counts, so the normal found is put back in and
            // the sum repeated a few times.
            Vector3 turn = spinAfter - spin;
            float along = pushSize;                         // the part of the push along the normal
            normal = push / pushSize;
            for (int i = 0; i < Refinements; i++)
            {
                Vector3 acrossRubber = turn - Vector3.Dot(turn, normal) * normal;
                Vector3 sideways = -(Radius / ShellTurnFactor) * (acrossRubber - Vector3.Dot(acrossRubber, push) / pushSquared * push);
                float sidewaysSize = sideways.magnitude;
                if (sidewaysSize > ThinnestFound * pushSize) sideways *= ThinnestFound * pushSize / sidewaysSize;
                along = Mathf.Sqrt(pushSquared - sideways.sqrMagnitude);
                normal = (Vector3.Cross(push, sideways) + along * push) / pushSquared;
            }

            // Along the normal the push is (1 + e_n) * approach speed; e_n depends on the approach speed.
            float approach = along / (1f + NormalRestitutionAtRest);
            for (int i = 0; i < Refinements; i++) approach = along / (1f + NormalRestitution(approach));
            // Along the rubber a full grip pushes with -(1 + e_t) / (1 + k) * slip; e_t depends on the
            // slip speed. On a thin contact the rubber gave less than that: undo it first.
            Vector3 grip = push - along * normal;
            float gripSize = grip.magnitude;
            float fullGrip = FullGripFor(gripSize, MostSidewaysPush(approach, NormalRestitution(approach)));
            float slipSpeed = fullGrip * (1f + ShellTurnFactor) / (1f + TangentialRestitutionAtRest);
            for (int i = 0; i < Refinements; i++) slipSpeed = fullGrip * (1f + ShellTurnFactor) / (1f + TangentialRestitution(slipSpeed));
            Vector3 slip = gripSize < .00001f ? Vector3.zero : -(slipSpeed / gripSize) * grip;

            // The slip is the ball's touching point against the rubber: take the ball's share away and
            // what is left is the rubber's own motion along its surface.
            Vector3 ballAlongRubber = velocity - Vector3.Dot(velocity, normal) * normal;
            Vector3 rubberAlong = ballAlongRubber - Radius * Vector3.Cross(spin, normal) - slip;
            surfaceVelocity = rubberAlong + (approach + Vector3.Dot(velocity, normal)) * normal;
            return true;
        }

        // Change of the ball's velocity along the surface. Gripped, the rubber reverses the slip of the
        // touching point: slip after = -e_t * slip before. Of that change, 1 / (1 + ShellTurnFactor) goes
        // into the ball's velocity and the rest into its spin. On a thin contact the rubber cannot
        // hold on that hard and gives less (GivenPush).
        static Vector3 SidewaysPush(Vector3 slip, float approach, float bounce, out bool slid, out float gripKept)
        {
            slid = false;
            gripKept = 1f;
            float slipSpeed = slip.magnitude;
            if (slipSpeed < .00001f) return Vector3.zero;
            float fullGrip = (1f + TangentialRestitution(slipSpeed)) / (1f + ShellTurnFactor) * slipSpeed;
            float most = MostSidewaysPush(approach, bounce);
            float given = GivenPush(fullGrip, most);
            slid = fullGrip > most;
            gripKept = given / fullGrip;
            return -(given / slipSpeed) * slip;
        }

        // The friction limit: the most the rubber can push sideways, from how hard the ball is pushed into it.
        static float MostSidewaysPush(float approach, float bounce) => GripLimit * (1f + bounce) * approach;

        // The sideways push the rubber really gives when a full grip would give `fullGrip` and
        // friction allows `most` (m/s of ball velocity). The whole of it while that is at most
        // FullGripUpTo of the limit; beyond that it rises ever more slowly towards the limit:
        //     given / most = 1 - (1 - f) * exp(-(share - f) / (1 - f)),   share = fullGrip / most,  f = FullGripUpTo,
        // which joins the straight part without a corner (same value and slope at share = f).
        static float GivenPush(float fullGrip, float most)
        {
            float share = fullGrip / most;
            if (share <= FullGripUpTo) return fullGrip;
            float room = 1f - FullGripUpTo;
            return most * (1f - room * Mathf.Exp(-(share - FullGripUpTo) / room));
        }

        // GivenPush backwards: the full-grip push for which the rubber gives `given`.
        static float FullGripFor(float given, float most)
        {
            float share = given / most;
            if (share <= FullGripUpTo) return given;
            float room = 1f - FullGripUpTo;
            share = Mathf.Min(share, ClosestToLimit);       // the curve only reaches the limit itself at infinity
            return most * (FullGripUpTo - room * Mathf.Log((1f - share) / room));
        }
        const float ClosestToLimit = .98f;
    }
}
