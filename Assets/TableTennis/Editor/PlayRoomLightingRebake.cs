using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Bakes the play room's lighting again. Menu: MetaTT > Setup > Rebake Play Room Lighting.
    ///
    /// The room came from the midterm together with its baked lightmap. The racket workbench that
    /// stood in it was taken out for the final (assembly has its own room now), but its shadow was
    /// still in the lightmap. Baking again with what is in the scene today removes it.
    ///
    /// The scene's own lighting settings are used (Assets/TableTennis/Settings/Table Tennis
    /// Lighting), so nothing else about the look is meant to change. The bake runs to its end
    /// before this menu item returns: the Editor does not respond for a few minutes.
    /// The result is written to ProjectNotes/play-room-rebake-report.txt.
    /// </summary>
    public static class PlayRoomLightingRebake
    {
        const string PlayScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string ReportFile = "ProjectNotes/play-room-rebake-report.txt";

        [MenuItem("MetaTT/Setup/Rebake Play Room Lighting")]
        public static void Apply()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                Scene play = EditorSceneManager.OpenScene(PlayScenePath, OpenSceneMode.Single);
                Describe(play, report);

                var watch = Stopwatch.StartNew();
                if (!Lightmapping.Bake()) throw new Exception("The bake did not finish (cancelled or failed). See the Unity Console.");
                report.Add($"Baked in {watch.Elapsed.TotalSeconds:0} s. Lightmaps: "
                           + string.Join(", ", LightmapSettings.lightmaps.Select(map => map.lightmapColor == null ? "none" : $"{map.lightmapColor.width} x {map.lightmapColor.height}")) + ".");

                EditorSceneManager.MarkSceneDirty(play);
                if (!EditorSceneManager.SaveScene(play)) throw new Exception("Could not save " + PlayScenePath + ".");
                AssetDatabase.SaveAssets();
                WriteReport("APPLIED", report);
                Debug.Log("Play room lighting baked again. Details in " + ReportFile);
            }
            catch (Exception e)
            {
                report.Add(e.ToString());
                WriteReport("FAILED", report);
                throw;
            }
        }

        // What goes into the bake: the settings, the objects marked as contributing to it, and the lights by kind.
        static void Describe(Scene play, List<string> report)
        {
            report.Add(Lightmapping.TryGetLightingSettings(out LightingSettings settings)
                ? $"Lighting settings: '{settings.name}'."
                : "The scene has no lighting settings asset: Unity's defaults are used.");
            int contributing = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Count(renderer => renderer.gameObject.scene == play
                                   && GameObjectUtility.GetStaticEditorFlags(renderer.gameObject).HasFlag(StaticEditorFlags.ContributeGI));
            report.Add($"Active renderers that contribute to the bake: {contributing}.");
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(light => light.gameObject.scene == play).ToArray();
            report.Add("Active lights: " + string.Join(", ", lights.GroupBy(light => light.lightmapBakeType).Select(kind => $"{kind.Count()} {kind.Key}")) + ".");
        }

        static void WriteReport(string result, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
            File.WriteAllLines(ReportFile, new[] { result, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }.Concat(lines));
        }
    }
}
