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
    /// Takes the imported practice paddle out of the project. Menu: MetaTT > Setup > Remove Old Practice Paddle.
    ///
    /// The paddle came with a course asset pack and was only left, switched off, on the play room's
    /// far stand: the rackets played with are the project's own. Its licence does not suit a
    /// public repository, so this removes both
    ///   - the object "Practice racket - existing asset" from PlayRoom (with the grip added to it), and
    ///   - the folder Assets/TableTennis/Imported/Paddle (model, material, texture, prefab, licence text).
    /// It refuses to delete the folder while anything else in the project still uses a file from it.
    /// Safe to run again. The result is written to ProjectNotes/old-paddle-removal-report.txt.
    /// </summary>
    public static class OldPaddleRemoval
    {
        const string PlayScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string PaddleName = "Practice racket - existing asset";
        const string PaddleFolder = "Assets/TableTennis/Imported/Paddle";
        const string ReportFile = "ProjectNotes/old-paddle-removal-report.txt";

        [MenuItem("MetaTT/Setup/Remove Old Practice Paddle")]
        public static void Apply()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                RemoveFromPlayRoom(report);
                DeleteFolder(report);
                AssetDatabase.SaveAssets();
                WriteReport("APPLIED", report);
                Debug.Log("Old practice paddle removed. Details in " + ReportFile);
            }
            catch (Exception e)
            {
                report.Add(e.ToString());
                WriteReport("FAILED", report);
                throw;
            }
        }

        static void RemoveFromPlayRoom(List<string> report)
        {
            Scene play = EditorSceneManager.OpenScene(PlayScenePath, OpenSceneMode.Single);
            Transform paddle = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(item => item.gameObject.scene == play && item.name == PaddleName);
            if (paddle == null)
            {
                report.Add($"'{PaddleName}': not in the scene.");
                return;
            }
            string parent = paddle.parent != null ? paddle.parent.name : "(scene root)";
            UnityEngine.Object.DestroyImmediate(paddle.gameObject);
            EditorSceneManager.MarkSceneDirty(play);
            if (!EditorSceneManager.SaveScene(play)) throw new Exception("Could not save " + PlayScenePath + ".");
            report.Add($"'{PaddleName}': removed from under '{parent}'.");
        }

        static void DeleteFolder(List<string> report)
        {
            if (!AssetDatabase.IsValidFolder(PaddleFolder))
            {
                report.Add(PaddleFolder + ": not in the project.");
                return;
            }
            string[] users = StillUsedBy();
            if (users.Length > 0) throw new Exception(PaddleFolder + " is still used by: " + string.Join(", ", users) + ". Nothing was deleted.");
            if (!AssetDatabase.DeleteAsset(PaddleFolder)) throw new Exception("Unity could not delete " + PaddleFolder + ".");
            report.Add(PaddleFolder + ": deleted.");
        }

        // Scenes, prefabs and materials outside the folder that depend on a file inside it.
        static string[] StillUsedBy()
        {
            string inside = PaddleFolder + "/";
            return AssetDatabase.FindAssets("t:Scene t:Prefab t:Material", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !path.StartsWith(inside))
                .Where(path => AssetDatabase.GetDependencies(path, true).Any(dependency => dependency.StartsWith(inside)))
                .ToArray();
        }

        static void WriteReport(string result, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
            File.WriteAllLines(ReportFile, new[] { result, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }.Concat(lines));
        }
    }
}
