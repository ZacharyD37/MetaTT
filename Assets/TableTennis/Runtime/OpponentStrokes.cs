using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// How well the opponent plays. Three levels: <see cref="Easy"/>, <see cref="Medium"/>, <see cref="Hard"/>.
    /// With these numbers, tried outside Unity, a plain ball the opponent can reach comes back on
    /// the table about 6 times in 10 (easy), 8 in 10 (medium) and 9 in 10 (hard); against heavy
    /// topspin (150 rad/s) about 5, 6 and 8 in 10.
    /// </summary>
    public struct OpponentLevel
    {
        public string name;
        public float racketSpeed;       // m/s the opponent's racket can travel to reach the ball
        public float aimNoise;          // degrees its launch direction is typically off (standard deviation)
        public float spinMisread;       // 0 to 1: how much of the incoming spin it fails to allow for
        public float pace;              // multiplies the speed of its attacking strokes
        public float width;             // 0 to 1: how far from the centre line it places the ball
        public float backspin;          // 0 to 1: how much of a strong player's backspin its pushes, chops and backspin serve carry

        public static OpponentLevel Easy => new OpponentLevel { name = "EASY", racketSpeed = 2.2f, aimNoise = 11f, spinMisread = .6f, pace = .8f, width = .45f, backspin = .5f };
        public static OpponentLevel Medium => new OpponentLevel { name = "MEDIUM", racketSpeed = 3.5f, aimNoise = 3f, spinMisread = .35f, pace = 1f, width = .75f, backspin = .8f };
        public static OpponentLevel Hard => new OpponentLevel { name = "HARD", racketSpeed = 6f, aimNoise = 1.2f, spinMisread = .15f, pace = 1.2f, width = 1f, backspin = 1f };
        public static OpponentLevel[] All => new[] { Easy, Medium, Hard };
    }

    /// <summary>One stroke the opponent means to play: how hard, with what spin, and where it should land.</summary>
    public struct Stroke
    {
        public string name;             // for the scoreboard
        public float speed;             // m/s off the racket
        public float topspin;           // rad/s; below zero is backspin
        public float sidespin;          // rad/s; above zero curves to the right of the ball's travel, which is the player's left
        public Vector3 target;          // table space, on the player's half, at the height the ball's centre lands at
    }

    /// <summary>
    /// The opponent's choice of strokes and serves, and its mistakes. Pure decisions and arithmetic,
    /// no scene access, so it can be tried without Unity. All positions are in table space
    /// (<see cref="TableSize"/>): the opponent is at z above 0 and plays towards z below 0.
    ///
    /// Its topspin and sidespin are light as they leave the racket (up to 120 rad/s): a ball with
    /// topspin picks up more from the table when it bounces. Its backspin is as heavy as a player's
    /// (see "Backspin that is still there when the ball arrives"). With the share of the player's
    /// spin that comes back (see "Spin that comes back") a return can reach 400 rad/s. Speeds go
    /// up to about 11 m/s for a hard loop.
    /// </summary>
    public static class OpponentStrokes
    {
        // ---- Where shots land: metres from the net, on the player's half ----
        const float ShortFrom = .3f, ShortTo = .5f;
        const float MiddleFrom = .65f, MiddleTo = .95f;
        const float HalfLongFrom = .8f, HalfLongTo = 1f;        // a serve that would bounce a second time just past the end of the table
        const float DeepFromEnd = .45f, DeepToEnd = .2f;        // measured back from the end line
        const float KeepFromSideLine = .12f;

        // ---- Reading the incoming ball ----
        const float HeavyBackspin = -40f;       // rad/s of incoming spin below which a drive would go into the net
        // Degrees the return leaves the racket too high (topspin) or too low (backspin), for each
        // rad/s of incoming spin the opponent did not allow for. 100 rad/s fully misread: 6 degrees.
        // Tried outside Unity: about 4 degrees too high or 7 too low halves the returns that land.
        const float DegreesPerSpin = .06f;
        const float SidewaysNoiseShare = .8f;   // aim noise to the side, as a share of the noise up and down

        // ---- Backspin that is still there when the ball arrives ----
        // Sliding on the table takes spin off the ball: about 35 rad/s for every m/s it falls at
        // (friction .25), so 70 to 100 rad/s at the bounce of a push or a serve. Backspin loses
        // that much; topspin gains it. Up to build 23 a push left the racket with 70 rad/s and a
        // backspin serve with 50, and reached the player with none (headset log of Dec 9: the
        // opponent's "backspin" arrived turning between 9 turns a second back and 8 forward). A
        // player who opens the racket to push such a ball back short sends it up at 25 to 40
        // degrees. These are a club player's figures, off the racket, at full level share
        // (<see cref="OpponentLevel.backspin"/>): about 37, 48 and 40 turns a second.
        const float PushBackspin = 230f, ChopBackspin = 300f, ServeBackspin = 250f;     // rad/s

        // ---- Spin that comes back ----
        // A return carries some of the spin it is played against, so what the player puts on the
        // ball shows in what comes back. Where the ball can go on turning the way it did (topspin
        // chopped or pushed back as backspin, backspin looped back as topspin) more of it is kept
        // than where the rubber has to turn the ball round (topspin blocked or driven back as
        // topspin, backspin pushed back as backspin). The shares are a player's rule of thumb,
        // not measurements.
        const float KeptWhenTurningOn = .4f, KeptWhenTurnedRound = .25f;
        const float MostSpinReturned = 400f;    // rad/s (64 turns a second), however heavy the incoming ball

        // ---- Making a stroke fit ----
        const int SpeedChanges = 8;             // times a stroke's speed is changed to make it land
        const float Faster = 1.15f, Slower = .87f;
        const float LobSpeed = 5.5f;            // the last resort: a plain ball to the middle of the table
        // A ball with backspin is meant to stay low. Where no flat path lands it at the stroke's
        // speed, the aim finds the lob instead, and a lob with heavy backspin stops dead where it
        // comes down (tried outside Unity: a short push at 4.2 m/s with 130 rad/s or more). Slower,
        // the flat path is there: so the speed is lowered until the ball leaves below this angle.
        const float SteepestLowBall = 35f;      // degrees above level, off the racket
        const float SlowestLowBall = 2.6f;      // m/s
        const float ShortPushSpeed = 3.4f;      // m/s: at this speed a push from over the table to a short target has its flat path

        /// <summary>
        /// A serve: one of five kinds, picked at random. All of them come off the end of the table
        /// (half-long or long): a short, heavy backspin serve that dies near the net is no fun to
        /// receive in a headset. The backspin serve is long, and its spin grows with the level.
        /// </summary>
        public static Stroke ChooseServe(System.Random dice, OpponentLevel level, TableSize table)
        {
            switch (dice.Next(5))
            {
                case 0: return Make("SERVE: long topspin", 5.5f * level.pace, 80f, 0f, Deep(dice, level, table));
                case 1: return Make("SERVE: long backspin", 5f, -ServeBackspin * level.backspin, 0f, Deep(dice, level, table));
                case 2: return Make("SERVE: sidespin, curves to your left", 4.8f, -15f, 100f, HalfLong(dice, level, table));
                case 3: return Make("SERVE: sidespin, curves to your right", 4.8f, -15f, -100f, HalfLong(dice, level, table));
                default: return Make("SERVE: long, no spin", 5.2f * level.pace, 0f, 0f, Deep(dice, level, table));
            }
        }

        /// <summary>
        /// The stroke to answer a ball with. <paramref name="hitPoint"/> is where the opponent meets
        /// the ball; <paramref name="incomingTopspin"/> is the ball's spin as it arrives (rad/s,
        /// below zero is backspin).
        /// </summary>
        public static Stroke ChooseReturn(System.Random dice, OpponentLevel level, TableSize table, Vector3 hitPoint, float incomingTopspin)
            => WithSpinOfIncoming(ChoosePlainReturn(dice, level, table, hitPoint, incomingTopspin), incomingTopspin);

        // The stroke with the share of the incoming spin that comes back with it (see "Spin that comes back").
        static Stroke WithSpinOfIncoming(Stroke stroke, float incomingTopspin)
        {
            if (stroke.topspin == 0f) return stroke;
            bool goesOnTurning = (stroke.topspin < 0f) == (incomingTopspin > 0f);      // travel is reversed, so backspin out is topspin in
            float carried = (goesOnTurning ? KeptWhenTurningOn : KeptWhenTurnedRound) * Mathf.Abs(incomingTopspin);
            float amount = Mathf.Min(Mathf.Abs(stroke.topspin) + carried, Mathf.Max(MostSpinReturned, Mathf.Abs(stroke.topspin)));
            stroke.topspin = stroke.topspin < 0f ? -amount : amount;
            return stroke;
        }

        // The stroke as the opponent would play it against a ball without spin of its own.
        static Stroke ChoosePlainReturn(System.Random dice, OpponentLevel level, TableSize table, Vector3 hitPoint, float incomingTopspin)
        {
            double roll = dice.NextDouble();
            bool overTheTable = hitPoint.z < table.halfLength;      // a short ball: no room for a full swing
            if (overTheTable)
            {
                if (incomingTopspin < 0f || roll < .6)
                    return roll < .3 ? Make("PUSH (backspin)", ShortPushSpeed, -PushBackspin * level.backspin, 0f, Short(dice, level, table))
                                     : Make("PUSH (backspin)", 4.2f, -PushBackspin * level.backspin, 0f, Middle(dice, level, table));
                return Make("FLICK (topspin)", 6f * level.pace, 40f, 0f, Deep(dice, level, table));
            }
            if (incomingTopspin < HeavyBackspin)
            {
                // Against backspin: push it back, or lift it with a loop. Better players loop more often.
                if (roll < .75 - .4 * level.width) return Make("PUSH (backspin)", 5f, -PushBackspin * level.backspin, 0f, Middle(dice, level, table));
                return Make("LOOP (heavy topspin)", 8.5f * level.pace, 120f, 0f, Deep(dice, level, table));
            }
            if (roll < .45) return Make("DRIVE (topspin)", 8.5f * level.pace, 60f, 0f, Deep(dice, level, table));
            if (roll < .65) return Make("LOOP (heavy topspin)", 9.5f * level.pace, 120f, 0f, Deep(dice, level, table));
            if (roll < .8) return Make("CHOP (heavy backspin)", 6.5f, -ChopBackspin * level.backspin, 0f, Deep(dice, level, table));
            if (roll < .9) return Make("SIDESPIN, curves to your left", 7.5f * level.pace, 30f, 90f, Middle(dice, level, table));
            return Make("SIDESPIN, curves to your right", 7.5f * level.pace, 30f, -90f, Middle(dice, level, table));
        }

        /// <summary>
        /// Turns a stroke into a launch from <paramref name="from"/>. The stroke's speed is what the
        /// opponent means; from where it stands that may be too little to reach the target or too
        /// much to come down on the table, so the speed is raised or lowered until the ball lands.
        /// If nothing works, a plain ball to the middle. False only when even that cannot be played.
        /// </summary>
        public static bool TryPlan(Stroke stroke, Vector3 from, TableSize table, out BallFlight.Shot shot)
        {
            if (stroke.topspin < 0f && TryAsLowBall(stroke, from, table, out shot)) return true;
            if (TryWithSpeedChanges(from, stroke.target, stroke.speed, stroke.topspin, stroke.sidespin, table, out shot)) return true;
            var middle = new Vector3(0f, table.BallRestsAt, -table.halfLength * .6f);
            return TryWithSpeedChanges(from, middle, LobSpeed, 0f, 0f, table, out shot);
        }

        // The stroke at its own speed or slower, as long as the ball leaves on the flat path (see SteepestLowBall).
        static bool TryAsLowBall(Stroke stroke, Vector3 from, TableSize table, out BallFlight.Shot shot)
        {
            for (float speed = stroke.speed; speed >= SlowestLowBall; speed *= Slower)
            {
                if (BallFlight.TryAim(from, stroke.target, speed, stroke.topspin, stroke.sidespin, table, overNet: true, out shot) != BallFlight.Aim.OnTarget) continue;
                float levelSpeed = Mathf.Sqrt(shot.velocity.x * shot.velocity.x + shot.velocity.z * shot.velocity.z);
                float climb = Mathf.Atan2(shot.velocity.y, levelSpeed) * Mathf.Rad2Deg;
                if (climb <= SteepestLowBall) return true;
            }
            shot = default;
            return false;
        }

        static bool TryWithSpeedChanges(Vector3 from, Vector3 target, float speed, float topspin, float sidespin, TableSize table, out BallFlight.Shot shot)
        {
            bool wentFaster = false, wentSlower = false;
            for (int change = 0; change <= SpeedChanges; change++)
            {
                BallFlight.Aim result = BallFlight.TryAim(from, target, speed, topspin, sidespin, table, overNet: true, out shot);
                if (result == BallFlight.Aim.OnTarget) return true;
                wentFaster |= result == BallFlight.Aim.TooSlow;
                wentSlower |= result == BallFlight.Aim.Blocked;
                if (wentFaster && wentSlower) break;        // too slow at one speed and blocked at the next: no speed fits
                speed *= result == BallFlight.Aim.TooSlow ? Faster : Slower;
            }
            shot = default;
            return false;
        }

        /// <summary>
        /// The launch velocity as the opponent really plays it: a little off at random, and off in
        /// proportion to the incoming spin it misread. Incoming topspin sends its return too high
        /// (long), backspin too low (into the net), sidespin off to one side.
        /// </summary>
        public static Vector3 WithMistakes(System.Random dice, OpponentLevel level, Vector3 velocity, float incomingTopspin, float incomingSidespin)
        {
            float up = Normal(dice) * level.aimNoise + incomingTopspin * DegreesPerSpin * level.spinMisread;
            float aside = Normal(dice) * level.aimNoise * SidewaysNoiseShare + incomingSidespin * DegreesPerSpin * level.spinMisread;

            float speed = velocity.magnitude;
            float levelSpeed = Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
            if (speed < 1e-4f || levelSpeed < 1e-4f) return velocity;
            float angle = Mathf.Atan2(velocity.y, levelSpeed) + up * Mathf.Deg2Rad;
            float turn = aside * Mathf.Deg2Rad;
            // Turn the level direction about the vertical, then tip it to the new angle.
            float x = (velocity.x * Mathf.Cos(turn) + velocity.z * Mathf.Sin(turn)) / levelSpeed;
            float z = (-velocity.x * Mathf.Sin(turn) + velocity.z * Mathf.Cos(turn)) / levelSpeed;
            return new Vector3(x * Mathf.Cos(angle), Mathf.Sin(angle), z * Mathf.Cos(angle)) * speed;
        }

        // ---- Helpers ----

        static Stroke Make(string name, float speed, float topspin, float sidespin, Vector3 target)
            => new Stroke { name = name, speed = speed, topspin = topspin, sidespin = sidespin, target = target };

        static Vector3 Short(System.Random dice, OpponentLevel level, TableSize table) => Target(dice, level, table, Between(dice, ShortFrom, ShortTo));
        static Vector3 Middle(System.Random dice, OpponentLevel level, TableSize table) => Target(dice, level, table, Between(dice, MiddleFrom, MiddleTo));
        static Vector3 HalfLong(System.Random dice, OpponentLevel level, TableSize table) => Target(dice, level, table, Between(dice, HalfLongFrom, HalfLongTo));
        static Vector3 Deep(System.Random dice, OpponentLevel level, TableSize table)
            => Target(dice, level, table, table.halfLength - Between(dice, DeepToEnd, DeepFromEnd));

        static Vector3 Target(System.Random dice, OpponentLevel level, TableSize table, float fromNet)
        {
            float aside = Between(dice, -1f, 1f) * level.width * (table.halfWidth - KeepFromSideLine);
            return new Vector3(aside, table.BallRestsAt, -fromNet);
        }

        static float Between(System.Random dice, float from, float to) => from + (float)dice.NextDouble() * (to - from);

        // A random number from the bell curve (mean 0, standard deviation 1), by the Box-Muller method.
        static float Normal(System.Random dice)
        {
            double u = 1.0 - dice.NextDouble(), v = dice.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u)) * System.Math.Cos(2.0 * System.Math.PI * v));
        }
    }
}
