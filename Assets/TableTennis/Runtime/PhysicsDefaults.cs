using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// The ball, table and rubber tuning from the midterm assumes two project-wide physics defaults:
    /// a 1 mm contact offset and 12 solver iterations. Meta's Project Setup Tool resets both to its
    /// own recommendations (10 mm, 8) in the project settings when a build starts, so they are set
    /// here instead. The contact offset only reaches colliders created afterwards, which is why this
    /// runs as early as scripts can and again just before the first scene wakes up.
    /// </summary>
    static class PhysicsDefaults
    {
        const float ContactOffsetMetres = .001f;
        const int SolverIterations = 12;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void ApplyAtStartUp() => Apply();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyBeforeFirstScene() => Apply();

        static void Apply()
        {
            Physics.defaultContactOffset = ContactOffsetMetres;
            Physics.defaultSolverIterations = SolverIterations;
        }
    }
}
