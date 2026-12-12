namespace TableTennis
{
    /// <summary>The two ends of the table.</summary>
    public enum Side { Player, Opponent }

    /// <summary>
    /// Follows one rally by the rules of table tennis and says when it is over and who won it.
    /// It is told what the ball touches (<see cref="Hit"/>, <see cref="Bounce"/>, <see cref="Net"/>,
    /// <see cref="Out"/>) and answers each time with a <see cref="Verdict"/>. It knows nothing of
    /// the scene, so it can be tried without Unity.
    ///
    /// The rules it applies:
    ///  - A serve must bounce once on the server's half, then on the receiver's half. A serve that
    ///    touches the net on the way and is otherwise good is a let: it is played again.
    ///  - Every other stroke must go straight to the other half (it may touch the net).
    ///  - The ball may bounce once on a half; the player there must then strike it before it bounces
    ///    again or leaves the table. Striking it before it has bounced loses the point.
    ///  - Nothing counts before the server has struck the ball.
    /// </summary>
    public sealed class RallyReferee
    {
        /// <summary>What a touch of the ball led to.</summary>
        public struct Verdict
        {
            public bool rallyOver;
            public bool isLet;          // over without a point: serve again
            public Side winner;         // meaningful when the rally is over and it is not a let
            public string reason;       // a few words for the scoreboard
        }

        // Two touches of the same racket closer together than this are one stroke (the ball can
        // touch a racket twice on the way off it).
        const float OneStrokeSeconds = .2f;

        public Side Server { get; private set; }
        /// <summary>True from the server's strike until the rally is over.</summary>
        public bool IsLive { get; private set; }
        /// <summary>Who struck the ball last. Meaningful while the rally is live.</summary>
        public Side LastHitter { get; private set; }
        /// <summary>How often the ball has bounced on the half of the player who must strike it next.</summary>
        public int BouncesOnFarHalf { get; private set; }

        bool isServe;               // the stroke in the air is the serve
        bool serveBouncedOnOwnHalf;
        bool touchedNet;
        float lastHitAt;

        static readonly Verdict PlayOn = new Verdict();

        /// <summary>A new rally: <paramref name="server"/> is about to serve.</summary>
        public void BeginServe(Side server)
        {
            Server = server;
            IsLive = false;
        }

        /// <summary>A racket struck the ball. <paramref name="time"/> is in seconds on any steady clock.</summary>
        public Verdict Hit(Side by, float time)
        {
            if (!IsLive)
            {
                if (by != Server) return PlayOn;        // the receiver touched a ball that is not in play yet
                IsLive = true;
                StartStroke(by, time, serve: true);
                return PlayOn;
            }
            if (by == LastHitter)
            {
                if (time - lastHitAt < OneStrokeSeconds) return PlayOn;
                return PointTo(Other(by), "double hit");
            }
            if (BouncesOnFarHalf == 0) return PointTo(LastHitter, "struck before the bounce");
            StartStroke(by, time, serve: false);
            return PlayOn;
        }

        /// <summary>The ball bounced on the playing surface, on the given player's half.</summary>
        public Verdict Bounce(Side half)
        {
            if (!IsLive) return PlayOn;
            if (half == LastHitter) return BounceOnOwnHalf();
            if (isServe && !serveBouncedOnOwnHalf) return PointTo(half, "serve did not bounce on the server's half");
            BouncesOnFarHalf++;
            if (BouncesOnFarHalf >= 2) return PointTo(LastHitter, "second bounce");
            if (isServe && touchedNet) return Let();
            return PlayOn;
        }

        Verdict BounceOnOwnHalf()
        {
            // It had landed on the far half and came back over the net untouched (heavy backspin).
            if (BouncesOnFarHalf == 1) return PointTo(LastHitter, "not returned");
            if (isServe && !serveBouncedOnOwnHalf)
            {
                serveBouncedOnOwnHalf = true;
                return PlayOn;
            }
            return PointTo(Other(LastHitter), isServe ? "serve bounced twice on the server's half" : "bounced on the striker's own half");
        }

        /// <summary>The ball touched the net or a net post. Play goes on.</summary>
        public Verdict Net()
        {
            if (IsLive && BouncesOnFarHalf == 0) touchedNet = true;
            return PlayOn;
        }

        /// <summary>The ball touched anything else (floor, wall, the table's side), or was lost.</summary>
        public Verdict Out()
        {
            if (!IsLive) return PlayOn;
            if (BouncesOnFarHalf == 1) return PointTo(LastHitter, "not returned");
            return PointTo(Other(LastHitter), touchedNet ? "into the net" : "missed the table");
        }

        public static Side Other(Side side) => side == Side.Player ? Side.Opponent : Side.Player;

        void StartStroke(Side by, float time, bool serve)
        {
            LastHitter = by;
            lastHitAt = time;
            isServe = serve;
            serveBouncedOnOwnHalf = false;
            touchedNet = false;
            BouncesOnFarHalf = 0;
        }

        Verdict PointTo(Side winner, string reason)
        {
            IsLive = false;
            return new Verdict { rallyOver = true, winner = winner, reason = reason };
        }

        Verdict Let()
        {
            IsLive = false;
            return new Verdict { rallyOver = true, isLet = true, reason = "let: the serve touched the net" };
        }
    }
}
