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
    /// Brings the blade model built by Tools/BladeModel/build_blade.py into the project.
    /// Menu: MetaTT > Models > Import Blade Model.
    ///
    /// Reads Tools/BladeModel/out/blade_model.json and
    ///  1. writes its meshes over the mesh assets the assembly station already uses (same files in
    ///     Assets/TableTennis/Completion, so every reference in the scene stays valid);
    ///  2. sets up the blade's materials with the textures in Assets/TableTennis/Models/Blade;
    ///  3. in AssemblyRoom, moves everything that follows the head outline to the new outline: the
    ///     trim marks, the blade's colliders and the area the glue can be painted on.
    /// The result is written to ProjectNotes/blade-import-report.txt.
    /// Run build_blade.py first whenever the blade's shape or colours change.
    /// </summary>
    public static class BladeModelImporter
    {
        // ---- Where things are ----
        const string ModelFile = "Tools/BladeModel/out/blade_model.json";
        const string ReportFile = "ProjectNotes/blade-import-report.txt";
        const string ScenePath = "Assets/TableTennis/Scenes/AssemblyRoom.unity";
        const string MeshFolder = "Assets/TableTennis/Completion";
        const string BladeFolder = "Assets/TableTennis/Models/Blade";
        const string LitShader = "Universal Render Pipeline/Lit";

        const string PlateMesh = "Assembly laminated blade";
        const string HandleMesh = "Assembly shaped handle";
        const string FittedRubberMesh = "Assembly fitted rubber";
        const string SheetCentreMesh = "Assembly sheet centre";
        const string GlueFilmMesh = "Blade glue film";
        const string TrimWedgeMesh = "Trim wedge ";       // followed by the wedge number

        // ---- The model file, as written by build_blade.py ----
        [Serializable] class ModelData
        {
            public MeshData[] meshes;
            public float[] rubberOutline;                  // x, z pairs around the rubber centre
            public float[] trimMarks;                      // x, y, z triples around the rubber centre
            public BoxData[] headBoxes;
            public BoxData gripBox;
            public float sheetSize;
            public float[] palePlyColour, darkPlyColour;   // sRGB, 0..1
        }

        // Internal rather than private: SecondBladeImporter reads the same kind of file.
        [Serializable] internal class MeshData
        {
            public string name;
            public float[] vertices, normals, uv;
            public SubmeshData[] submeshes;
        }

        [Serializable] internal class SubmeshData { public int[] triangles; }

        [Serializable] internal class BoxData { public float[] center, size; }

        struct BladeMaterials { public Material veneer, palePly, darkPly, handleWood; }

        // Materials an earlier version of the model used (it had metal badges on the handle).
        static readonly string[] RetiredAssets = { BladeFolder + "/Blade badge metal.mat", BladeFolder + "/Blade emblem enamel.mat" };

        // ---- Entry point ----

        [MenuItem("MetaTT/Models/Import Blade Model")]
        public static void Import()
        {
            var report = new List<string>();
            try
            {
                if (EditorApplication.isPlaying) throw new Exception("Leave Play mode first.");
                ModelData model = ReadModel();
                Dictionary<string, Mesh> meshes = SaveMeshes(model, report);
                BladeMaterials materials = PrepareMaterials(model);
                ApplyToAssemblyRoom(model, meshes, materials, report);
                DeleteRetiredAssets(report);
                AssetDatabase.SaveAssets();
                WriteReport("IMPORTED", report);
                Debug.Log("Blade model imported. Details in " + ReportFile);
            }
            catch (Exception e)
            {
                report.Add(e.ToString());
                WriteReport("FAILED", report);
                throw;
            }
        }

        static ModelData ReadModel()
        {
            if (!File.Exists(ModelFile))
                throw new FileNotFoundException(ModelFile + " not found. Run Tools/BladeModel/build_blade.py first.");
            var model = JsonUtility.FromJson<ModelData>(File.ReadAllText(ModelFile));
            if (model == null || model.meshes == null || model.meshes.Length == 0)
                throw new Exception(ModelFile + " holds no meshes. Run build_blade.py again.");
            return model;
        }

        static void WriteReport(string result, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
            File.WriteAllLines(ReportFile, new[] { result, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }.Concat(lines));
        }

        // ---- Meshes ----

        static Dictionary<string, Mesh> SaveMeshes(ModelData model, List<string> report)
        {
            var saved = new Dictionary<string, Mesh>();
            foreach (MeshData data in model.meshes) saved[data.name] = SaveMesh(ToMesh(data));
            report.Add($"Meshes written: {saved.Count} ({PlateMesh}: {saved[PlateMesh].vertexCount} vertices, "
                       + $"{HandleMesh}: {saved[HandleMesh].vertexCount} vertices)");
            return saved;
        }

        internal static Mesh ToMesh(MeshData data)
        {
            var mesh = new Mesh { name = data.name };
            mesh.SetVertices(ToVectors(data.vertices));
            mesh.SetNormals(ToVectors(data.normals));
            mesh.SetUVs(0, ToPairs(data.uv));
            mesh.subMeshCount = data.submeshes.Length;
            for (int slot = 0; slot < data.submeshes.Length; slot++) mesh.SetTriangles(data.submeshes[slot].triangles, slot);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        // Writes into the existing asset when there is one, so objects that use it keep their reference.
        static Mesh SaveMesh(Mesh mesh)
        {
            string path = MeshFolder + "/" + mesh.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static List<Vector3> ToVectors(float[] flat)
        {
            var vectors = new List<Vector3>(flat.Length / 3);
            for (int i = 0; i + 2 < flat.Length; i += 3) vectors.Add(new Vector3(flat[i], flat[i + 1], flat[i + 2]));
            return vectors;
        }

        static List<Vector2> ToPairs(float[] flat)
        {
            var pairs = new List<Vector2>(flat.Length / 2);
            for (int i = 0; i + 1 < flat.Length; i += 2) pairs.Add(new Vector2(flat[i], flat[i + 1]));
            return pairs;
        }

        internal static Color ToColour(float[] rgb) => new Color(rgb[0], rgb[1], rgb[2], 1f);

        // ---- Materials ----

        static BladeMaterials PrepareMaterials(ModelData model)
        {
            Texture2D veneerMap = LoadTexture(BladeFolder + "/Blade veneer.png");
            Texture2D handleMap = LoadTexture(BladeFolder + "/Blade handle wood.png");
            return new BladeMaterials
            {
                // The three plate materials already exist; the veneer now gets its colour from the texture alone.
                veneer = LitMaterial(MeshFolder + "/Blade natural veneer.mat", Color.white, .28f, 0f, veneerMap),
                palePly = LitMaterial(MeshFolder + "/Blade ply edge.mat", ToColour(model.palePlyColour), .2f),
                darkPly = LitMaterial(MeshFolder + "/Blade cross plies.mat", ToColour(model.darkPlyColour), .2f),
                handleWood = LitMaterial(BladeFolder + "/Blade handle wood.mat", Color.white, .34f, 0f, handleMap),
            };
        }

        static void DeleteRetiredAssets(List<string> report)
        {
            foreach (string path in RetiredAssets)
                if (AssetDatabase.LoadMainAssetAtPath(path) != null && AssetDatabase.DeleteAsset(path)) report.Add("Removed " + path);
        }

        internal static Texture2D LoadTexture(string path)
        {
            AssetDatabase.ImportAsset(path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException(path + " not found. Run Tools/BladeModel/build_blade.py first.");
            // Wood grain is seen at shallow angles in the hand; anisotropic filtering keeps it from smearing.
            if (importer.anisoLevel != 4)
            {
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        internal static Material LitMaterial(string path, Color colour, float smoothness, float metallic = 0f, Texture2D map = null)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find(LitShader);
                if (shader == null) throw new Exception("Shader '" + LitShader + "' not found. Is the Universal Render Pipeline installed?");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (map != null) material.SetTexture("_BaseMap", map);
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---- The scene ----

        static void ApplyToAssemblyRoom(ModelData model, Dictionary<string, Mesh> meshes, BladeMaterials materials, List<string> report)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("Cancelled: the open scene has unsaved changes.");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var station = Object.FindFirstObjectByType<AssemblyStation>(FindObjectsInactive.Include);
            if (station == null) throw new Exception("No AssemblyStation in " + ScenePath + ".");

            Transform blade = station.blade.transform;
            SetModel(Child(blade, "Laminated wood blade"), meshes[PlateMesh], materials.veneer, materials.palePly, materials.darkPly);
            SetModel(Child(blade, "Handle wood"), meshes[HandleMesh], materials.handleWood);
            foreach (GameObject face in station.finishedFaces) SetMesh(face.transform, meshes[FittedRubberMesh]);
            foreach (AssemblyPiece sheet in station.sheets) FitSheet(sheet.transform, meshes);
            PlaceTrimMarks(station, model);
            FitColliders(blade, model);
            FitGlueArea(station.bladeCoating, model, meshes[GlueFilmMesh]);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + ScenePath + ".");
            report.Add($"AssemblyRoom updated: {station.trimMarks.Length} trim marks, {model.headBoxes.Length + 1} colliders, "
                       + $"glue area with {model.rubberOutline.Length / 2} outline points, {station.sheets.Length} rubber sheets.");
        }

        static Transform Child(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child == null) throw new Exception("'" + parent.name + "' has no child called '" + name + "'.");
            return child;
        }

        static void SetMesh(Transform target, Mesh mesh)
        {
            var filter = target.GetComponent<MeshFilter>();
            if (filter == null) throw new Exception("'" + target.name + "' has no MeshFilter.");
            filter.sharedMesh = mesh;
            EditorUtility.SetDirty(filter);
        }

        static void SetModel(Transform target, Mesh mesh, params Material[] materials)
        {
            SetMesh(target, mesh);
            var renderer = target.GetComponent<MeshRenderer>();
            if (renderer == null) throw new Exception("'" + target.name + "' has no MeshRenderer.");
            renderer.sharedMaterials = materials;
            EditorUtility.SetDirty(renderer);
        }

        // An uncut sheet holds the trimmed centre and the offcuts that fall away around it.
        static void FitSheet(Transform sheet, Dictionary<string, Mesh> meshes)
        {
            SetMesh(Child(sheet, "Rubber face"), meshes[SheetCentreMesh]);
            for (int i = 0; meshes.TryGetValue(TrimWedgeMesh + i, out Mesh wedge); i++) SetMesh(Child(sheet, "Removable edge " + i), wedge);
        }

        static void PlaceTrimMarks(AssemblyStation station, ModelData model)
        {
            List<Vector3> positions = ToVectors(model.trimMarks);
            if (positions.Count != station.trimMarks.Length)
                throw new Exception($"The model has {positions.Count} trim marks but the station has {station.trimMarks.Length}.");
            for (int i = 0; i < positions.Count; i++)
            {
                station.trimMarks[i].localPosition = positions[i];
                EditorUtility.SetDirty(station.trimMarks[i]);
            }
        }

        // The blade has one box around the handle (the one nearest the butt) and a row of boxes across the head.
        static void FitColliders(Transform blade, ModelData model)
        {
            BoxCollider[] boxes = blade.GetComponents<BoxCollider>().OrderBy(box => box.center.x).ToArray();
            BoxCollider[] head = boxes.Skip(1).OrderBy(box => box.center.z).ToArray();
            if (head.Length != model.headBoxes.Length)
                throw new Exception($"The model has {model.headBoxes.Length} head colliders but the blade has {head.Length}.");
            Fit(boxes[0], model.gripBox);
            for (int i = 0; i < head.Length; i++) Fit(head[i], model.headBoxes[i]);
        }

        internal static void Fit(BoxCollider box, BoxData data)
        {
            box.center = new Vector3(data.center[0], data.center[1], data.center[2]);
            box.size = new Vector3(data.size[0], data.size[1], data.size[2]);
            EditorUtility.SetDirty(box);
        }

        static void FitGlueArea(GlueCoating coating, ModelData model, Mesh film)
        {
            coating.outline = ToPairs(model.rubberOutline).ToArray();
            coating.width = model.sheetSize;
            SetMesh(coating.transform, film);
            EditorUtility.SetDirty(coating);
        }
    }
}
