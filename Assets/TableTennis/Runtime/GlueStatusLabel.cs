using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TableTennis
{
    /// <summary>
    /// One line of the glue guide: says what to do next on one surface ("SQUEEZE GLUE", "ROLL IT OUT",
    /// "DONE") and, if it has a bar, how much of the surface is coated.
    /// The same component is used for a row on the guide panel and for a label printed on the work mat.
    /// <see cref="AssemblyStation"/> feeds it through a <see cref="GlueSurface"/>.
    /// </summary>
    public sealed class GlueStatusLabel : MonoBehaviour
    {
        [Tooltip("The text that says what to do next.")]
        public TMP_Text status;
        [Tooltip("Optional: the bar that grows as the surface gets coated. Its pivot must be on its left edge.")]
        public RectTransform bar;
        [Tooltip("Width of the bar when the surface is fully coated, in canvas units.")]
        public float barWidth = 360f;

        // ---- Wording and colours ----
        static readonly Color ToDo = new Color(1f, .78f, .25f);        // amber: needs the bottle
        static readonly Color Working = new Color(.2f, .82f, .83f);    // teal: needs the roller
        static readonly Color Finished = new Color(.45f, .9f, .5f);    // green

        GlueStep shownStep = (GlueStep)(-1);
        int shownPercent = -1;
        Graphic barGraphic;

        /// <param name="progress">Share of the coat that is there, 0 to 1.</param>
        public void Show(GlueStep step, float progress)
        {
            int percent = Mathf.RoundToInt(progress * 100f);
            // Called every frame while glue moves: only touch the canvas when what it shows has changed.
            if (step == shownStep && percent == shownPercent) return;
            shownStep = step;
            shownPercent = percent;

            Color colour = ColourOf(step);
            if (status != null)
            {
                status.text = TextOf(step);
                status.color = colour;
            }
            if (bar == null) return;
            if (barGraphic == null) barGraphic = bar.GetComponent<Graphic>();
            if (barGraphic != null) barGraphic.color = colour;
            float width = step == GlueStep.Waiting ? 0f : barWidth * percent / 100f;
            bar.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        static string TextOf(GlueStep step)
        {
            switch (step)
            {
                case GlueStep.Squeeze: return "SQUEEZE GLUE";
                case GlueStep.Roll: return "ROLL IT OUT";
                case GlueStep.MoreGlue: return "ADD GLUE";
                case GlueStep.Done: return "DONE";
                default: return "";
            }
        }

        static Color ColourOf(GlueStep step)
        {
            switch (step)
            {
                case GlueStep.Roll: return Working;
                case GlueStep.Done: return Finished;
                default: return ToDo;
            }
        }
    }
}
