using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Turns a thumbstick that is held to one side into steps: one at once, then, after a short
    /// delay, one every so often until the stick is let go. Used by the panels that are worked with
    /// the controllers. Keep one per stick axis, as a field, and ask it once every frame.
    /// </summary>
    public struct StickRepeat
    {
        /// <summary>Seconds between repeated steps for a value with many steps (a height in centimetres).</summary>
        public const float Fast = .07f;
        /// <summary>Seconds between repeated steps for a choice among a few (a 3 x 3 grid).</summary>
        public const float Slow = .3f;
        const float Pushed = .6f;       // how far the stick must be pushed, 0 to 1
        const float Delay = .4f;        // seconds a stick is held before it starts to repeat

        int direction;                  // +1, -1, or 0 at rest
        float nextStepAt;

        /// <summary>
        /// +1 or -1 when a step is due this frame, otherwise 0.
        /// <paramref name="stick"/> is one axis of the thumbstick, -1 to 1.
        /// </summary>
        public int StepsFor(float stick, float repeatEvery)
        {
            int pushed = stick > Pushed ? 1 : stick < -Pushed ? -1 : 0;
            if (pushed != direction)
            {
                direction = pushed;
                nextStepAt = Time.unscaledTime + Delay;
                return pushed;
            }
            if (pushed == 0 || Time.unscaledTime < nextStepAt) return 0;
            nextStepAt = Time.unscaledTime + repeatEvery;
            return pushed;
        }
    }
}
