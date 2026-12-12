using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Moves a held object through the physics engine, so that it strikes things with the speed of
    /// the hand. Made for the racket.
    ///
    /// Why it is needed: the Interaction SDK makes a grabbed body kinematic, and the grip then sets
    /// its transform every frame. To the physics engine an object moved like that does not travel:
    /// it vanishes in one place and appears in the next. A ball met by a swinging racket then
    /// bounces as if off a wall that stands still.
    /// A kinematic body moved with Rigidbody.MovePosition and MoveRotation does travel: for that
    /// physics step the engine gives it the velocity that takes it to the new pose, and whatever it
    /// touches is struck with that velocity.
    ///
    /// How it works: every frame the grip passes on the pose the hand wants (<see cref="Follow"/>).
    /// Physics steps come more often than frames (180 a second against 72 to 90), so between two
    /// frames the pose is carried on with the hand's speed and change of speed, which are measured
    /// from the last three poses.
    /// Each physics step moves the body to where the hand is expected to be at that step's time.
    /// The body's velocity for the step is published for the racket's contact model
    /// (<see cref="Velocity"/>, <see cref="AngularVelocity"/>, <see cref="PointVelocity"/>).
    ///
    /// The turn is carried on with the turning speed of the last frame only. In a hard loop the
    /// forearm turns the racket over by 30 to 57 degrees within one frame (headset log, Dec 9),
    /// speeding up and slowing down again inside three frames; carrying on a change of turning
    /// speed measured a frame earlier then overshoots (tried outside Unity: worse on every stroke
    /// with a wrist snap, and worse with noisy tracking).
    ///
    /// Looking back: carried on, the body's face is still 5 to 10 degrees from the hand's on average
    /// in such a stroke and 20 to 35 at worst, because where the hand goes within a frame is only
    /// known once the next pose is there. So the last two poses are kept, and
    /// <see cref="TryMotionAt"/> says how the hand really moved at a moment between them. The ball
    /// uses it to work a hit out again one frame later (ContinuousContactFriction).
    ///
    /// What is seen is kept apart from this: the object's visible parts (<see cref="look"/>) are put
    /// exactly where the hand is, every frame, the way a held tool is. The body that things collide
    /// with is the one moved through physics, a few millimetres from it at most. Without that split
    /// the small errors of carrying the pose on showed as a racket trembling in the hand.
    /// For the same reason the carrying-on fades out when the hand is nearly still: there it would
    /// only multiply the tracking's own noise.
    ///
    /// When the body has to catch up: a tracked position is sometimes corrected by several
    /// centimetres from one frame to the next (the headset finds the controller again after a fast
    /// swing took it out of sight), and sometimes a frame takes far too long. Then the body is put
    /// where the hand is, but the step it takes to get there is not a speed of the hand: the stroke
    /// goes on with the motion measured from the poses before. A correction therefore neither bats
    /// a ball away nor stops a swing. (Builds 15 and 16 stopped the racket dead at such a moment and
    /// measured its speed afresh, which threw away the fastest part of a loop: seen in a headset log.)
    ///
    /// Limits: the held body is kinematic, so nothing pushes back on it. It passes through the
    /// table, and a ball does not slow the racket down.
    ///
    /// Setup: beside the Rigidbody and the Grabbable, with <see cref="ControllerAlignedGrip.physicalHold"/>
    /// pointing at it. Set the body's collision detection to Continuous Speculative, the only
    /// continuous mode a kinematic body supports. Put the renderers under one child and name it in
    /// <see cref="look"/>; the colliders stay on the body.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10000)]      // its LateUpdate comes after whatever moved the hand this frame
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PhysicalHold : MonoBehaviour
    {
        // A wanted pose is carried forward for at most this long. Frames are 11 to 14 ms apart; a
        // pose older than this means frames stopped coming (a hitch), and guessing further would
        // overshoot: the body then waits where the carrying-on ended.
        const float LongestCarryOn = .03f;
        // Two poses further apart than this are not taken as one motion (the app was paused, or the
        // racket was let go and taken again). Up to here a late pose still gives the hand's average speed.
        const float LongestGap = .1f;
        const float ShortestFrame = .002f;      // two poses closer together than this give no usable speed
        // More than this in one physics step (0.3 m in 1/180 s is 54 m/s) is the racket being taken
        // up or moved to another place altogether. The body is put there and has no speed.
        const float JumpDistance = .3f;
        // No hand moves the racket faster than this. Measured rackets of national-level players reach
        // about 14 to 15 m/s at the ball; this leaves room above that. A step that would be faster
        // is the body catching up, not a swing: the body is put in place (see the class comment).
        const float FastestSwing = 25f;         // m/s, at the centre of mass
        const float FastestTurn = 90f;          // rad/s
        // The body may be turned through the engine faster than any hand turns, when it has to
        // catch up with the hand's face after a wrist snap: 300 rad/s is 95 degrees in one step.
        // (Up to build 21 it was put in place above FastestTurn, and a ball arriving in that step
        // met a racket that was not moving: seen in the headset log as a loop that went through the ball.)
        const float FastestBodyTurn = 300f;     // rad/s
        // Nor does a hand change its speed faster than this from one frame to the next. A tracked
        // position that is corrected by 10 cm within a 14 ms frame looks like 500 m/s2 and more; the
        // hardest swings stay well under 300. Such a frame says where the hand is, not how it moves.
        // (The turn has no such limit: a wrist snap changes the turning speed by more than 3000 rad/s2,
        // and up to build 21 that limit took the hardest loops for tracking jumps.)
        const float MostAcceleration = 450f;            // m/s2
        // A physics step whose speed differs from the hand's measured speed by more than this is
        // catching up as well, though slower than FastestSwing: 3 m/s plus 0.3 of the hand's speed,
        // or 12 rad/s plus 0.3 of its turning speed. Ordinary steps differ by a third of that at most.
        const float CatchUpFrom = 3f, CatchUpShare = .3f;
        const float TurnCatchUpFrom = 12f;
        const float SecondsBetweenReports = .5f;
        // Looking back (TryMotionAt) reaches this far before the older of the last two poses: a
        // touch in the first physics step of a frame can lie a few milliseconds before it.
        const float LookBackBeforeOlderPose = .006f;
        // Carrying the pose on multiplies tracking noise two to four times (tried outside Unity), which
        // makes a still racket shake. So below the first speed the newest pose is used as it is, and the
        // carrying-on comes in fully by the second. Hand speed in m/s, turning speed in rad/s.
        const float StillBelow = .15f, MovingFrom = .6f;
        const float NotTurningBelow = 1f, TurningFrom = 4f;

        [Tooltip("The child that holds everything that is drawn (no colliders). While held it is shown exactly at the hand; the body follows through physics.")]
        public Transform look;

        /// <summary>True during the physics steps in which this component moves the body.</summary>
        public bool IsDriving { get; private set; }
        /// <summary>Velocity of the centre of mass during the current physics step, m/s. Zero when not driving.</summary>
        public Vector3 Velocity { get; private set; }
        /// <summary>Angular velocity during the current physics step, rad/s, world axes. Zero when not driving.</summary>
        public Vector3 AngularVelocity { get; private set; }
        /// <summary>
        /// How the body itself is moved through the physics engine in the current step: the same as
        /// <see cref="Velocity"/> and <see cref="AngularVelocity"/>, except while it catches up (see
        /// the class comment). Those two say how hard a ball is struck; these say where the body
        /// will be, which is what decides whether and when a ball is met.
        /// </summary>
        public Vector3 BodyVelocity { get; private set; }
        public Vector3 BodyAngularVelocity { get; private set; }

        Rigidbody body;
        HeldState held;
        bool hasWanted;                 // a pose has arrived since the grab
        Pose wanted;                    // the newest pose the hand wants
        float wantedAt;                 // Time.time when it arrived
        Pose wantedBefore;              // the pose before it, for looking back (TryMotionAt)
        float wantedBeforeAt = float.NegativeInfinity;      // negative infinity: there is none that belongs to the same motion
        Vector3 frameBeforeVelocity, frameBeforeAngularVelocity;    // pose-to-pose speeds of the frame that ended at wantedBefore
        bool knowsFrameBefore;          // those two are known
        // How the wanted pose was moving when it arrived, worked out from the last three poses.
        Vector3 handVelocity, handAngularVelocity;              // m/s and rad/s
        Vector3 handAcceleration;                               // m/s2; the turn is carried on at a steady speed
        // The plain pose-to-pose speeds over the frame before, and how long that frame was. Zero: not known.
        Vector3 lastFrameVelocity, lastFrameAngularVelocity;
        float lastFrameSeconds;
        float secondsNotMeasured;       // frames since then that said nothing about the motion (the pose was corrected)
        float reportedAt = float.NegativeInfinity;

        // ---- Start-up ----

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            held = HeldState.For(gameObject);
        }

        void OnEnable() => held.Released += StopDriving;

        void OnDisable()
        {
            held.Released -= StopDriving;
            StopDriving();
        }

        // ---- From the grip, once a frame while held ----

        /// <summary>
        /// Tells where the hand wants the object now, in world space. Call it every frame while the
        /// object is held; the body follows in the next physics steps.
        /// </summary>
        public void Follow(Pose wantedNow)
        {
            float sinceLast = Time.time - wantedAt;
            if (!hasWanted || sinceLast > LongestGap)
            {
                ForgetMotion();     // first pose after a grab or after a pause
                wantedBeforeAt = float.NegativeInfinity;
            }
            else if (sinceLast >= ShortestFrame)
            {
                frameBeforeVelocity = lastFrameVelocity;
                frameBeforeAngularVelocity = lastFrameAngularVelocity;
                knowsFrameBefore = lastFrameSeconds > 0f && secondsNotMeasured == 0f;
                MeasureMotion(wantedNow, sinceLast);
                wantedBefore = wanted;
                wantedBeforeAt = wantedAt;
            }
            // A second pose within the same frame replaces the first and leaves the pose before as it is.
            wanted = wantedNow;
            wantedAt = Time.time;
            hasWanted = true;
        }

        /// <summary>
        /// How the hand moved at a moment that lies between its last two poses: the pose it wanted
        /// then, the velocity of that pose's origin and the angular velocity. Unlike the body's own
        /// motion in a physics step, which is a guess ahead from the newest pose, this is read off
        /// the poses on both sides of the moment.
        /// </summary>
        /// <param name="time">On the clock of Time.time and Time.fixedTime, seconds.</param>
        /// <returns>False when the moment is not between the last two poses, or the hand's motion between them is not known (a pause, a tracking jump).</returns>
        public bool TryMotionAt(float time, out Pose pose, out Vector3 velocity, out Vector3 angularVelocity)
        {
            pose = wanted;
            velocity = angularVelocity = Vector3.zero;
            float frame = wantedAt - wantedBeforeAt;
            float into = time - wantedBeforeAt;
            if (!hasWanted || into < -LookBackBeforeOlderPose || time > wantedAt || frame < ShortestFrame || frame > LongestGap) return false;

            Vector3 frameVelocity = (wanted.position - wantedBefore.position) / frame;
            Vector3 frameAngularVelocity = AngularVelocityBetween(wantedBefore.rotation, wanted.rotation, frame);
            if (frameVelocity.sqrMagnitude > FastestSwing * FastestSwing || frameAngularVelocity.sqrMagnitude > FastestTurn * FastestTurn) return false;

            // The pose-to-pose speeds are the hand's speeds in the middle of the frame. Before the
            // middle the moment lies between this frame's middle and the one before: the speed is
            // read off between the two. After it there is nothing on the far side yet, and the
            // frame's own speed stands.
            velocity = frameVelocity;
            angularVelocity = frameAngularVelocity;
            float beforeMiddle = frame * .5f - into;
            if (knowsFrameBefore && beforeMiddle > 0f)
            {
                float share = Mathf.Clamp01(beforeMiddle / frame);      // frames are nearly equal in length
                velocity = Vector3.Lerp(frameVelocity, frameBeforeVelocity, share);
                angularVelocity = Vector3.Lerp(frameAngularVelocity, frameBeforeAngularVelocity, share);
            }
            // Between the two poses the hand is taken to move steadily from one to the other; just
            // before the older one, to have arrived there at the speed it had at that moment.
            pose = into >= 0f
                ? new Pose(Vector3.Lerp(wantedBefore.position, wanted.position, into / frame), Turn(frameAngularVelocity, into) * wantedBefore.rotation)
                : new Pose(wantedBefore.position + velocity * into, Turn(angularVelocity, into) * wantedBefore.rotation);
            return true;
        }

        // The speed between two poses is the average over that frame, so it is half a frame old when
        // the newer pose arrives, and a swing changes speed a lot within a frame. With a third pose
        // the change of speed is known too: the speed is brought up to date with it, and the pose is
        // then carried on along a curve instead of a straight line.
        void MeasureMotion(Pose wantedNow, float sinceLast)
        {
            Vector3 frameVelocity = (wantedNow.position - wanted.position) / sinceLast;
            Vector3 frameAngularVelocity = AngularVelocityBetween(wanted.rotation, wantedNow.rotation, sinceLast);
            Vector3 acceleration = Vector3.zero;
            bool knowsLastFrame = lastFrameSeconds > 0f;
            if (knowsLastFrame)
            {
                // The two averages belong to the middles of their frames.
                float betweenMiddles = (sinceLast + lastFrameSeconds) * .5f + secondsNotMeasured;
                acceleration = (frameVelocity - lastFrameVelocity) / betweenMiddles;
            }
            if (IsPoseCorrection(frameVelocity, frameAngularVelocity, acceleration))
            {
                // The hand goes on as measured before; how its speed is changing is not known from here on.
                Report("Tracked pose corrected by {0:0} cm and {1:0} degrees in a frame of {2:0} ms: not taken as speed. Hand at {3:0.0} m/s.",
                    (wantedNow.position - wanted.position).magnitude * 100f, Quaternion.Angle(wanted.rotation, wantedNow.rotation),
                    sinceLast * 1000f, handVelocity.magnitude);
                // Through the first such frame the speed is taken to have gone on changing as it was.
                if (secondsNotMeasured == 0f) handVelocity += handAcceleration * sinceLast;
                handAcceleration = Vector3.zero;
                if (knowsLastFrame) secondsNotMeasured += sinceLast;
                return;
            }
            handAcceleration = acceleration;
            handVelocity = frameVelocity + handAcceleration * (sinceLast * .5f);
            handAngularVelocity = frameAngularVelocity;     // carried on as it is (see the class comment)
            lastFrameVelocity = frameVelocity;
            lastFrameAngularVelocity = frameAngularVelocity;
            lastFrameSeconds = sinceLast;
            secondsNotMeasured = 0f;
        }

        // A frame in which the pose moved as no hand does: faster than a swing, or with a change of
        // speed no arm makes. Tracking put the controller somewhere else.
        static bool IsPoseCorrection(Vector3 velocity, Vector3 angularVelocity, Vector3 acceleration)
            => velocity.sqrMagnitude > FastestSwing * FastestSwing
            || angularVelocity.sqrMagnitude > FastestTurn * FastestTurn
            || acceleration.sqrMagnitude > MostAcceleration * MostAcceleration;

        void ForgetMotion()
        {
            handVelocity = handAngularVelocity = Vector3.zero;
            handAcceleration = Vector3.zero;
            lastFrameSeconds = 0f;
            secondsNotMeasured = 0f;
            knowsFrameBefore = false;
        }

        // ---- Every physics step ----

        void FixedUpdate()
        {
            // The Interaction SDK makes the body kinematic for the time it is held; MovePosition is only meant for that.
            IsDriving = hasWanted && held.IsHeld && body.isKinematic;
            if (!IsDriving)
            {
                PublishStill();
                return;
            }

            float sincePose = Time.fixedTime - wantedAt;
            Pose next = ExpectedPose(sincePose);
            if ((next.position - body.position).sqrMagnitude > JumpDistance * JumpDistance)
            {
                Place(next);
                PublishStill();
                return;
            }
            // The velocity the physics engine will give the body for this step: from where it is to
            // where it is told to go, in one step. Taken at the centre of mass, as the engine does.
            float step = Time.fixedDeltaTime;
            Vector3 centreNext = next.position + next.rotation * body.centerOfMass;
            Vector3 stepVelocity = (centreNext - body.worldCenterOfMass) / step;
            Vector3 stepAngularVelocity = AngularVelocityBetween(body.rotation, next.rotation, step);
            HandMotion(sincePose, next, out Vector3 handNow, out Vector3 handTurningNow);
            if (!IsCatchingUp(stepVelocity, stepAngularVelocity, handNow, handTurningNow))
            {
                Velocity = BodyVelocity = stepVelocity;
                AngularVelocity = BodyAngularVelocity = stepAngularVelocity;
                body.MovePosition(next.position);
                body.MoveRotation(next.rotation);
                return;
            }

            // Catching up with a corrected pose or after a hitch. What strikes the ball is the hand's
            // own motion; the body only gets to its place.
            Velocity = NoLongerThan(handNow, FastestSwing);
            AngularVelocity = NoLongerThan(handTurningNow, FastestTurn);
            if (stepVelocity.sqrMagnitude <= FastestSwing * FastestSwing && stepAngularVelocity.sqrMagnitude <= FastestBodyTurn * FastestBodyTurn)
            {
                // Moved through the engine all the same, so that a ball on the way is still met.
                BodyVelocity = stepVelocity;
                BodyAngularVelocity = stepAngularVelocity;
                body.MovePosition(next.position);
                body.MoveRotation(next.rotation);
                return;
            }
            BodyVelocity = BodyAngularVelocity = Vector3.zero;      // put there, not moved there
            Report("Racket body put in place: it was {0:0} cm and {1:0} degrees from the hand, {2:0} ms after the last pose. Stroke goes on at {3:0.0} m/s.",
                stepVelocity.magnitude * step * 100f, stepAngularVelocity.magnitude * step * Mathf.Rad2Deg, sincePose * 1000f, Velocity.magnitude);
            Place(next);
        }

        // Where the hand should be so long after its newest pose: that pose, carried on with the
        // hand's speed and change of speed (distance = v t + a t2 / 2) and its turning speed.
        // Not carried further than LongestCarryOn: after that the body waits there for the next pose.
        Pose ExpectedPose(float sincePose)
        {
            if (sincePose <= 0f) return wanted;
            float ahead = Mathf.Min(sincePose, LongestCarryOn);
            float trust = Mathf.Max(Mathf.InverseLerp(StillBelow, MovingFrom, handVelocity.magnitude),
                                    Mathf.InverseLerp(NotTurningBelow, TurningFrom, handAngularVelocity.magnitude));
            Vector3 moved = (handVelocity * ahead + handAcceleration * (.5f * ahead * ahead)) * trust;
            Vector3 turned = handAngularVelocity * ahead * trust;
            return new Pose(wanted.position + moved, Turn(turned, 1f) * wanted.rotation);
        }

        // The hand's own motion so long after its newest pose, as measured from the poses: velocity
        // of the body's centre of mass and angular velocity. Unknown (zero) once poses stopped coming.
        void HandMotion(float sincePose, Pose bodyPose, out Vector3 velocity, out Vector3 angularVelocity)
        {
            if (sincePose > LongestGap)
            {
                velocity = angularVelocity = Vector3.zero;
                return;
            }
            float ahead = Mathf.Clamp(sincePose, 0f, LongestCarryOn);
            angularVelocity = handAngularVelocity;
            Vector3 toCentreOfMass = bodyPose.rotation * body.centerOfMass;
            velocity = handVelocity + handAcceleration * ahead + Vector3.Cross(angularVelocity, toCentreOfMass);
        }

        // A step that differs from the hand's measured motion by more than ordinary steps do.
        static bool IsCatchingUp(Vector3 stepVelocity, Vector3 stepAngularVelocity, Vector3 hand, Vector3 handTurning)
        {
            float most = CatchUpFrom + CatchUpShare * hand.magnitude;
            float mostTurn = TurnCatchUpFrom + CatchUpShare * handTurning.magnitude;
            return (stepVelocity - hand).sqrMagnitude > most * most
                || (stepAngularVelocity - handTurning).sqrMagnitude > mostTurn * mostTurn;
        }

        static Vector3 NoLongerThan(Vector3 vector, float most)
        {
            float length = vector.magnitude;
            return length > most ? vector * (most / length) : vector;
        }

        // ---- What is seen ----

        void LateUpdate()
        {
            if (look == null) return;
            if (hasWanted && held.IsHeld) look.SetPositionAndRotation(wanted.position, wanted.rotation);
            else if (look.localPosition != Vector3.zero || look.localRotation != Quaternion.identity)
                look.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);      // let go: back onto the body
        }

        // Puts the body there without moving it through the physics engine: for that step the engine
        // sees no velocity, so nothing is struck by the way there.
        void Place(Pose pose)
        {
            body.position = pose.position;
            body.rotation = pose.rotation;
        }

        // For the headset log, at most twice a second.
        void Report(string format, params object[] numbers)
        {
            if (Time.time - reportedAt < SecondsBetweenReports) return;
            reportedAt = Time.time;
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this, "[MetaTT] " + format, numbers);
        }

        void StopDriving()
        {
            hasWanted = false;
            wantedBeforeAt = float.NegativeInfinity;
            IsDriving = false;
            PublishStill();
        }

        void PublishStill()
        {
            Velocity = AngularVelocity = Vector3.zero;
            BodyVelocity = BodyAngularVelocity = Vector3.zero;
        }

        // ---- For the contact model ----

        /// <summary>Velocity of the point of the body that is at <paramref name="worldPoint"/>, during the current physics step.</summary>
        public Vector3 PointVelocity(Vector3 worldPoint)
            => Velocity + Vector3.Cross(AngularVelocity, worldPoint - body.worldCenterOfMass);

        // ---- Rotation helpers ----

        /// <summary>The steady angular velocity (rad/s, world axes) that turns <paramref name="from"/> into <paramref name="to"/> in the given time.</summary>
        public static Vector3 AngularVelocityBetween(Quaternion from, Quaternion to, float seconds)
        {
            (to * Quaternion.Inverse(from)).ToAngleAxis(out float degrees, out Vector3 axis);
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x)) return Vector3.zero;
            if (degrees > 180f) degrees -= 360f;        // the short way round
            return axis * (degrees * Mathf.Deg2Rad / seconds);
        }

        /// <summary>The rotation made by turning at <paramref name="angularVelocity"/> (rad/s, world axes) for the given time.</summary>
        public static Quaternion Turn(Vector3 angularVelocity, float seconds)
        {
            float speed = angularVelocity.magnitude;
            if (speed < 1e-5f) return Quaternion.identity;
            return Quaternion.AngleAxis(speed * seconds * Mathf.Rad2Deg, angularVelocity / speed);
        }
    }
}
