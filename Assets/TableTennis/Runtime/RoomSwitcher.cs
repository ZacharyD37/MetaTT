using System.Collections;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace TableTennis
{
    /// <summary>
    /// Moves the player between the two rooms. Right B and left X must be held together for a
    /// short time, so a button pressed during a rally or while gripping a tool cannot switch rooms
    /// by accident. The view fades to black, the other scene loads, and that scene's own
    /// RoomSwitcher fades back in.
    /// Editor only: holding R on the keyboard does the same, for Play mode without a headset.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomSwitcher : MonoBehaviour
    {
        [Tooltip("Name of the scene to load. It must be in the build's scene list.")]
        public string otherRoom = "PlayRoom";
        [Tooltip("Seconds both buttons must stay down before the switch starts.")]
        [Min(.1f)] public float holdSeconds = .6f;
        [Min(0f)] public float fadeSeconds = .25f;
        [Tooltip("The fade-in waits for this room's start pose, so the player never sees the jump.")]
        public RoomStartPose startPose;

        /// <summary>True while both buttons are down, so other uses of B or X can stand aside.</summary>
        public static bool ComboHeld { get; private set; }
        /// <summary>0 to 1 while the buttons are being held.</summary>
        public float HoldProgress => Mathf.Clamp01(heldFor / holdSeconds);
        public bool IsSwitching { get; private set; }

        float heldFor;
        // Arriving with both buttons still down must not send the player straight back.
        bool waitForRelease = true;
        Canvas fadeCanvas;
        Image fadeImage;

        IEnumerator Start()
        {
            BuildFade();
            SetFade(1f);
            // Stay black until the room has been placed around the player.
            yield return null;
            float giveUpAt = Time.unscaledTime + 8f;   // the MR room may wait a few seconds for the room scan
            while (startPose != null && !startPose.IsPlaced && Time.unscaledTime < giveUpAt) yield return null;
            yield return null;
            Debug.Log($"[MetaTT] Room ready: {gameObject.scene.name}");
            yield return Fade(1f, 0f);
        }

        void Update()
        {
            ComboHeld = BothButtonsDown();
            if (IsSwitching) return;
            if (!ComboHeld)
            {
                heldFor = 0f;
                waitForRelease = false;
                return;
            }
            if (waitForRelease) return;

            heldFor += Time.unscaledDeltaTime;
            // A rising buzz in both hands says "keep holding".
            float strength = Mathf.Lerp(.08f, .35f, HoldProgress);
            ControllerHaptics.Pulse(Handedness.Left, strength, .05f);
            ControllerHaptics.Pulse(Handedness.Right, strength, .05f);
            if (heldFor >= holdSeconds) StartCoroutine(SwitchRoom());
        }

        static bool BothButtonsDown()
        {
            if (OVRInput.Get(OVRInput.RawButton.B) && OVRInput.Get(OVRInput.RawButton.X)) return true;
#if UNITY_EDITOR
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.isPressed) return true;
#endif
            return false;
        }

        IEnumerator SwitchRoom()
        {
            IsSwitching = true;
            if (!Application.CanStreamedLevelBeLoaded(otherRoom))
            {
                Debug.LogError($"RoomSwitcher: scene '{otherRoom}' is not in the build's scene list.", this);
                heldFor = 0f;
                waitForRelease = true;
                IsSwitching = false;
                yield break;
            }
            Debug.Log($"[MetaTT] Switching room: {gameObject.scene.name} -> {otherRoom}");
            yield return Fade(0f, 1f);
            ControllerHaptics.Stop(Handedness.Left);
            ControllerHaptics.Stop(Handedness.Right);
            SceneManager.LoadSceneAsync(otherRoom, LoadSceneMode.Single);
        }

        // A black panel just beyond the near plane of the eye camera, wide enough to cover both eyes.
        // In the MR room it also covers passthrough, because it writes an opaque pixel over the underlay.
        void BuildFade()
        {
            var rig = FindAnyObjectByType<OVRCameraRig>();
            Camera eye = rig != null ? rig.centerEyeAnchor.GetComponent<Camera>() : Camera.main;
            if (eye == null) return;

            var overlay = new GameObject("Room fade", typeof(RectTransform), typeof(Canvas));
            overlay.layer = 2;   // Ignore Raycast
            overlay.transform.SetParent(eye.transform, false);
            overlay.transform.localPosition = new Vector3(0f, 0f, eye.nearClipPlane + .02f);
            fadeCanvas = overlay.GetComponent<Canvas>();
            fadeCanvas.renderMode = RenderMode.WorldSpace;
            fadeCanvas.sortingOrder = 32767;
            ((RectTransform)overlay.transform).sizeDelta = new Vector2(5f, 5f);

            var black = new GameObject("Blackout", typeof(RectTransform), typeof(Image));
            black.layer = 2;
            black.transform.SetParent(overlay.transform, false);
            var rect = (RectTransform)black.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            fadeImage = black.GetComponent<Image>();
            fadeImage.raycastTarget = false;
        }

        IEnumerator Fade(float from, float to)
        {
            for (float elapsed = 0f; elapsed < fadeSeconds; elapsed += Time.unscaledDeltaTime)
            {
                SetFade(Mathf.Lerp(from, to, elapsed / fadeSeconds));
                yield return null;
            }
            SetFade(to);
        }

        void SetFade(float alpha)
        {
            if (fadeImage == null) return;
            fadeImage.color = new Color(0f, 0f, 0f, alpha);
            fadeCanvas.enabled = alpha > 0f;
        }

        void OnDestroy()
        {
            ComboHeld = false;
            if (fadeCanvas != null) Destroy(fadeCanvas.gameObject);
        }
    }
}
