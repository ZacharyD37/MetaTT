using System;
using System.Collections;
using Unity.Collections;
using Oculus.Interaction.Input;
using UnityEngine;

namespace TableTennis
{
    /// <summary>Rubber grip, speed-dependent rebound, and impact feedback for the practice racket.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TableTennisRacket : MonoBehaviour
    {
        public const float RubberFriction = 0.8f;

        // ---- The feel of a brushed ball ----
        // The contact itself is over in a thousandth of a second or two, whatever the stroke; a hand
        // cannot feel how long it lasts. What is felt as the ball staying on the rubber comes after it.
        // Here that is a buzz following the click of the hit: longer and stronger the faster the
        // rubber slid across the ball, absent on a flat hit.
        const float BrushFeltFrom = 2f, BrushFullAt = 10f;          // m/s across the rubber
        const float BrushShortest = .05f, BrushLongest = .16f;      // seconds the buzz lasts
        const float BrushWeakest = .1f, BrushStrongest = .4f;       // its strength at the start, 0 to 1
        const float ClickSeconds = .048f;                           // the click of the hit comes first (RubberPulse)
        const float SameHitSeconds = .1f;                           // a click this soon after a buzz began belongs to the same hit
        // ---- What the ball meets ----
        // The engine is asked about each box of the head in turn; RacketHead answers for the whole head.
        // It looks this many physics steps ahead: one step, and a quarter more so that a ball arriving
        // just after the step's end is already handed over as a contact with the rubber.
        const float LookAheadSteps = 1.25f;
        // A contact normal within about 37 degrees of the face's own is a contact with the face, not with an edge.
        const float FaceNormalShare = .8f;
        const float BallRadius = TableTennisBall.DiameterMetres * .5f;

        // One box of the head. The engine's callbacks give the box's own pose; these turn it into the
        // racket's pose and its centre of mass.
        struct RubberFace
        {
            public int colliderId;
            public Vector3 centreOfMassOffset;      // from the box's centre to the racket's centre of mass, in the box's frame
            public Vector3 racketPosition;          // the racket's origin, in the box's frame
            public Quaternion racketRotation;       // the racket's rotation, in the box's frame
        }
        RubberFace[] faces = Array.Empty<RubberFace>();
        RacketHead head;
        float lookAhead;        // seconds; copied here because worker threads may not read Time
        // For the headset log, counted since the last report: the engine's contacts that were taken
        // away (nothing to meet), edge contacts that were turned square to the face, contacts left
        // to the engine because the ball met the rim, and face hits only the swept pass found.
        int droppedContacts, squaredContacts, rimContacts, sweptFaceContacts;
        int bodyId;
        Rigidbody racketBody;
        HeldState held;
        // While the racket is held, PhysicalHold moves it and knows its velocity. Optional.
        PhysicalHold hold;
        bool hasHold;       // a plain flag: the contact callbacks run on worker threads, where Unity's null check is not allowed
        // ---- Squeezing the grip button: a firmer hand ----
        // While the racket is locked in the hand (tap B), that hand's grip button has nothing to do.
        // Squeezing it during a stroke makes the racket's own movement count for more in the hit:
        // the ball leaves as it would from the same stroke swung that much faster, with more pace
        // and more spin together and at the angle the stroke gives anyway. A touch with a racket
        // that hardly moves stays as soft as it is.
        // (Build 23 made only the brush across the ball count more, 1.4 times: loops left 3 degrees
        // higher and 26% spinnier but no faster, and the ball's lift does not grow above about 45
        // turns a second. In the headset log that read as loops that would not travel.)
        // Not while the racket is held with the grip button itself: there the button is always down.
        const float SqueezeCountsFrom = .15f, FullSqueeze = .85f;       // share of the button's travel
        const float SwingWithFullSqueeze = 1.25f;
        RacketLock handLock;        // optional
        Coroutine impactPulse;
        Coroutine brushBuzz;
        float brushBeganAt = float.NegativeInfinity;

        void Awake()
        {
            var body = GetComponent<Rigidbody>();
            racketBody = body;
            bodyId = body.GetInstanceID();
            held = HeldState.For(gameObject);
            hasHold = TryGetComponent(out hold);
            TryGetComponent(out handLock);
            body.solverIterations = 12;
            body.solverVelocityIterations = 12;
            body.maxAngularVelocity = 40f;
        }

        void OnEnable()
        {
            var body = GetComponent<Rigidbody>();
            var list = new System.Collections.Generic.List<RubberFace>();
            var boxes = new System.Collections.Generic.List<Bounds>();
            foreach (var contact in GetComponentsInChildren<Collider>())
            {
                contact.contactOffset = .001f;
                // Imported blade extends along local +X; the handle is the box centred at x=.018.
                if (!(contact is BoxCollider box)
                    || transform.InverseTransformPoint(box.transform.TransformPoint(box.center)).x < .07f) continue;
                contact.hasModifiableContacts = true;
                Quaternion toBox = Quaternion.Inverse(contact.transform.rotation);
                Vector3 boxCentre = box.transform.TransformPoint(box.center);
                list.Add(new RubberFace
                {
                    colliderId = contact.GetInstanceID(),
                    // Contact modification reports the shape pose, which includes BoxCollider.center.
                    centreOfMassOffset = toBox * (body.worldCenterOfMass - boxCentre),
                    racketPosition = toBox * (transform.position - boxCentre),
                    racketRotation = toBox * transform.rotation
                });
                boxes.Add(InRacketSpace(box));
            }
            // Published once; worker callbacks only read these, IDs, and contact-buffer values.
            faces = list.ToArray();
            head = new RacketHead(boxes.ToArray());
            lookAhead = Time.fixedDeltaTime * LookAheadSteps;
            Physics.ContactModifyEvent += ModifyContacts;
            Physics.ContactModifyEventCCD += ModifySweptContacts;
        }

        // The box as the racket sees it: the smallest box along the racket's own axes that holds its eight corners.
        Bounds InRacketSpace(BoxCollider box)
        {
            var bounds = new Bounds(transform.InverseTransformPoint(box.transform.TransformPoint(box.center)), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                var half = new Vector3((corner & 1) == 0 ? -.5f : .5f, (corner & 2) == 0 ? -.5f : .5f, (corner & 4) == 0 ? -.5f : .5f);
                bounds.Encapsulate(transform.InverseTransformPoint(box.transform.TransformPoint(box.center + Vector3.Scale(half, box.size))));
            }
            return bounds;
        }

        void OnDisable()
        {
            Physics.ContactModifyEvent -= ModifyContacts;
            Physics.ContactModifyEventCCD -= ModifySweptContacts;
            if (impactPulse != null) StopCoroutine(impactPulse);
            impactPulse = null;
            if (brushBuzz != null) StopCoroutine(brushBuzz);
            brushBuzz = null;
        }

        /// <summary>
        /// Velocity of the racket's surface at a point in the world. A held racket is kinematic, and
        /// its velocity is then the one PhysicalHold moves it with, not what the Rigidbody reports.
        /// </summary>
        public Vector3 PointVelocity(Vector3 worldPoint)
            => hasHold && hold.IsDriving ? hold.PointVelocity(worldPoint) : racketBody.GetPointVelocity(worldPoint);

        void ModifyContacts(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs) => ModifyRubberContacts(pairs, swept: false);
        void ModifySweptContacts(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs) => ModifyRubberContacts(pairs, swept: true);

        // Called by the engine, on worker threads, with the contacts it has found for this step. For
        // a ball against a box of the head, the engine's contact (nearest point of that one box, as
        // things stand at the start of the step) is replaced by what RacketHead foresees for the
        // whole head over the step:
        //  - the ball lands on the rubber: one contact with the rubber's plane, square to the face,
        //    and the ball's state is handed to ContinuousContactFriction for the rubber's answer;
        //  - it clips the rim: the engine's contact stands;
        //  - neither: no contact. This is what stops the leading edge of the head from pushing the
        //    ball away in a brushing stroke, a step before the ball would have come down on the face.
        // A swept contact (found by the engine's own sweep of the ball's path) is a real touch: it is
        // never dropped, only squared to the face when it is on the rubber.
        void ModifyRubberContacts(NativeArray<ModifiableContactPair> pairs, bool swept)
        {
            // Read once per call: PhysicalHold only changes these between physics steps.
            bool driven = hasHold && hold.IsDriving;
            Vector3 drivenLinear = driven ? hold.Velocity : Vector3.zero;
            Vector3 drivenAngular = driven ? hold.AngularVelocity : Vector3.zero;
            // Where the body goes in this step, which is not always how the hand moves (PhysicalHold).
            Vector3 bodyLinear = driven ? hold.BodyVelocity : Vector3.zero;
            Vector3 bodyAngular = driven ? hold.BodyAngularVelocity : Vector3.zero;
            foreach (var pair in pairs)
            {
                bool first = pair.bodyInstanceID == bodyId;
                if (!first && pair.otherBodyInstanceID != bodyId) continue;
                int ballId = first ? pair.otherColliderInstanceID : pair.colliderInstanceID;
                if (!TableTennisBall.IsBallCollider(ballId) || pair.contactCount == 0) continue;
                int racketId = first ? pair.colliderInstanceID : pair.otherColliderInstanceID;
                // A ball this racket has just struck has left the rubber. A racket that goes on
                // speeding up catches it again a few steps later; that is not a second hit.
                if (ContinuousContactFriction.WasJustStruckBy(ballId, bodyId))
                {
                    for (int i = 0; i < pair.contactCount; i++) pair.IgnoreContact(i);
                    continue;
                }
                foreach (var face in faces)
                {
                    if (face.colliderId != racketId) continue;
                    Quaternion rotation = first ? pair.rotation : pair.otherRotation;
                    Vector3 position = first ? pair.position : pair.otherPosition;
                    // A held (kinematic) racket: use the velocity it is being moved with this step.
                    Vector3 linear = driven ? drivenLinear : first ? pair.bodyVelocity : pair.otherBodyVelocity;
                    Vector3 angular = driven ? drivenAngular : first ? pair.bodyAngularVelocity : pair.otherBodyAngularVelocity;
                    Vector3 ballVelocity = first ? pair.otherBodyVelocity : pair.bodyVelocity;
                    Vector3 ballAngular = first ? pair.otherBodyAngularVelocity : pair.bodyAngularVelocity;
                    Vector3 ballPosition = first ? pair.otherPosition : pair.position;
                    Vector3 centre = position + rotation * face.centreOfMassOffset;
                    Quaternion racketRotation = rotation * face.racketRotation;
                    Vector3 racketPosition = position + rotation * face.racketPosition;

                    Quaternion toRacket = Quaternion.Inverse(racketRotation);
                    // Whether and when the ball is met follows from where the body really goes;
                    // how hard it is struck (further down) from the hand's motion.
                    Vector3 racketAtBall = driven
                        ? bodyLinear + Vector3.Cross(bodyAngular, ballPosition - centre)
                        : linear + Vector3.Cross(angular, ballPosition - centre);
                    Vector3 ballInRacket = toRacket * (ballPosition - racketPosition);
                    RacketHead.Outlook outlook = head.Foresee(ballInRacket, toRacket * (ballVelocity - racketAtBall), lookAhead);
                    if (outlook.meets == RacketHead.Meets.Rim)
                    {
                        System.Threading.Interlocked.Increment(ref rimContacts);
                        break;
                    }
                    if (outlook.meets == RacketHead.Meets.Nothing)
                    {
                        if (!swept)
                        {
                            for (int i = 0; i < pair.contactCount; i++) pair.IgnoreContact(i);
                            System.Threading.Interlocked.Increment(ref droppedContacts);
                            break;
                        }
                        // The swept pass says the ball strikes this box within the step all the same.
                        // On an edge that stays the engine's affair; on the face it is a hit on the
                        // rubber like any other, and must not go without the rubber's answer.
                        Vector3 faceNormal = racketRotation * Vector3.up;
                        if (Mathf.Abs(Vector3.Dot(pair.GetNormal(0), faceNormal)) < FaceNormalShare) break;
                        outlook.gap = 0f;
                        outlook.seconds = 0f;       // it is taken to touch where it is now
                        outlook.x = ballInRacket.x;
                        outlook.z = ballInRacket.z;
                        System.Threading.Interlocked.Increment(ref sweptFaceContacts);
                    }

                    // On the rubber. The racket's y axis is the face's normal; turn it to the ball's side.
                    Vector3 outOfRubber = racketRotation * new Vector3(0f, outlook.side, 0f);
                    Vector3 onRubber = ballPosition - outOfRubber * (BallRadius + outlook.gap);     // the point of the plane under the ball
                    // The engine's normals run from one body of the pair to the other; keep its direction.
                    // A ball above the face is on the rubber's side of every box, so the engine's normal
                    // leans the rubber's way when it runs towards the ball and against it otherwise.
                    Vector3 engineNormal = pair.GetNormal(0);
                    float leans = Vector3.Dot(engineNormal, outOfRubber);
                    float engineWay = Mathf.Abs(leans) > .05f ? Mathf.Sign(leans)
                        : Vector3.Dot(engineNormal, ballPosition - pair.GetPoint(0)) >= 0f ? 1f : -1f;   // sunk to the blade's level: go by where the ball is
                    if (Mathf.Abs(leans) < FaceNormalShare) System.Threading.Interlocked.Increment(ref squaredContacts);
                    for (int i = 0; i < pair.contactCount; i++)
                    {
                        if (i > 0 && !swept)
                        {
                            pair.IgnoreContact(i);      // one contact says it all
                            continue;
                        }
                        pair.SetNormal(i, engineWay * outOfRubber);
                        pair.SetBounciness(i, RubberImpact.NormalRestitution(outlook.approach));
                        if (swept) continue;
                        pair.SetPoint(i, onRubber);
                        pair.SetSeparation(i, outlook.gap);
                    }
                    Vector3 rubberVelocity = linear + Vector3.Cross(angular, onRubber - centre);
                    // For working the hit out again once the hand's next pose is known: the rubber's
                    // normal and the point the ball lands on, in the racket's own space (which is the
                    // space of its body), and how long after the start of this step it lands.
                    float planeHeight = ballInRacket.y - outlook.side * (BallRadius + outlook.gap);
                    ContinuousContactFriction.RecordRubberContact(ballId, racketId,
                        ballVelocity, ballAngular, rubberVelocity, outOfRubber,
                        new Vector3(0f, outlook.side, 0f), new Vector3(outlook.x, planeHeight, outlook.z), outlook.seconds);
                    break;
                }
            }
        }

        /// <summary>
        /// For the headset log: what became of the engine's contacts with this racket's head since
        /// this was last asked (taken away, squared to the face, left at the rim, face hits found
        /// only by the swept pass).
        /// </summary>
        public void TakeContactCounts(out int dropped, out int squared, out int rim, out int sweptFace)
        {
            dropped = System.Threading.Interlocked.Exchange(ref droppedContacts, 0);
            squared = System.Threading.Interlocked.Exchange(ref squaredContacts, 0);
            rim = System.Threading.Interlocked.Exchange(ref rimContacts, 0);
            sweptFace = System.Threading.Interlocked.Exchange(ref sweptFaceContacts, 0);
        }

        /// <summary>
        /// How many times the racket's speed counts for a hit made now: 1, or up to
        /// <see cref="SwingWithFullSqueeze"/> with the grip button of the hand the racket is locked in squeezed.
        /// </summary>
        public float SwingGain
        {
            get
            {
                if (handLock == null || !handLock.IsLocked || !held.HasHand) return 1f;
                float squeeze = OVRInput.Get(held.Hand == Handedness.Left ? OVRInput.RawAxis1D.LHandTrigger : OVRInput.RawAxis1D.RHandTrigger);
                return Mathf.Lerp(1f, SwingWithFullSqueeze, Mathf.InverseLerp(SqueezeCountsFrom, FullSqueeze, squeeze));
            }
        }

        public void NotifyBallImpact(float speed)
        {
            if (!isActiveAndEnabled || held == null || !held.IsHeld || !held.HasHand
                || float.IsNaN(speed) || float.IsInfinity(speed)) return;
            Handedness hand = held.Hand;
            // A new hit ends the buzz of the one before; the click and the buzz of one hit may arrive in either order.
            if (brushBuzz != null && Time.unscaledTime - brushBeganAt > SameHitSeconds)
            {
                StopCoroutine(brushBuzz);
                brushBuzz = null;
            }
            if (impactPulse != null) StopCoroutine(impactPulse);
            // Even a soft tap or brush produces an immediate pulse. A newer hit replaces
            // the previous tail rather than waiting for an audio or haptic cooldown.
            float peak = Mathf.Lerp(.14f, .5f, Mathf.Clamp01(speed / 8f));
            impactPulse = StartCoroutine(RubberPulse(hand, peak));
        }

        IEnumerator RubberPulse(Handedness hand, float peak)
        {
            // Immediate contact feedback with a short rounded decay; no ball-holding delay.
            ControllerHaptics.Pulse(hand, peak, .018f);
            yield return new WaitForSecondsRealtime(.018f);
            if (!StillHeldBy(hand))
            {
                impactPulse = null;
                yield break;
            }
            ControllerHaptics.Pulse(hand, peak * .55f, .014f);
            yield return new WaitForSecondsRealtime(.014f);
            if (StillHeldBy(hand)) ControllerHaptics.Pulse(hand, peak * .25f, .016f);
            impactPulse = null;
        }

        /// <summary>
        /// The rubber answered a hit in which it slid across the ball at this speed (m/s): the hand
        /// that holds the racket feels a buzz after the click, longer and stronger for a faster brush.
        /// </summary>
        public void NotifyBrush(float slipSpeed)
        {
            float brush = Mathf.InverseLerp(BrushFeltFrom, BrushFullAt, slipSpeed);
            if (brush <= 0f || !isActiveAndEnabled || held == null || !held.IsHeld || !held.HasHand) return;
            if (brushBuzz != null) StopCoroutine(brushBuzz);
            brushBeganAt = Time.unscaledTime;
            brushBuzz = StartCoroutine(BrushBuzz(held.Hand, Mathf.Lerp(BrushWeakest, BrushStrongest, brush), Mathf.Lerp(BrushShortest, BrushLongest, brush)));
        }

        IEnumerator BrushBuzz(Handedness hand, float strength, float seconds)
        {
            yield return new WaitForSecondsRealtime(ClickSeconds);
            float began = Time.unscaledTime;
            while (StillHeldBy(hand))
            {
                float left = 1f - (Time.unscaledTime - began) / seconds;
                if (left <= 0f) break;
                // Fades out; each frame's pulse lasts a little longer than a frame, so the buzz has no gaps.
                ControllerHaptics.Pulse(hand, strength * left, .03f);
                yield return null;
            }
            brushBuzz = null;
        }

        bool StillHeldBy(Handedness hand) => held != null && held.IsHeld && held.Hand == hand;
    }
}
