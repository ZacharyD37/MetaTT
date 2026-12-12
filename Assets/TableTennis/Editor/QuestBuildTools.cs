using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Builds the Quest APK from the "Meta Quest" build profile and puts it on a connected headset.
    /// Use the MetaTT > Quest menu, or write one word (build, run, build-and-run, log, refresh) into
    /// ProjectNotes/quest-build-command.txt: the open Editor picks it up within a second. Progress and
    /// the result go to ProjectNotes/quest-build-status.txt, so a build can be started and followed
    /// from outside the Editor. "log" saves the headset's Unity log lines to ProjectNotes/quest-logcat.txt.
    /// "refresh" only imports files changed on disk and compiles. "menu " followed by a menu path
    /// (for example "menu MetaTT/Models/Import Blade Model") does the same and then runs that menu item.
    /// Before files are imported the open scenes are closed, and they are opened again afterwards:
    /// a scene file that changed on disk while it was open would otherwise stop the Editor with a
    /// "modified externally" question that nobody is there to answer.
    /// Same idea as the midterm's QuestBuildTools.
    /// </summary>
    [InitializeOnLoad]
    public static class QuestBuildTools
    {
        public const string ProductName = "MetaTT";
        const string ProfilePath = "Assets/Settings/Build Profiles/Meta Quest.asset";
        const string ApkPath = "Builds/Quest/MetaTT.apk";
        const string CommandFile = "ProjectNotes/quest-build-command.txt";
        const string StatusFile = "ProjectNotes/quest-build-status.txt";
        const string ReportFile = "ProjectNotes/quest-build-report.txt";
        const string LogFile = "ProjectNotes/quest-logcat.txt";
        const string SwitchAttemptsKey = "MetaTT.QuestBuild.SwitchAttempts";
        const string MenuPrefix = "menu ";
        const string PreparedKey = "MetaTT.QuestBuild.Prepared";
        const string OpenScenesKey = "MetaTT.QuestBuild.OpenScenes";
        static double nextPoll;

        static QuestBuildTools() { EditorApplication.update += Poll; }

        [MenuItem("MetaTT/Quest/Build APK")]
        public static void MenuBuild() => Request("build");
        [MenuItem("MetaTT/Quest/Build and Run on Headset")]
        public static void MenuBuildAndRun() => Request("build-and-run");
        [MenuItem("MetaTT/Quest/Run Last Build on Headset")]
        public static void MenuRun() => Request("run");
        [MenuItem("MetaTT/Quest/Save Headset Log")]
        public static void MenuLog() => Request("log");

        static void Request(string command) => File.WriteAllText(CommandFile, command);

        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer
                || EditorApplication.timeSinceStartup < nextPoll) return;
            nextPoll = EditorApplication.timeSinceStartup + 1;
            if (!File.Exists(CommandFile)) return;
            string command = File.ReadAllText(CommandFile).Trim();
            try
            {
                bool runsMenuItem = command.StartsWith(MenuPrefix);
                if (command != "build" && command != "run" && command != "build-and-run" && command != "log" && command != "refresh" && !runsMenuItem)
                    throw new Exception("Unknown command '" + command + "'. Use build, run, build-and-run, log, refresh or menu <path>.");
                if (command == "log")
                {
                    File.Delete(CommandFile);
                    SaveHeadsetLog();
                    return;
                }
                if (command == "run")
                {
                    File.Delete(CommandFile);
                    InstallAndLaunch();
                    return;
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    // Nothing can be imported or built in Play mode. Leave it and come back on the next poll.
                    EditorApplication.ExitPlaymode();
                    return;
                }
                if (!SessionState.GetBool(PreparedKey, false))
                {
                    // Take in files changed on disk while the Editor was in the background, so the build
                    // is of what is on disk. Changed scripts compile now; the poll waits for that (see
                    // the top of this method) and carries on from here afterwards.
                    CloseOpenScenes();
                    SessionState.SetBool(PreparedKey, true);
                    WriteStatus("REFRESHING", "Importing files changed on disk.");
                    AssetDatabase.Refresh();
                    return;
                }
                if (EditorUtility.scriptCompilationFailed)
                    throw new Exception("The scripts have compile errors. See the Unity Console.");
                if (command == "refresh")
                {
                    File.Delete(CommandFile);
                    Finish();
                    WriteStatus("REFRESHED", "Files imported and scripts compiled at " + DateTime.Now.ToString("HH:mm:ss"));
                    return;
                }
                if (runsMenuItem)
                {
                    File.Delete(CommandFile);
                    string item = command.Substring(MenuPrefix.Length).Trim();
                    bool found = EditorApplication.ExecuteMenuItem(item);
                    Finish();
                    if (!found) throw new Exception("There is no menu item '" + item + "'.");
                    WriteStatus("DONE", "Ran menu item: " + item, "at " + DateTime.Now.ToString("HH:mm:ss"));
                    return;
                }
                if (!UseQuestProfile()) return;   // platform switch started; the command file stays
                File.Delete(CommandFile);
                Build();
                if (command == "build-and-run") InstallAndLaunch();
                Finish();
            }
            catch (Exception e)
            {
                if (File.Exists(CommandFile)) File.Delete(CommandFile);
                try { Finish(); } catch (Exception restore) { Debug.LogException(restore); }
                WriteStatus("FAILED", e.ToString());
                Debug.LogException(e);
            }
        }

        // Saves what is open, remembers which scenes they were, and leaves an empty scene open.
        static void CloseOpenScenes()
        {
            if (!EditorSceneManager.SaveOpenScenes()) throw new Exception("Could not save the open scene.");
            var paths = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                string path = SceneManager.GetSceneAt(i).path;
                if (!string.IsNullOrEmpty(path)) paths.Add(path);
            }
            SessionState.SetString(OpenScenesKey, string.Join("\n", paths));
            if (paths.Count > 0) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // Opens the scenes CloseOpenScenes put away, now as they are on disk, and forgets the command's state.
        static void Finish()
        {
            string remembered = SessionState.GetString(OpenScenesKey, "");
            SessionState.EraseString(OpenScenesKey);
            SessionState.EraseBool(PreparedKey);
            SessionState.EraseInt(SwitchAttemptsKey);
            bool first = true;
            foreach (string path in remembered.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!File.Exists(path)) continue;
                EditorSceneManager.OpenScene(path, first ? OpenSceneMode.Single : OpenSceneMode.Additive);
                first = false;
            }
        }

        static BuildProfile LoadProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(ProfilePath);
            if (profile == null) throw new Exception("Build profile not found: " + ProfilePath);
            return profile;
        }

        // Returns true when "Meta Quest" is the active build profile. Otherwise starts the switch
        // (Android re-import and a script reload) and returns false; the poll carries on afterwards.
        static bool UseQuestProfile()
        {
            BuildProfile profile = LoadProfile();
            if (BuildProfile.GetActiveBuildProfile() == profile) return true;
            int attempts = SessionState.GetInt(SwitchAttemptsKey, 0);
            if (attempts >= 2) throw new Exception("Could not make 'Meta Quest' the active build profile.");
            SessionState.SetInt(SwitchAttemptsKey, attempts + 1);
            WriteStatus("SWITCHING", "Making 'Meta Quest' (Android) the active build profile. Assets are re-imported for Android.");
            BuildProfile.SetActiveBuildProfile(profile);
            return false;
        }

        // The app's name. A build profile with its own player settings answers PlayerSettings.* itself,
        // so the project-wide value is written through its serialized object as well.
        static void ApplyProductName()
        {
            foreach (UnityEngine.Object settings in AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset"))
            {
                var serialized = new SerializedObject(settings);
                SerializedProperty name = serialized.FindProperty("productName");
                if (name == null || name.stringValue == ProductName) continue;
                name.stringValue = ProductName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            if (PlayerSettings.productName != ProductName) PlayerSettings.productName = ProductName;
            AssetDatabase.SaveAssets();
        }

        static void Build()
        {
            BuildProfile profile = LoadProfile();
            ApplyProductName();
            Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            EditorUserBuildSettings.connectProfiler = false;
            EditorUserBuildSettings.allowDebugging = false;
            WriteStatus("BUILDING", "Started " + DateTime.Now.ToString("HH:mm:ss") + "  ->  " + ApkPath,
                "Product: " + PlayerSettings.productName + "   Id: " + PlayerSettings.applicationIdentifier);

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
            {
                buildProfile = profile,
                locationPathName = ApkPath,
                options = BuildOptions.CompressWithLz4
            });

            BuildSummary summary = report.summary;
            var lines = new List<string>
            {
                "Product: " + PlayerSettings.productName + "   Id: " + PlayerSettings.applicationIdentifier,
                "APK: " + Path.GetFullPath(ApkPath),
                "APK size: " + (new FileInfo(ApkPath).Length / (1024f * 1024f)).ToString("0.0") + " MB",
                "Duration: " + summary.totalTime,
                "Errors: " + summary.totalErrors + "   Warnings: " + summary.totalWarnings
            };
            foreach (BuildStep step in report.steps)
                foreach (BuildStepMessage message in step.messages)
                    if (message.type == LogType.Error || message.type == LogType.Exception) lines.Add("ERROR: " + message.content);
            var reportLines = new List<string> { summary.result.ToString() };
            reportLines.AddRange(lines);
            File.WriteAllLines(ReportFile, reportLines);
            if (summary.result != BuildResult.Succeeded)
                throw new Exception("Quest build " + summary.result + ". See " + ReportFile + Environment.NewLine + string.Join(Environment.NewLine, lines));
            WriteStatus("BUILT", lines.ToArray());
        }

        // ---- headset -------------------------------------------------------------------------------

        static void InstallAndLaunch()
        {
            if (!File.Exists(ApkPath)) throw new Exception("No APK at " + ApkPath + ". Build first.");
            string adb = FindAdb();
            string headset = FirstHeadset(adb);
            string serial = "-s " + headset + " ";
            WriteStatus("INSTALLING", "Headset: " + headset, "APK: " + Path.GetFullPath(ApkPath));
            string install = Adb(adb, serial + "install -r \"" + Path.GetFullPath(ApkPath) + "\"", 300000);
            if (!install.Contains("Success")) throw new Exception("adb install did not report success:" + Environment.NewLine + install);

            // Start this run with an empty, larger headset log: the Quest writes a few hundred lines a
            // second, and the default buffer only keeps about the last half minute of them.
            Adb(adb, serial + "logcat -G 16M", 20000);
            Adb(adb, serial + "logcat -c", 20000);

            string id = PlayerSettings.applicationIdentifier;
            string launch = Adb(adb, serial + "shell monkey -p " + id + " -c android.intent.category.LAUNCHER 1", 30000);
            WriteStatus("RUNNING", "Headset: " + headset, "Installed and started " + id,
                launch.Contains("Events injected: 1") ? "Launch request accepted by the headset." : launch.Trim());
        }

        // The serial number of the first headset adb can talk to.
        static string FirstHeadset(string adb)
        {
            string devices = Adb(adb, "devices", 20000);
            foreach (string line in devices.Split('\n'))
            {
                string[] parts = line.Trim().Split('\t');
                if (parts.Length == 2 && parts[1] == "device") return parts[0];
            }
            throw new Exception("No headset is ready for adb. Connect the Quest by USB, put it on and allow USB debugging."
                + Environment.NewLine + devices);
        }

        // What the app's Unity player wrote on the headset since it was last started from here:
        // Debug.Log lines, warnings and exceptions, plus Android's own crash reports.
        static void SaveHeadsetLog()
        {
            string adb = FindAdb();
            string headset = FirstHeadset(adb);
            string log = Adb(adb, "-s " + headset + " logcat -d -v time -s Unity:V AndroidRuntime:E DEBUG:I", 90000);
            File.WriteAllText(LogFile, log);
            WriteStatus("LOG", "Headset: " + headset, "Saved " + log.Split('\n').Length + " lines to " + LogFile);
        }

        static string FindAdb()
        {
            var candidates = new List<string>
            {
                Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"),
                Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
            };
            foreach (string variable in new[] { "ANDROID_SDK_ROOT", "ANDROID_HOME" })
            {
                string root = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrEmpty(root)) candidates.Add(Path.Combine(root, "platform-tools/adb.exe"));
            }
            foreach (string path in candidates) if (File.Exists(path)) return path;
            throw new Exception("adb not found. Looked in:" + Environment.NewLine + string.Join(Environment.NewLine, candidates));
        }

        static string Adb(string adb, string arguments, int timeoutMilliseconds)
        {
            var info = new ProcessStartInfo(adb, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (Process process = Process.Start(info))
            {
                // Read both streams without blocking on either: adb install can fill a pipe.
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeoutMilliseconds))
                {
                    try { process.Kill(); } catch (InvalidOperationException) { }
                    throw new Exception("adb " + arguments + " timed out.");
                }
                return output.Result + error.Result;
            }
        }

        static void WriteStatus(string state, params string[] details)
        {
            var lines = new List<string> { state };
            lines.AddRange(details);
            File.WriteAllLines(StatusFile, lines);
        }
    }

}
