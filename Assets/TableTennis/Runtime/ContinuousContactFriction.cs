using System.Collections.Concurrent;
using Unity.Collections;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Completes CCD sliding friction, and answers a hit on racket rubber with RubberImpact's result.
    /// Every other bounce remains entirely PhysX.
    ///
    /// A hit on a held racket is answered twice. At once, in the physics step of the touch, from
    /// the racket's body as it stands in that step, so that the ball leaves without delay. And once
    /// more a frame later, when the hand's next pose is there: between two poses the body is only a
    /// guess ahead, and in a hard loop, where the forearm turns the racket over by 30 to 57 degrees
    /// within one frame, its face was 5 to 10 degrees from the hand's on average and 20 to 35 at
    /// worst (tried outside Unity; seen in the headset log of Dec 9 as loops flying off at 66 degrees).
    /// With the poses on both sides of the touch the face is known to 1 to 2 degrees and the
    /// rubber's speed to a few tenths of a m/s (PhysicalHold.TryMotionAt). The ball is then given
    /// the flight that this truer hit makes; it has travelled at most a frame on the first one.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public sealed class ContinuousContactFriction : MonoBehaviour
    {
        // After a rubber hit, ordinary sliding friction against that racket is left out for this long (seconds).
        const float QuietAfterRubberHit = .03f;
        // PhysX counts as having bounced the ball once the ball has turned back by this share of its approach speed.
        const float BouncedShare = .5f;
        // One stroke: from the first moment a rubber acts on the ball, every touch of that rubber within
        // this time is the same stroke. Real contact lasts one to two thousandths of a second and the
        // ball then leaves; here a racket still speeding up catches the ball again a few steps later.
        // The first answered touch is the hit. What follows within the stroke changes nothing: the
        // racket's contacts with that ball are switched off for the rest of it (WasJustStruckBy).
        // (Up to build 21 the stroke lasted 0.03 s and each later touch worked the hit out again from
        // the racket as it moved by then: 5 hits in 93 in the headset log of Dec 9 were decided by a
        // racket 12 to 56 ms further into its swing than at the touch.)
        const float OneStrokeSeconds = .15f;
        // That holds for a ball struck away. A ball that leaves the rubber slower than this (m/s)
        // is being bounced on the racket or is settling on it: its stroke lasts only as long as
        // one touch can be reported for, and the racket's contacts stay on, or it would sink in.
        const float StruckAwayFrom = 1f;
        const float OneTouchSeconds = .03f;
        // A hit waits this long for the hand's next pose to be worked out again; then the first answer stands.
        const float LongestWaitForNextPose = .05f;

        static readonly ConcurrentDictionary<int, ContinuousContactFriction> balls = new ConcurrentDictionary<int, ContinuousContactFriction>();
        // The ball and the rubber just before they meet. normal points out of the rubber, toward the ball.
        // localNormal and landsOn are the same normal and the point of the rubber the ball lands on, fixed
        // to the racket's body; touchSeconds is how long after the start of the physics step it lands.
        struct RubberContact { public Vector3 velocity, spin, surfaceVelocity, normal, localNormal, landsOn; public float touchSeconds; }
        enum RubberAnswer { Answered, NoRubberContact, TooGentle, NotBouncedYet }
        readonly ConcurrentDictionary<int, RubberContact> rubberContacts = new ConcurrentDictionary<int, RubberContact>();
        Rigidbody lastRubberBody;
        float lastRubberHit = float.NegativeInfinity;
        // The stroke in progress: which racket, since when, the ball as it was before the stroke, and how often it has been answered.
        Rigidbody strokeRacket;
        float strokeBeganAt = float.NegativeInfinity;
        Vector3 velocityBeforeStroke, spinBeforeStroke;
        int strokeAnswers;
        // The hit of that stroke: what the ball was given, and what it takes to work it out again.
        RubberImpact.Rebound strokeHit;
        PhysicalHold strokeHold;                    // the hand that moves the racket; null: nobody holds it
        Vector3 strokeLocalNormal, strokeLandsOn;   // fixed to the racket's body
        float strokeTouchedAt, strokeAnsweredAt;    // on the clock of Time.fixedTime: when the ball landed on the rubber, and when it was given its new flight
        float strokeLasts = OneTouchSeconds;        // seconds from strokeBeganAt
        float strokeSwing = 1f;                     // how many times the racket's speed counted in the hit (TableTennisRacket.SwingGain)
        // For the log: where the ball of the last hit was struck, until it comes down somewhere.
        bool awaitsLanding;
        Vector3 struckAt;
        float struckAtTime;
        bool struckAway;                            // the hit sent the ball off the rubber for good
        bool waitsForNextPose;
        // Read by the racket's contact callback on worker threads: the instance ID of the racket body
        // whose stroke is still on, or zero. Written between physics steps only.
        volatile int struckByBody;
        TableTennisBall sound;
        readonly ConcurrentDictionary<int, byte> sweptContacts = new ConcurrentDictionary<int, byte>();
        Rigidbody body;
        int sphereId;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            sphereId = GetComponent<SphereCollider>().GetInstanceID();
            GetComponent<SphereCollider>().hasModifiableContacts = true;
            TryGetComponent(out sound);
        }
        void OnEnable()
        {
            balls[sphereId] = this;
            Physics.ContactModifyEventCCD += RecordSweptContacts;
        }

        // Called by the racket contact modifier, before PhysX changes either body's velocity.
        // Worker threads only access managed concurrent maps and value-type snapshots.
        internal static void RecordRubberContact(int ballCollider, int racketCollider,
            Vector3 velocity, Vector3 spin, Vector3 surfaceVelocity, Vector3 normal,
            Vector3 localNormal, Vector3 landsOn, float touchSeconds)
        {
            if (balls.TryGetValue(ballCollider, out var target))
                target.rubberContacts.TryAdd(racketCollider, new RubberContact
                {
                    velocity = velocity, spin = spin, surfaceVelocity = surfaceVelocity, normal = normal,
                    localNormal = localNormal, landsOn = landsOn, touchSeconds = touchSeconds
                });
        }

        /// <summary>
        /// True while the stroke in which this racket body struck this ball is still on. For the
        /// racket's contact callback (worker threads): it then leaves the ball alone.
        /// </summary>
        internal static bool WasJustStruckBy(int ballCollider, int racketBody)
            => balls.TryGetValue(ballCollider, out var target) && target.struckByBody == racketBody;
        void OnDisable()
        {
            Physics.ContactModifyEventCCD -= RecordSweptContacts;
            balls.TryRemove(sphereId, out _);
            sweptContacts.Clear();
            rubberContacts.Clear();
        }
        void FixedUpdate()
        {
            sweptContacts.Clear();
            rubberContacts.Clear();
            bool leaveBallAlone = struckAway && strokeAnswers > 0 && strokeRacket != null && Time.fixedTime - strokeBeganAt <= strokeLasts;
            struckByBody = leaveBallAlone ? strokeRacket.GetInstanceID() : 0;
        }

        // Physics can call this on worker threads. Only IDs and the thread-safe set are touched.
        void RecordSweptContacts(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
        {
            foreach (var pair in pairs)
            {
                if (pair.colliderInstanceID == sphereId) sweptContacts.TryAdd(pair.otherColliderInstanceID, 0);
                else if (pair.otherColliderInstanceID == sphereId) sweptContacts.TryAdd(pair.colliderInstanceID, 0);
            }
        }
        void OnCollisionEnter(Collision collision)
        {
            RubberAnswer answer = CompleteFriction(collision);
            if (answer == RubberAnswer.Answered) return;
            ReportUnansweredTouch(collision, answer);
            ReportLanding(collision);
        }

        // One line for each hit: where the ball was struck and what it came down on first. From
        // these a headset log tells how deep the player's shots land, which the hits alone do not.
        void ReportLanding(Collision collision)
        {
            if (!awaitsLanding || collision.contactCount == 0) return;
            if (collision.rigidbody != null && collision.rigidbody == strokeRacket) return;     // the racket again
            awaitsLanding = false;
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
                "[MetaTT] Shot came down on '{0}' at {1}, {2:0.00} s after it was struck at {3}; it arrived at {4:0.0} m/s.",
                collision.collider.name, collision.GetContact(0).point.ToString("0.000"), Time.fixedTime - struckAtTime,
                struckAt.ToString("0.000"), collision.relativeVelocity.magnitude);
        }
        void OnCollisionStay(Collision collision) => CompleteFriction(collision);

        RubberAnswer CompleteFriction(Collision collision)
        {
            if (body.isKinematic || collision.contactCount == 0) return RubberAnswer.NoRubberContact;
            bool swept = false, rubber = false;
            RubberContact before = default;
            var contact = collision.GetContact(0);
            for (int i = 0; i < collision.contactCount; i++)
            {
                var candidate = collision.GetContact(i);
                int id = candidate.otherCollider.GetInstanceID();
                swept |= sweptContacts.TryRemove(id, out _);
                // The racket hands a contact over only when its own geometry says the ball is on the
                // rubber (TableTennisRacket, RacketHead), with the rubber's normal. That stands
                // whatever normal the engine reports for the box it happened to touch.
                if (!rubber && rubberContacts.TryRemove(id, out var captured))
                {
                    rubber = true;
                    before = captured;
                    contact = candidate;
                }
            }
            var other = collision.rigidbody;
            RubberAnswer answer = rubber ? AnswerAsRubber(before, other) : RubberAnswer.NoRubberContact;
            if (answer == RubberAnswer.Answered) return answer;
            // The rubber has just thrown the ball off with spin. Sliding friction against the same
            // racket in the moments after (its edge, or a second touch) would take part of that spin back.
            if (other != null && other == lastRubberBody && Time.fixedTime - lastRubberHit < QuietAfterRubberHit) return answer;
            if (!swept) return answer;
            var ballMaterial = contact.thisCollider.sharedMaterial;
            var surfaceMaterial = contact.otherCollider.sharedMaterial;
            if (ballMaterial == null || surfaceMaterial == null) return answer;
            float friction = CombinedFriction(ballMaterial, surfaceMaterial);
            if (friction <= 0f) return answer;

            // Orient toward the ball. Collision callbacks have ordinary normals; the CCD
            // modification callback's inverted normal convention is never used here.
            Vector3 normal = contact.normal.normalized;
            if (Vector3.Dot(normal, body.worldCenterOfMass - contact.point) < 0f) normal = -normal;
            Vector3 ballArm = -normal * (TableTennisBall.DiameterMetres * .5f);
            Vector3 otherArm = other != null ? contact.point - other.worldCenterOfMass : Vector3.zero;
            Vector3 surfaceVelocity = other != null ? SurfaceVelocity(other, contact.point) : Vector3.zero;
            Vector3 slip = Vector3.ProjectOnPlane(body.linearVelocity + Vector3.Cross(body.angularVelocity, ballArm) - surfaceVelocity, normal);
            float slipSpeed = slip.magnitude;
            if (slipSpeed < .0001f) return answer;

            // Use the remaining Coulomb budget, so a future solver that already applies
            // some CCD friction cannot receive a second full friction impulse.
            float normalImpulse = Mathf.Abs(Vector3.Dot(collision.impulse, normal));
            float usedFriction = Vector3.ProjectOnPlane(collision.impulse, normal).magnitude;
            float remaining = Mathf.Max(0f, friction * normalImpulse - usedFriction);
            if (remaining <= 0f) return answer;
            Vector3 direction = slip / slipSpeed;
            float inverseEffectiveMass = 1f / body.mass + AngularResponse(body, ballArm, direction);
            if (other != null && !other.isKinematic)
                inverseEffectiveMass += 1f / other.mass + AngularResponse(other, otherArm, direction);
            if (inverseEffectiveMass <= 0f) return answer;
            // Ordinary sliding stops at zero slip.
            // Use post-solver slip so friction already applied by PhysX is not doubled.
            float required = slipSpeed / inverseEffectiveMass;
            Vector3 impulse = -direction * Mathf.Min(remaining, required);

            // Equal/opposite impulses preserve momentum; the Coulomb limit bounds grip.
            ApplyImpulse(body, impulse, ballArm);
            if (other != null && !other.isKinematic) ApplyImpulse(other, -impulse, otherArm);
            return answer;
        }

        // A hit on rubber. PhysX has bounced the ball along the normal and rubbed it a little; the whole
        // result is replaced by RubberImpact's, worked out from the ball as it was before the hit. Setting
        // it (not adding to what PhysX did) gives the same ball however the engine resolved the contact,
        // and the same ball when two boxes of one rubber report the same hit.
        RubberAnswer AnswerAsRubber(RubberContact before, Rigidbody racket)
        {
            TableTennisRacket struckWith = null;
            if (racket != null) racket.TryGetComponent(out struckWith);
            float swing = struckWith != null ? struckWith.SwingGain : 1f;       // above 1 with the grip squeezed
            Vector3 rubberVelocity = before.surfaceVelocity * swing;
            if (!RubberImpact.TryRebound(before.velocity, before.spin, rubberVelocity, before.normal, out var after))
                return RubberAnswer.TooGentle;
            bool sameStroke = racket == strokeRacket && Time.fixedTime - strokeBeganAt <= strokeLasts;
            if (sameStroke && strokeAnswers > 0)
            {
                // The hit has been made. (Two boxes of one rubber report it in the same step; from the
                // next step on the racket's contacts with this ball are off.) PhysX has bounced the
                // ball again for this touch: it gets back what the hit gave it.
                body.linearVelocity = strokeHit.velocity;
                body.angularVelocity = strokeHit.spin;
                lastRubberBody = racket;
                lastRubberHit = Time.fixedTime;
                return RubberAnswer.Answered;
            }
            if (!sameStroke) BeginStroke(before, racket);
            // A contact PhysX only foresees (the ball arrives a step later) has not turned the ball back yet.
            // Answering it now would turn the ball before it touches; the real contact follows. PhysX may
            // already have slowed the ball for it, which is why the stroke remembers the ball from here.
            float turnedBack = Vector3.Dot(body.linearVelocity - before.velocity, before.normal);
            if (turnedBack < BouncedShare * after.approachSpeed) return RubberAnswer.NotBouncedYet;

            // The stroke is worked out from the ball as the stroke found it and the rubber as it moves now.
            // (If the rubber is no longer moving into that ball, the answer from this step's ball stands.)
            if (RubberImpact.TryRebound(velocityBeforeStroke, spinBeforeStroke, rubberVelocity, before.normal, out var wholeStroke))
                after = wholeStroke;
            body.linearVelocity = after.velocity;
            body.angularVelocity = after.spin;
            ReportRubberHit(before, after, struckWith, swing);
            GiveFeel(struckWith, after);
            strokeAnswers++;
            RememberHit(before, after, racket, swing);
            awaitsLanding = true;
            struckAt = body.position;
            struckAtTime = Time.fixedTime;
            lastRubberBody = racket;
            lastRubberHit = Time.fixedTime;
            return RubberAnswer.Answered;
        }

        // Keeps what the hit gave the ball, and, for a racket moved by a hand, what it takes to work
        // the hit out again when the hand's next pose is there.
        void RememberHit(RubberContact before, RubberImpact.Rebound after, Rigidbody racket, float swing)
        {
            strokeHit = after;
            strokeSwing = swing;
            strokeAnsweredAt = Time.fixedTime;
            struckAway = Vector3.Dot(after.velocity - before.surfaceVelocity, before.normal) >= StruckAwayFrom;
            strokeLasts = struckAway ? OneStrokeSeconds : OneTouchSeconds;
            strokeHold = null;
            if (racket != null) racket.TryGetComponent(out strokeHold);
            waitsForNextPose = strokeHold != null && strokeHold.IsDriving;
            strokeLocalNormal = before.localNormal;
            strokeLandsOn = before.landsOn;
            // The contact was found at the start of the physics step that has just ended.
            strokeTouchedAt = Time.fixedTime - Time.fixedDeltaTime + before.touchSeconds;
        }

        // Once a frame, after the hand's new pose has been passed on: the hit of this frame's physics
        // steps is worked out again from how the hand really moved at the touch (see the class comment).
        void LateUpdate()
        {
            if (!waitsForNextPose) return;
            if (strokeHold == null || !strokeHold.TryMotionAt(strokeTouchedAt, out Pose hand, out Vector3 handVelocity, out Vector3 handTurning))
            {
                // No pose after the touch yet, or the hand's motion around it is not known.
                if (strokeHold == null || Time.time - strokeTouchedAt > LongestWaitForNextPose) waitsForNextPose = false;
                return;
            }
            waitsForNextPose = false;
            if (body.isKinematic) return;       // the ball has been taken out of play since

            Vector3 normal = hand.rotation * strokeLocalNormal;
            Vector3 arm = hand.rotation * strokeLandsOn;
            Vector3 rubberVelocity = (handVelocity + Vector3.Cross(handTurning, arm)) * strokeSwing;
            // If, seen properly, the rubber was not moving into the ball, the first answer stands.
            if (!RubberImpact.TryRebound(velocityBeforeStroke, spinBeforeStroke, rubberVelocity, normal, out var truer)) return;

            Vector3 change = truer.velocity - strokeHit.velocity;
            float flown = Mathf.Max(Time.fixedTime - strokeAnsweredAt, 0f);       // on the first answer's flight
            ReportHitSeenAgain(strokeHit, truer, flown);
            // What the flight has done to the ball since the touch (gravity, air) stays; only the hit is exchanged.
            body.linearVelocity += change;
            body.angularVelocity += truer.spin - strokeHit.spin;
            body.position += change * flown;
            strokeHit = truer;
        }

        void BeginStroke(RubberContact before, Rigidbody racket)
        {
            strokeRacket = racket;
            strokeBeganAt = Time.fixedTime;
            velocityBeforeStroke = before.velocity;
            spinBeforeStroke = before.spin;
            strokeAnswers = 0;
            struckAway = false;
            strokeLasts = OneTouchSeconds;
        }

        // What the hand and the ear get from how much the rubber slid across the ball.
        void GiveFeel(TableTennisRacket struckWith, RubberImpact.Rebound after)
        {
            if (struckWith != null) struckWith.NotifyBrush(after.slipSpeed);
            if (sound == null) return;
            // The click of the hit normally comes with the engine's contact; asked for here as well, so
            // that a hit the rubber model answered is never silent (the ball plays one click per contact).
            sound.PlayRubberHit(after.approachSpeed);
            sound.PlayBrush(after.slipSpeed);
        }

        // ---- Headset log: what each hit did, so the model can be compared with real play ----
        const float RadiansPerTurn = 2f * Mathf.PI;

        // How much the second look changed the hit: for an ordinary stroke next to nothing, for a
        // loop with a wrist snap it can be tens of degrees.
        void ReportHitSeenAgain(RubberImpact.Rebound first, RubberImpact.Rebound truer, float flown)
        {
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
                "[MetaTT] Hit seen again with the hand's next pose, {0:0} ms after the touch: ball {1:0.0} m/s {2:0} deg up {3:0} rps -> {4:0.0} m/s {5:0} deg up {6:0} rps (flight turned {7:0} deg).",
                flown * 1000f,
                first.velocity.magnitude, ClimbOf(first.velocity), first.spin.magnitude / RadiansPerTurn,
                truer.velocity.magnitude, ClimbOf(truer.velocity), truer.spin.magnitude / RadiansPerTurn,
                Vector3.Angle(first.velocity, truer.velocity));
        }

        static float ClimbOf(Vector3 velocity)
            => Mathf.Atan2(velocity.y, new Vector2(velocity.x, velocity.z).magnitude) * Mathf.Rad2Deg;

        void ReportRubberHit(RubberContact before, RubberImpact.Rebound after, TableTennisRacket struckWith, float swing)
        {
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
                "[MetaTT] Hit: racket {0:0.0} m/s, into rubber {1:0.0} m/s, across {2:0.0} m/s, {3}. "
                + "Ball {4:0.0} m/s {5:0} rps -> {6:0.0} m/s {7:0} rps.{8}{9}",
                before.surfaceVelocity.magnitude, after.approachSpeed, after.slipSpeed, GripInWords(after),
                velocityBeforeStroke.magnitude, spinBeforeStroke.magnitude / RadiansPerTurn,
                after.velocity.magnitude, after.spin.magnitude / RadiansPerTurn,
                strokeAnswers > 0 ? " Same stroke, touch " + (strokeAnswers + 1) + "." : "",
                swing > 1.005f ? " Grip squeezed: the racket's speed counts " + swing.ToString("0.00") + " times." : "");
            // The whole hit in numbers (world axes: x across the table, y up, z along it), enough to
            // work the stroke out again afterwards; and what the racket's head did with the engine's
            // contacts since the hit before.
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
                "[MetaTT] Hit detail: face {0}, racket {1}, ball {2} spin {3} -> {4} spin {5}. {6}",
                before.normal.ToString("0.00"), before.surfaceVelocity.ToString("0.0"),
                velocityBeforeStroke.ToString("0.0"), spinBeforeStroke.ToString("0"),
                after.velocity.ToString("0.0"), after.spin.ToString("0"), ContactCountsInWords(struckWith));
        }

        static string GripInWords(RubberImpact.Rebound after)
            => after.gripKept >= .995f ? "gripped"
             : (after.slid ? "slid" : "part slid") + ", " + Mathf.RoundToInt(after.gripKept * 100f) + "% of the grip";

        // What the racket's head did with the engine's contacts since the last report.
        static string ContactCountsInWords(TableTennisRacket racket)
        {
            if (racket == null) return "";
            racket.TakeContactCounts(out int dropped, out int squared, out int rim, out int sweptFace);
            return "Engine contacts: " + dropped + " dropped, " + squared + " squared, " + rim + " at the rim, " + sweptFace + " found by the sweep.";
        }

        // A first touch on a racket that the rubber model did not answer, and why. A foreseen contact
        // reports here once and is answered a step later; a touch on the edge or handle stays here.
        void ReportUnansweredTouch(Collision collision, RubberAnswer answer)
        {
            var other = collision.rigidbody;
            if (other == null || collision.contactCount == 0 || !other.TryGetComponent(out TableTennisRacket racket)) return;
            if (other == lastRubberBody && Time.fixedTime - lastRubberHit < QuietAfterRubberHit) return;
            // The racket's own speed at the touch tells a swing that went unanswered from a ball
            // that ran into a still racket's edge.
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
                "[MetaTT] Racket touch without the rubber model: {0}. Closing speed {1:0.0} m/s, racket {2:0.0} m/s, on {3}. {4}",
                answer, collision.relativeVelocity.magnitude, racket.PointVelocity(collision.GetContact(0).point).magnitude,
                collision.GetContact(0).otherCollider.name, ContactCountsInWords(racket));
        }

        // A held racket is kinematic and is moved by PhysicalHold, so the racket knows its surface
        // velocity; the Rigidbody of a kinematic body may report none.
        static Vector3 SurfaceVelocity(Rigidbody other, Vector3 point)
            => other.TryGetComponent(out TableTennisRacket racket) ? racket.PointVelocity(point) : other.GetPointVelocity(point);

        static float CombinedFriction(PhysicsMaterial a, PhysicsMaterial b)
        {
            var mode = (PhysicsMaterialCombine)Mathf.Max((int)a.frictionCombine, (int)b.frictionCombine);
            switch (mode)
            {
                case PhysicsMaterialCombine.Maximum: return Mathf.Max(a.dynamicFriction, b.dynamicFriction);
                case PhysicsMaterialCombine.Minimum: return Mathf.Min(a.dynamicFriction, b.dynamicFriction);
                case PhysicsMaterialCombine.Multiply: return a.dynamicFriction * b.dynamicFriction;
                default: return (a.dynamicFriction + b.dynamicFriction) * .5f;
            }
        }
        static Vector3 InverseInertia(Rigidbody target, Vector3 torque)
        {
            Quaternion axes = target.rotation * target.inertiaTensorRotation;
            Vector3 local = Quaternion.Inverse(axes) * torque;
            Vector3 inertia = target.inertiaTensor;
            return axes * new Vector3(inertia.x > 0f ? local.x / inertia.x : 0f,
                inertia.y > 0f ? local.y / inertia.y : 0f, inertia.z > 0f ? local.z / inertia.z : 0f);
        }
        static float AngularResponse(Rigidbody target, Vector3 arm, Vector3 direction)
            => Vector3.Dot(direction, Vector3.Cross(InverseInertia(target, Vector3.Cross(arm, direction)), arm));
        static void ApplyImpulse(Rigidbody target, Vector3 impulse, Vector3 arm)
        {
            target.linearVelocity += impulse / target.mass;
            target.angularVelocity += InverseInertia(target, Vector3.Cross(arm, impulse));
        }
    }
}
