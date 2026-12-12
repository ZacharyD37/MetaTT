using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TableTennis.EditorTools
{
    /// <summary>
    /// Saves pictures of the play room as it looks in the Editor, to check the baked lighting
    /// without putting the headset on. Menu: MetaTT > Setup > Save Play Room Pictures.
    ///
    /// Five pictures go to Logs/play-room-pictures/ (the Logs folder is not in git):
    /// one straight down onto the floor, and four at eye height looking along +Z, +X, -Z and -X.
    /// The scene itself is not changed: the camera used is temporary.
    /// </summary>
    public static class PlayRoomPictures
    {
        const string PlayScenePath = "Assets/TableTennis/Scenes/PlayRoom.unity";
        const string PictureFolder = "Logs/play-room-pictures";
        const int PictureSize = 1024;        // pixels, square
        const float EyeHeight = 1.6f;        // metres
        const float CutAbove = 2.2f;         // the view from above leaves out what is higher (ceiling, lamps)
        const float FieldOfView = 90f;       // four of these cover the whole room

        [MenuItem("MetaTT/Setup/Save Play Room Pictures")]
        public static void Save()
        {
            Scene play = SceneManager.GetActiveScene();
            if (play.path != PlayScenePath) play = EditorSceneManager.OpenScene(PlayScenePath, OpenSceneMode.Single);
            Bounds room = BoundsOfBakedObjects(play);
            Directory.CreateDirectory(PictureFolder);

            var holder = new GameObject("Picture camera (temporary)") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Camera camera = holder.AddComponent<Camera>();
                camera.enabled = false;      // it renders only when asked to, below
                SaveFromAbove(camera, room);
                Vector3 eye = new Vector3(room.center.x, EyeHeight, room.center.z);
                SaveLooking(camera, eye, Vector3.forward, "looking-plus-z");
                SaveLooking(camera, eye, Vector3.right, "looking-plus-x");
                SaveLooking(camera, eye, Vector3.back, "looking-minus-z");
                SaveLooking(camera, eye, Vector3.left, "looking-minus-x");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
            Debug.Log($"Play room pictures saved in {PictureFolder}. Room centre {room.center}, size {room.size}.");
        }

        // The room is as large as the objects that take part in the bake (walls, floor, furniture).
        static Bounds BoundsOfBakedObjects(Scene play)
        {
            MeshRenderer[] baked = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(renderer => renderer.gameObject.scene == play
                                   && GameObjectUtility.GetStaticEditorFlags(renderer.gameObject).HasFlag(StaticEditorFlags.ContributeGI))
                .ToArray();
            if (baked.Length == 0) throw new Exception("No object in " + PlayScenePath + " is marked to contribute to the bake.");
            Bounds room = baked[0].bounds;
            foreach (MeshRenderer renderer in baked) room.Encapsulate(renderer.bounds);
            return room;
        }

        // A plan view without perspective. The camera stands above the roof and starts seeing at CutAbove.
        static void SaveFromAbove(Camera camera, Bounds room)
        {
            float cameraHeight = room.max.y + 1f;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(room.extents.x, room.extents.z);
            camera.transform.SetPositionAndRotation(new Vector3(room.center.x, cameraHeight, room.center.z), Quaternion.Euler(90f, 0f, 0f));
            camera.nearClipPlane = cameraHeight - CutAbove;
            camera.farClipPlane = cameraHeight + 0.5f;
            SavePicture(camera, "from-above");
        }

        static void SaveLooking(Camera camera, Vector3 eye, Vector3 direction, string name)
        {
            camera.orthographic = false;
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 60f;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(direction, Vector3.up));
            SavePicture(camera, name);
        }

        static void SavePicture(Camera camera, string name)
        {
            var target = new RenderTexture(PictureSize, PictureSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var picture = new Texture2D(PictureSize, PictureSize, TextureFormat.RGB24, false);
            RenderTexture activeBefore = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, PictureSize, PictureSize), 0, 0);
                picture.Apply();
                File.WriteAllBytes(Path.Combine(PictureFolder, name + ".jpg"), picture.EncodeToJPG(88));
            }
            finally
            {
                RenderTexture.active = activeBefore;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(picture);
            }
        }
    }
}
