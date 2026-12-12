using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Sets the play room (PlayRoom scene) up for playing with the two assembled rackets.
    /// Menu: MetaTT > Setup > Set Up Play Room.
    ///
    ///  1. Rackets: copies both blades from AssemblyRoom as finished rackets (both rubbers on, racket
    ///     physics on, seated in the controller when grabbed, moved through physics while held so a
    ///     swing drives the ball, lockable in the hand with B) and lays them on the player's end of the table, handles over the
    ///     edge towards the player. A RacketRest looks after them.
    ///  2. Player height: gives the room-control object a PlayerHeight and a PlayerHeightPanel, and
    ///     builds the panel that the Y button opens (a measurement and a fine-tune).
    ///  3. Serving machine: gives the room-control object a ServingMachineButtons, and writes on the
    ///     machine's panel which button does what.
    ///  4. Welcome panel: says in order what to do first, lists the other controls, and tells how to
    ///     get to the racket workshop. A closes it. (MetaTT > Setup > Set Up Room Hints rewrites only
    ///     this text, without doing steps 1 to 3 again.)
    ///
    /// Safe to run again. The rackets are copied afresh each time, so they follow changes made to the
    /// blades in AssemblyRoom, and anything changed on a play racket in the Inspector is lost: change
    /// the numbers at the top of this file instead. The panels' texts are found by name and updated.
    /// The result is written to ProjectNotes/play-room-setup-report.txt.
    /// </summary>
    public static class PlayRoomSetup
    {
        // ---- Where things are ----
        const string PlayScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string AssemblyScenePath = "Assets/TableTennis/Scenes/AssemblyRoom.unity";
        const string ReportFile = "ProjectNotes/play-room-setup-report.txt";
        const string TableNameStart = "Regulation table", SurfaceName = "Playing surface";
        const string RestName = "Play rackets";
        static readonly string[] RacketNames = { "Play racket - first blade", "Play racket - Aigis" };
        static readonly string[] FinishedFaceChildren = { "Finished red rubber", "Finished black rubber" };

        // ---- Rackets on the table ----
        // Racket space: x runs from the end of the handle (-0.03) to the tip of the blade (0.235),
        // y is the red face's normal, the blade's colliders are 12 mm thick.
        const float HandleLength = .075f;           // from the racket's origin to where the blade begins; this much hangs over the table edge
        const float BladeHalfThickness = .006f;
        const float LiesAboveTable = .0005f;        // a hair's breadth: a racket in its place is kinematic and does not settle
        const float SideOfCentreLine = .28f;        // first blade this far to the player's left, the Aigis to the right

        // ---- Racket in the controller: the midterm's hold ----
        // Taken from the midterm scene (TableTennisRoom.unity) and its RacketControllerGrip:
        //  - Each controller object carried a "Racket visible-handle anchor" at (0, -0.041, -0.1), turned
        //    -35 degrees about x. The controller object followed the controller's aim pose (the XRI rig's
        //    "Position" action: pointerPosition first).
        //  - The practice racket's "Handle grip" (middle of the handle, forward along the handle towards
        //    the blade, up across the blade) was put on that anchor, 2 cm forward along it (positionTrim)
        //    and rolled -10 degrees about it (rotationTrim).
        //  - Both hands used the same numbers.
        // ControllerAlignedGrip wants one offset and one turn from the pose, so the two steps are combined:
        //    offset = anchor place + anchor turn * (0, 0, 0.02) = (0, -0.041 + 0.02 sin 35, -0.1 + 0.02 cos 35)
        //    turn   = Euler(-35, 0, -10), which Unity applies as the roll first and then the tip-up, as the midterm did.
        const string GripPoseName = "Controller grip pose";
        static readonly Vector3 GripPointOnHandle = new Vector3(.02f, 0f, 0f);         // the middle of the handle (it runs from x = -0.03 to 0.07)
        static readonly Quaternion GripPoseTurn = Quaternion.LookRotation(Vector3.right, Vector3.forward);   // the midterm's "Handle grip" rotation
        static readonly Vector3 GripOffsetFromAimPose = new Vector3(0f, -.02953f, -.08362f);
        static readonly Vector3 GripTurnFromAimPose = new Vector3(-35f, 0f, -10f);
        const string LookName = "Racket look";      // the child that holds the racket's visible parts

        // ---- Height panel, in canvas units (1000 x 520 with the origin at its centre) ----
        const string HeightPanelName = "Player height panel";
        static readonly Vector2 PanelSize = new Vector2(1000f, 520f);
        const float AccentHeight = 8f;
        const float TitleY = 195f, EyeTrimRowY = 70f, StatusY = -60f, FooterY = -205f;
        static readonly string[] RemovedTexts = { "Height name", "Height value", "Height in feet", "Height hint" };   // the body-height row of builds 10 to 12
        const float NameX = -300f, ValueX = -30f, HintX = 350f;     // centres of a row's three columns
        const float NameWidth = 280f, ValueWidth = 250f, HintWidth = 200f;
        const float RowHeight = 70f;
        const string FooterWords = "A  measure          Y  close          RIGHT STICK PRESS  real height";

        internal static readonly Color Bright = new Color(.96f, .97f, .98f);
        internal static readonly Color Soft = new Color(.72f, .77f, .82f);
        internal static readonly Color ToDo = new Color(1f, .78f, .25f);     // amber, as PlayerHeightPanel shows before measuring

        // ---- Serving machine panel, in its canvas units (1000 x 960 with the origin at its centre) ----
        const string MachinePanelName = "Serving machine controls";
        const float MachineHintX = 240f, MachineHintWidth = 400f, MachineHintHeight = 45f;   // right-hand end of the SPEED and SPIN lines
        const float MachineHintSize = 22f;
        const string SpeedHintWords = "LEFT STICK  up / down";
        const string SpinHintWords = "LEFT STICK  left / right";
        const string LandingHintWords = "RIGHT STICK moves the landing point";
        const string StartWords = "START   ( A )", StopWords = "STOP   ( A )";

        // ---- Welcome panel, in its canvas units (1000 x 660 with the origin at its centre) ----
        // The app starts in this room, so this is the first thing a new player reads: what to do
        // first, in order, then the other controls, then how to get to the other room.
        internal const string WelcomeName = "Welcome panel";
        const string WelcomeTitleWords = "TABLE TENNIS ROOM";
        // Nine lines. A line never wraps; the whole text shrinks instead if it does not fit its box,
        // so a line that is a little too long cannot push the last one out of the panel.
        const float WelcomeFontSize = 27f, WelcomeSmallestFontSize = 20f;
        static readonly Vector2 WelcomeListCentre = new Vector2(0f, 45f), WelcomeListSize = new Vector2(880f, 310f);
        const string WelcomeWords =
            "<b>1</b>   Tap <b>B</b>: a racket comes into your right hand and stays.\n"
            + "<b>2</b>   Press <b>A</b>: this panel closes. <b>A</b> again: a match starts.\n"
            + "<b>3</b>   To serve: hold your other hand's <b>TRIGGER</b> for a ball.\n"
            + "      Let go to toss it up, then hit it over the net.\n\n"
            + "<b>GRIP</b>, racket hand<pos=30%>Squeeze as you hit: more power and spin\n"
            + "<b>LEFT STICK</b><pos=30%>Up / down: easy, medium or hard opponent\n"
            + "<b>X</b><pos=30%>Practise with the ball machine instead\n"
            + "<b>Y</b><pos=30%>Table too high or too low? Set your height";
        // The second text on the panel: the way to the other room. (Its object keeps the name
        // "Welcome serve" from when it held the serving note, so earlier scenes are still found.)
        const string WelcomeOtherRoomWords =
            "Want to build your own racket? Hold <b>B + X</b> together\n"
            + "to go to the <b>RACKET WORKSHOP</b>, and again to come back.";
        internal static readonly Color OtherRoomColour = new Color(.2f, .82f, .83f);     // the panels' teal, so the line stands out from the list
        const string WelcomeCloseWords = "PRESS  A  TO CLOSE";
        static readonly Vector2 WelcomeCloseSize = new Vector2(340f, 70f);              // the button was 230 wide, for "PRESS A"

        /// <summary>How a text on a panel looks.</summary>
        internal struct TextStyle
        {
            public float size;
            public Color colour;
            public FontStyles weight;
            public TextAlignmentOptions alignment;

            public TextStyle(float size, Color colour, FontStyles weight, TextAlignmentOptions alignment)
            {
                this.size = size;
                this.colour = colour;
                this.weight = weight;
                this.alignment = alignment;
            }
        }
        static readonly TextStyle Title = new TextStyle(46f, Bright, FontStyles.Bold, TextAlignmentOptions.Center);
        static readonly TextStyle RowName = new TextStyle(30f, Soft, FontStyles.Normal, TextAlignmentOptions.Left);
        static readonly TextStyle Value = new TextStyle(52f, Bright, FontStyles.Bold, TextAlignmentOptions.Left);
        static readonly TextStyle Hint = new TextStyle(24f, Soft, FontStyles.Normal, TextAlignmentOptions.Right);
        static readonly TextStyle Status = new TextStyle(38f, ToDo, FontStyles.Bold, TextAlignmentOptions.Center);
        static readonly TextStyle Footer = new TextStyle(24f, Soft, FontStyles.Normal, TextAlignmentOptions.Center);

        // ---- Entry point ----

        [MenuItem("MetaTT/Setup/Set Up Play Room")]
        public static void Apply()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                Scene play = EditorSceneManager.OpenScene(PlayScenePath, OpenSceneMode.Single);
                RoomStartPose startPose = Only<RoomStartPose>(play);
                if (startPose.standPoint == null) throw new Exception("RoomStartPose in " + PlayScenePath + " has no stand point.");

                // The blades are scene objects of the other room, so that scene is opened beside this one for the copy.
                Scene assembly = EditorSceneManager.OpenScene(AssemblyScenePath, OpenSceneMode.Additive);
                PutRacketsOnTable(play, assembly, startPose.standPoint, report);
                EditorSceneManager.CloseScene(assembly, true);

                RectTransform welcome = (RectTransform)SceneObject(play, WelcomeName);
                PlayerHeightPanel heightControls = AddPlayerHeight(startPose, welcome, report);
                ServingMachine machine = Only<ServingMachine>(play);
                AddMachineButtons(startPose.gameObject, machine, new[] { welcome.gameObject, heightControls.panel }, report);
                LabelMachinePanel(play, report);
                UpdateWelcomePanel(machine, welcome, report);

                EditorSceneManager.MarkSceneDirty(play);
                if (!EditorSceneManager.SaveScene(play)) throw new Exception("Could not save " + PlayScenePath + ".");
                AssetDatabase.SaveAssets();
                WriteReport("APPLIED", report);
                Debug.Log("Play room set up. Details in " + ReportFile);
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

        // ---- Finding things ----
        // Two scenes are open during the copy and both have, for example, a RoomStartPose, so every
        // search names its scene.

        internal static T Only<T>(Scene scene) where T : Component
        {
            T found = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(item => item.gameObject.scene == scene);
            if (found == null) throw new Exception("No " + typeof(T).Name + " in " + scene.path + ".");
            return found;
        }

        internal static Transform SceneObject(Scene scene, string name, bool nameStart = false)
        {
            Transform found = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(item => item.gameObject.scene == scene && (nameStart ? item.name.StartsWith(name) : item.name == name));
            if (found == null) throw new Exception("Nothing called '" + name + "' in " + scene.path + ".");
            return found;
        }

        internal static Transform Child(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child == null) throw new Exception("'" + parent.name + "' has no child called '" + name + "'.");
            return child;
        }

        // ---- 1. Rackets ----

        static void PutRacketsOnTable(Scene play, Scene assembly, Transform standPoint, List<string> report)
        {
            AssemblyStation station = Only<AssemblyStation>(assembly);
            if (station.blade == null || station.secondBlade == null)
                throw new Exception("The AssemblyStation needs both blades. Run MetaTT > Models > Import Second Blade first.");
            Transform table = SceneObject(play, TableNameStart, nameStart: true);

            Transform old = table.Find(RestName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var rest = new GameObject(RestName).transform;
            rest.SetParent(table, false);

            Pose[] places = RacketPlaces(table, standPoint, report);
            AssemblyPiece[] blades = { station.blade, station.secondBlade };
            var rackets = new Rigidbody[blades.Length];
            for (int i = 0; i < blades.Length; i++)
            {
                GameObject racket = CopyAsFinishedRacket(blades[i], RacketNames[i], rest, play);
                racket.transform.localPosition = places[i].position;
                racket.transform.localRotation = places[i].rotation;
                CheckNothingPointsInto(assembly, racket);
                rackets[i] = racket.GetComponent<Rigidbody>();
                report.Add($"{racket.name}: copied from '{blades[i].name}', at {racket.transform.position:F3} in the room; "
                           + $"{racket.GetComponentsInChildren<Collider>().Length} colliders, mass {rackets[i].mass} kg, "
                           + $"collision detection {rackets[i].collisionDetectionMode}, PhysicalHold {(racket.GetComponent<ControllerAlignedGrip>().physicalHold != null ? "connected" : "MISSING")}, "
                           + $"RacketLock {(racket.GetComponent<RacketLock>() != null ? "added" : "MISSING")}.");
            }

            var looksAfter = rest.gameObject.AddComponent<RacketRest>();
            looksAfter.rackets = rackets;
            looksAfter.floor = standPoint;
            report.Add($"'{RestName}' under '{table.name}': RacketRest looks after {rackets.Length} rackets.");
        }

        /// <summary>
        /// Where the rackets lie, in the table's local space: flat on the playing surface at the player's
        /// end, red face up, blade pointing at the net, the handle over the edge towards the player.
        /// </summary>
        static Pose[] RacketPlaces(Transform table, Transform standPoint, List<string> report)
        {
            Transform surface = Child(table, SurfaceName);
            if (surface.localRotation != Quaternion.identity)
                throw new Exception("'" + SurfaceName + "' is turned inside the table; this script expects it square to the table.");
            // The surface is a unit cube scaled to the size of the table top.
            float top = surface.localPosition.y + surface.localScale.y * .5f;
            float halfLength = surface.localScale.z * .5f;
            Vector3 toPlayer = table.InverseTransformPoint(standPoint.position).z < surface.localPosition.z ? Vector3.back : Vector3.forward;
            Vector3 toPlayersRight = Vector3.Cross(Vector3.up, -toPlayer);     // the player faces the net

            Vector3 edge = new Vector3(surface.localPosition.x, top, surface.localPosition.z) + toPlayer * halfLength;
            Vector3 centre = edge + toPlayer * HandleLength + Vector3.up * (BladeHalfThickness + LiesAboveTable);
            // The racket's x axis (handle to tip) points at the net and its y axis (red face) up.
            Quaternion flat = Quaternion.LookRotation(Vector3.Cross(-toPlayer, Vector3.up), Vector3.up);
            report.Add($"Table top at {top:F3} m, the player's edge at z = {edge.z:F3} (table space). Rackets {SideOfCentreLine * 100:0} cm either side of the centre line.");
            return new[]
            {
                new Pose(centre - toPlayersRight * SideOfCentreLine, flat),
                new Pose(centre + toPlayersRight * SideOfCentreLine, flat)
            };
        }

        /// <summary>A copy of an assembly blade in the play scene, as the racket it is once both rubbers are on.</summary>
        static GameObject CopyAsFinishedRacket(AssemblyPiece blade, string name, Transform rest, Scene play)
        {
            GameObject racket = Object.Instantiate(blade.gameObject);
            SceneManager.MoveGameObjectToScene(racket, play);
            racket.name = name;
            racket.transform.SetParent(rest, false);
            racket.SetActive(true);

            // What belongs to the assembly bench only. RacketRest does the returning in this room.
            Object.DestroyImmediate(racket.GetComponent<AssemblyPiece>());
            Object.DestroyImmediate(racket.GetComponent<WorkbenchReturn>());

            // The same switches AssemblyStation.FinishFace flips when the second rubber is trimmed.
            foreach (string face in FinishedFaceChildren) Child(racket.transform, face).gameObject.SetActive(true);
            racket.GetComponent<TableTennisRacket>().enabled = true;
            racket.GetComponent<RacketControllerGrip>().enabled = true;
            var body = racket.GetComponent<Rigidbody>();
            // In its place on the table a racket is kinematic (RacketRest); let go, it must fall. The
            // Grabbable restores "kinematic" after a grab unless it is told to force it off.
            body.isKinematic = true;
            body.useGravity = true;
            var grabbable = new SerializedObject(racket.GetComponent<Oculus.Interaction.Grabbable>());
            SerializedProperty forceOff = grabbable.FindProperty("_forceKinematicDisabled");
            if (forceOff == null) throw new Exception("This Interaction SDK's Grabbable has no '_forceKinematicDisabled' setting; RacketRest relies on it.");
            forceOff.boolValue = true;
            grabbable.ApplyModifiedPropertiesWithoutUndo();
            // A held racket is kinematic, and this is the only continuous mode a kinematic body supports.
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            SeatInController(racket);
            return racket;
        }

        // Held with a controller, the racket sits in the hand exactly as it did in the midterm (see the
        // numbers at the top of this file).
        static void SeatInController(GameObject racket)
        {
            var gripPose = new GameObject(GripPoseName).transform;
            gripPose.SetParent(racket.transform, false);
            gripPose.localPosition = GripPointOnHandle;
            gripPose.localRotation = GripPoseTurn;

            var grip = racket.AddComponent<ControllerAlignedGrip>();
            grip.gripPose = gripPose;
            grip.seatFromAimPose = true;
            grip.mirrorForLeftHand = false;
            grip.offsetInController = GripOffsetFromAimPose;
            grip.turnInController = GripTurnFromAimPose;
            // The grip decides where the racket should be; PhysicalHold takes the body there with a real
            // velocity and shows the racket's visible parts exactly at the hand.
            var hold = racket.AddComponent<PhysicalHold>();
            hold.look = GatherLook(racket.transform);
            grip.physicalHold = hold;
            // Tap B: the racket stays in the hand without the grip button, as in the midterm.
            racket.AddComponent<RacketLock>();
        }

        // Puts everything of the racket that is drawn under one child, so that it can be shown apart from the body.
        static Transform GatherLook(Transform racket)
        {
            var look = new GameObject(LookName).transform;
            look.SetParent(racket, false);
            foreach (Transform part in racket.Cast<Transform>().Where(child => child.GetComponent<MeshRenderer>() != null).ToList())
                part.SetParent(look, false);
            if (look.childCount == 0) throw new Exception("'" + racket.name + "' has no visible parts among its children.");
            return look;
        }

        // The copy must be complete in itself. A link back into the other scene would silently become
        // empty when that scene closes, so stop here instead.
        static void CheckNothingPointsInto(Scene other, GameObject copy)
        {
            foreach (Component component in copy.GetComponentsInChildren<Component>(true))
            {
                if (component == null) continue;    // a script that no longer exists
                SerializedProperty property = new SerializedObject(component).GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                    Object target = property.objectReferenceValue;
                    GameObject owner = target is Component c ? c.gameObject : target as GameObject;
                    if (owner != null && owner.scene == other)
                        throw new Exception($"'{copy.name}': {component.GetType().Name}.{property.propertyPath} still points at '{owner.name}' in {other.path}.");
                }
            }
        }

        // ---- 2. Player height ----

        static PlayerHeightPanel AddPlayerHeight(RoomStartPose startPose, RectTransform welcome, List<string> report)
        {
            GameObject owner = startPose.gameObject;
            PlayerHeight height = owner.TryGetComponent(out PlayerHeight existing) ? existing : owner.AddComponent<PlayerHeight>();
            height.floor = startPose.standPoint;
            PlayerHeightPanel controls = owner.TryGetComponent(out PlayerHeightPanel existingControls) ? existingControls : owner.AddComponent<PlayerHeightPanel>();
            controls.height = height;
            controls.waitsFor = welcome.gameObject;
            BuildHeightPanel(owner.transform, welcome, controls);
            EditorUtility.SetDirty(height);
            EditorUtility.SetDirty(controls);
            report.Add($"'{owner.name}': PlayerHeight (floor = '{height.floor.name}') and PlayerHeightPanel. "
                       + $"Panel '{HeightPanelName}' {PanelSize.x * welcome.localScale.x:F2} x {PanelSize.y * welcome.localScale.y:F2} m, closed until Y is pressed.");
            return controls;
        }

        /// <summary>
        /// Builds the height panel as a child of <paramref name="owner"/>, looking like the welcome panel
        /// (same scale, background, accent line and font), and hands its texts to <paramref name="controls"/>.
        /// </summary>
        static void BuildHeightPanel(Transform owner, RectTransform welcome, PlayerHeightPanel controls)
        {
            Transform found = owner.Find(HeightPanelName);
            GameObject panel = found != null ? found.gameObject : new GameObject(HeightPanelName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            panel.layer = welcome.gameObject.layer;
            var rect = (RectTransform)panel.transform;
            rect.SetParent(owner, false);
            rect.sizeDelta = PanelSize;
            rect.localScale = welcome.localScale;
            CopyCanvasSettings(welcome, panel);

            Place((RectTransform)Copy(rect, "Panel background", Child(welcome, "Panel background").gameObject), Vector2.zero, PanelSize);
            Place((RectTransform)Copy(rect, "Top accent", Child(welcome, "Top accent").gameObject),
                  new Vector2(0f, (PanelSize.y - AccentHeight) * .5f), new Vector2(PanelSize.x, AccentHeight));

            var texts = new PanelTexts(rect, Child(welcome, "Welcome title").GetComponent<TMP_Text>());
            texts.Add("Title", "PLAYER HEIGHT", Title, new Vector2(0f, TitleY), PanelSize.x);
            foreach (string removed in RemovedTexts)
            {
                Transform old = rect.Find(removed);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            texts.Add("Fine-tune name", "FINE-TUNE EYES", RowName, new Vector2(NameX, EyeTrimRowY), NameWidth);
            controls.eyeTrimText = texts.Add("Fine-tune value", "0.0 cm", Value, new Vector2(ValueX, EyeTrimRowY), ValueWidth);
            texts.Add("Fine-tune hint", "LEFT STICK", Hint, new Vector2(HintX, EyeTrimRowY), HintWidth);
            controls.statusText = texts.Add("Status", "Stand straight. Look ahead. Press A.", Status, new Vector2(0f, StatusY), PanelSize.x);
            texts.Add("Footer", FooterWords, Footer, new Vector2(0f, FooterY), PanelSize.x);

            controls.panel = panel;
            panel.SetActive(false);
        }

        internal static void CopyCanvasSettings(RectTransform welcome, GameObject panel)
        {
            var canvas = panel.GetComponent<Canvas>();
            var like = welcome.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels = like.additionalShaderChannels;
            canvas.sortingOrder = like.sortingOrder + 1;    // in front of the welcome panel if both are in view
            if (!welcome.TryGetComponent(out CanvasScaler likeScaler)) return;
            var scaler = panel.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = likeScaler.dynamicPixelsPerUnit;
            scaler.referencePixelsPerUnit = likeScaler.referencePixelsPerUnit;
        }

        /// <summary>Makes the texts of one panel, each a copy of the same existing text so the font matches.</summary>
        internal sealed class PanelTexts
        {
            readonly RectTransform panel;
            readonly TMP_Text template;

            public PanelTexts(RectTransform panel, TMP_Text template)
            {
                this.panel = panel;
                this.template = template;
            }

            /// <summary>Adds the text, or updates the one of that name from an earlier run.</summary>
            public TMP_Text Add(string name, string words, TextStyle style, Vector2 centre, float width, float height = RowHeight)
            {
                Transform found = panel.Find(name);
                TMP_Text text = found != null ? found.GetComponent<TMP_Text>() : Object.Instantiate(template.gameObject, panel).GetComponent<TMP_Text>();
                text.name = name;
                text.gameObject.layer = panel.gameObject.layer;
                text.gameObject.SetActive(true);
                Place(text.rectTransform, centre, new Vector2(width, height));
                text.text = words;
                text.fontSize = style.size;
                text.color = style.colour;
                text.fontStyle = style.weight;
                text.alignment = style.alignment;
                text.enableAutoSizing = false;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.raycastTarget = false;
                EditorUtility.SetDirty(text);
                return text;
            }
        }

        // The child of that name, or a copy of the template under that name.
        internal static Transform Copy(Transform parent, string name, GameObject template)
        {
            Transform found = parent.Find(name);
            Transform copy = found != null ? found : Object.Instantiate(template, parent).transform;
            copy.name = name;
            copy.gameObject.layer = parent.gameObject.layer;
            copy.gameObject.SetActive(true);
            if (copy.TryGetComponent(out Graphic graphic)) graphic.raycastTarget = false;
            return copy;
        }

        // Centre and size in canvas units, measured from the panel's centre.
        internal static void Place(RectTransform rect, Vector2 centre, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = centre;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            EditorUtility.SetDirty(rect);
        }

        // ---- 3. Serving machine ----

        static void AddMachineButtons(GameObject owner, ServingMachine machine, GameObject[] panelsWithTheSameButtons, List<string> report)
        {
            ServingMachineButtons buttons = owner.TryGetComponent(out ServingMachineButtons existing) ? existing : owner.AddComponent<ServingMachineButtons>();
            buttons.machine = machine;
            buttons.standsAsideFor = panelsWithTheSameButtons;
            EditorUtility.SetDirty(buttons);
            report.Add($"'{owner.name}': ServingMachineButtons -> '{machine.name}', stands aside for {string.Join(", ", panelsWithTheSameButtons.Select(panel => "'" + panel.name + "'"))}.");
        }

        // The panel still looks like something to point at. These texts say which button does each thing.
        static void LabelMachinePanel(Scene play, List<string> report)
        {
            var panel = (RectTransform)SceneObject(play, MachinePanelName);
            var landingHint = Child(panel, "Target instructions").GetComponent<TMP_Text>();
            landingHint.text = LandingHintWords;
            EditorUtility.SetDirty(landingHint);

            MachineHint(panel, "Speed hint", SpeedHintWords, Child(panel, "Speed"), landingHint);
            MachineHint(panel, "Spin hint", SpinHintWords, Child(panel, "Spin"), landingHint);
            SetCaption(Child(panel, "START"), StartWords);
            SetCaption(Child(panel, "STOP"), StopWords);
            report.Add($"'{MachinePanelName}': hints for speed, spin and landing point; buttons read '{StartWords}' and '{StopWords}'.");
        }

        // A small text at the right-hand end of a line of the panel (the line's own text starts at the left).
        static void MachineHint(RectTransform panel, string name, string words, Transform line, TMP_Text template)
        {
            Transform found = panel.Find(name);
            TMP_Text hint = found != null ? found.GetComponent<TMP_Text>() : Object.Instantiate(template.gameObject, panel).GetComponent<TMP_Text>();
            hint.name = name;
            Place(hint.rectTransform, new Vector2(MachineHintX, ((RectTransform)line).anchoredPosition.y), new Vector2(MachineHintWidth, MachineHintHeight));
            hint.text = words;
            hint.fontSize = MachineHintSize;
            hint.color = Soft;
            hint.alignment = TextAlignmentOptions.Right;
            hint.textWrappingMode = TextWrappingModes.NoWrap;
            hint.raycastTarget = false;
            EditorUtility.SetDirty(hint);
        }

        static void SetCaption(Transform button, string words)
        {
            var caption = Child(button, "Caption").GetComponent<TMP_Text>();
            caption.text = words;
            EditorUtility.SetDirty(caption);
        }

        // ---- 4. Welcome panel ----

        internal static void UpdateWelcomePanel(ServingMachine machine, RectTransform welcome, List<string> report)
        {
            var title = Child(welcome, "Welcome title").GetComponent<TMP_Text>();
            title.text = WelcomeTitleWords;
            EditorUtility.SetDirty(title);

            var instructions = Child(welcome, "Welcome instructions").GetComponent<TMP_Text>();
            Place(instructions.rectTransform, WelcomeListCentre, WelcomeListSize);
            instructions.richText = true;       // for bold key names and the <pos> column
            instructions.alignment = TextAlignmentOptions.TopLeft;
            ShrinkToFit(instructions, WelcomeFontSize, WelcomeSmallestFontSize);
            instructions.text = WelcomeWords;
            EditorUtility.SetDirty(instructions);

            var otherRoom = Child(welcome, "Welcome serve").GetComponent<TMP_Text>();
            otherRoom.richText = true;
            otherRoom.color = OtherRoomColour;
            ShrinkToFit(otherRoom, WelcomeFontSize, WelcomeSmallestFontSize);
            otherRoom.text = WelcomeOtherRoomWords;
            otherRoom.gameObject.SetActive(true);
            EditorUtility.SetDirty(otherRoom);
            EditorUtility.SetDirty(otherRoom.gameObject);

            var button = (RectTransform)Child(welcome, "OK");
            Place(button, button.anchoredPosition, WelcomeCloseSize);
            foreach (TMP_Text caption in button.GetComponentsInChildren<TMP_Text>(true))
                Place(caption.rectTransform, Vector2.zero, WelcomeCloseSize - new Vector2(12f, 0f));
            SetCaption(button, WelcomeCloseWords);

            WelcomePanelClose close = welcome.TryGetComponent(out WelcomePanelClose existing) ? existing : welcome.gameObject.AddComponent<WelcomePanelClose>();
            close.machine = machine;
            EditorUtility.SetDirty(close);
            report.Add($"'{WelcomeName}': titled '{WelcomeTitleWords}', first steps and control list rewritten, way to the workshop added, button reads '{WelcomeCloseWords}', closes with A (WelcomePanelClose -> '{close.machine.name}').");
        }

        /// <summary>The text keeps its lines whole and is drawn as large as fits its box, between the two sizes.</summary>
        internal static void ShrinkToFit(TMP_Text text, float largest, float smallest)
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true;
            text.fontSizeMax = largest;
            text.fontSizeMin = smallest;
            text.fontSize = largest;
        }
    }
}
