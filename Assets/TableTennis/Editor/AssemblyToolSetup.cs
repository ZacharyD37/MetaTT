using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Oculus.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Changes to the AssemblyRoom scene for the squeeze-and-spread glue step.
    /// Menu: MetaTT > Setup > Set Up Assembly Tools.
    ///
    ///  1. Removes the handheld inspection light and its label (not part of this project), and the
    ///     script and materials only it used.
    ///  2. Gives the glue bottle, the roller and the knife a ControllerAlignedGrip, so that each one
    ///     points where the controller points while it is held.
    ///  3. Gives the glue bottle the line that draws its stream of glue.
    /// Safe to run again: it skips what is already there, and it never overwrites the grip numbers of a
    /// tool that already has a ControllerAlignedGrip (tune those in the Inspector).
    ///
    /// Menu: MetaTT > Setup > Reset Tool Grips To Defaults does the same and also puts the grip numbers
    /// in this file back on all three tools, replacing whatever was set in the Inspector.
    /// The result of either is written to ProjectNotes/assembly-tool-setup-report.txt.
    /// </summary>
    public static class AssemblyToolSetup
    {
        // ---- Where things are ----
        const string ScenePath = "Assets/TableTennis/Scenes/AssemblyRoom.unity";
        const string OtherScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string ReportFile = "ProjectNotes/assembly-tool-setup-report.txt";
        const string StreamMaterialPath = "Assets/TableTennis/Materials/Glue stream.mat";
        const string UnlitShader = "Universal Render Pipeline/Unlit";

        // ---- The inspection light ----
        static readonly string[] LightObjects = { "Handheld inspection light", "Inspection light instructions" };
        static readonly string[] LightAssets =
        {
            "Assets/TableTennis/Runtime/HandheldInspectionLight.cs",
            "Assets/TableTennis/Materials/Inspection light lens.mat",
            "Assets/TableTennis/Materials/Inspection light orange.mat",
        };

        // ---- How each tool sits in the controller ----
        // offset: where the tool's grip pose sits, in metres from the controller (x right, y up, z forward).
        // turn:   extra turn in degrees (x tips the tool's front down, so a negative x tips it up).
        // The knife and the roller already have a grip child whose forward axis runs along the handle to
        // the working end; it lies a little behind the middle of the handle, so a small negative z puts
        // the middle of the handle in the hand. The bottle gets a grip child part-way up, looking out
        // along the nozzle; turned 60 degrees up it stands in the fist like a bottle, nozzle at the thumb end.
        const string HandleGripName = "Natural handle grip";
        const string BottleGripName = "Controller grip pose";
        static readonly Vector3 KnifeOffset = new Vector3(0f, 0f, -.015f);
        static readonly Vector3 RollerOffset = new Vector3(0f, 0f, -.01f);
        static readonly Vector3 BottleOffset = new Vector3(0f, -.013f, -.008f);
        static readonly Vector3 BottleTurn = new Vector3(-60f, 0f, 0f);
        static readonly Vector3 BottleGripPosition = new Vector3(0f, .06f, 0f);

        // ---- The stream of glue ----
        const string StreamName = "Glue stream";
        const float StreamWidthAtNozzle = .003f, StreamWidthAtEnd = .0045f;     // metres
        static readonly Color GlueColour = new Color(.97f, .96f, .92f);

        // ---- Entry points ----

        [MenuItem("MetaTT/Setup/Set Up Assembly Tools")]
        public static void Apply() => Run("APPLIED", resetGrips: false);

        [MenuItem("MetaTT/Setup/Reset Tool Grips To Defaults")]
        public static void ResetGrips() => Run("GRIPS RESET", resetGrips: true);

        static void Run(string result, bool resetGrips)
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

                RemoveInspectionLight(report);
                AssemblyTool bottle = FindTool(AssemblyTool.ToolKind.Glue);
                AssemblyTool roller = FindTool(AssemblyTool.ToolKind.Roller);
                AssemblyTool knife = FindTool(AssemblyTool.ToolKind.Trimmer);
                SeatInController(knife, Child(knife.transform, HandleGripName), KnifeOffset, Vector3.zero, resetGrips, report);
                SeatInController(roller, Child(roller.transform, HandleGripName), RollerOffset, Vector3.zero, resetGrips, report);
                SeatInController(bottle, BottleGrip(bottle.transform), BottleOffset, BottleTurn, resetGrips, report);
                CheckRollerHead(roller, report);
                AddGlueStream(bottle, report);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + ScenePath + ".");
                DeleteUnusedLightAssets(report);
                AssetDatabase.SaveAssets();
                WriteReport(result, report);
                Debug.Log("Assembly tools set up. Details in " + ReportFile);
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

        // ---- Finding things in the scene ----

        static AssemblyTool FindTool(AssemblyTool.ToolKind kind)
        {
            AssemblyTool[] found = Object.FindObjectsByType<AssemblyTool>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(tool => tool.kind == kind).ToArray();
            if (found.Length != 1) throw new Exception($"Expected one {kind} tool in {ScenePath}, found {found.Length}.");
            return found[0];
        }

        static Transform Child(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child == null) throw new Exception("'" + parent.name + "' has no child called '" + name + "'.");
            return child;
        }

        // ---- 1. The inspection light ----

        static void RemoveInspectionLight(List<string> report)
        {
            GameObject[] found = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(item => LightObjects.Contains(item.name)).Select(item => item.gameObject).ToArray();
            foreach (GameObject item in found) Object.DestroyImmediate(item);
            report.Add(found.Length == 0 ? "Inspection light: already gone." : $"Inspection light: removed {found.Length} objects.");

            // The real-table placement lists the light among the things it moves; drop the emptied entries.
            var realTable = Object.FindFirstObjectByType<RealTableStation>(FindObjectsInactive.Include);
            if (realTable == null) return;
            int before = realTable.spots.Length + realTable.benchOnly.Length;
            realTable.spots = realTable.spots.Where(spot => spot.item != null).ToArray();
            realTable.benchOnly = realTable.benchOnly.Where(item => item != null).ToArray();
            EditorUtility.SetDirty(realTable);
            report.Add($"Real-table placement: dropped {before - realTable.spots.Length - realTable.benchOnly.Length} emptied entries, "
                       + $"{realTable.spots.Length} items still placed.");
        }

        // Deletes the light's own script and materials, unless a scene turns out to still use one.
        static void DeleteUnusedLightAssets(List<string> report)
        {
            var stillUsed = new HashSet<string>(AssetDatabase.GetDependencies(new[] { ScenePath, OtherScenePath }, true));
            foreach (string path in LightAssets)
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) == null) continue;
                if (stillUsed.Contains(path)) report.Add("Kept (a scene still uses it): " + path);
                else if (AssetDatabase.DeleteAsset(path)) report.Add("Deleted: " + path);
                else report.Add("Could not delete: " + path);
            }
        }

        // ---- 2. Tools that point where the controller points ----

        // reset: also replace the numbers of a tool that already has a grip.
        static void SeatInController(AssemblyTool tool, Transform gripPose, Vector3 offset, Vector3 turn, bool reset, List<string> report)
        {
            // ControllerAlignedGrip works through the tool's own Grabbable; Unity would silently add a second one.
            if (!tool.TryGetComponent(out Grabbable _)) throw new Exception("'" + tool.name + "' has no Grabbable on its root object.");
            bool isNew = !tool.TryGetComponent(out ControllerAlignedGrip grip);
            if (!isNew && !reset)
            {
                report.Add($"{tool.name}: already has a controller grip (offset {Millimetres(grip.offsetInController)}, turn {grip.turnInController}); left as it is.");
                return;
            }
            string before = isNew ? "" : $" Was: offset {Millimetres(grip.offsetInController)}, turn {grip.turnInController}.";
            if (isNew) grip = tool.gameObject.AddComponent<ControllerAlignedGrip>();
            grip.gripPose = gripPose;
            grip.offsetInController = offset;
            grip.turnInController = turn;
            EditorUtility.SetDirty(grip);
            report.Add($"{tool.name}: controller grip {(isNew ? "added" : "reset")} (grip pose '{gripPose.name}', offset {Millimetres(offset)}, turn {turn}).{before}");
        }

        // Vector3's own text rounds to centimetres, which hides the differences that matter here.
        static string Millimetres(Vector3 metres) => $"({metres.x * 1000:0}, {metres.y * 1000:0}, {metres.z * 1000:0}) mm";

        static Transform BottleGrip(Transform bottle)
        {
            Transform grip = bottle.Find(BottleGripName);
            if (grip != null) return grip;
            grip = new GameObject(BottleGripName).transform;
            grip.SetParent(bottle, false);
            grip.localPosition = BottleGripPosition;
            // The bottle stands along its y axis with the nozzle on top: look out along the nozzle.
            grip.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.back);
            return grip;
        }

        // The roller spreads glue with its head, which it reads from its CapsuleCollider.
        static void CheckRollerHead(AssemblyTool roller, List<string> report)
        {
            if (!roller.TryGetComponent(out CapsuleCollider head)) throw new Exception("'" + roller.name + "' has no CapsuleCollider for its head.");
            report.Add($"{roller.name}: head is {head.height * 100:0.#} cm long, {head.radius * 200:0.#} cm across.");
        }

        // ---- 3. The stream of glue ----

        static void AddGlueStream(AssemblyTool bottle, List<string> report)
        {
            Transform existing = bottle.transform.Find(StreamName);
            LineRenderer line = existing != null ? existing.GetComponent<LineRenderer>() : null;
            if (line == null)
            {
                var holder = new GameObject(StreamName);
                holder.transform.SetParent(bottle.transform, false);
                line = holder.AddComponent<LineRenderer>();
            }
            line.useWorldSpace = true;          // AssemblyTool gives it world-space points along the falling glue
            line.positionCount = 0;
            line.enabled = false;               // shown only while glue flows
            line.startWidth = StreamWidthAtNozzle;
            line.endWidth = StreamWidthAtEnd;
            line.numCapVertices = 4;
            line.numCornerVertices = 2;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = StreamMaterial();
            bottle.stream = line;
            EditorUtility.SetDirty(line);
            EditorUtility.SetDirty(bottle);
            report.Add($"{bottle.name}: glue stream {(existing != null ? "updated" : "added")}.");
        }

        static Material StreamMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(StreamMaterialPath);
            if (material != null) return material;
            Shader shader = Shader.Find(UnlitShader);
            if (shader == null) throw new Exception("Shader not found: " + UnlitShader);
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(StreamMaterialPath) };
            material.SetColor("_BaseColor", GlueColour);
            AssetDatabase.CreateAsset(material, StreamMaterialPath);
            return material;
        }
    }
}
