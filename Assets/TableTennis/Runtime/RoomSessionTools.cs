using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Recovers loose balls without interrupting a held one.
    /// Midterm: a push button (XR Interaction Toolkit simple interactable) called <see cref="ResetBalls"/>.
    /// Meta SDK port: the button's poke interaction is not rebuilt yet, so for now this is reachable
    /// from other scripts and from the component's context menu only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomSessionTools : MonoBehaviour
    {
        public TableTennisBall[] balls;

        [ContextMenu("Reset loose balls")]
        public void ResetBalls()
        {
            TableTennisBall[] targets = balls;
            if (targets == null || targets.Length == 0)
                targets = FindObjectsByType<TableTennisBall>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            foreach (TableTennisBall ball in targets)
            {
                if (ball != null && ball.gameObject.scene == gameObject.scene && !ball.IsHeld)
                    ball.ResetBall();
            }
        }
    }
}
