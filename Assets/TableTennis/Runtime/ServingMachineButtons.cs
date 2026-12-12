using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.UI;

namespace TableTennis
{
    /// <summary>
    /// Works the serving machine from the controllers:
    ///
    ///     A (right controller)          start or stop serving
    ///     right thumbstick              landing point: left / right, up = shorter, down = deeper
    ///     left thumbstick up / down     ball speed
    ///     left thumbstick left / right  spin: right = more topspin, left = more backspin
    ///
    /// The machine's panel shows the result. The panel can also be pointed at with the free hand
    /// (see PanelPointingSetup); these buttons are the way that needs no aiming, with a racket in the hand.
    /// Speed and spin go through the panel's sliders, so the sliders stay in step with the machine.
    /// The buttons are left alone while a panel that uses the same ones is showing (the welcome
    /// panel, the height panel), and for one frame after it closes, so the press that closes a panel
    /// does not also start the machine.
    ///
    /// Setup: on an object that is always active. The Editor menu MetaTT > Setup > Set Up Play Room adds it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ServingMachineButtons : MonoBehaviour
    {
        // ---- Steps ----
        const float SpeedStep = .1f;                    // m/s; the machine's range is 6.0 to 7.2
        const float SpinStep = 2f * 2f * Mathf.PI;      // 2 turns a second, in rad/s; the range is 60 turns a second each way (ServingMachine.MaximumSpin)
        const int Columns = 3, Rows = 3;                // the landing points, as ServingMachine.TargetIndex counts them: row * 3 + column
        const float TickStrength = .2f, TickSeconds = .02f;     // the tap felt for each step or press

        public ServingMachine machine;
        [Tooltip("Panels that use the same buttons. While one of them is showing, the machine's buttons do nothing.")]
        public GameObject[] standsAsideFor;

        StickRepeat columnStick, rowStick, speedStick, spinStick;
        int lastFrameAside = -1;

        void Update()
        {
            if (machine == null || AnotherPanelHasTheButtons()) return;

            if (OVRInput.GetDown(OVRInput.RawButton.A)) StartOrStop();
            MoveLandingPoint(MainAxisOnly(OVRInput.Get(OVRInput.RawAxis2D.RThumbstick)));
            ChangeSpeedAndSpin(MainAxisOnly(OVRInput.Get(OVRInput.RawAxis2D.LThumbstick)));
        }

        bool AnotherPanelHasTheButtons()
        {
            foreach (GameObject panel in standsAsideFor)
                if (panel != null && panel.activeInHierarchy) lastFrameAside = Time.frameCount;
            return Time.frameCount - lastFrameAside <= 1;
        }

        // A stick pushed diagonally means the direction it is pushed further in.
        static Vector2 MainAxisOnly(Vector2 stick)
            => Mathf.Abs(stick.x) > Mathf.Abs(stick.y) ? new Vector2(stick.x, 0f) : new Vector2(0f, stick.y);

        void StartOrStop()
        {
            if (machine.Running) machine.StopServing();
            else machine.StartServing();
            Tick(Handedness.Right);
        }

        // The panel draws the short row at the top and the player's side at the bottom, so up is shorter.
        void MoveLandingPoint(Vector2 stick)
        {
            int column = machine.TargetIndex % Columns + columnStick.StepsFor(stick.x, StickRepeat.Slow);
            int row = machine.TargetIndex / Columns - rowStick.StepsFor(stick.y, StickRepeat.Slow);
            int target = Mathf.Clamp(row, 0, Rows - 1) * Columns + Mathf.Clamp(column, 0, Columns - 1);
            if (target == machine.TargetIndex) return;
            machine.SelectTarget(target);
            Tick(Handedness.Right);
        }

        void ChangeSpeedAndSpin(Vector2 stick)
        {
            int speedSteps = speedStick.StepsFor(stick.y, StickRepeat.Fast);
            if (speedSteps != 0) StepSlider(machine.speedControl, speedSteps, SpeedStep);
            int spinSteps = spinStick.StepsFor(stick.x, StickRepeat.Fast);
            if (spinSteps != 0) StepSlider(machine.spinControl, spinSteps, SpinStep);
        }

        // Setting the slider's value makes the slider tell the machine, the same way dragging it would.
        // The slider keeps the value inside its own range.
        static void StepSlider(Slider slider, int steps, float step)
        {
            if (slider == null) return;
            float before = slider.value;
            slider.value = Mathf.Round((before + steps * step) / step) * step;
            if (!Mathf.Approximately(slider.value, before)) Tick(Handedness.Left);
        }

        static void Tick(Handedness hand) => ControllerHaptics.Pulse(hand, TickStrength, TickSeconds);
    }
}
