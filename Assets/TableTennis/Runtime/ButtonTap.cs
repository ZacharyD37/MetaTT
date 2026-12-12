using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Tells a short press of B or X apart from the two-button hold that switches rooms (B + X held
    /// together, see <see cref="RoomSwitcher"/>). A tap counts when the button comes up again soon
    /// and its partner was never down meanwhile. Keep one per button, as a field, and ask it once
    /// every frame.
    /// </summary>
    public struct ButtonTap
    {
        const float LongestTap = .5f;       // seconds; a longer press is somebody starting the hold, or a resting thumb

        bool isDown, spoiled;
        float wentDownAt;

        /// <summary>True in the frame a tap of <paramref name="button"/> is completed.</summary>
        public bool Tapped(OVRInput.RawButton button, OVRInput.RawButton partner)
        {
            if (OVRInput.GetDown(button))
            {
                isDown = true;
                spoiled = false;
                wentDownAt = Time.unscaledTime;
            }
            if (!isDown) return false;
            if (RoomSwitcher.ComboHeld || OVRInput.Get(partner)) spoiled = true;
            if (OVRInput.Get(button)) return false;         // still held
            isDown = false;
            return !spoiled && Time.unscaledTime - wentDownAt <= LongestTap;
        }
    }
}
