using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Builds the glue guide in the AssemblyRoom scene. Menu: MetaTT > Setup > Set Up Glue Guide.
    ///
    ///  1. Guide panel: a checklist with one row for the blade and one for the rubber (name, bar, what
    ///     to do next). It shows during the glue step, in place of the ordinary progress bar. The
    ///     instruction text gets larger.
    ///  2. Work mat: extended to the player's right, with a marked square for the rubber sheet next to
    ///     the blade and a label on the mat in front of each of the two surfaces.
    ///  3. Layout: the red rubber starts on that square. The black rubber stays out of sight until its
    ///     side is built (AssemblyStation puts it on the square then). The bare blade starts behind
    ///     the square.
    ///  4. Roller: tells it which part of its model turns white while it carries glue.
    /// Safe to run again: whatever it made before is found by name and updated.
    /// The result is written to ProjectNotes/glue-guide-setup-report.txt.
    ///
    /// Positions on the table are in bench space: metres in the station root's local space, x to the
    /// player's left, z towards the player, work surface at y = 0.9.
    /// </summary>
    public static class GlueGuideSetup
    {
        // ---- Where things are ----
        const string ScenePath = "Assets/TableTennis/Scenes/AssemblyRoom.unity";
        const string ReportFile = "ProjectNotes/glue-guide-setup-report.txt";
        const string MarkingMaterialPath = "Assets/TableTennis/Materials/Work mat marking.mat";
        const string UnlitShader = "Universal Render Pipeline/Unlit";
        const string MatName = "Assembly cutting mat", GridName = "Mat grid";
        const string RollerHeadName = "Roller head";

        // ---- Guide panel, in canvas units (the panel is 1000 x 500 with the origin at its centre) ----
        const float InstructionFontSize = 40f;
        // The two lines at the foot of the panel: the two buttons this room uses, and the way to the
        // other room (in the panels' teal, as on the play room's welcome panel).
        const string ControlReminder =
            "<b>GRIP</b>  pick up and hold<pos=42%><b>TRIGGER</b>  squeeze glue, cut with the knife\n"
            + "<color=#33D1D4>Hold <b>B + X</b> together: go to the <b>TABLE TENNIS ROOM</b></color>";
        static readonly Vector2 ReminderCentre = new Vector2(0f, -213f), ReminderSize = new Vector2(880f, 66f);     // was one line, 34 high
        const float ReminderFontSize = 23f, ReminderSmallestFontSize = 18f;                                         // was 21
        const float FirstRowY = -100f, RowSpacing = 54f, RowHeight = 44f, RowFontSize = 28f;
        const float RowNameX = -440f, RowNameWidth = 190f;          // left edge and width of the surface's name
        const float RowBarX = -235f, RowBarWidth = 330f, RowBarHeight = 14f;
        const float RowStatusX = 120f, RowStatusWidth = 320f;       // left edge and width of "what to do next"

        // ---- Work mat ----
        const float MatRightEdge = -.425f;                          // the mat used to end at x = -0.325
        const float GridSpacing = .05f, GridMargin = .025f;         // grid lines every 5 cm, none closer than this to the edge
        static readonly Vector3 RubberPlace = new Vector3(-.27f, .909f, .01f);    // centre of the sheet as it lies on the mat
        static readonly Vector3 BladeStart = new Vector3(-.405f, .936f, -.212f);  // behind the rubber, handle to the player's right (same as SecondBladeImporter.FirstBladeStart)
        const float SheetSize = .18f;
        const float OutlineGap = .006f, OutlineWidth = .003f, OutlineThickness = .0004f;
        const float MarkingHeight = .9082f;                         // just above the mat's top (0.907) and its grid lines
        static readonly Color MarkingColour = new Color(.2f, .82f, .83f);

        // ---- Labels on the mat: small canvases lying flat, read from the player's side ----
        const float LabelScale = .00075f;                           // metres per canvas unit, as on the guide panel
        static readonly Vector2 LabelSize = new Vector2(250f, 96f); // about 19 x 7 cm
        static readonly Vector3 BladeLabelPlace = new Vector3(.03f, .9085f, .132f);
        static readonly Vector3 RubberLabelPlace = new Vector3(-.27f, .9085f, .142f);
        const float LabelTitleY = 24f, LabelTitleSize = 36f, LabelStatusY = -12f, LabelStatusSize = 27f;
        const float LabelBarY = -38f, LabelBarWidth = 200f, LabelBarHeight = 8f;

        // The pieces of the existing panel that new texts and bars are copied from, so they look the same.
        struct Templates { public TMP_Text text; public GameObject barTrack, barFill; }

        // ---- Entry point ----

        [MenuItem("MetaTT/Setup/Set Up Glue Guide")]
        public static void Apply()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var station = Object.FindFirstObjectByType<AssemblyStation>(FindObjectsInactive.Include);
                if (station == null) throw new Exception("No AssemblyStation in " + ScenePath + ".");
                Transform mat = SceneObject(MatName);
                Transform bench = mat.parent;                       // the station root: its local space is bench space

                BuildPanel(station, out GlueStatusLabel bladeRow, out GlueStatusLabel rubberRow, report);
                Templates templates = TemplatesFrom(station);
                ExtendMat(mat, report);
                station.rubberPlace = MarkRubberPlace(bench, mat, report);
                GlueStatusLabel bladeLabel = MatLabel(bench, "Blade mat label", "BLADE", BladeLabelPlace, templates);
                GlueStatusLabel rubberLabel = MatLabel(bench, "Rubber mat label", "RUBBER", RubberLabelPlace, templates);
                report.Add("Mat labels: BLADE and RUBBER, each with a status line and a bar.");
                station.bladeGlueLabels = new[] { bladeRow, bladeLabel };
                station.rubberGlueLabels = new[] { rubberRow, rubberLabel };
                MoveParts(station, bench, report);
                ShowGlueOnRoller(report);
                EditorUtility.SetDirty(station);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + ScenePath + ".");
                AssetDatabase.SaveAssets();
                WriteReport("APPLIED", report);
                Debug.Log("Glue guide set up. Details in " + ReportFile);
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

        static Transform SceneObject(string name)
        {
            Transform found = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(item => item.name == name);
            if (found == null) throw new Exception("Nothing called '" + name + "' in " + ScenePath + ".");
            return found;
        }

        // ---- 1. The guide panel ----

        /// <summary>Writes the foot of the guide panel: the room's two buttons and the way to the table tennis room.</summary>
        /// <returns>False if the panel has no "Control reminder" text.</returns>
        internal static bool WriteControlReminder(Transform panel)
        {
            Transform reminder = panel.Find("Control reminder");
            if (reminder == null || !reminder.TryGetComponent(out TMP_Text text)) return false;
            PlayRoomSetup.Place(text.rectTransform, ReminderCentre, ReminderSize);
            text.richText = true;
            PlayRoomSetup.ShrinkToFit(text, ReminderFontSize, ReminderSmallestFontSize);
            text.text = ControlReminder;
            EditorUtility.SetDirty(text);
            return true;
        }

        static void BuildPanel(AssemblyStation station, out GlueStatusLabel bladeRow, out GlueStatusLabel rubberRow, List<string> report)
        {
            var panel = (RectTransform)station.stepLabel.transform.parent;
            station.instructionLabel.fontSize = InstructionFontSize;
            EditorUtility.SetDirty(station.instructionLabel);
            WriteControlReminder(panel);

            // The ordinary progress bar and its text go into one group, so the station can swap it for the checklist.
            RectTransform stepProgress = Group(panel, "Step progress");
            foreach (Transform part in panel.Cast<Transform>().Where(child => child.name.StartsWith("Progress")).ToArray())
                part.SetParent(stepProgress, false);
            station.stepProgress = stepProgress.gameObject;

            RectTransform checklist = Group(panel, "Glue checklist");
            Templates templates = TemplatesFrom(station);
            bladeRow = PanelRow(checklist, "Blade row", "BLADE", FirstRowY, templates);
            rubberRow = PanelRow(checklist, "Rubber row", "RUBBER", FirstRowY - RowSpacing, templates);
            checklist.gameObject.SetActive(false);                  // the station shows it during the glue step
            station.glueChecklist = checklist.gameObject;
            report.Add($"Guide panel: instruction text at size {InstructionFontSize:0}, checklist with a BLADE and a RUBBER row, progress bar grouped.");
        }

        static Templates TemplatesFrom(AssemblyStation station)
        {
            Transform track = station.progressFill.transform.parent.Find("Progress track");
            if (track == null) throw new Exception("The guide panel has no 'Progress track' next to its progress fill.");
            return new Templates { text = station.progressLabel, barTrack = track.gameObject, barFill = station.progressFill.gameObject };
        }

        // An empty rectangle the size of its parent, found by name or made.
        static RectTransform Group(RectTransform parent, string name)
        {
            Transform found = parent.Find(name);
            var group = found != null ? (RectTransform)found : (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            group.gameObject.layer = parent.gameObject.layer;
            group.SetParent(parent, false);
            group.SetAsLastSibling();
            Place(group, Vector2.zero, parent.sizeDelta, new Vector2(.5f, .5f));
            return group;
        }

        // One line of the checklist: the surface's name, a bar, and what to do next.
        static GlueStatusLabel PanelRow(RectTransform checklist, string rowName, string title, float y, Templates templates)
        {
            RectTransform row = Group(checklist, rowName);
            Text(row, "Name", templates, title, RowFontSize, new Vector2(RowNameX, y), new Vector2(RowNameWidth, RowHeight), TextAlignmentOptions.Left);
            TMP_Text status = Text(row, "Status", templates, "", RowFontSize, new Vector2(RowStatusX, y), new Vector2(RowStatusWidth, RowHeight), TextAlignmentOptions.Left);
            RectTransform fill = Bar(row, templates, new Vector2(RowBarX, y), new Vector2(RowBarWidth, RowBarHeight));
            return StatusLabel(row.gameObject, status, fill, RowBarWidth);
        }

        static GlueStatusLabel StatusLabel(GameObject owner, TMP_Text status, RectTransform bar, float barWidth)
        {
            GlueStatusLabel label = owner.TryGetComponent(out GlueStatusLabel existing) ? existing : owner.AddComponent<GlueStatusLabel>();
            label.status = status;
            label.bar = bar;
            label.barWidth = barWidth;
            EditorUtility.SetDirty(label);
            return label;
        }

        // A text copied from the panel's own, found by name or made. "place" is its left edge (or its centre
        // for centred text) at mid-height.
        static TMP_Text Text(RectTransform parent, string name, Templates templates, string words, float fontSize, Vector2 place, Vector2 size, TextAlignmentOptions alignment)
        {
            Transform found = parent.Find(name);
            TMP_Text text = found != null ? found.GetComponent<TMP_Text>() : Object.Instantiate(templates.text.gameObject, parent).GetComponent<TMP_Text>();
            text.name = name;
            text.gameObject.layer = parent.gameObject.layer;
            text.gameObject.SetActive(true);
            bool centred = alignment == TextAlignmentOptions.Center;
            Place(text.rectTransform, place, size, new Vector2(centred ? .5f : 0f, .5f));
            text.text = words;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            EditorUtility.SetDirty(text);
            return text;
        }

        // A bar copied from the panel's progress bar: a dark track with a fill that grows from its left end.
        // "place" is the bar's left end at mid-height. Returns the fill.
        static RectTransform Bar(RectTransform parent, Templates templates, Vector2 place, Vector2 size)
        {
            var track = (RectTransform)Copy(parent, "Bar track", templates.barTrack);
            Place(track, place, size, new Vector2(0f, .5f));
            var fill = (RectTransform)Copy(parent, "Bar fill", templates.barFill);
            Place(fill, place, new Vector2(0f, size.y), new Vector2(0f, .5f));
            return fill;
        }

        static Transform Copy(Transform parent, string name, GameObject template)
        {
            Transform found = parent.Find(name);
            Transform copy = found != null ? found : Object.Instantiate(template, parent).transform;
            copy.name = name;
            copy.gameObject.layer = parent.gameObject.layer;
            copy.gameObject.SetActive(true);
            copy.SetAsLastSibling();
            if (copy.TryGetComponent(out Graphic graphic)) graphic.raycastTarget = false;
            return copy;
        }

        // Puts a rectangle at a point of its parent's centre-based coordinates.
        static void Place(RectTransform rect, Vector2 place, Vector2 size, Vector2 pivot)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = pivot;
            rect.anchoredPosition = place;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            EditorUtility.SetDirty(rect);
        }

        // ---- 2. The work mat ----

        // Stretches the mat (a scaled cube) and its grid to the player's right. Its left edge stays where it is.
        static void ExtendMat(Transform mat, List<string> report)
        {
            float leftEdge = mat.localPosition.x + mat.localScale.x * .5f;
            float width = leftEdge - MatRightEdge, middle = (leftEdge + MatRightEdge) * .5f;
            mat.localScale = new Vector3(width, mat.localScale.y, mat.localScale.z);
            mat.localPosition = new Vector3(middle, mat.localPosition.y, mat.localPosition.z);
            EditorUtility.SetDirty(mat);

            Transform[] grid = mat.parent.Cast<Transform>().Where(child => child.name == GridName).ToArray();
            Transform[] acrossLines = grid.Where(line => line.localScale.x > line.localScale.z).ToArray();     // run left to right
            Transform[] depthLines = grid.Where(line => line.localScale.x <= line.localScale.z).ToArray();     // run front to back
            if (depthLines.Length == 0) throw new Exception("The mat has no grid lines to copy.");
            foreach (Transform line in acrossLines)
            {
                line.localScale = new Vector3(width - .01f, line.localScale.y, line.localScale.z);
                line.localPosition = new Vector3(middle, line.localPosition.y, line.localPosition.z);
                EditorUtility.SetDirty(line);
            }
            int added = 0;
            float firstLine = depthLines.Min(line => line.localPosition.x);
            for (float x = firstLine - GridSpacing; x > MatRightEdge + GridMargin - .001f; x -= GridSpacing)
            {
                Transform line = Object.Instantiate(depthLines[0].gameObject, mat.parent).transform;
                line.name = GridName;
                line.localPosition = new Vector3(x, depthLines[0].localPosition.y, depthLines[0].localPosition.z);
                added++;
            }
            report.Add($"Work mat: now {width * 100:0.#} cm wide (x from {MatRightEdge:0.###} to {leftEdge:0.###}), {added} grid lines added.");
        }

        // A square outline on the mat where the rubber sheet lies while it is glued. Returns its centre:
        // a transform at the pose the sheet has when it lies there.
        static Transform MarkRubberPlace(Transform bench, Transform mat, List<string> report)
        {
            const string placeName = "Rubber gluing place";
            Transform place = bench.Find(placeName);
            if (place == null) place = new GameObject(placeName).transform;
            place.gameObject.layer = mat.gameObject.layer;
            place.SetParent(bench, false);
            place.localPosition = RubberPlace;
            place.localRotation = Quaternion.identity;
            foreach (Transform old in place.Cast<Transform>().ToArray()) Object.DestroyImmediate(old.gameObject);

            Material marking = MarkingMaterial();
            float half = SheetSize * .5f + OutlineGap, length = half * 2f + OutlineWidth, height = MarkingHeight - RubberPlace.y;
            OutlineBar(place, marking, new Vector3(0f, height, half), new Vector3(length, OutlineThickness, OutlineWidth));
            OutlineBar(place, marking, new Vector3(0f, height, -half), new Vector3(length, OutlineThickness, OutlineWidth));
            OutlineBar(place, marking, new Vector3(half, height, 0f), new Vector3(OutlineWidth, OutlineThickness, length));
            OutlineBar(place, marking, new Vector3(-half, height, 0f), new Vector3(OutlineWidth, OutlineThickness, length));
            report.Add($"Rubber place: outlined square at bench ({RubberPlace.x:0.###}, {RubberPlace.z:0.###}), {half * 200:0.#} cm across.");
            return place;
        }

        static void OutlineBar(Transform parent, Material material, Vector3 position, Vector3 size)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(bar.GetComponent<Collider>());       // a marking: nothing should rest on it or bump into it
            bar.name = "Outline";
            bar.layer = parent.gameObject.layer;
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = position;
            bar.transform.localScale = size;
            var renderer = bar.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static Material MarkingMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MarkingMaterialPath);
            if (material != null) return material;
            Shader shader = Shader.Find(UnlitShader);
            if (shader == null) throw new Exception("Shader not found: " + UnlitShader);
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(MarkingMaterialPath) };
            material.SetColor("_BaseColor", MarkingColour);
            AssetDatabase.CreateAsset(material, MarkingMaterialPath);
            return material;
        }

        // A label printed on the mat: the surface's name, what to do next on it, and a bar.
        static GlueStatusLabel MatLabel(Transform bench, string name, string title, Vector3 place, Templates templates)
        {
            Transform found = bench.Find(name);
            GameObject label = found != null ? found.gameObject : new GameObject(name, typeof(RectTransform), typeof(Canvas));
            label.layer = templates.text.gameObject.layer;
            label.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)label.transform;
            rect.SetParent(bench, false);
            rect.sizeDelta = LabelSize;
            rect.localScale = Vector3.one * LabelScale;
            rect.localPosition = place;
            // Flat on the mat, facing up, with the top of the text away from the player.
            rect.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.back);

            Text(rect, "Name", templates, title, LabelTitleSize, new Vector2(0f, LabelTitleY), new Vector2(LabelSize.x, 44f), TextAlignmentOptions.Center);
            TMP_Text status = Text(rect, "Status", templates, "", LabelStatusSize, new Vector2(0f, LabelStatusY), new Vector2(LabelSize.x, 34f), TextAlignmentOptions.Center);
            RectTransform fill = Bar(rect, templates, new Vector2(-LabelBarWidth * .5f, LabelBarY), new Vector2(LabelBarWidth, LabelBarHeight));
            return StatusLabel(label, status, fill, LabelBarWidth);
        }

        // ---- 3. Where the parts start ----

        static void MoveParts(AssemblyStation station, Transform bench, List<string> report)
        {
            AssemblyPiece red = station.sheets[0], black = station.sheets[1];
            Vector3 onMat = bench.TransformPoint(RubberPlace);
            foreach (AssemblyPiece sheet in new[] { red, black })
            {
                sheet.transform.SetPositionAndRotation(onMat, bench.rotation);
                EditorUtility.SetDirty(sheet.transform);
            }
            black.gameObject.SetActive(false);      // the station brings it out when the black side is built

            // On a real table the parts are laid out again from this list.
            var realTable = Object.FindFirstObjectByType<RealTableStation>(FindObjectsInactive.Include);
            if (realTable == null)
            {
                report.Add("Parts: rubber sheets moved in the scene. No RealTableStation found, so no real-table layout to change.");
                return;
            }
            var spots = realTable.spots.Where(spot => spot.item != black.transform).ToList();
            SetSpot(spots, red.transform, RubberPlace, 0f);
            SetSpot(spots, station.blade.transform, BladeStart, 0f);
            realTable.spots = spots.ToArray();
            EditorUtility.SetDirty(realTable);
            report.Add($"Parts: red rubber on the rubber place, black rubber hidden until its side, bare blade at bench ({BladeStart.x:0.###}, {BladeStart.z:0.###}) on a real table. "
                       + $"{realTable.spots.Length} items in the real-table layout.");
        }

        // Gives a part a fixed place in the real-table layout (one that does not slide in on a narrow table).
        static void SetSpot(List<RealTableStation.Spot> spots, Transform item, Vector3 benchPosition, float yaw)
        {
            int index = spots.FindIndex(spot => spot.item == item);
            if (index < 0) throw new Exception("'" + item.name + "' is not in the real-table layout.");
            RealTableStation.Spot spot = spots[index];
            spot.benchPosition = benchPosition;
            spot.yaw = yaw;
            spot.column = RealTableStation.Column.Centre;
            spots[index] = spot;
        }

        // ---- 4. The roller ----

        static void ShowGlueOnRoller(List<string> report)
        {
            AssemblyTool roller = Object.FindObjectsByType<AssemblyTool>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(tool => tool.kind == AssemblyTool.ToolKind.Roller);
            Transform head = roller != null ? roller.transform.Find(RollerHeadName) : null;
            if (head == null || !head.TryGetComponent(out Renderer surface))
            {
                report.Add($"Roller: no '{RollerHeadName}' with a renderer found, so it will not show the glue it carries.");
                return;
            }
            roller.rollerSurface = surface;
            EditorUtility.SetDirty(roller);
            report.Add($"Roller: '{RollerHeadName}' turns white while it carries glue.");
        }
    }
}
