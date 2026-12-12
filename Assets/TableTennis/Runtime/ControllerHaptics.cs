using Oculus.Interaction.Input;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Short vibration pulses on a Touch controller, timed so that each one stops by itself.
    /// A new pulse on the same hand replaces the one before it. Tracked hands have no motor,
    /// so a pulse sent while the controllers are put down simply does nothing.
    /// </summary>
    public sealed class ControllerHaptics : MonoBehaviour
    {
        static ControllerHaptics runner;
        readonly float[] stopAt = new float[2];
        readonly bool[] vibrating = new bool[2];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetRunner() => runner = null;

        public static OVRInput.Controller ControllerOf(Handedness hand)
            => hand == Handedness.Left ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;

        /// <param name="amplitude">0 to 1.</param>
        /// <param name="seconds">How long the motor runs. Shorter than a frame still lasts one frame.</param>
        public static void Pulse(Handedness hand, float amplitude, float seconds)
        {
            if (!Application.isPlaying) return;
            if (runner == null)
            {
                var host = new GameObject("Controller haptics");
                DontDestroyOnLoad(host);
                runner = host.AddComponent<ControllerHaptics>();
            }
            OVRInput.SetControllerVibration(1f, Mathf.Clamp01(amplitude), ControllerOf(hand));
            runner.stopAt[(int)hand] = Time.unscaledTime + Mathf.Max(0f, seconds);
            runner.vibrating[(int)hand] = true;
        }

        public static void Stop(Handedness hand)
        {
            OVRInput.SetControllerVibration(0f, 0f, ControllerOf(hand));
            if (runner != null) runner.vibrating[(int)hand] = false;
        }

        void Update()
        {
            for (int i = 0; i < 2; i++)
                if (vibrating[i] && Time.unscaledTime >= stopAt[i]) Stop((Handedness)i);
        }

        // Never leave a motor running when the app loses focus or the headset is taken off.
        void OnApplicationPause(bool paused) { if (paused) StopBoth(); }
        void OnDisable() => StopBoth();
        void StopBoth() { Stop(Handedness.Left); Stop(Handedness.Right); }
    }
}
