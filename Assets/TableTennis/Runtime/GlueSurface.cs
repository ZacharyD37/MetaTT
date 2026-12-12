using UnityEngine;

namespace TableTennis
{
    /// <summary>What the player should do next on a surface that needs glue.</summary>
    public enum GlueStep
    {
        Waiting,    // not the glue step: nothing to do here yet
        Squeeze,    // no glue on it yet
        Roll,       // a blob lies on it, or it is partly coated and the roller still carries glue: spread it
        MoreGlue,   // spread as far as it goes, but not enough to cover the surface
        Done        // coated
    }

    /// <summary>
    /// One surface that has to be glued before the rubber goes on: the blade face, or the rubber sheet.
    /// Wraps the surface's <see cref="GlueCoating"/>, decides when the surface is finished and what the
    /// player should do next on it, and shows that on the surface's labels.
    /// Made by <see cref="AssemblyStation"/> at the start of each glue step.
    /// </summary>
    public sealed class GlueSurface
    {
        // ---- Tuning ----
        const float CoatedEnough = .85f;      // share of the surface that must carry a film before it counts as done;
                                              // the rest is closed when the surface is levelled
        const float Untouched = .01f;         // below this share the surface counts as having no glue at all
        const float WorthRolling = .003f;     // square metres of film on the roller from which "roll it out" is still
                                              // good advice on a partly coated surface (about a seventh of a blade face)

        /// <summary>Name for the instructions, in capitals: "BLADE", "RED RUBBER".</summary>
        public readonly string name;
        readonly GlueCoating coating;
        readonly GlueStatusLabel[] labels;

        /// <summary>True once the surface is coated. It then takes no more glue.</summary>
        public bool Done { get; private set; }

        /// <summary>How far along the coat is, 0 to 1.</summary>
        public float Progress => Done ? 1f : Mathf.Clamp01(coating.Coverage / CoatedEnough);

        public GlueSurface(string name, GlueCoating coating, GlueStatusLabel[] labels)
        {
            this.name = name;
            this.coating = coating;
            this.labels = labels;
        }

        /// <summary>True if a drop of glue falling between the two points lands here; "to" becomes the landing point.</summary>
        public bool Catches(Vector3 from, ref Vector3 to) => !Done && coating.Catches(from, ref to);

        /// <summary>Glue lands at a point. Returns true if it stayed on this surface.</summary>
        public bool Pour(Vector3 point, float filmArea) => !Done && coating.Pour(point, filmArea);

        /// <summary>The roller's head touches down. Returns true if it moved any glue here.</summary>
        public bool Spread(Vector3 centre, Vector3 axis, float halfLength, float radius, ref float carried, float capacity)
        {
            if (Done || !coating.SpreadWithRoller(centre, axis, halfLength, radius, ref carried, capacity)) return false;
            if (coating.Coverage >= CoatedEnough)
            {
                coating.Level();
                Done = true;
            }
            return true;
        }

        /// <param name="glueOnRoller">Square metres of film the roller carries.</param>
        public GlueStep NextStep(float glueOnRoller)
        {
            if (Done) return GlueStep.Done;
            if (coating.HasPuddle) return GlueStep.Roll;
            // Nothing here yet: ask for glue even if the roller carries some, or a surface nobody has
            // touched would say "roll it out" as soon as the roller picks glue up somewhere else.
            if (coating.Coverage < Untouched) return GlueStep.Squeeze;
            return glueOnRoller >= WorthRolling ? GlueStep.Roll : GlueStep.MoreGlue;
        }

        public void Show(GlueStep step)
        {
            if (labels == null) return;
            foreach (GlueStatusLabel label in labels)
                if (label != null) label.Show(step, Progress);
        }
    }
}
