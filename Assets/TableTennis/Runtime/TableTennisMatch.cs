using Oculus.Interaction.Input;
using TMPro;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// A match against the opponent: who serves, the rally, the points, the scoreboard, and the
    /// buttons that run it. Also switches the room between the opponent and the serving machine.
    ///
    ///     A (right controller)        start a match, or stop it
    ///     X (left controller), tap    opponent or serving machine
    ///     left thumbstick up / down   the opponent's level (easy, medium, hard)
    ///     trigger of the free hand    on your serve: hold for a ball above that hand, let go to toss it
    ///
    /// The rules are the referee's (<see cref="RallyReferee"/>); this component passes on what the
    /// ball touches (<see cref="MatchBall"/>) and acts on the verdicts. A game goes to 11 points,
    /// two clear; the serve changes every two points, and every point from 10 all. The opponent
    /// serves first.
    ///
    /// Your serve: nothing counts until your racket strikes the ball, so a ball that is dropped can
    /// simply be taken again. The toss is given a small upward push if the hand gives none.
    ///
    /// Setup: on an object that is always active. The Editor menu MetaTT > Setup > Set Up Match builds
    /// the ball, the opponent and the scoreboard and fills the fields.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TableTennisMatch : MonoBehaviour
    {
        // ---- The game ----
        const int PointsToWin = 11, LeadToWin = 2, ServesEach = 2;
        const Side FirstServer = Side.Opponent;

        // ---- Timing, seconds ----
        const float BeforeOpponentServes = 1.4f;
        const float AfterPoint = 2.2f;
        const float BallLostAfter = 6f;             // a live ball that has touched nothing for this long is out
        const float ServeBallGoneAfter = 4f;        // a tossed serve ball that was not struck comes back to the hand after this

        // ---- Your serve ----
        const float BallAboveHand = .09f;           // metres above the controller
        const float LeastToss = 1.5f;               // m/s upwards the released ball gets at least (rises about 11 cm)
        const float MostSideways = 1.5f;            // m/s of the hand's sideways motion the ball keeps
        const float HandSpeedSmoothing = .5f;       // 0 to 1: how much of each frame's new hand speed is taken on
        const float TriggerHeld = .5f;
        const float DroppedBelow = .3f;             // metres above the floor: a serve ball this low was dropped

        // ---- Feedback ----
        const float TickStrength = .2f, TickSeconds = .02f;
        const float PointPulse = .35f, PointPulseSeconds = .08f;
        static readonly Color Calm = new Color(.91f, .95f, .96f);
        static readonly Color ToDo = new Color(1f, .78f, .25f);
        static readonly Color Good = new Color(.45f, .9f, .5f);
        static readonly Color Bad = new Color(1f, .5f, .45f);

        enum Activity { Opponent, Machine }
        enum Phase { Idle, OpponentToServe, PlayerToServe, Rally, BetweenPoints, GameOver }

        [Header("The table and the ball")]
        public Transform table;
        public MatchBall ball;
        public AiOpponent opponent;
        [Tooltip("A point on the floor (the room's stand point).")]
        public Transform floor;

        [Header("Opponent or serving machine")]
        public ServingMachine machine;
        public ServingMachineButtons machineButtons;
        [Tooltip("Shown only while playing the opponent.")]
        public GameObject[] opponentOnly;
        [Tooltip("Shown only while using the serving machine.")]
        public GameObject[] machineOnly;

        [Header("Scoreboard")]
        public TMP_Text titleText;
        public TMP_Text scoreText, statusText, hintText;

        [Tooltip("Panels that use the same buttons. While one of them is showing, the match's buttons do nothing.")]
        public GameObject[] standsAsideFor;

        readonly RallyReferee referee = new RallyReferee();
        Activity activity = Activity.Opponent;
        Phase phase = Phase.Idle;
        int playerPoints, opponentPoints, levelIndex = 1;
        Side server;
        float phaseEndsAt;              // when the current wait is over (OpponentToServe, BetweenPoints)
        float lastTouchAt;
        string lastStroke = "";
        bool opponentServeBounced;      // the opponent's serve has bounced on its own half and is to be sent over the net

        // Your serve
        TableTennisRacket[] rackets;
        bool carrying;
        Vector3 carriedAt, handVelocity;
        float tossedAt;

        ButtonTap activityButton;
        StickRepeat levelStick;
        int lastFrameAside = -1;
        AudioSource chime;

        // ---- Start-up ----

        void Start()
        {
            rackets = FindObjectsByType<TableTennisRacket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            chime = gameObject.AddComponent<AudioSource>();
            chime.clip = MakeChime();
            chime.playOnAwake = false;
            chime.spatialBlend = 0f;
            chime.volume = .35f;
            ball.Touched += OnBallTouched;
            opponent.SetLevel(OpponentLevel.All[levelIndex]);
            Show(Activity.Opponent);
        }

        void OnDestroy()
        {
            if (ball != null) ball.Touched -= OnBallTouched;
            if (chime != null && chime.clip != null) Destroy(chime.clip);
        }

        // ---- Every frame ----

        void Update()
        {
            if (!AnotherPanelHasTheButtons()) ReadButtons();
            switch (phase)
            {
                case Phase.OpponentToServe: if (Time.time >= phaseEndsAt) OpponentServes(); break;
                case Phase.PlayerToServe: OfferServeBall(); break;
                case Phase.Rally: FollowRally(); break;
                case Phase.BetweenPoints: if (Time.time >= phaseEndsAt) NextPoint(); break;
            }
        }

        // ---- Buttons ----

        bool AnotherPanelHasTheButtons()
        {
            foreach (GameObject panel in standsAsideFor)
                if (panel != null && panel.activeInHierarchy) lastFrameAside = Time.frameCount;
            return Time.frameCount - lastFrameAside <= 1;
        }

        void ReadButtons()
        {
            if (activityButton.Tapped(OVRInput.RawButton.X, OVRInput.RawButton.B))
            {
                Show(activity == Activity.Opponent ? Activity.Machine : Activity.Opponent);
                Tick(Handedness.Left);
            }
            if (activity != Activity.Opponent) return;      // the serving machine has its own buttons

            if (OVRInput.GetDown(OVRInput.RawButton.A))
            {
                if (phase == Phase.Idle || phase == Phase.GameOver) StartMatch();
                else StopMatch();
                Tick(Handedness.Right);
            }
            int step = levelStick.StepsFor(OVRInput.Get(OVRInput.RawAxis2D.LThumbstick).y, StickRepeat.Slow);
            if (step != 0 && phase != Phase.Rally) ChangeLevel(step);      // not by a thumb that slips during a rally
        }

        void ChangeLevel(int step)
        {
            int wanted = Mathf.Clamp(levelIndex + step, 0, OpponentLevel.All.Length - 1);
            if (wanted == levelIndex) return;
            levelIndex = wanted;
            opponent.SetLevel(OpponentLevel.All[levelIndex]);
            Tick(Handedness.Left);
            ShowScore();
        }

        // ---- Opponent or serving machine ----

        void Show(Activity wanted)
        {
            activity = wanted;
            StopMatch();
            bool playOpponent = wanted == Activity.Opponent;
            if (machine != null && playOpponent)
            {
                // The machine's own Update, which clears its balls away, stops with the machine.
                if (machine.Running) machine.StopServing();
                foreach (Rigidbody served in machine.balls)
                    if (served != null) served.gameObject.SetActive(false);
            }
            foreach (GameObject item in machineOnly) if (item != null) item.SetActive(!playOpponent);
            foreach (GameObject item in opponentOnly) if (item != null) item.SetActive(playOpponent);
            if (machineButtons != null) machineButtons.enabled = !playOpponent;
            ShowScore();
        }

        // ---- The match ----

        void StartMatch()
        {
            playerPoints = opponentPoints = 0;
            lastStroke = "";
            BeginPoint();
        }

        void StopMatch()
        {
            phase = Phase.Idle;
            carrying = false;
            if (ball != null) ball.PutAway();
            if (opponent != null && opponent.isActiveAndEnabled) opponent.Rest();
            ShowStatus(activity == Activity.Opponent ? "Press A to start a match" : "", ToDo);
            ShowScore();
        }

        void BeginPoint()
        {
            server = ServerNow();
            referee.BeginServe(server);
            ball.PutAway();
            opponent.Rest();
            carrying = false;
            if (server == Side.Opponent)
            {
                phase = Phase.OpponentToServe;
                phaseEndsAt = Time.time + BeforeOpponentServes;
                opponent.PrepareServe(BeforeOpponentServes);    // the toss and the swing are seen before the ball leaves
                ShowStatus("Opponent serves", Calm);
            }
            else
            {
                phase = Phase.PlayerToServe;
                ShowStatus("YOUR SERVE: hold the free hand's trigger for a ball", ToDo);
            }
            ShowScore();
        }

        // Two serves each in turn; from 10 all, one each.
        Side ServerNow()
        {
            int played = playerPoints + opponentPoints;
            int deuceFrom = (PointsToWin - 1) * 2;
            int turn = played < deuceFrom ? played / ServesEach : deuceFrom / ServesEach + (played - deuceFrom);
            return turn % 2 == 0 ? FirstServer : RallyReferee.Other(FirstServer);
        }

        void OpponentServes()
        {
            opponentServeBounced = false;
            lastStroke = opponent.Serve();
            lastTouchAt = Time.time;
            phase = Phase.Rally;
            Act(referee.Hit(Side.Opponent, Time.time));
            ShowStatus("Opponent: " + lastStroke, Calm);
        }

        void NextPoint()
        {
            bool won = Mathf.Max(playerPoints, opponentPoints) >= PointsToWin && Mathf.Abs(playerPoints - opponentPoints) >= LeadToWin;
            if (!won)
            {
                BeginPoint();
                return;
            }
            phase = Phase.GameOver;
            ball.PutAway();
            bool playerWon = playerPoints > opponentPoints;
            ShowStatus((playerWon ? "YOU WIN" : "OPPONENT WINS") + "   Press A to play again", playerWon ? Good : Bad);
        }

        // ---- Your serve ----

        // While the free hand's trigger is held the ball rides above that hand; letting go tosses it.
        void OfferServeBall()
        {
            Handedness free = FreeHand();
            bool triggerHeld = OVRInput.Get(free == Handedness.Left ? OVRInput.RawAxis1D.LIndexTrigger : OVRInput.RawAxis1D.RIndexTrigger) > TriggerHeld;
            if (triggerHeld && ControllerAlignedGrip.TryGetControllerPose(free, out Pose hand))
            {
                Vector3 at = table.InverseTransformPoint(hand.position + Vector3.up * BallAboveHand);
                Vector3 speedNow = carrying && Time.deltaTime > 0f ? (at - carriedAt) / Time.deltaTime : Vector3.zero;
                handVelocity = carrying ? Vector3.Lerp(handVelocity, speedNow, HandSpeedSmoothing) : Vector3.zero;
                carriedAt = at;
                carrying = true;
                ball.Carry(at);
            }
            else if (carrying)
            {
                carrying = false;
                tossedAt = Time.time;
                ball.Launch(carriedAt, TossVelocity(), Vector3.zero);
            }
            else if (ball.IsInPlay && !ball.IsGrabbed && ServeBallIsGone()) ball.PutAway();
        }

        // The hand's own motion, with not too much sideways and at least a small lift, so that a
        // ball let go from a still hand can be struck.
        Vector3 TossVelocity()
        {
            Vector3 sideways = Vector3.ClampMagnitude(new Vector3(handVelocity.x, 0f, handVelocity.z), MostSideways);
            return new Vector3(sideways.x, Mathf.Max(handVelocity.y, LeastToss), sideways.z);
        }

        bool ServeBallIsGone()
        {
            float floorHeight = floor != null ? table.InverseTransformPoint(floor.position).y : 0f;
            return ball.Position.y < floorHeight + DroppedBelow || Time.time - tossedAt > ServeBallGoneAfter;
        }

        // The hand that does not hold a racket; the left one while no racket is held.
        Handedness FreeHand()
        {
            foreach (TableTennisRacket racket in rackets)
            {
                if (racket == null || !racket.gameObject.activeInHierarchy) continue;
                HeldState held = HeldState.For(racket.gameObject);
                if (held.IsHeld && held.HasHand) return held.Hand == Handedness.Left ? Handedness.Right : Handedness.Left;
            }
            return Handedness.Left;
        }

        // ---- The rally ----

        void FollowRally()
        {
            if (!referee.IsLive) return;
            if (opponentServeBounced)
            {
                opponentServeBounced = false;
                opponent.ContinueServe();
            }
            if (ball.IsGrabbed || Time.time - lastTouchAt > BallLostAfter)
            {
                Act(referee.Out());
                return;
            }
            if (referee.LastHitter != Side.Player) return;
            if (!opponent.Play(referee.BouncesOnFarHalf == 1, out string stroke)) return;
            lastStroke = stroke;
            lastTouchAt = Time.time;
            ShowStatus("Opponent: " + stroke, Calm);
            Act(referee.Hit(Side.Opponent, Time.time));
        }

        void OnBallTouched(BallTouch touch)
        {
            if (phase != Phase.Rally && phase != Phase.PlayerToServe) return;
            lastTouchAt = Time.time;
            switch (touch)
            {
                case BallTouch.PlayerRacket: PlayerStruck(); break;
                case BallTouch.PlayerHalf: Act(referee.Bounce(Side.Player)); break;
                case BallTouch.OpponentHalf: OpponentHalfBounce(); break;
                case BallTouch.Net: Act(referee.Net()); break;
                default: Act(referee.Out()); break;
            }
        }

        void PlayerStruck()
        {
            bool wasLive = referee.IsLive;
            RallyReferee.Verdict verdict = referee.Hit(Side.Player, Time.time);
            if (!wasLive && referee.IsLive)
            {
                // Your serve has been struck: the rally is on.
                phase = Phase.Rally;
                carrying = false;
                ShowStatus("Rally", Calm);
            }
            if (referee.IsLive && referee.LastHitter == Side.Player) opponent.NewBallComing();
            Act(verdict);
        }

        void OpponentHalfBounce()
        {
            RallyReferee.Verdict verdict = referee.Bounce(Side.Opponent);
            // Not sent on from inside the collision message: the ball's own friction script answers the
            // same collision afterwards and would change the new velocity. FollowRally does it this frame.
            if (!verdict.rallyOver && opponent.IsServing) opponentServeBounced = true;
            Act(verdict);
        }

        // Acts on what the referee said: nothing while play goes on, otherwise the point or the let.
        void Act(RallyReferee.Verdict verdict)
        {
            if (!verdict.rallyOver) return;
            if (verdict.isLet) ShowStatus("LET: the serve touched the net. Again.", ToDo);
            else
            {
                bool playerWon = verdict.winner == Side.Player;
                if (playerWon) playerPoints++;
                else opponentPoints++;
                ShowStatus((playerWon ? "POINT TO YOU: " : "POINT TO OPPONENT: ") + verdict.reason, playerWon ? Good : Bad);
                chime.pitch = playerWon ? 1.25f : .8f;
                chime.Play();
                ControllerHaptics.Pulse(Handedness.Left, PointPulse, PointPulseSeconds);
                ControllerHaptics.Pulse(Handedness.Right, PointPulse, PointPulseSeconds);
            }
            opponent.Rest();
            phase = Phase.BetweenPoints;
            phaseEndsAt = Time.time + AfterPoint;
            ShowScore();
        }

        // ---- Scoreboard ----

        void ShowScore()
        {
            bool playOpponent = activity == Activity.Opponent;
            if (titleText != null) titleText.text = playOpponent ? "MATCH   /   LEVEL: " + OpponentLevel.All[levelIndex].name : "SERVING MACHINE";
            if (scoreText != null) scoreText.text = playOpponent ? "YOU   " + playerPoints + " : " + opponentPoints + "   OPPONENT" : "";
            if (hintText != null)
                hintText.text = playOpponent ? "A  start / stop        LEFT STICK  level        X  serving machine" : "X  play the opponent";
        }

        void ShowStatus(string words, Color colour)
        {
            if (statusText == null) return;
            statusText.text = words;
            statusText.color = colour;
        }

        static void Tick(Handedness hand) => ControllerHaptics.Pulse(hand, TickStrength, TickSeconds);

        // A short two-tone chime for a point, made here so the project needs no sound file for it.
        static AudioClip MakeChime()
        {
            const int rate = 24000;
            var samples = new float[rate / 4];
            for (int i = 0; i < samples.Length; i++)
            {
                float time = (float)i / rate;
                float fade = Mathf.Exp(-time * 14f);
                samples[i] = fade * (.5f * Mathf.Sin(2f * Mathf.PI * 880f * time) + .3f * Mathf.Sin(2f * Mathf.PI * 1320f * time));
            }
            AudioClip clip = AudioClip.Create("Point chime", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
