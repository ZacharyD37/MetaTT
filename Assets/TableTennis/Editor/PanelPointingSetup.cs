using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Oculus.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Makes the play room's panels answer to pointing: aim a controller at a panel and pull the
    /// trigger. Menu: MetaTT > Setup > Set Up Panel Pointing.
    ///
    /// It does what the Interaction SDK's own quick action "Add Ray Interaction to Canvas" does, for
    /// the two panels that have something to press (the welcome panel's OK button, and the serving
    /// machine's buttons and sliders):
    ///
    ///  1. A GraphicRaycaster on the canvas, so uGUI can find the button or slider under a point.
    ///  2. A copy of the SDK's ray template under the canvas: a surface as large as the canvas for
    ///     the rig's pointers to hit (RayInteractable), and a PointableCanvas that passes the hits on.
    ///  3. A PointableCanvasModule on the scene's EventSystem, which turns the hits into uGUI
    ///     clicks and drags. The buttons' own click actions (set up for the midterm) do the rest.
    ///
    /// The rig (OVRComprehensiveInteractionRig) already carries a pointer on each controller and
    /// hand, so nothing is added to it. The other panels only show information; they are not touched.
    /// It also adds FreeHandPointing next to the room's other controls.
    /// The controller buttons keep working as before. Safe to run again.
    /// The result is written to ProjectNotes/panel-pointing-setup-report.txt.
    /// </summary>
    public static class PanelPointingSetup
    {
        const string PlayScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string ReportFile = "ProjectNotes/panel-pointing-setup-report.txt";
        static readonly string[] PanelNames = { "Welcome panel", "Serving machine controls" };
        // Interaction SDK 209: Editor/QuickActions/Templates/Template_RayInteraction.prefab, the
        // prefab its quick action copies. The copy in the scene is a plain object, not a prefab link.
        const string RayTemplateGuid = "8369d93f7b6b99742bbea0649a41b7b1";
        const string RayObjectName = "ISDK_RayCanvasInteraction";       // the name the quick action gives it

        [MenuItem("MetaTT/Setup/Set Up Panel Pointing")]
        public static void Apply()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                Scene play = EditorSceneManager.OpenScene(PlayScenePath, OpenSceneMode.Single);

                AddCanvasModule(play, report);
                foreach (string panelName in PanelNames) MakePointable(FindPanel(play, panelName), report);
                AddFreeHandPointing(play, report);

                EditorSceneManager.MarkSceneDirty(play);
                if (!EditorSceneManager.SaveScene(play)) throw new Exception("Could not save " + PlayScenePath + ".");
                WriteReport("APPLIED", report);
                Debug.Log("Panel pointing set up. Details in " + ReportFile);
            }
            catch (Exception e)
            {
                report.Add(e.ToString());
                WriteReport("FAILED", report);
                throw;
            }
        }

        // ---- The scene's EventSystem ----

        static void AddCanvasModule(Scene play, List<string> report)
        {
            if (InScene<PointableCanvasModule>(play).Any())
            {
                report.Add("PointableCanvasModule: already in the scene.");
                return;
            }
            EventSystem events = InScene<EventSystem>(play).FirstOrDefault();
            if (events == null)
            {
                events = new GameObject("EventSystem").AddComponent<EventSystem>();
                report.Add("EventSystem: the scene had none, added one.");
            }
            // Added in the Editor, the module starts in its exclusive mode (it switches other input
            // modules on the EventSystem off). This scene has no other module.
            events.gameObject.AddComponent<PointableCanvasModule>();
            report.Add($"PointableCanvasModule: added to '{events.name}'. Other input modules on it: "
                       + (events.GetComponents<BaseInputModule>().Length - 1) + ".");
        }

        // ---- One panel ----

        static Canvas FindPanel(Scene play, string panelName)
        {
            Canvas[] found = InScene<Canvas>(play).Where(canvas => canvas.name == panelName).ToArray();
            if (found.Length != 1) throw new Exception($"Expected one canvas called '{panelName}' in {PlayScenePath}, found {found.Length}.");
            if (found[0].renderMode != RenderMode.WorldSpace) throw new Exception($"'{panelName}' is not a world-space canvas.");
            return found[0];
        }

        static void MakePointable(Canvas panel, List<string> report)
        {
            if (panel.GetComponent<GraphicRaycaster>() == null) panel.gameObject.AddComponent<GraphicRaycaster>();

            PointableCanvas pointable = panel.GetComponentsInChildren<PointableCanvas>(true).FirstOrDefault(each => each.Canvas == panel);
            bool added = pointable == null;
            if (added) pointable = AddRayTemplate(panel);

            int pressable = panel.GetComponentsInChildren<Selectable>(true).Length;
            report.Add($"'{panel.name}': {(added ? "ray surface added" : "ray surface already there")} ('{pointable.name}'), "
                       + $"GraphicRaycaster on the canvas, {pressable} buttons and sliders on it.");
        }

        static PointableCanvas AddRayTemplate(Canvas panel)
        {
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(RayTemplateGuid));
            if (template == null) throw new Exception("The Interaction SDK's ray template was not found (guid " + RayTemplateGuid + "). Is this still SDK version 209?");

            GameObject copy = UnityEngine.Object.Instantiate(template, panel.transform, false);
            copy.name = RayObjectName;
            // Stretched over the whole canvas, as the quick action leaves it: the template's surface takes its size from this rectangle.
            var rect = (RectTransform)copy.transform;
            rect.localPosition = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = Vector2.zero;

            PointableCanvas pointable = copy.GetComponent<PointableCanvas>();
            if (pointable == null || copy.GetComponent<RayInteractable>() == null)
                throw new Exception("The Interaction SDK's ray template is not built as expected (no PointableCanvas or RayInteractable on its root).");
            pointable.InjectCanvas(panel);
            EditorUtility.SetDirty(pointable);
            return pointable;
        }

        // ---- The racket hand does not point ----

        static void AddFreeHandPointing(Scene play, List<string> report)
        {
            if (InScene<FreeHandPointing>(play).Any())
            {
                report.Add("FreeHandPointing: already in the scene.");
                return;
            }
            // Next to the room's other controller handling, on an object that is always active.
            ServingMachineButtons controls = InScene<ServingMachineButtons>(play).FirstOrDefault();
            if (controls == null) throw new Exception("No ServingMachineButtons in the scene: run MetaTT > Setup > Set Up Play Room first.");
            controls.gameObject.AddComponent<FreeHandPointing>();
            report.Add($"FreeHandPointing: added to '{controls.name}'.");
        }

        // ---- Helpers ----

        static IEnumerable<T> InScene<T>(Scene scene) where T : Component
            => UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(each => each.gameObject.scene == scene);

        static void WriteReport(string result, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
            File.WriteAllLines(ReportFile, new[] { result, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }.Concat(lines));
        }
    }
}
