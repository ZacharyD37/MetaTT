using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// The table's measurements in table space: metres, origin on the floor under the middle of the
    /// table, x across the table, z along it, the net at z = 0. The player's half is z below 0, the
    /// opponent's half z above 0.
    /// </summary>
    [System.Serializable]
    public struct TableSize
    {
        public float halfLength, halfWidth;     // of the playing surface
        public float top;                       // height of the playing surface
        public float netHeight;                 // of the net above the playing surface

        public static TableSize Regulation => new TableSize { halfLength = 1.37f, halfWidth = .7625f, top = .76f, netHeight = .1525f };

        /// <summary>Height of the ball's centre while it touches the table.</summary>
        public float BallRestsAt => top + TableTennisBall.DiameterMetres * .5f;
        public float NetTop => top + netHeight;
        /// <summary>True when the point is above or below the playing surface, at any height.</summary>
        public bool IsOver(Vector3 point) => Mathf.Abs(point.x) <= halfWidth && Mathf.Abs(point.z) <= halfLength;
    }

    /// <summary>
    /// Predicts how the ball flies, and finds the launch velocity that lands it on a chosen point.
    /// The opponent uses it to place its shots; nothing here touches the scene.
    ///
    /// The flight is stepped exactly like the ball's own physics (TableTennisBall: gravity, air drag,
    /// lift from spin, the Rigidbody's angular damping, 180 steps a second), the same way
    /// ServingMachine.Predict does it. Bounces are not modelled: a flight ends where the ball first
    /// comes down to a given height.
    /// All positions and velocities are in table space (see <see cref="TableSize"/>).
    /// </summary>
    public static class BallFlight
    {
        public const float Step = TableTennisBall.RecommendedFixedDeltaTime;
        const float SpinLossPerSecond = .05f;       // the ball Rigidbody's angular damping
        const int LongestFlight = 360;              // steps: 2 seconds, longer than any shot across the table
        // Drag deceleration = DragFactor * speed * velocity (F = 0.5 rho Cd A v2, divided by the mass).
        static readonly float DragFactor = .5f * TableTennisBall.AirDensity * TableTennisBall.DefaultDragCoefficient
            * Mathf.PI * .25f * TableTennisBall.DiameterMetres * TableTennisBall.DiameterMetres / TableTennisBall.MassKilograms;

        // ---- Aiming ----
        const float LowestAngle = -30f, HighestAngle = 65f, AngleStep = 5f;     // launch angles tried, degrees above level
        const int Refinements = 13;                 // halvings of the angle step: well under a millimetre of range
        const int CurveCorrections = 4;             // times the aim is shifted against the sideways drift of sidespin
        const float CloseEnough = .01f;             // metres between landing and target that count as on target
        /// <summary>How far above the net's top edge the ball's centre must pass for a shot to count as clearing it.</summary>
        public const float NetMargin = .045f;

        /// <summary>One flight: where it ended and what it passed on the way.</summary>
        public struct Path
        {
            public bool landed;             // came down to the asked height within the longest flight
            public Vector3 landing;         // where; the last position if it did not land
            public bool crossedNet;         // passed the net's plane (z = 0)
            public float heightAtNet;       // height of the ball's centre there
            public bool clippedTable;       // was inside the table top's thickness from the side or from below
            public float seconds;
        }

        /// <summary>Why an aim did or did not work, so the caller knows which way to change the speed.</summary>
        public enum Aim
        {
            OnTarget,
            TooSlow,        // the ball comes down before it gets there, at every launch angle
            Blocked         // it can get there, but not past the net or the table's edge; or it is too fast to come down in time
        }

        /// <summary>A launch that lands on the target.</summary>
        public struct Shot
        {
            public Vector3 velocity, spin;
            public Path path;
        }

        /// <summary>Moves the ball on by one physics step.</summary>
        public static void Advance(ref Vector3 position, ref Vector3 velocity, ref Vector3 spin)
        {
            Vector3 acceleration = Physics.gravity - DragFactor * velocity.magnitude * velocity
                + TableTennisBall.CalculateSpinLift(velocity, spin) / TableTennisBall.MassKilograms;
            velocity += acceleration * Step;
            spin *= 1f - SpinLossPerSecond * Step;
            position += velocity * Step;
        }

        /// <summary>
        /// Flies the ball until its centre comes down to <paramref name="landingHeight"/>.
        /// </summary>
        public static Path Fly(Vector3 position, Vector3 velocity, Vector3 spin, TableSize table, float landingHeight)
        {
            var path = new Path();
            for (int i = 0; i < LongestFlight; i++)
            {
                Vector3 before = position;
                Advance(ref position, ref velocity, ref spin);
                path.seconds += Step;
                if (before.z * position.z <= 0f && Mathf.Abs(position.z - before.z) > 1e-5f)
                {
                    path.crossedNet = true;
                    path.heightAtNet = Mathf.Lerp(before.y, position.y, -before.z / (position.z - before.z));
                }
                if (position.y <= landingHeight && velocity.y < 0f)
                {
                    path.landed = true;
                    path.landing = Vector3.Lerp(before, position, (before.y - landingHeight) / (before.y - position.y));
                    return path;
                }
                // Rising through the table top from underneath (a ball struck below table height, close to the end).
                if (velocity.y > 0f && position.y < table.BallRestsAt && position.y > table.top - .05f && table.IsOver(position))
                    path.clippedTable = true;
            }
            path.landing = position;
            return path;
        }

        /// <summary>
        /// The spin of a shot that travels along <paramref name="direction"/> (level, length 1), rad/s.
        /// Topspin above zero makes the ball dip, below zero is backspin and makes it float.
        /// Sidespin above zero curves the ball to the right of its own direction of travel.
        /// </summary>
        public static Vector3 SpinFor(Vector3 direction, float topspin, float sidespin)
            => Vector3.Cross(Vector3.up, direction) * topspin + Vector3.up * sidespin;

        /// <summary>
        /// Finds the launch with the given speed and spin that lands on <paramref name="target"/>.
        /// With <paramref name="overNet"/> the ball must also clear the net by <see cref="NetMargin"/>.
        /// The flattest launch that works is chosen; a lob only when no flat one clears the net.
        /// When this speed cannot do it, the result says whether more or less speed could.
        /// </summary>
        public static Aim TryAim(Vector3 start, Vector3 target, float speed, float topspin, float sidespin,
                                 TableSize table, bool overNet, out Shot shot)
        {
            shot = default;
            Vector3 aim = target;
            for (int correction = 0; correction <= CurveCorrections; correction++)
            {
                Vector3 level = Level(aim - start);
                float distance = level.magnitude;
                if (distance < .05f) return Aim.Blocked;
                Vector3 direction = level / distance;
                Vector3 spin = SpinFor(direction, topspin, sidespin);
                Aim result = TryAngle(start, direction, distance, speed, spin, table, target.y, overNet, out shot);
                if (result != Aim.OnTarget) return result;
                // Sidespin carries the ball off the line it was launched on: aim that much the other way.
                Vector3 miss = Level(shot.path.landing - target);
                if (miss.magnitude < CloseEnough) return Aim.OnTarget;
                aim -= miss;
            }
            return Aim.Blocked;
        }

        static Vector3 Level(Vector3 vector) => new Vector3(vector.x, 0f, vector.z);

        static Vector3 Launch(Vector3 direction, float degrees, float speed)
            => (direction * Mathf.Cos(degrees * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(degrees * Mathf.Deg2Rad)) * speed;

        // Tries launch angles from steep down to steep up. The distance flown grows with the angle
        // and then shrinks again, so the wanted distance is passed up to twice: first by the flat
        // shot, then by the lob. Each time, the exact angle is found by halving, and the shot is
        // taken if it is allowed.
        static Aim TryAngle(Vector3 start, Vector3 direction, float distance, float speed, Vector3 spin,
                            TableSize table, float landingHeight, bool overNet, out Shot shot)
        {
            shot = default;
            float previousAngle = LowestAngle;
            float previousError = TooFar(LowestAngle);
            bool reaches = previousError >= 0f;
            for (float angle = LowestAngle + AngleStep; angle <= HighestAngle; angle += AngleStep)
            {
                float error = TooFar(angle);
                reaches |= error >= 0f;
                if (previousError * error <= 0f && TryBetween(previousAngle, previousError, angle, out shot)) return Aim.OnTarget;
                previousAngle = angle;
                previousError = error;
            }
            return reaches ? Aim.Blocked : Aim.TooSlow;

            // Metres the ball lands beyond the wanted distance, measured along the launch direction.
            float TooFar(float degrees)
            {
                Path path = Fly(start, Launch(direction, degrees, speed), spin, table, landingHeight);
                return path.landed ? Vector3.Dot(path.landing - start, direction) - distance : float.MaxValue;
            }

            // Between these two angles the ball goes from too short to too far, or back: halve the gap
            // until the angle that lands on the distance is found.
            bool TryBetween(float low, float lowError, float high, out Shot found)
            {
                found = default;
                for (int i = 0; i < Refinements; i++)
                {
                    float middle = (low + high) * .5f;
                    float middleError = TooFar(middle);
                    if (middleError * lowError > 0f) { low = middle; lowError = middleError; }
                    else high = middle;
                }
                Vector3 velocity = Launch(direction, (low + high) * .5f, speed);
                Path path = Fly(start, velocity, spin, table, landingHeight);
                // Where the ball stops coming down in time, the distance jumps without ever matching: not a hit.
                bool onTarget = path.landed && Mathf.Abs(Vector3.Dot(path.landing - start, direction) - distance) < CloseEnough;
                if (!onTarget || !IsAllowed(path, table, overNet)) return false;
                found = new Shot { velocity = velocity, spin = spin, path = path };
                return true;
            }
        }

        static bool IsAllowed(Path path, TableSize table, bool overNet)
        {
            if (!path.landed || path.clippedTable) return false;
            return !overNet || (path.crossedNet && path.heightAtNet >= table.NetTop + NetMargin);
        }
    }
}
