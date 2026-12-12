using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Writes the hints a new player reads in the two rooms, and makes the table tennis room the
    /// room the app starts in. Menu: MetaTT > Setup > Set Up Room Hints.
    ///
    ///  1. PlayRoom: the welcome panel's text (what to do first, the other controls, the way to the
    ///     racket workshop). The words are in PlayRoomSetup, next to the rest of that panel.
    ///  2. AssemblyRoom: the two lines at the foot of the guide panel (the room's two buttons, the
    ///     way to the table tennis room). The words are in GlueGuideSetup.
    ///  3. Build settings: PlayRoom is put first in the scene list, so the app opens there.
    ///
    /// Only texts and the scene order change: no racket, part or tool is touched, which is why this
    /// is its own menu item and not a second run of the two big room setups.
    /// Safe to run again. The result is written to ProjectNotes/room-hints-setup-report.txt.
    /// </summary>
    public static class RoomHintsSetup
    {
        const string PlayScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string AssemblyScenePath = "Assets/TableTennis/Scenes/AssemblyRoom.unity";
        const string ReportFile = "ProjectNotes/room-hints-setup-report.txt";

        [MenuItem("MetaTT/Setup/Set Up Room Hints")]
        public static void Apply()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");

                WritePlayRoomHints(report);
                WriteWorkshopHints(report);
                StartInPlayRoom(report);

                AssetDatabase.SaveAssets();
                WriteReport("APPLIED", report);
                Debug.Log("Room hints set up. Details in " + ReportFile);
            }
            catch (Exception e)
            {
                report.Add(e.ToString());
                WriteReport("FAILED", report);
                throw;
            }
        }

        static void WritePlayRoomHints(List<string> report)
        {
            Scene play = EditorSceneManager.OpenScene(PlayScenePath, OpenSceneMode.Single);
            var welcome = (RectTransform)PlayRoomSetup.SceneObject(play, PlayRoomSetup.WelcomeName);
            PlayRoomSetup.UpdateWelcomePanel(PlayRoomSetup.Only<ServingMachine>(play), welcome, report);
            Save(play);
        }

        static void WriteWorkshopHints(List<string> report)
        {
            Scene assembly = EditorSceneManager.OpenScene(AssemblyScenePath, OpenSceneMode.Single);
            AssemblyStation station = PlayRoomSetup.Only<AssemblyStation>(assembly);
            if (station.stepLabel == null) throw new Exception("The AssemblyStation in " + AssemblyScenePath + " has no step label, so its guide panel cannot be found.");
            Transform panel = station.stepLabel.transform.parent;
            if (!GlueGuideSetup.WriteControlReminder(panel)) throw new Exception("'" + panel.name + "' has no text called 'Control reminder'.");
            report.Add($"'{panel.name}': the foot of the panel names GRIP and TRIGGER and the way to the table tennis room (two lines).");
            Save(assembly);
        }

        // The build takes its scenes from this list, in this order, and the app opens the first one.
        static void StartInPlayRoom(List<string> report)
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            int play = scenes.FindIndex(scene => scene.path == PlayScenePath);
            if (play < 0) throw new Exception(PlayScenePath + " is not in the build's scene list (File > Build Profiles > Scene List).");
            if (play > 0)
            {
                EditorBuildSettingsScene playRoom = scenes[play];
                scenes.RemoveAt(play);
                scenes.Insert(0, playRoom);
            }
            scenes[0].enabled = true;
            EditorBuildSettings.scenes = scenes.ToArray();
            report.Add("Build scene list: " + string.Join(", ", scenes.Select(scene => Path.GetFileNameWithoutExtension(scene.path) + (scene.enabled ? "" : " (off)"))) + ". The app starts in the first.");
        }

        static void Save(Scene scene)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + scene.path + ".");
        }

        static void WriteReport(string result, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
            File.WriteAllLines(ReportFile, new[] { result, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }.Concat(lines));
        }
    }
}
