using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// The head of a racket as plain geometry, to say what a ball near it is going to touch: the
    /// flat rubber, the rim, or nothing.
    ///
    /// Why it exists: the physics engine sees the head as a few boxes and looks 180 times a second.
    /// In a brushing stroke the racket travels along its own face, several centimetres per look, and
    /// the engine then often reports the ball against the leading edge of a box before the ball has
    /// come down onto the face, and pushes it off that edge. Here the question is asked the way the
    /// stroke really goes: follow the ball's path against the racket until its surface reaches the
    /// plane of the rubber, and see where over the head that is.
    ///
    /// Plain arithmetic on numbers copied at start-up, so it can run inside the engine's contact
    /// callbacks (which are on worker threads) and in tests outside Unity.
    ///
    /// Racket space: y is across the blade's thickness (out of the red rubber), x and z lie in the face.
    /// </summary>
    public sealed class RacketHead
    {
        public enum Meets
        {
            Nothing,    // it passes by, or is not coming closer
            Rubber,     // it lands on the face, or lies on it
            Rim         // it clips the edge of the head
        }

        /// <summary>What the ball is going to meet, and how the contact with the rubber stands.</summary>
        public struct Outlook
        {
            public Meets meets;
            public float side;          // +1: the ball is on the +y side of the blade, -1: on the other
            public float gap;           // metres between the ball's surface and the rubber's plane; below zero when pressed in
            public float approach;      // m/s at which that gap is closing; below zero when opening
            public float seconds;       // until the ball's surface reaches the plane; zero when it is there already
            public float x, z;          // where over the face its centre is at that moment, racket space
        }

        // The ball counts as on the rubber's level from this gap down (the engine starts contacts 2 mm apart).
        const float TouchingGap = .004f;
        // Slower than this towards the rubber is not coming closer.
        const float SlowestApproach = .02f;
        // A landing this far outside the outline is still a hit on the rubber. 3 mm of it is for the
        // boxes following the round outline in steps. The rest is forgiveness: a ball whose centre
        // comes down a centimetre beyond the edge would clip the rim of a real racket, but a real
        // player feels where on the blade the ball is and a player in a headset does not. In the
        // headset log of Dec 9 one loop in ten came down 0.3 to 2 cm outside and flew off the rim.
        const float OnRubberBeyondOutline = .012f;
        const float BallRadius = TableTennisBall.DiameterMetres * .5f;

        readonly float[] xFrom, xTo, zFrom, zTo;    // the boxes' outlines in the plane of the face
        readonly float halfThickness;               // from the middle of the blade to the rubber's surface

        /// <param name="boxes">The head's boxes in racket space (centre and size).</param>
        public RacketHead(Bounds[] boxes)
        {
            xFrom = new float[boxes.Length];
            xTo = new float[boxes.Length];
            zFrom = new float[boxes.Length];
            zTo = new float[boxes.Length];
            for (int i = 0; i < boxes.Length; i++)
            {
                xFrom[i] = boxes[i].min.x;
                xTo[i] = boxes[i].max.x;
                zFrom[i] = boxes[i].min.z;
                zTo[i] = boxes[i].max.z;
                halfThickness = Mathf.Max(halfThickness, boxes[i].extents.y);
            }
        }

        /// <summary>
        /// What a ball is going to meet within a given time.
        /// </summary>
        /// <param name="ballCentre">In racket space, metres.</param>
        /// <param name="velocityAgainstRacket">The ball's velocity minus the racket's at the ball, in racket space, m/s.</param>
        /// <param name="withinSeconds">How far ahead to look: a little more than one physics step.</param>
        public Outlook Foresee(Vector3 ballCentre, Vector3 velocityAgainstRacket, float withinSeconds)
        {
            var outlook = new Outlook { side = ballCentre.y >= 0f ? 1f : -1f, x = ballCentre.x, z = ballCentre.z };
            outlook.gap = Mathf.Abs(ballCentre.y) - halfThickness - BallRadius;
            outlook.approach = -outlook.side * velocityAgainstRacket.y;

            float x = ballCentre.x, z = ballCentre.z;
            if (outlook.gap > 0f && outlook.approach >= SlowestApproach)
            {
                // Coming down onto the rubber's plane: it meets what lies under it when it gets there,
                // which in a brushing stroke is centimetres from what lies under it now.
                outlook.seconds = outlook.gap / outlook.approach;
                if (outlook.seconds > withinSeconds) return outlook;        // not yet
                x += velocityAgainstRacket.x * outlook.seconds;
                z += velocityAgainstRacket.z * outlook.seconds;
            }
            else if (outlook.gap > TouchingGap) return outlook;     // clear of the plane and not coming closer
            // Otherwise it is at the plane already (lying, rolling, pressed in): what lies under it now.
            outlook.x = x;
            outlook.z = z;
            float outside = OutsideTheHead(x, z);
            outlook.meets = outside <= OnRubberBeyondOutline ? Meets.Rubber
                : outside <= BallRadius ? Meets.Rim
                : Meets.Nothing;
            return outlook;
        }

        // Metres from a point in the plane of the face to the nearest box; zero inside one.
        float OutsideTheHead(float x, float z)
        {
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < xFrom.Length; i++)
            {
                float alongX = Mathf.Max(Mathf.Max(xFrom[i] - x, x - xTo[i]), 0f);
                float alongZ = Mathf.Max(Mathf.Max(zFrom[i] - z, z - zTo[i]), 0f);
                nearest = Mathf.Min(nearest, Mathf.Sqrt(alongX * alongX + alongZ * alongZ));
            }
            return nearest;
        }
    }
}
