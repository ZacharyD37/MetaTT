using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Brings the second blade (a Xiom Aigis AL) into the project, as a second blade to choose from at
    /// the assembly station. Menu: MetaTT > Models > Import Second Blade.
    ///
    /// Reads Tools/BladeModel/out/aigis_blade.json (written by Tools/BladeModel/build_blade.py) and
    ///  1. saves its plate and handle meshes and makes its materials, in Assets/TableTennis/Models/Blade;
    ///  2. in AssemblyRoom, makes the second blade as a copy of the first one (same parts, grab setup
    ///     and scripts) and gives the copy its own meshes, materials and handle collider;
    ///  3. tells the AssemblyStation about it, and lays both blades out side by side behind the jig.
    /// The two blades share the head outline, so the rubbers, the glue area and the trim marks fit both.
    /// Safe to run again. The result is written to ProjectNotes/second-blade-import-report.txt.
    /// </summary>
    public static class SecondBladeImporter
    {
        // ---- Where things are ----
        const string ModelFile = "Tools/BladeModel/out/aigis_blade.json";
        const string ReportFile = "ProjectNotes/second-blade-import-report.txt";
        const string ScenePath = "Assets/TableTennis/Scenes/AssemblyRoom.unity";
        const string BladeFolder = "Assets/TableTennis/Models/Blade";
        const string SecondBladeName = "Assembly blade - Aigis";
        const string PlateMesh = "Aigis laminated blade", HandleMesh = "Aigis shaped handle";
        const string PlateChild = "Laminated wood blade", HandleChild = "Handle wood";
        static readonly string[] FinishedFaceChildren = { "Finished red rubber", "Finished black rubber" };

        // ---- Where the blades start ----
        // Bench space: metres in the station root's local space, x to the player's left, z towards the player.
        // Both lie behind the jig and the rubber's place, handle to the player's right, the first blade on the right.
        static readonly Vector3 FirstBladeStart = new Vector3(-.405f, .936f, -.212f);
        static readonly Vector3 SecondBladeStart = new Vector3(-.115f, .936f, -.212f);
        // Offset from the first blade to the second where the virtual bench is used instead of a real table.
        static readonly Vector3 OnBenchBesideFirst = new Vector3(0f, 0f, -.246f);
        // The blade socket seats a blade that rests inside its trigger box. The box reached 13.5 cm behind
        // the jig's centre, which is where the second blade now lies; this depth ends 2 cm short of it.
        const float BladeSocketDepth = .19f;

        [Serializable] class SecondBladeData
        {
            public BladeModelImporter.MeshData[] meshes;
            public BladeModelImporter.BoxData gripBox;
            public float[] palePlyColour, darkPlyColour;       // sRGB, 0..1
        }

        // ---- Entry point ----

        [MenuItem("MetaTT/Models/Import Second Blade")]
        public static void Import()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                SecondBladeData model = ReadModel();
                Dictionary<string, Mesh> meshes = model.meshes.Select(BladeModelImporter.ToMesh).ToDictionary(mesh => mesh.name, SaveMesh);
                Material[] plateMaterials = PlateMaterials(model);
                Material handleMaterial = BladeModelImporter.LitMaterial(BladeFolder + "/Aigis handle.mat", Color.white, .42f, 0f,
                                                                         BladeModelImporter.LoadTexture(BladeFolder + "/Aigis handle.png"));
                report.Add($"Meshes: {PlateMesh} ({meshes[PlateMesh].vertexCount} vertices), {HandleMesh} ({meshes[HandleMesh].vertexCount} vertices). Materials: 4.");

                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var station = Object.FindFirstObjectByType<AssemblyStation>(FindObjectsInactive.Include);
                if (station == null) throw new Exception("No AssemblyStation in " + ScenePath + ".");
                AssemblyPiece second = MakeSecondBlade(station, meshes, plateMaterials, handleMaterial, model, report);
                station.secondBlade = second;
                station.secondFinishedFaces = FinishedFaceChildren.Select(name => Child(second.transform, name).gameObject).ToArray();
                EditorUtility.SetDirty(station);
                LayOutBlades(station, second, report);
                ShortenBladeSocket(station, report);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + ScenePath + ".");
                AssetDatabase.SaveAssets();
                WriteReport("IMPORTED", report);
                Debug.Log("Second blade imported. Details in " + ReportFile);
            }
            catch (Exception e)
            {
                report.Add(e.ToString());
                WriteReport("FAILED", report);
                throw;
            }
        }

        static SecondBladeData ReadModel()
        {
            if (!File.Exists(ModelFile))
                throw new FileNotFoundException(ModelFile + " not found. Run Tools/BladeModel/build_blade.py first.");
            var model = JsonUtility.FromJson<SecondBladeData>(File.ReadAllText(ModelFile));
            if (model == null || model.meshes == null || model.meshes.Length != 2)
                throw new Exception(ModelFile + " should hold the plate and the handle mesh. Run build_blade.py again.");
            return model;
        }

        static void WriteReport(string result, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
            File.WriteAllLines(ReportFile, new[] { result, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }.Concat(lines));
        }

        // ---- Assets ----

        // Writes into the existing asset when there is one, so the scene keeps its reference.
        static Mesh SaveMesh(Mesh mesh)
        {
            string path = BladeFolder + "/" + mesh.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // The plate's three material slots: veneer faces, pale plies, darker plies.
        static Material[] PlateMaterials(SecondBladeData model)
        {
            Texture2D veneerMap = BladeModelImporter.LoadTexture(BladeFolder + "/Aigis veneer.png");
            return new[]
            {
                BladeModelImporter.LitMaterial(BladeFolder + "/Aigis veneer.mat", Color.white, .28f, 0f, veneerMap),
                BladeModelImporter.LitMaterial(BladeFolder + "/Aigis ply edge.mat", BladeModelImporter.ToColour(model.palePlyColour), .2f),
                BladeModelImporter.LitMaterial(BladeFolder + "/Aigis fibre plies.mat", BladeModelImporter.ToColour(model.darkPlyColour), .2f),
            };
        }

        // ---- The scene ----

        static Transform Child(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child == null) throw new Exception("'" + parent.name + "' has no child called '" + name + "'.");
            return child;
        }

        // The second blade is a copy of the first, so it is grabbed, seated and finished in exactly the same way.
        static AssemblyPiece MakeSecondBlade(AssemblyStation station, Dictionary<string, Mesh> meshes, Material[] plateMaterials,
                                             Material handleMaterial, SecondBladeData model, List<string> report)
        {
            Transform first = FirstBlade(station).transform;
            Transform second = first.parent.Find(SecondBladeName);
            bool isNew = second == null;
            if (isNew)
            {
                second = Object.Instantiate(first.gameObject, first.parent).transform;
                second.name = SecondBladeName;
                second.SetPositionAndRotation(first.position + first.parent.TransformVector(OnBenchBesideFirst), first.rotation);
            }
            SetModel(Child(second, PlateChild), meshes[PlateMesh], plateMaterials);
            SetModel(Child(second, HandleChild), meshes[HandleMesh], handleMaterial);
            // The handle's box is the one nearest the butt; the boxes over the head are the same as the first blade's.
            BoxCollider grip = second.GetComponents<BoxCollider>().OrderBy(box => box.center.x).First();
            BladeModelImporter.Fit(grip, model.gripBox);
            report.Add($"Scene: '{SecondBladeName}' {(isNew ? "made as a copy of" : "updated; it is a copy of")} '{first.name}'.");
            return second.GetComponent<AssemblyPiece>();
        }

        // The station's "blade" is the first blade unless this importer ran before and something swapped them.
        static AssemblyPiece FirstBlade(AssemblyStation station)
        {
            if (station.blade == null) throw new Exception("The AssemblyStation has no blade.");
            if (station.blade.name == SecondBladeName) throw new Exception("The AssemblyStation's blade is the second blade; set it back to the first one.");
            return station.blade;
        }

        static void SetModel(Transform target, Mesh mesh, params Material[] materials)
        {
            var filter = target.GetComponent<MeshFilter>();
            var renderer = target.GetComponent<MeshRenderer>();
            if (filter == null || renderer == null) throw new Exception("'" + target.name + "' has no mesh to replace.");
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = materials;
            EditorUtility.SetDirty(filter);
            EditorUtility.SetDirty(renderer);
        }

        // On a real table the parts are laid out from RealTableStation's list.
        static void LayOutBlades(AssemblyStation station, AssemblyPiece second, List<string> report)
        {
            var realTable = Object.FindFirstObjectByType<RealTableStation>(FindObjectsInactive.Include);
            if (realTable == null)
            {
                report.Add("Layout: no RealTableStation found, so no real-table layout to change.");
                return;
            }
            var spots = realTable.spots.ToList();
            SetSpot(spots, station.blade.transform, FirstBladeStart);
            SetSpot(spots, second.transform, SecondBladeStart);
            realTable.spots = spots.ToArray();
            EditorUtility.SetDirty(realTable);
            report.Add($"Layout on a real table: first blade at bench ({FirstBladeStart.x:0.###}, {FirstBladeStart.z:0.###}), "
                       + $"second at ({SecondBladeStart.x:0.###}, {SecondBladeStart.z:0.###}). {realTable.spots.Length} items in the list.");
        }

        // Gives a blade a fixed place in the real-table layout, adding it to the list if it is not there.
        static void SetSpot(List<RealTableStation.Spot> spots, Transform item, Vector3 benchPosition)
        {
            var spot = new RealTableStation.Spot { item = item, benchPosition = benchPosition, yaw = 0f, column = RealTableStation.Column.Centre };
            int index = spots.FindIndex(existing => existing.item == item);
            if (index < 0) spots.Add(spot);
            else spots[index] = spot;
        }

        static void ShortenBladeSocket(AssemblyStation station, List<string> report)
        {
            if (!station.bladeSocket.TryGetComponent(out BoxCollider zone)) throw new Exception("The blade socket has no BoxCollider.");
            if (zone.size.z <= BladeSocketDepth)
            {
                report.Add($"Blade socket: already {zone.size.z * 100:0.#} cm deep.");
                return;
            }
            report.Add($"Blade socket: depth {zone.size.z * 100:0.#} cm -> {BladeSocketDepth * 100:0.#} cm, so a blade lying behind the jig is not pulled in.");
            zone.size = new Vector3(zone.size.x, zone.size.y, BladeSocketDepth);
            EditorUtility.SetDirty(zone);
        }
    }
}
