using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// The opponent at the far end of the table: it serves, goes to the ball, and plays it back.
    ///
    /// It does not swing a physical racket. When it strikes, the ball is given the velocity and
    /// spin of the stroke it chose, worked out with the ball's own flight model so that the ball
    /// lands where the opponent aimed (<see cref="BallFlight"/>), and then spoiled a little by the
    /// opponent's mistakes (<see cref="OpponentStrokes"/>). The player's side of the rally is
    /// ordinary physics.
    ///
    /// What is seen is made to tell the truth about that ball. The stroke is chosen while the ball
    /// is still on its way, and the figure is shown playing it the way a person would
    /// (<see cref="OpponentSwing"/>): the racket brushes up, down or across the ball as the spin
    /// needs, with the face closed, open or turned, fast or slow, on an arc about the shoulder.
    /// A ball on its right is taken with the forehand (the red rubber), a ball on its left with the
    /// backhand (the black rubber); both are ordinary inverted rubber, like the player's. It holds
    /// the racket the shakehand way: the blade carries on from the forearm, and the racket always
    /// sweeps broadside, never along its own length. So for topspin and backspin the blade points
    /// out to the side, and for sidespin it hangs down and swings across like a pendulum. The body
    /// turns with the swing. A serve is shown the same way, with the ball held on the free hand,
    /// tossed and struck, and its first bounce nearer the net the shorter the serve is. The stroke
    /// is also heard: a click for the hit, a hiss for the brush. So the player can read the spin
    /// from the racket, as across a real table.
    ///
    /// It can miss in two ways: its racket does not get to the ball in time (it has a top speed),
    /// or its stroke goes into the net or off the table (aim noise, and spin it misread).
    ///
    /// <see cref="TableTennisMatch"/> runs it: PrepareServe, Serve, ContinueServe, Play, Rest.
    /// Everything here is in table space (<see cref="TableSize"/>): the opponent is at z above 0.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AiOpponent : MonoBehaviour
    {
        // ---- When it strikes a ball that has bounced on its half ----
        const float SoonestAfterBounce = .05f;      // seconds
        const float LatestAfterBounce = .45f;
        const float BehindEndLine = .3f;            // metres: a ball that gets this far past the end of the table is struck there
        const float Reach = .3f;                    // metres between racket and ball at which it can still strike
        const float TableBounce = .9f;              // share of the downward speed the ball keeps upwards off the table; only used to guess where to go
        const int LongestLookAhead = 200;           // physics steps after the bounce

        // ---- Where its racket may go ----
        const float NearestToNet = .25f, FurthestSideways = 1.4f, LowestAboveTable = .03f, HighestAboveTable = .9f;
        const float LowestAboveFloor = .25f;        // for the shown racket, behind the table
        static readonly Vector3 ReadyPlace = new Vector3(0f, .25f, .3f);    // x; height above the table; distance behind the end line

        // ---- Serve ----
        const float ServeHeightAboveTable = .28f, ServeBehindEndLine = .12f, ServeAside = .3f;
        const float FirstLegSpeed = 3.2f;           // m/s from the racket to its own half
        // Where the serve first bounces, as a share of its half's length measured from the net: a
        // short serve bounces near the net first, a long one near the server's end line.
        const float OwnBounceForShort = .4f, OwnBounceForLong = .72f;
        const float ShortestServe = .4f;            // metres from the net on the player's half: the first bounce is at OwnBounceForShort
        const float OwnBounceTowardsTarget = .3f;   // how far the first bounce is shifted from the racket towards the target, sideways
        const float ServeNoiseShare = .3f;          // a serve is steadier than a stroke: this share of the level's aim noise
        const float TossRise = .22f;                // metres the ball rises from the palm (the rules ask for at least 0.16)
        const float StruckAbovePalm = .04f;         // it is struck on the way down, this far above where it left the palm
        const float PalmLifts = .12f;               // metres the free hand goes up with the ball before letting it go

        // ---- Looks ----
        const float HandoverSeconds = .12f;         // a new swing takes over from the last one's pose in this time
        const float BodyBehindEndLine = .85f, BodyFollows = 4f; // where the body stands at most, and how quickly it follows the racket
        const float BodyBehindRacket = .35f, BodyNearestToTable = .3f;   // it steps in behind the racket, but not into the table
        const float ArmReachesForward = .4f, MostLean = 40f;    // metres the hand may be ahead of the feet before the figure leans; degrees
        // The arms: from the shoulder (in the figure's own space) to the hand, bent at the elbow.
        // The figure faces the net, so its right is -x: the player sees its racket arm on the left.
        static readonly Vector3 ShoulderInFigure = new Vector3(-.2f, 1.38f, 0f);
        static readonly Vector3 FreeShoulderInFigure = new Vector3(.2f, 1.38f, 0f);
        const float UpperArm = .32f, Forearm = .31f, ArmThickness = .075f;
        static readonly Vector3 FreeHandRests = new Vector3(.24f, 1.02f, -.26f);    // in the figure's space: in front of its left hip
        static readonly Vector3 FreeElbowLeans = new Vector3(.5f, -1f, .3f);
        const float FreeHandFollows = 10f;          // how quickly the free hand goes back to its rest

        // ---- Forehand and backhand ----
        const float BackhandFrom = .12f;            // table x, on its left, from which a ball is taken with the backhand
        // Where the figure stands, sideways from the ball (+x is its left): beside the ball for a
        // forehand, behind it for a backhand, a little closer for a serve.
        // The forehand needs room for the forearm and the blade between the body and the ball. In
        // the ready position the racket is in front of its right hip.
        const float ForehandStance = .7f, BackhandStance = -.05f, ServeStance = .45f, ReadyStance = .2f;
        // A forehand is played beside the body, not in front of it: the figure stands this far behind the ball then.
        const float BodyBehindForehand = .15f;
        // The point the swing's arc is drawn about, in the figure's space: the right shoulder for a
        // forehand; for a backhand a point in front of the body, where the elbow leads the stroke.
        static readonly Vector3 ForehandPivot = new Vector3(-.2f, 1.3f, 0f), BackhandPivot = new Vector3(.02f, 1.12f, -.22f);
        // The shakehand grip. The blade lies across the swing (see BladeFor); of the two ways it
        // can then point, it takes the one nearer to these: out to the right, a little down and
        // forward on the forehand (so it hangs down when the swing goes sideways); across to the
        // left and a little up on the backhand. A stroke straight through the ball has no "across":
        // there the blade simply points this way.
        static readonly Vector3 ForehandBlade = new Vector3(-1f, -.35f, -.25f), BackhandBlade = new Vector3(1f, .3f, -.3f);
        // The elbow lies behind the handle on the blade's line, so that forearm and blade make one
        // line as far as the arm's length allows; and a little low, as an arm hangs.
        const float ElbowHangs = .3f;
        // In a serve the racket hangs: the blade points this much further down than across the swing
        // (a share of its length), as servers hold it to reach under and around the tossed ball.
        const float ServeBladeHangs = .8f;
        // The ready position: blade pointing at the net and a little up, the red (forehand) face to its left.
        static readonly Vector3 ReadyBlade = new Vector3(0f, .35f, -1f), ReadyRedFace = new Vector3(1f, 0f, 0f);
        // The body: side-on to the table for a forehand, square for a backhand, and turning with the
        // swing by a share of the arm's angle (degrees of turn to its right are above zero).
        const float ForehandSideOn = 20f, BackhandSideOn = -8f, BodyTurnsWithSwing = .35f, BodyTurnFollows = 12f;

        // ---- The racket model and the sound of a stroke ----
        const float HalfBlade = .079f;              // metres from the middle of the blade to its tip (a blade is about 158 mm long)
        const float TypicalHeadFromHandle = .17f;   // used when the model's size cannot be measured
        const float RubberFromBallCentre = .028f;   // the ball's radius plus half the racket's thickness
        const float BallRadius = TableTennisBall.DiameterMetres * .5f;
        const float SoundRebound = .85f;            // share of the closing speed kept off the rubber: turns the ball's change of velocity into a hit speed
        const float BrushHeard = 1.5f;              // the rubber's slide across the ball, as a multiple of the surface speed it changed

        public Transform table;
        public TableSize size = TableSize.Regulation;
        public MatchBall ball;
        [Tooltip("The racket that is shown. Moved in table space. Its handle is at its origin, the blade along its x axis, the red face along its y axis.")]
        public Transform racket;
        [Tooltip("The figure that is shown. It follows the racket sideways. An arm is made from a copy of its child 'Torso'.")]
        public Transform body;

        public OpponentLevel Level { get; private set; } = OpponentLevel.Medium;
        /// <summary>True between its serve leaving the racket and bouncing on its own half.</summary>
        public bool IsServing { get; private set; }

        // Where the opponent expects to strike the ball, and what the ball will be doing there.
        struct Meeting
        {
            public bool expected;           // the ball is coming to this half
            public Vector3 place, velocity, spin;
            public float seconds;           // from now
        }

        readonly System.Random dice = new System.Random();
        Vector3 racketPlace;            // table space: where the racket's hand is; the swing is drawn around it
        Quaternion racketFacing;        // the racket's rest rotation, from the scene
        bool gaveUp;                    // this ball is out of reach or cannot be played: stop trying
        float bouncedAt = -1f;          // Time.time of the incoming ball's bounce on this half; below zero: not yet

        // The stroke for the ball that is coming, chosen while it is on its way.
        Stroke planned;
        bool hasPlan;

        // The serve that is being prepared or has been struck.
        Stroke serve;
        bool preparingServe, serveIsReady;
        Vector3 serveFrom, serveVelocity, serveSpin;    // where the ball is struck, and how it leaves
        float tossSeconds, tossSpeed;                   // how long the toss takes, and its speed off the palm
        Vector3 serveFalls;                             // the tossed ball's velocity when it is struck

        // What is shown.
        OpponentSwing swing;
        float contactAt = float.NegativeInfinity;       // Time.time of the swing's contact: expected, and once struck, actual
        bool struck;
        Vector3 handoverOffset;                         // the last swing's offset when this one took over
        float handoverShare, handoverAt = float.NegativeInfinity;
        Vector3 shownOffset;
        float shownShare;
        Transform upperArm, forearm, freeUpperArm, freeForearm;
        float lean;                                     // degrees the figure leans towards the net
        float turn;                                     // degrees the figure is turned to its right
        bool backhand;                                  // the stroke shown is a backhand
        bool serving;                                   // from the wind-up of its serve until the rally is over or the next ball comes
        bool ready = true;                              // waiting in the ready position: no stroke chosen yet
        Vector3 bladeAtContact;                         // the way the blade points at the contact, before the face has its say
        float headFromHandle;                           // metres from the racket's origin (its handle) to the middle of its blade
        Vector3 freeHand;                               // table space: where the free hand is
        Vector3 ballOnPalm;                             // table space: where the free hand holds the ball for a serve
        bool holdsBall;                                 // the ball is on the free hand: from the wind-up until it leaves the palm

        void Awake()
        {
            Rest();
            racket.localPosition = racketPlace;
            // The scene stores the racket upright with its face to the player; a player waiting with a
            // shakehand grip points the blade at the opponent.
            racketFacing = Facing(ReadyBlade, ReadyRedFace);
            headFromHandle = MeasureHeadFromHandle();
            // For reading headset logs: the ball reports where shots come down in world coordinates.
            Debug.Log($"[MetaTT] Table space in the world: origin {table.TransformPoint(Vector3.zero):0.000}, one metre towards the opponent {table.TransformPoint(Vector3.forward):0.000}, one metre up {table.TransformPoint(Vector3.up):0.000}.");
            MakeArms();
            if (body != null) freeHand = body.localPosition + FreeHandRests;
        }

        public void SetLevel(OpponentLevel level) => Level = level;

        // ---- Serving ----

        /// <summary>
        /// Gets a serve ready to be struck in <paramref name="seconds"/> from now: the kind of serve
        /// is chosen, the ball is shown held, then tossed, and the racket swings so that it meets
        /// the ball at that moment. <see cref="Serve"/> then sends the ball off.
        /// </summary>
        public void PrepareServe(float seconds)
        {
            ChooseServe();
            // The toss: up from the palm, and struck on the way down.
            float fall = TossRise - StruckAbovePalm;
            float gravity = -Physics.gravity.y;
            tossSpeed = Mathf.Sqrt(2f * gravity * TossRise);
            float fallSeconds = Mathf.Sqrt(2f * fall / gravity);
            tossSeconds = tossSpeed / gravity + fallSeconds;
            var falling = new Vector3(0f, -gravity * fallSeconds, 0f);

            MoveRacketTo(serveFrom);
            backhand = false;
            serving = true;
            ready = false;
            ShowSwingFor(serveFrom, falling, serveVelocity, serveSpin, Time.time + seconds);
            struck = false;
            preparingServe = true;
            holdsBall = true;
            serveFalls = falling;
        }

        /// <summary>
        /// Strikes the serve: the ball leaves the racket towards the opponent's own half. Returns the
        /// name of the serve for the scoreboard.
        /// </summary>
        public string Serve()
        {
            if (!serveIsReady) ChooseServe();       // not prepared: served without the wind-up
            preparingServe = false;
            serveIsReady = false;
            holdsBall = false;
            ball.Launch(serveFrom, serveVelocity, serveSpin);
            SoundStroke(serveFalls, Vector3.zero, serveVelocity, serveSpin);
            MoveRacketTo(serveFrom);
            contactAt = Time.time;
            struck = true;
            IsServing = true;
            gaveUp = false;
            bouncedAt = -1f;
            return serve.name;
        }

        // Picks the serve, where it is struck, and how the ball leaves the racket for its first bounce.
        void ChooseServe()
        {
            serve = OpponentStrokes.ChooseServe(dice, Level, size);
            serveFrom = new Vector3(((float)dice.NextDouble() * 2f - 1f) * ServeAside, size.top + ServeHeightAboveTable, size.halfLength + ServeBehindEndLine);
            float depth = Mathf.Clamp01((-serve.target.z - ShortestServe) / (size.halfLength - ShortestServe));
            float ownBounceAt = Mathf.Lerp(OwnBounceForShort, OwnBounceForLong, depth);
            var ownBounce = new Vector3(Mathf.Lerp(serveFrom.x, serve.target.x, OwnBounceTowardsTarget), size.BallRestsAt, size.halfLength * ownBounceAt);
            Vector3 towardsTarget = serve.target - serveFrom;
            towardsTarget.y = 0f;
            serveSpin = BallFlight.SpinFor(towardsTarget.normalized, serve.topspin, serve.sidespin);
            serveVelocity = BallFlight.TryAim(serveFrom, ownBounce, FirstLegSpeed, 0f, 0f, size, overNet: false, out BallFlight.Shot firstLeg) == BallFlight.Aim.OnTarget
                ? firstLeg.velocity
                : (ownBounce - serveFrom).normalized * FirstLegSpeed;       // straight at it; from this close that lands near enough
            serveIsReady = true;
        }

        /// <summary>
        /// The serve has bounced on the opponent's own half: now it is sent over the net to its
        /// target with the serve's speed and spin. Done here, not at the racket, because the bounce
        /// is PhysX's and cannot be predicted well enough to aim through it.
        /// </summary>
        public void ContinueServe()
        {
            if (!IsServing) return;
            IsServing = false;
            Vector3 from = ball.Position;
            if (!OpponentStrokes.TryPlan(serve, from, size, out BallFlight.Shot shot)) return;     // left as it bounced: a fault
            OpponentLevel steady = Level;
            steady.aimNoise *= ServeNoiseShare;
            ball.Launch(from, OpponentStrokes.WithMistakes(dice, steady, shot.velocity, 0f, 0f), shot.spin);
        }

        // Before the serve the ball lies on the palm under the point where it will be struck, then
        // goes up and comes down to that point as the racket arrives.
        void Update()
        {
            if (!preparingServe) return;
            Vector3 palm = serveFrom - Vector3.up * StruckAbovePalm;
            float sinceToss = tossSeconds - (contactAt - Time.time);
            float risen = sinceToss <= 0f ? 0f : tossSpeed * sinceToss + .5f * Physics.gravity.y * sinceToss * sinceToss;
            ball.Carry(palm + Vector3.up * Mathf.Max(risen, 0f));
            // The free hand lifts the ball for the first part of the toss, then lets it go.
            if (risen > PalmLifts) holdsBall = false;
            if (holdsBall) ballOnPalm = palm + Vector3.up * (Mathf.Max(risen, 0f) - BallRadius);
        }

        // ---- Rallying ----

        /// <summary>
        /// Call every frame while the player's ball is on its way: the racket goes to meet it, and
        /// once the ball <paramref name="hasBounced"/> on the opponent's half it is struck when the
        /// time is right. True in the frame it strikes; then <paramref name="stroke"/> names the stroke.
        /// </summary>
        public bool Play(bool hasBounced, out string stroke)
        {
            stroke = null;
            if (hasBounced && bouncedAt < 0f) bouncedAt = Time.time;
            Vector3 position = ball.Position, velocity = ball.Velocity, spin = ball.Spin;

            Meeting meeting = ExpectedMeeting(position, velocity, spin, hasBounced);
            MoveRacketTowards(meeting.place);
            if (meeting.expected && !gaveUp)
            {
                // The stroke is chosen as soon as the ball is seen to be coming, so that the swing
                // can be shown from its backswing on. The time of the contact is corrected every frame.
                if (!hasPlan) PlanStroke(meeting);
                if (hasPlan && !struck) contactAt = Time.time + meeting.seconds;
            }
            if (!hasBounced || gaveUp || !IsTimeToStrike(position, velocity, Time.time - bouncedAt)) return false;
            if (Vector3.Distance(racketPlace, position) > Reach)
            {
                gaveUp = true;      // too far away: it watches the ball go by
                return false;
            }
            return Strike(position, velocity, spin, out stroke);
        }

        /// <summary>Between rallies: back to the middle, ready for the next ball.</summary>
        public void Rest()
        {
            IsServing = false;
            preparingServe = false;
            serveIsReady = false;
            gaveUp = false;
            hasPlan = false;
            holdsBall = false;
            serving = false;
            backhand = false;
            ready = true;
            bouncedAt = -1f;
            racketPlace = new Vector3(ReadyPlace.x, size.top + ReadyPlace.y, size.halfLength + ReadyPlace.z);
            if (!struck) CancelSwing();     // a swing still on its way to a ball that is no longer in play
        }

        /// <summary>The player has struck the ball again: a new ball to meet.</summary>
        public void NewBallComing()
        {
            gaveUp = false;
            hasPlan = false;
            struck = false;
            serving = false;
            bouncedAt = -1f;
        }

        // Chooses the stroke for the ball that is coming and starts showing its swing. The swing is
        // worked out for the place the ball is expected at; the strike repeats the sum with the real one.
        void PlanStroke(Meeting meeting)
        {
            planned = OpponentStrokes.ChooseReturn(dice, Level, size, meeting.place, TopspinOf(meeting.velocity, meeting.spin));
            hasPlan = true;
            ready = false;
            backhand = meeting.place.x > BackhandFrom;
            if (OpponentStrokes.TryPlan(planned, meeting.place, size, out BallFlight.Shot shot))
                ShowSwingFor(meeting.place, meeting.velocity, shot.velocity, shot.spin, Time.time + meeting.seconds);
        }

        bool Strike(Vector3 position, Vector3 velocity, Vector3 spin, out string stroke)
        {
            float incomingTopspin = TopspinOf(velocity, spin);
            float incomingSidespin = spin.y;

            Stroke chosen = hasPlan ? planned : OpponentStrokes.ChooseReturn(dice, Level, size, position, incomingTopspin);
            if (!hasPlan) backhand = position.x > BackhandFrom;      // a planned stroke keeps the side its swing started on
            ready = false;
            stroke = chosen.name;
            if (!OpponentStrokes.TryPlan(chosen, position, size, out BallFlight.Shot shot))
            {
                gaveUp = true;
                return false;
            }
            Vector3 played = OpponentStrokes.WithMistakes(dice, Level, shot.velocity, incomingTopspin, incomingSidespin);
            ball.Launch(position, played, shot.spin);
            SoundStroke(velocity, spin, played, shot.spin);
            MoveRacketTo(position);
            // The rest of the swing follows the ball as it was really played, mistakes included.
            ShowSwingFor(position, velocity, played, shot.spin, Time.time);
            struck = true;
            return true;
        }

        // The click and the hiss of the opponent's stroke. Its racket is only shown, so the engine
        // reports no contact: the loudness comes from how hard the ball was turned round, the hiss
        // from how much its spin was changed.
        void SoundStroke(Vector3 incoming, Vector3 incomingSpin, Vector3 outgoing, Vector3 outgoingSpin)
        {
            float hitSpeed = (outgoing - incoming).magnitude / (1f + SoundRebound);
            float brushSpeed = BrushHeard * BallRadius * (outgoingSpin - incomingSpin).magnitude;
            ball.SoundOfStroke(hitSpeed, brushSpeed);
        }

        // The incoming spin as the opponent's racket meets it: about the axis across the ball's travel.
        // Above zero is topspin, below zero backspin, rad/s.
        static float TopspinOf(Vector3 velocity, Vector3 spin)
        {
            Vector3 travel = new Vector3(velocity.x, 0f, velocity.z).normalized;
            return Vector3.Dot(spin, Vector3.Cross(Vector3.up, travel));
        }

        // A bounced ball is struck at the top of its bounce, or when it gets behind the end of the
        // table, whichever comes first; and in any case before it comes down again.
        bool IsTimeToStrike(Vector3 position, Vector3 velocity, float sinceBounce)
        {
            if (sinceBounce < SoonestAfterBounce) return false;
            return velocity.y <= 0f || position.z >= size.halfLength + BehindEndLine || sinceBounce >= LatestAfterBounce;
        }

        // Where and when the opponent expects to strike the ball: the flight is run forward to the
        // bounce on its half (guessed as a plain bounce) and on to the moment it would strike.
        Meeting ExpectedMeeting(Vector3 position, Vector3 velocity, Vector3 spin, bool hasBounced)
        {
            var meeting = new Meeting { place = racketPlace };      // not coming: stay
            float sinceBounce = hasBounced ? Time.time - bouncedAt : 0f;
            if (!hasBounced)
            {
                BallFlight.Path path = BallFlight.Fly(position, velocity, spin, size, size.BallRestsAt);
                bool landsOnThisHalf = path.landed && path.landing.z > 0f && size.IsOver(path.landing);
                if (!landsOnThisHalf) return meeting;
                // Fly it again to that bounce, to have its velocity there.
                for (float t = 0f; t < path.seconds; t += BallFlight.Step) BallFlight.Advance(ref position, ref velocity, ref spin);
                velocity.y = Mathf.Abs(velocity.y) * TableBounce;
                meeting.seconds = path.seconds;
            }
            for (int i = 0; i < LongestLookAhead && !IsTimeToStrike(position, velocity, sinceBounce); i++)
            {
                BallFlight.Advance(ref position, ref velocity, ref spin);
                sinceBounce += BallFlight.Step;
                meeting.seconds += BallFlight.Step;
            }
            meeting.expected = true;
            meeting.place = position;
            meeting.velocity = velocity;
            meeting.spin = spin;
            return meeting;
        }

        // ---- The racket's hand ----

        void MoveRacketTowards(Vector3 place) => racketPlace = Vector3.MoveTowards(racketPlace, InsideItsEnd(place), Level.racketSpeed * Time.deltaTime);

        void MoveRacketTo(Vector3 place) => racketPlace = InsideItsEnd(place);

        Vector3 InsideItsEnd(Vector3 place) => new Vector3(
            Mathf.Clamp(place.x, -FurthestSideways, FurthestSideways),
            Mathf.Clamp(place.y, size.top + LowestAboveTable, size.top + HighestAboveTable),
            Mathf.Max(place.z, NearestToNet));

        // ---- What is seen ----

        // Starts showing the swing for a ball met at the given place, with its contact at the given
        // time. A swing that starts now takes over smoothly from the pose shown so far; one that is
        // already at its contact (the strike itself) carries straight on.
        void ShowSwingFor(Vector3 place, Vector3 incoming, Vector3 outgoing, Vector3 outgoingSpin, float contactTime)
        {
            bool atItsContact = contactTime <= Time.time;
            handoverOffset = shownOffset;
            handoverShare = shownShare;
            handoverAt = atItsContact ? float.NegativeInfinity : Time.time;

            Vector3 pivot = StanceFor(place) + (backhand ? BackhandPivot : ForehandPivot);
            swing = OpponentSwing.For(incoming, outgoing, outgoingSpin, place - pivot);
            bladeAtContact = BladeFor(swing.faceNormal, swing.direction);
            if (serving) bladeAtContact = bladeAtContact.normalized + ServeBladeHangs * Vector3.down;
            contactAt = contactTime;
        }

        // Lets the racket drift back to the ready pose from wherever the swing had got to.
        void CancelSwing()
        {
            handoverOffset = shownOffset;
            handoverShare = shownShare;
            handoverAt = Time.time;
            contactAt = float.PositiveInfinity;
        }

        void LateUpdate()
        {
            float toContact = contactAt - Time.time;
            float takenOver = Mathf.Clamp01((Time.time - handoverAt) / HandoverSeconds);
            shownOffset = Vector3.Lerp(handoverOffset, swing.OffsetAt(toContact), takenOver);
            shownShare = Mathf.Lerp(handoverShare, swing.FaceShareAt(toContact), takenOver);

            // The swing is drawn for the middle of the blade, where the ball is met; the racket
            // model's origin is its handle, so the handle is set back from there along the blade.
            Vector3 head = ClearOfTableAndFloor(racketPlace + shownOffset);
            Quaternion facing = swing.IsPlanned
                ? Quaternion.Slerp(racketFacing, FacingFor(swing.FaceNormalAt(toContact), swing.TurnedWithArm(bladeAtContact, toContact)), shownShare)
                : racketFacing;
            Vector3 blade = facing * Vector3.right;
            float rubberSide = backhand && swing.IsPlanned ? -1f : 1f;
            Vector3 handle = head - facing * new Vector3(headFromHandle, rubberSide * RubberFromBallCentre * shownShare, 0f);
            racket.localPosition = handle;
            racket.localRotation = facing;
            if (body == null) return;
            PlaceBody(head, toContact);
            Vector3 shoulder = body.localPosition + body.localRotation * ShoulderInFigure;
            PlaceArm(upperArm, forearm, shoulder, handle, ElbowHangs * Vector3.down - blade);
            PlaceFreeArm();
        }

        // Where the figure's feet belong for a ball met at the given place: beside it for a
        // forehand, behind it for a backhand, stepping in towards a short ball but not into the table.
        Vector3 StanceFor(Vector3 place)
        {
            float aside = ready ? ReadyStance : serving ? ServeStance : backhand ? BackhandStance : ForehandStance;
            float behind = ready || serving || backhand ? BodyBehindRacket : BodyBehindForehand;
            return new Vector3(
                Mathf.Clamp(place.x + aside, -FurthestSideways, FurthestSideways),
                0f,
                Mathf.Clamp(place.z + behind, size.halfLength + BodyNearestToTable, size.halfLength + BodyBehindEndLine));
        }

        // The figure goes to its stance, leans over the table when the racket is still further
        // forward than its arm reaches, and turns with the swing: away from the ball in the
        // backswing, through it in the forward swing.
        void PlaceBody(Vector3 hand, float toContact)
        {
            float follow = Time.deltaTime * BodyFollows;
            Vector3 stance = StanceFor(racketPlace);
            Vector3 stand = body.localPosition;
            stand.x = Mathf.Lerp(stand.x, stance.x, follow);
            stand.z = Mathf.Lerp(stand.z, stance.z, follow);
            body.localPosition = stand;

            float tooFarForward = stand.z - hand.z - ArmReachesForward;
            float wantedLean = tooFarForward <= 0f ? 0f
                : Mathf.Min(Mathf.Asin(Mathf.Min(tooFarForward / ShoulderInFigure.y, 1f)) * Mathf.Rad2Deg, MostLean);
            lean = Mathf.Lerp(lean, wantedLean, follow * 2f);

            // In the backswing the arm's angle is below zero. A forehand then turns the body further
            // to its right, a backhand to its left; after the contact the turn goes the other way.
            float swingTurn = BodyTurnsWithSwing * swing.AngleAt(toContact) * Mathf.Rad2Deg * shownShare;
            float wantedTurn = backhand ? BackhandSideOn + swingTurn : ForehandSideOn - swingTurn;
            turn = Mathf.Lerp(turn, wantedTurn, Time.deltaTime * BodyTurnFollows);
            body.localRotation = Quaternion.Euler(-lean, turn, 0f);    // top of the figure towards the net
        }

        // The way the blade points at the contact, for a shakehand grip: across the swing and in the
        // plane of the face, because an arm swings a racket broadside (the racket moves at right
        // angles to the forearm it carries on from). That leaves two ways, opposite each other; the
        // one nearer to where the hand naturally points on that side is taken. The less the racket
        // brushes (a push straight through the ball), the more that natural way decides alone.
        // In a rally a swing across the ball would leave the blade pointing straight down, which
        // the arm standing beside the ball cannot hold: there it meets the natural way half-way,
        // and the racket goes round the ball slanting (a hook), not hanging.
        Vector3 BladeFor(Vector3 faceNormal, Vector3 swingWay)
        {
            Vector3 natural = (backhand ? BackhandBlade : ForehandBlade).normalized;
            Vector3 acrossSwing = Vector3.Cross(faceNormal, swingWay);      // its length is the share of the swing that brushes
            float brushes = acrossSwing.magnitude;
            if (Vector3.Dot(acrossSwing, natural) < 0f) acrossSwing = -acrossSwing;
            float leavesNatural = brushes > .01f ? 1f - Mathf.Abs(Vector3.Dot(acrossSwing, natural)) / brushes : 0f;      // 0: the same way, 1: at right angles
            float naturalShare = serving ? 1f - brushes : Mathf.Max(1f - brushes, leavesNatural);
            return acrossSwing + naturalShare * natural;
        }

        // The racket's rotation for a face that looks along the given normal, with the blade
        // pointing as near to the given way as the face allows. The forehand strikes with the
        // model's red face (its +y), the backhand with the black one (its -y).
        Quaternion FacingFor(Vector3 faceNormal, Vector3 bladeWay)
            => Facing(bladeWay, backhand ? -faceNormal : faceNormal);

        // The racket model has its blade along x and its red face along y.
        static Quaternion Facing(Vector3 bladeWay, Vector3 redFace)
        {
            redFace = redFace.normalized;
            Vector3 blade = bladeWay - Vector3.Dot(bladeWay, redFace) * redFace;
            if (blade.sqrMagnitude < .01f) blade = Vector3.up - Vector3.Dot(Vector3.up, redFace) * redFace;
            if (blade.sqrMagnitude < .01f) blade = Vector3.back - Vector3.Dot(Vector3.back, redFace) * redFace;   // face straight up or down
            blade = blade.normalized;
            return Quaternion.LookRotation(Vector3.Cross(blade, redFace), redFace);     // z is blade cross red face
        }

        // A swing may start below or behind the ball, but the shown racket stays out of the table top and off the floor.
        Vector3 ClearOfTableAndFloor(Vector3 place)
        {
            bool overTable = Mathf.Abs(place.x) <= size.halfWidth && place.z <= size.halfLength;
            place.y = Mathf.Max(place.y, overTable ? size.top + LowestAboveTable : LowestAboveFloor);
            return place;
        }

        // How far the middle of the blade is from the racket's origin, read off the racket model:
        // the furthest point of its meshes along the blade is the tip.
        float MeasureHeadFromHandle()
        {
            float tip = 0f;
            foreach (MeshFilter part in racket.GetComponentsInChildren<MeshFilter>())
            {
                if (part.sharedMesh == null) continue;
                Bounds box = part.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var inMesh = new Vector3(
                        box.center.x + ((corner & 1) == 0 ? -box.extents.x : box.extents.x),
                        box.center.y + ((corner & 2) == 0 ? -box.extents.y : box.extents.y),
                        box.center.z + ((corner & 4) == 0 ? -box.extents.z : box.extents.z));
                    tip = Mathf.Max(tip, racket.InverseTransformPoint(part.transform.TransformPoint(inMesh)).x);
                }
            }
            float head = tip - HalfBlade;
            bool believable = head > .08f && head < .3f;
            Debug.Log($"[MetaTT] Opponent racket: tip {tip:0.000} m from the handle, blade middle taken at {(believable ? head : TypicalHeadFromHandle):0.000} m.");
            return believable ? head : TypicalHeadFromHandle;
        }

        // ---- The arms ----

        // Copies of the figure's torso shape, stretched into upper arms and forearms. Made here and
        // not in the scene, so the scene needs no change.
        void MakeArms()
        {
            Transform torso = body != null ? body.Find("Torso") : null;
            if (torso == null) return;
            upperArm = MakeLimb(torso, "Upper arm");
            forearm = MakeLimb(torso, "Forearm");
            freeUpperArm = MakeLimb(torso, "Free upper arm");
            freeForearm = MakeLimb(torso, "Free forearm");
        }

        Transform MakeLimb(Transform shape, string name)
        {
            Transform limb = Instantiate(shape.gameObject, racket.parent).transform;
            limb.name = name;
            return limb;
        }

        // The free hand holds the ball for a serve and lifts it into the toss; otherwise it rests
        // in front of the body.
        void PlaceFreeArm()
        {
            if (freeUpperArm == null) return;
            Vector3 rest = body.localPosition + body.localRotation * FreeHandRests;
            freeHand = holdsBall ? ballOnPalm : Vector3.Lerp(freeHand, rest, Time.deltaTime * FreeHandFollows);
            Vector3 shoulder = body.localPosition + body.localRotation * FreeShoulderInFigure;
            PlaceArm(freeUpperArm, freeForearm, shoulder, freeHand, FreeElbowLeans);
        }

        // Shoulder to hand with one bend: the elbow lies on the circle where the two arm lengths
        // meet, on the side the elbow naturally leans to. A hand out of reach gets a straight arm
        // (the forearm is drawn as long as it takes).
        static void PlaceArm(Transform upper, Transform fore, Vector3 shoulder, Vector3 hand, Vector3 elbowLeans)
        {
            if (upper == null) return;
            Vector3 toHand = hand - shoulder;
            float distance = toHand.magnitude;
            if (distance < .001f) return;
            Vector3 along = toHand / distance;
            float reach = Mathf.Min(distance, UpperArm + Forearm - .001f);
            float toElbow = (UpperArm * UpperArm - Forearm * Forearm + reach * reach) / (2f * reach);
            float bend = Mathf.Sqrt(Mathf.Max(0f, UpperArm * UpperArm - toElbow * toElbow));
            Vector3 lean = elbowLeans - Vector3.Dot(elbowLeans, along) * along;
            lean = lean.sqrMagnitude > .0001f ? lean.normalized : Vector3.down;
            Vector3 elbow = shoulder + along * toElbow + lean * bend;
            Stretch(upper, shoulder, elbow);
            Stretch(fore, elbow, hand);
        }

        // Unity's capsule shape is 2 long and 1 thick along its y axis.
        static void Stretch(Transform limb, Vector3 from, Vector3 to)
        {
            Vector3 span = to - from;
            float length = span.magnitude;
            if (length < .001f) return;
            limb.localPosition = (from + to) * .5f;
            limb.localRotation = Quaternion.FromToRotation(Vector3.up, span / length);
            limb.localScale = new Vector3(ArmThickness, length * .5f, ArmThickness);
        }
    }
}
