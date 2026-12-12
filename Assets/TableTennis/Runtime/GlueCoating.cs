using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Liquid glue on a flat surface: it is poured on in puddles and spread into a film with a roller.
    /// The surface is this object's local X-Z plane, inside <see cref="outline"/>. The glue lives in a
    /// grid of <see cref="Resolution"/> x <see cref="Resolution"/> cells over a square of side
    /// <see cref="width"/>; each cell holds an amount measured in film thicknesses (1 = a thin, even
    /// coat). The grid is drawn into a texture on this object's renderer: a film is translucent,
    /// a puddle is opaque and shaded by its slope so that it reads as liquid.
    /// A little glue goes a long way: a blob the size of a coin holds enough film for a whole blade face.
    /// Used by <see cref="AssemblyStation"/> for the blade face and for each rubber sheet; the bottle and
    /// the roller reach it through the station.
    /// </summary>
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class GlueCoating : MonoBehaviour
    {
        [Tooltip("Edge of the area that can hold glue, as x/z points in this object's space.")]
        public Vector2[] outline;
        [Tooltip("Side of the square the glue grid covers, in metres.")]
        public float width = .18f;

        // ---- Tuning ----
        const int Resolution = 128;
        const float CoatedFrom = .55f;        // film thicknesses from which a cell counts as coated
        const float PuddleFrom = 3f;          // film thicknesses from which a cell counts as a puddle still to spread
        const float PuddleLimit = 30f;        // glue deeper than this runs out to the neighbouring cells; higher = smaller, thicker blobs
        const float PuddleFlow = .2f;         // share of that excess that moves to each lower neighbour per flow step
        const int FlowStepsPerFrame = 3;      // more steps: the glue runs out faster, as if it were thinner
        const float RestsWithin = .05f;       // a puddle this close to the limit has stopped moving
        const float PourRadius = .006f;       // metres; size of the spot where a stream of glue lands
        const float LandsFromAbove = .01f;    // metres; the blade's collision boxes stand a few mm proud of the wood,
        const float LandsFromBelow = .004f;   //         so glue that is stopped this close to the surface counts as on it
        const float FacingUp = .5f;           // the surface takes glue while it is tilted less than 60 degrees (cosine of the tilt)
        const float RollerPickUp = .7f;       // share of the glue above film thickness that a roller lifts per frame
        const float RollerHover = .025f;      // metres a roller may stay above the surface and still count as touching...
        const float RollerSink = .03f;        // ...or be pushed through it: nothing stops the hand at a virtual surface
        const float RollerContact = .012f;    // metres; half the width of the strip a roller touches
        const float FilmOpacity = .9f;        // how quickly glue turns opaque with depth
        const float ReliefStrength = .05f;    // how strongly a puddle's slope is shaded

        float[] amount;                       // glue per cell, in film thicknesses
        float[] flow;                         // scratch: glue moving into (+) or out of (-) each cell this frame
        bool[] holdsGlue;                     // cells inside the outline
        Color32[] pixels;
        Texture2D texture;
        MeshRenderer surface;
        int cells, coated, pooled;
        RectInt toDraw;                       // cells whose colour is out of date; empty when the texture is current
        RectInt unsettled;                    // cells where a puddle may still be running out; empty when all glue rests

        /// <summary>Share of the surface that has at least a thin coat, 0 to 1.</summary>
        public float Coverage => cells == 0 ? 0f : (float)coated / cells;

        /// <summary>True while glue stands in a blob or puddle somewhere, waiting to be spread.</summary>
        public bool HasPuddle => pooled > 0;

        float CellSize => width / Resolution;
        float CellArea => CellSize * CellSize;

        // A loose sheet can be picked up and turned over: glue only goes on while its glue side is shown and faces up.
        bool TakesGlue => surface.enabled && transform.up.y > FacingUp;

        void Awake() => Prepare();

        void Prepare()
        {
            if (texture != null) return;
            surface = GetComponent<MeshRenderer>();
            amount = new float[Resolution * Resolution];
            flow = new float[amount.Length];
            holdsGlue = new bool[amount.Length];
            pixels = new Color32[amount.Length];
            for (int i = 0; i < amount.Length; i++)
            {
                holdsGlue[i] = InsideOutline(CellCentre(i % Resolution, i / Resolution));
                if (holdsGlue[i]) cells++;
                pixels[i] = new Color32(255, 255, 255, 0);
            }
            texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
            {
                name = "Liquid glue",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            // A property block leaves the shared material asset untouched.
            var block = new MaterialPropertyBlock();
            surface.GetPropertyBlock(block);
            block.SetTexture("_BaseMap", texture);
            surface.SetPropertyBlock(block);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
        }

        // ---- Grid geometry ----
        // Cell (x, y) covers local x and z; the film mesh's UVs use the same mapping.

        Vector2 CellCentre(int x, int y) => new Vector2((x + .5f) / Resolution - .5f, (y + .5f) / Resolution - .5f) * width;

        int CellAlong(float local) => Mathf.FloorToInt((local / width + .5f) * Resolution);

        static bool OnGrid(int x, int y) => x >= 0 && y >= 0 && x < Resolution && y < Resolution;

        bool HoldsGlueAt(Vector2 local)
        {
            int x = CellAlong(local.x), y = CellAlong(local.y);
            return OnGrid(x, y) && holdsGlue[y * Resolution + x];
        }

        bool InsideOutline(Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
            {
                Vector2 a = outline[i], b = outline[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        // The cells from (x0, y0) to (x1, y1) inclusive, clipped to the grid.
        static RectInt Cells(int x0, int y0, int x1, int y1)
        {
            x0 = Mathf.Max(x0, 0);
            y0 = Mathf.Max(y0, 0);
            x1 = Mathf.Min(x1, Resolution - 1);
            y1 = Mathf.Min(y1, Resolution - 1);
            return new RectInt(x0, y0, Mathf.Max(0, x1 - x0 + 1), Mathf.Max(0, y1 - y0 + 1));
        }

        RectInt CellsAround(Vector2 from, Vector2 to, float margin)
            => Cells(CellAlong(Mathf.Min(from.x, to.x) - margin), CellAlong(Mathf.Min(from.y, to.y) - margin),
                     CellAlong(Mathf.Max(from.x, to.x) + margin), CellAlong(Mathf.Max(from.y, to.y) + margin));

        static bool IsEmpty(RectInt area) => area.width <= 0 || area.height <= 0;

        static RectInt Union(RectInt a, RectInt b)
        {
            if (IsEmpty(a)) return b;
            if (IsEmpty(b)) return a;
            return Cells(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax) - 1, Mathf.Max(a.yMax, b.yMax) - 1);
        }

        // The same cells and one more ring around them.
        static RectInt Grown(RectInt area) => IsEmpty(area) ? area : Cells(area.xMin - 1, area.yMin - 1, area.xMax, area.yMax);

        static RectInt WholeGrid => Cells(0, 0, Resolution - 1, Resolution - 1);

        // Every change to a cell goes through here so that the coated and puddle counts stay right.
        void Set(int index, float value)
        {
            float before = amount[index];
            coated += AtLeast(value, CoatedFrom) - AtLeast(before, CoatedFrom);
            pooled += AtLeast(value, PuddleFrom) - AtLeast(before, PuddleFrom);
            amount[index] = value;
        }

        static int AtLeast(float value, float threshold) => value >= threshold ? 1 : 0;

        // ---- Pouring ----

        /// <summary>
        /// True if a drop falling from <paramref name="from"/> to <paramref name="to"/> (world space) comes down
        /// on the surface; <paramref name="to"/> then becomes the point where it lands.
        /// </summary>
        public bool Catches(Vector3 from, ref Vector3 to)
        {
            Prepare();
            if (!TakesGlue) return false;
            Vector3 above = transform.InverseTransformPoint(from), below = transform.InverseTransformPoint(to);
            if (above.y <= 0f || below.y > 0f) return false;
            Vector3 landing = Vector3.Lerp(above, below, above.y / (above.y - below.y));
            if (!HoldsGlueAt(new Vector2(landing.x, landing.z))) return false;
            to = transform.TransformPoint(landing);
            return true;
        }

        /// <summary>
        /// Adds glue where a stream lands. <paramref name="filmArea"/> is the amount, given as the area in
        /// square metres it would cover as a thin film. Glue that lands beside the surface is lost.
        /// Returns true if any stayed on the surface.
        /// </summary>
        public bool Pour(Vector3 worldPoint, float filmArea)
        {
            Prepare();
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            if (!TakesGlue || filmArea <= 0f || local.y > LandsFromAbove || local.y < -LandsFromBelow) return false;
            var centre = new Vector2(local.x, local.z);
            RectInt area = CellsAround(centre, centre, PourRadius);

            // First pass: how the landing spot is shared between its cells (more in the middle).
            float shares = 0f;
            foreach (Vector2Int cell in area.allPositionsWithin) shares += PourShare(cell, centre);
            if (shares <= 0f) return false;

            float perShare = filmArea / CellArea / shares;
            bool landed = false;
            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                int index = cell.y * Resolution + cell.x;
                if (!holdsGlue[index]) continue;
                Set(index, amount[index] + PourShare(cell, centre) * perShare);
                landed = true;
            }
            if (!landed) return false;
            toDraw = Union(toDraw, area);
            unsettled = Union(unsettled, area);
            return true;
        }

        float PourShare(Vector2Int cell, Vector2 centre)
            => Mathf.Clamp01(1f - Vector2.Distance(CellCentre(cell.x, cell.y), centre) / (PourRadius + CellSize));

        // One step of puddles levelling out: a cell deeper than the limit passes part of its excess to each
        // lower neighbour. All moves are worked out from the same starting state, then applied together,
        // so a puddle spreads evenly in every direction.
        void LetPuddlesRunOut()
        {
            RectInt reach = Grown(unsettled);
            bool moved = false;
            foreach (Vector2Int cell in unsettled.allPositionsWithin)
            {
                int index = cell.y * Resolution + cell.x;
                float excess = amount[index] - PuddleLimit;
                if (excess <= RestsWithin) continue;
                float share = excess * PuddleFlow;
                moved |= PlanFlow(index, cell.x - 1, cell.y, share);
                moved |= PlanFlow(index, cell.x + 1, cell.y, share);
                moved |= PlanFlow(index, cell.x, cell.y - 1, share);
                moved |= PlanFlow(index, cell.x, cell.y + 1, share);
            }
            if (!moved)
            {
                unsettled = default;
                return;
            }
            foreach (Vector2Int cell in reach.allPositionsWithin)
            {
                int index = cell.y * Resolution + cell.x;
                if (flow[index] == 0f) continue;
                Set(index, amount[index] + flow[index]);
                flow[index] = 0f;
            }
            unsettled = reach;
            toDraw = Union(toDraw, reach);
        }

        bool PlanFlow(int from, int x, int y, float share)
        {
            if (!OnGrid(x, y)) return false;
            int to = y * Resolution + x;
            if (!holdsGlue[to] || amount[to] >= amount[from]) return false;      // not over the edge, not uphill
            flow[from] -= share;
            flow[to] += share;
            return true;
        }

        // ---- Spreading ----

        /// <summary>
        /// A roller lying on the surface lifts glue off puddles and lays it down as a film where there is none.
        /// The roller is a cylinder: <paramref name="centre"/> and <paramref name="axis"/> in world space,
        /// <paramref name="halfLength"/> and <paramref name="radius"/> in metres. <paramref name="carried"/>
        /// is the glue on the roller, in square metres of film; what it lifts beyond
        /// <paramref name="capacity"/> is squeezed off and lost. Returns true if any glue moved.
        /// </summary>
        public bool SpreadWithRoller(Vector3 centre, Vector3 axis, float halfLength, float radius, ref float carried, float capacity)
        {
            Prepare();
            Vector3 localCentre = transform.InverseTransformPoint(centre);
            Vector3 localAxis = transform.InverseTransformDirection(axis).normalized;
            bool touching = localCentre.y < radius + RollerHover && localCentre.y > -(radius + RollerSink);
            bool lyingFlat = Mathf.Abs(localAxis.y) < .5f;
            if (!TakesGlue || !touching || !lyingFlat) return false;

            // The roller touches the surface along a strip under its axis.
            var middle = new Vector2(localCentre.x, localCentre.z);
            Vector2 along = new Vector2(localAxis.x, localAxis.z).normalized * halfLength;
            Vector2 from = middle - along, to = middle + along;
            RectInt area = CellsAround(from, to, RollerContact);

            float onRoller = carried / CellArea, mostOnRoller = capacity / CellArea;     // in cells of film
            bool moved = false;
            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                int index = cell.y * Resolution + cell.x;
                if (!holdsGlue[index] || DistanceToSegment(CellCentre(cell.x, cell.y), from, to) > RollerContact) continue;
                float here = amount[index];
                float change = here > 1f ? -(here - 1f) * RollerPickUp      // lift most of what stands above a film
                                         : Mathf.Min(1f - here, onRoller);   // lay a film where it is thin or missing
                if (change == 0f) continue;
                Set(index, here + change);
                onRoller = Mathf.Min(onRoller - change, mostOnRoller);
                moved |= Mathf.Abs(change) > .001f;
            }
            carried = onRoller * CellArea;
            if (moved) toDraw = Union(toDraw, area);
            return moved;
        }

        static float DistanceToSegment(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 segment = to - from;
            float along = segment.sqrMagnitude < 1e-12f ? 0f : Mathf.Clamp01(Vector2.Dot(point - from, segment) / segment.sqrMagnitude);
            return Vector2.Distance(point, from + segment * along);
        }

        // ---- Whole-surface operations ----

        /// <summary>
        /// Leaves the whole surface with one thin, even coat: closes the last small gaps and flattens what
        /// is left of any blob. For a surface that is nearly covered already.
        /// </summary>
        public void Level()
        {
            Prepare();
            for (int i = 0; i < amount.Length; i++)
                if (holdsGlue[i] && amount[i] != 1f) Set(i, 1f);
            unsettled = default;
            toDraw = WholeGrid;
        }

        /// <summary>Removes all glue and shows the (empty) surface again.</summary>
        public void Clear()
        {
            Prepare();
            System.Array.Clear(amount, 0, amount.Length);
            coated = pooled = 0;
            unsettled = default;
            surface.enabled = true;
            toDraw = WholeGrid;
        }

        /// <summary>Stops drawing the glue and stops taking more, until <see cref="Clear"/>.</summary>
        public void Hide()
        {
            Prepare();
            surface.enabled = false;
        }

        // ---- Drawing ----

        void LateUpdate()
        {
            for (int step = 0; step < FlowStepsPerFrame && !IsEmpty(unsettled); step++) LetPuddlesRunOut();
            if (IsEmpty(toDraw)) return;
            // One ring wider: a cell's shading depends on its neighbours.
            foreach (Vector2Int cell in Grown(toDraw).allPositionsWithin)
                pixels[cell.y * Resolution + cell.x] = Colour(cell.x, cell.y);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            toDraw = default;
        }

        // Opacity from the depth of the glue; brightness from its slope, as if lit from one side.
        Color32 Colour(int x, int y)
        {
            float alpha = 1f - Mathf.Exp(-FilmOpacity * AmountAt(x, y));
            float slope = (AmountAt(x + 1, y) - AmountAt(x - 1, y) + AmountAt(x, y + 1) - AmountAt(x, y - 1)) * .7f;
            float brightness = Mathf.Clamp01(.92f + Mathf.Clamp(-slope * ReliefStrength, -.2f, .08f));
            byte white = (byte)Mathf.RoundToInt(255f * brightness);
            byte warmWhite = (byte)Mathf.RoundToInt(255f * brightness * .97f);
            return new Color32(white, white, warmWhite, (byte)Mathf.RoundToInt(255f * alpha));
        }

        float AmountAt(int x, int y)
            => amount[Mathf.Clamp(y, 0, Resolution - 1) * Resolution + Mathf.Clamp(x, 0, Resolution - 1)];

        void OnDestroy()
        {
            if (texture == null) return;
            if (Application.isPlaying) Destroy(texture);
            else DestroyImmediate(texture);
        }
    }
}
