using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Builds the match against the opponent in the PlayRoom scene. Menu: MetaTT > Setup > Set Up Match.
    /// Run MetaTT > Setup > Set Up Play Room first: this uses one of its rackets as the model for the
    /// opponent's racket, and its serving-machine buttons.
    ///
    ///  1. Match ball: a copy of a serving-machine ball with a MatchBall on it, switched off until a
    ///     point starts.
    ///  2. Opponent: a plain figure and a racket at the far end, with the AiOpponent that plays.
    ///  3. Scoreboard: a panel beside the net, on the player's right, facing the player.
    ///  4. The match itself: a TableTennisMatch on the room-control object, which also switches
    ///     between the opponent and the serving machine.
    ///
    /// Safe to run again: the ball, the opponent and the scoreboard are found by name and rebuilt.
    /// The result is written to ProjectNotes/match-setup-report.txt.
    ///
    /// Positions are in table space: metres in the table root's local space, x across the table,
    /// z along it, the player at z below 0 and the opponent at z above 0.
    /// </summary>
    public static class MatchSetup
    {
        // ---- Where things are ----
        const string ScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string ReportFile = "ProjectNotes/match-setup-report.txt";
        const string TableNameStart = "Regulation table", SurfaceName = "Playing surface";
        const string NetNameStart = "Net |", NetPostName = "Net post";
        const string MachineTableName = "Serving machine support table", MachinePanelName = "Serving machine controls";
        const string WelcomeName = "Welcome panel";
        const string RacketModelName = "Play racket - Aigis";
        const string BallName = "Match ball", OpponentName = "AI opponent", ScoreboardName = "Match scoreboard";

        // ---- Opponent figure: a torso and a head, no arms, so the racket floats in front of it ----
        const string FigureMaterialPath = "Assets/TableTennis/Materials/Opponent figure.mat";
        static readonly Color FigureColour = new Color(.2f, .24f, .3f);
        const float FigureSmoothness = .35f;
        const float StandsBehindEndLine = .85f;
        static readonly Vector3 TorsoPlace = new Vector3(0f, 1.05f, 0f), TorsoSize = new Vector3(.36f, .5f, .24f);   // a capsule 1 m tall
        static readonly Vector3 HeadPlace = new Vector3(0f, 1.66f, 0f);
        const float HeadSize = .22f;
        // The racket as the player sees it: handle down, blade up, red face towards the player.
        // Racket space: x from handle to tip, y the red face's normal.
        static readonly Quaternion RacketFacing = Quaternion.LookRotation(Vector3.left, Vector3.back);
        static readonly Vector3 RacketReady = new Vector3(0f, .25f, .3f);   // sideways; above the table; behind the end line (as AiOpponent.ReadyPlace)

        // ---- Scoreboard ----
        static readonly Vector3 ScoreboardPlace = new Vector3(1.35f, 1.3f, -.15f);      // beside the net, on the player's right
        const float ScoreboardScale = .001f;                                            // metres per canvas unit: 1 m x 0.44 m
        static readonly Vector2 ScoreboardSize = new Vector2(1000f, 440f);
        const float AccentHeight = 8f;
        const float TitleY = 165f, ScoreY = 55f, StatusY = -75f, HintY = -170f;
        const float ScoreHeight = 150f;
        const float StatusSmallest = 20f;       // the status line shrinks to fit long reasons
        static readonly PlayRoomSetup.TextStyle Title = new PlayRoomSetup.TextStyle(38f, PlayRoomSetup.Soft, FontStyles.Normal, TextAlignmentOptions.Center);
        static readonly PlayRoomSetup.TextStyle Score = new PlayRoomSetup.TextStyle(110f, PlayRoomSetup.Bright, FontStyles.Bold, TextAlignmentOptions.Center);
        static readonly PlayRoomSetup.TextStyle Status = new PlayRoomSetup.TextStyle(40f, PlayRoomSetup.ToDo, FontStyles.Bold, TextAlignmentOptions.Center);
        static readonly PlayRoomSetup.TextStyle Hint = new PlayRoomSetup.TextStyle(24f, PlayRoomSetup.Soft, FontStyles.Normal, TextAlignmentOptions.Center);

        /// <summary>The scoreboard's four texts.</summary>
        struct ScoreboardTexts { public TMP_Text title, score, status, hint; }

        // ---- Entry point ----

        [MenuItem("MetaTT/Setup/Set Up Match")]
        public static void Apply()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                RoomStartPose startPose = PlayRoomSetup.Only<RoomStartPose>(scene);
                Transform table = PlayRoomSetup.SceneObject(scene, TableNameStart, nameStart: true);
                TableSize size = MeasureTable(table, startPose.standPoint, out Collider surface, out Collider[] net, report);
                ServingMachine machine = PlayRoomSetup.Only<ServingMachine>(scene);

                MatchBall ball = MakeBall(table, machine, surface, net, report);
                AiOpponent opponent = MakeOpponent(scene, table, size, ball, report);
                ScoreboardTexts texts = BuildScoreboard(scene, table, startPose.standPoint, report);
                AddMatch(scene, startPose, table, ball, opponent, machine, texts, report);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + ScenePath + ".");
                AssetDatabase.SaveAssets();
                WriteReport("APPLIED", report);
                Debug.Log("Match set up. Details in " + ReportFile);
            }
            catch (Exception e)
            {
                report.Add(e.ToString());
                WriteReport("FAILED", report);
                throw;
            }
        }

        static void WriteReport(string result, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
            File.WriteAllLines(ReportFile, new[] { result, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }.Concat(lines));
        }

        // ---- The table's measurements ----

        // Reads them from the scene, and checks that the table lies the way table space assumes:
        // upright, unscaled, its length along its own z, and the player at the z-below-0 end.
        static TableSize MeasureTable(Transform table, Transform standPoint, out Collider surface, out Collider[] net, List<string> report)
        {
            if (table.lossyScale != Vector3.one || Vector3.Angle(table.up, Vector3.up) > .1f)
                throw new Exception("The table is scaled or tilted; the match expects it upright at scale 1.");
            if (table.InverseTransformPoint(standPoint.position).z >= 0f)
                throw new Exception("The player's stand point is at the table's z-above-0 end; the match expects the player at z below 0.");

            Transform top = PlayRoomSetup.Child(table, SurfaceName);
            surface = top.GetComponent<Collider>();
            Transform netObject = table.Cast<Transform>().FirstOrDefault(child => child.name.StartsWith(NetNameStart));
            if (surface == null || netObject == null || !netObject.TryGetComponent(out BoxCollider netBox))
                throw new Exception("The table needs a '" + SurfaceName + "' with a collider and a '" + NetNameStart + "...' with a box collider.");
            net = new Collider[] { netBox }
                .Concat(table.Cast<Transform>().Where(child => child.name == NetPostName).Select(post => post.GetComponent<Collider>()).Where(post => post != null))
                .ToArray();

            // The playing surface is a unit cube scaled to the size of the table top.
            var size = new TableSize
            {
                halfLength = top.localScale.z * .5f,
                halfWidth = top.localScale.x * .5f,
                top = top.localPosition.y + top.localScale.y * .5f
            };
            float netTop = netObject.localPosition.y + (netBox.center.y + netBox.size.y * .5f) * netObject.localScale.y;
            size.netHeight = netTop - size.top;
            report.Add($"Table: {size.halfLength * 2:F3} x {size.halfWidth * 2:F3} m, top at {size.top:F3} m, net {size.netHeight * 1000:F1} mm high; {net.Length} net colliders.");
            return size;
        }

        // ---- 1. Match ball ----

        static MatchBall MakeBall(Transform table, ServingMachine machine, Collider surface, Collider[] net, List<string> report)
        {
            if (machine.balls == null || machine.balls.Length == 0 || machine.balls[0] == null)
                throw new Exception("The serving machine has no balls to copy the match ball from.");
            Transform old = table.Find(BallName);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject model = machine.balls[0].gameObject;
            GameObject copy = Object.Instantiate(model, table);
            copy.name = BallName;
            copy.transform.localScale = model.transform.lossyScale;     // the table is unscaled, so this keeps the ball's size
            copy.transform.localPosition = new Vector3(0f, 1f, 0f);
            copy.SetActive(false);
            var ball = copy.AddComponent<MatchBall>();
            ball.table = table;
            ball.playingSurface = surface;
            ball.net = net;
            report.Add($"'{BallName}': copy of '{model.name}', {copy.transform.localScale.x * 1000:F0} mm across, switched off until a point starts.");
            return ball;
        }

        // ---- 2. Opponent ----

        static AiOpponent MakeOpponent(Scene scene, Transform table, TableSize size, MatchBall ball, List<string> report)
        {
            Transform old = table.Find(OpponentName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(OpponentName).transform;
            root.SetParent(table, false);

            Transform figure = MakeFigure(root, size);
            Transform racket = MakeRacket(scene, root, size);
            var opponent = root.gameObject.AddComponent<AiOpponent>();
            opponent.table = table;
            opponent.size = size;
            opponent.ball = ball;
            opponent.racket = racket;
            opponent.body = figure;
            report.Add($"'{OpponentName}': figure {StandsBehindEndLine * 100:F0} cm behind the far end line, racket with {racket.childCount} parts copied from '{RacketModelName}', AiOpponent.");
            return opponent;
        }

        static Transform MakeFigure(Transform root, TableSize size)
        {
            Material material = BladeModelImporter.LitMaterial(FigureMaterialPath, FigureColour, FigureSmoothness);
            var figure = new GameObject("Opponent figure").transform;
            figure.SetParent(root, false);
            figure.localPosition = new Vector3(0f, 0f, size.halfLength + StandsBehindEndLine);
            Shape(figure, "Torso", PrimitiveType.Capsule, TorsoPlace, TorsoSize, material);
            Shape(figure, "Head", PrimitiveType.Sphere, HeadPlace, Vector3.one * HeadSize, material);
            return figure;
        }

        // Only to be looked at: the ball must fly through the figure, so the shape's collider is removed.
        static void Shape(Transform parent, string name, PrimitiveType type, Vector3 place, Vector3 scale, Material material)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = place;
            shape.transform.localScale = scale;
            shape.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        // The opponent's racket is only the look of a play racket: its visible meshes, no physics, no grab.
        static Transform MakeRacket(Scene scene, Transform root, TableSize size)
        {
            Transform model = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(item => item.gameObject.scene == scene && item.name == RacketModelName);
            if (model == null) throw new Exception("'" + RacketModelName + "' not found. Run MetaTT > Setup > Set Up Play Room first.");

            var racket = new GameObject("Opponent racket").transform;
            racket.SetParent(root, false);
            racket.localPosition = new Vector3(RacketReady.x, size.top + RacketReady.y, size.halfLength + RacketReady.z);
            racket.localRotation = RacketFacing;
            foreach (MeshFilter part in model.GetComponentsInChildren<MeshFilter>(false))
            {
                // Each visible part, placed in the copy as it sits in the model (the model is unscaled).
                var copy = new GameObject(part.name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                copy.SetParent(racket, false);
                copy.localPosition = model.InverseTransformPoint(part.transform.position);
                copy.localRotation = Quaternion.Inverse(model.rotation) * part.transform.rotation;
                copy.localScale = part.transform.lossyScale;
                copy.GetComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                copy.GetComponent<MeshRenderer>().sharedMaterials = part.GetComponent<MeshRenderer>().sharedMaterials;
            }
            if (racket.childCount == 0) throw new Exception("'" + RacketModelName + "' has no visible parts to copy.");
            return racket;
        }

        // ---- 3. Scoreboard ----

        static ScoreboardTexts BuildScoreboard(Scene scene, Transform table, Transform standPoint, List<string> report)
        {
            var welcome = (RectTransform)PlayRoomSetup.SceneObject(scene, WelcomeName);
            Transform found = table.Find(ScoreboardName);
            GameObject board = found != null ? found.gameObject : new GameObject(ScoreboardName, typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            board.layer = welcome.gameObject.layer;
            var rect = (RectTransform)board.transform;
            rect.SetParent(table, false);
            rect.sizeDelta = ScoreboardSize;
            rect.localScale = Vector3.one * ScoreboardScale;
            rect.localPosition = ScoreboardPlace;
            // A world-space canvas is read from behind its forward axis: it looks away from the player.
            Vector3 fromPlayer = ScoreboardPlace - table.InverseTransformPoint(standPoint.position);
            fromPlayer.y = 0f;
            rect.localRotation = Quaternion.LookRotation(fromPlayer.normalized, Vector3.up);
            PlayRoomSetup.CopyCanvasSettings(welcome, board);

            PlayRoomSetup.Place((RectTransform)PlayRoomSetup.Copy(rect, "Panel background", PlayRoomSetup.Child(welcome, "Panel background").gameObject), Vector2.zero, ScoreboardSize);
            PlayRoomSetup.Place((RectTransform)PlayRoomSetup.Copy(rect, "Top accent", PlayRoomSetup.Child(welcome, "Top accent").gameObject),
                                new Vector2(0f, (ScoreboardSize.y - AccentHeight) * .5f), new Vector2(ScoreboardSize.x, AccentHeight));

            var make = new PlayRoomSetup.PanelTexts(rect, PlayRoomSetup.Child(welcome, "Welcome title").GetComponent<TMP_Text>());
            var texts = new ScoreboardTexts
            {
                title = make.Add("Title", "MATCH   /   LEVEL: MEDIUM", Title, new Vector2(0f, TitleY), ScoreboardSize.x),
                score = make.Add("Score", "YOU   0 : 0   OPPONENT", Score, new Vector2(0f, ScoreY), ScoreboardSize.x, ScoreHeight),
                status = make.Add("Status", "Press A to start a match", Status, new Vector2(0f, StatusY), ScoreboardSize.x - 60f),
                hint = make.Add("Hint", "A  start / stop        LEFT STICK  level        X  serving machine", Hint, new Vector2(0f, HintY), ScoreboardSize.x)
            };
            // Reasons for a point can be long ("serve did not bounce on the server's half"): let that line shrink to fit.
            texts.status.enableAutoSizing = true;
            texts.status.fontSizeMax = Status.size;
            texts.status.fontSizeMin = StatusSmallest;
            // The score has to fit beside two names whatever it is.
            texts.score.enableAutoSizing = true;
            texts.score.fontSizeMax = Score.size;
            texts.score.fontSizeMin = Score.size * .5f;
            board.SetActive(true);
            report.Add($"'{ScoreboardName}': {ScoreboardSize.x * ScoreboardScale:F2} x {ScoreboardSize.y * ScoreboardScale:F2} m at {ScoreboardPlace} (table space), facing the stand point.");
            return texts;
        }

        // ---- 4. The match ----

        static void AddMatch(Scene scene, RoomStartPose startPose, Transform table, MatchBall ball, AiOpponent opponent,
                             ServingMachine machine, ScoreboardTexts texts, List<string> report)
        {
            GameObject owner = startPose.gameObject;
            if (!owner.TryGetComponent(out ServingMachineButtons machineButtons))
                throw new Exception("'" + owner.name + "' has no ServingMachineButtons. Run MetaTT > Setup > Set Up Play Room first.");
            TableTennisMatch match = owner.TryGetComponent(out TableTennisMatch existing) ? existing : owner.AddComponent<TableTennisMatch>();
            match.table = table;
            match.ball = ball;
            match.opponent = opponent;
            match.floor = startPose.standPoint;
            match.machine = machine;
            match.machineButtons = machineButtons;
            match.opponentOnly = new[] { opponent.gameObject };
            match.machineOnly = new[]
            {
                PlayRoomSetup.SceneObject(scene, MachineTableName).gameObject,
                PlayRoomSetup.SceneObject(scene, MachinePanelName).gameObject
            };
            match.titleText = texts.title;
            match.scoreText = texts.score;
            match.statusText = texts.status;
            match.hintText = texts.hint;
            // The same panels the serving machine's buttons stand aside for: the welcome panel and the height panel.
            match.standsAsideFor = machineButtons.standsAsideFor.ToArray();
            EditorUtility.SetDirty(match);
            report.Add($"'{owner.name}': TableTennisMatch. Opponent only: {Names(match.opponentOnly)}. Machine only: {Names(match.machineOnly)}. Stands aside for: {Names(match.standsAsideFor)}.");
        }

        static string Names(GameObject[] items) => string.Join(", ", items.Select(item => "'" + item.name + "'"));
    }
}
