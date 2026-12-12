using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace TableTennis
{
    /// <summary>
    /// The task lamp's brightness and warmth. Midterm: a custom XR Interaction Toolkit interactable
    /// turned the cap with wrist rotation, with detent clicks and haptics, and the trigger toggled warmth.
    /// Meta SDK port: the turning interaction is NOT REBUILT YET. The lamp is lit at its saved setting,
    /// and <see cref="SetBrightness"/> and <see cref="ToggleWarmth"/> still work from other scripts.
    /// The detent and feedback settings are kept for the rebuild.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LampBrightnessDial : MonoBehaviour
    {
        public Transform rotatingCap;
        public Light taskLight;
        public AudioSource clickAudio;
        public Renderer ledPanel;
        public bool warmLight = true;
        public Color warmColor = new Color(1f, .78f, .48f);
        public Color coolColor = new Color(.86f, .93f, 1f);
        [Range(0, 1)] public float brightness = .65f;
        public float minimumIntensity = 0f;
        public float minimumBeamAngle = 40f;
        public float maximumBeamAngle = 110f;
        public Color unlitPanelColor = new Color(.94f, .94f, .94f);
        public float maximumIntensity = 2.4f;
        public float minimumAngle = -120f;
        public float maximumAngle = 120f;
        [Min(1)] public int detentCount = 24;
        [Range(0, .4f)] public float detentHysteresis = .15f;
        [Min(.01f)] public float reachDistance = .12f;
        [Min(.01f)] public float releaseDistance = .22f;
        [Range(0, 1)] public float tickAmplitude = .22f;
        public float tickDuration = .018f;
        [Range(0, 1)] public float stopAmplitude = .42f;
        public float stopDuration = .035f;
        [FormerlySerializedAs("m_Colliders")] public List<Collider> colliders = new List<Collider>();

        MaterialPropertyBlock panelProperties;

        void Awake() => SetBrightness(brightness);

        public void SetBrightness(float value)
        {
            brightness = Mathf.Clamp01(value);
            if (rotatingCap != null)
                rotatingCap.localRotation = Quaternion.AngleAxis(Mathf.Lerp(minimumAngle, maximumAngle, brightness), Vector3.up);
            ApplyLightAppearance();
        }

        public void ToggleWarmth()
        {
            warmLight = !warmLight;
            ApplyLightAppearance();
        }

        public void ApplyLightAppearance()
        {
            Color tint = warmLight ? warmColor : coolColor;
            if (taskLight != null)
            {
                taskLight.enabled = brightness > .0001f;
                taskLight.intensity = brightness <= .0001f ? 0f : Mathf.Lerp(minimumIntensity, maximumIntensity, brightness);
                taskLight.color = tint;
                // Wider coverage at a higher setting; the cookie keeps the LED-shaped distribution.
                taskLight.spotAngle = Mathf.Lerp(minimumBeamAngle, maximumBeamAngle, brightness);
                taskLight.innerSpotAngle = taskLight.spotAngle * .92f;
            }
            if (ledPanel == null) return;
            if (panelProperties == null) panelProperties = new MaterialPropertyBlock();
            ledPanel.GetPropertyBlock(panelProperties);
            panelProperties.SetColor("_BaseColor", Color.Lerp(unlitPanelColor, tint, brightness * .3f));
            panelProperties.SetColor("_EmissionColor", brightness <= .0001f ? Color.black : tint * (2.4f * Mathf.Pow(brightness, .7f)));
            ledPanel.SetPropertyBlock(panelProperties);
        }
    }
}
