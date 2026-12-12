using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Closes the play room's welcome panel when the right controller's A button is pressed.
    /// The panel hangs over the table, so it needs a way to be closed that asks for no aiming.
    /// (Its OK button can also be pointed at and pressed with the trigger: see PanelPointingSetup.)
    /// Setup: on the welcome panel itself, so it only listens while the panel is showing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WelcomePanelClose : MonoBehaviour
    {
        [Tooltip("Closes the panel through the serving machine, which also plays the click. When the machine is put away (playing the opponent) or missing, the panel is just switched off.")]
        public ServingMachine machine;

        void Update()
        {
            if (!OVRInput.GetDown(OVRInput.RawButton.A)) return;
            if (machine != null && machine.isActiveAndEnabled) machine.DismissWelcome();
            else gameObject.SetActive(false);
        }
    }
}
