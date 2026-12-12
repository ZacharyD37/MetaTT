using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// A hand tool that acts on the assembly station while it is held:
    ///   Glue     the bottle. Squeezing the trigger sends a stream of glue out of the nozzle; it falls like a
    ///            liquid and puddles where it lands on the blade or on the rubber sheet.
    ///   Roller   spreads those puddles into a thin film wherever its head rolls. No trigger needed.
    ///            Its head turns white while it carries glue.
    ///   Trimmer  the knife. With the trigger held, its tip cuts along the guide around the blade.
    /// A bare tracked hand has no trigger: there the bottle pours when it is tipped nozzle-down and the
    /// knife cuts whenever it is held.
    /// The station decides what the work achieves; this component only reports where the tool is working.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class AssemblyTool : MonoBehaviour
    {
        public enum ToolKind { Glue, Roller, Trimmer }
        public ToolKind kind;
        [Tooltip("Glue: the nozzle. Roller: the outside of the head. Trimmer: the point of the blade.")]
        public Transform tip;
        public AssemblyStation station;
        [Tooltip("Glue bottle only: the line that draws the stream of glue.")]
        public LineRenderer stream;
        [Tooltip("Roller only: the part of the model that turns glue-white while the roller carries glue.")]
        public Renderer rollerSurface;

        // ---- Tuning: glue bottle ----
        const float GlueRate = .04f;           // square metres of thin film per second at a full squeeze: half a second covers a blade face (.02), a second a rubber sheet (.032)
        const float SqueezeFrom = .08f;        // trigger travel before any glue comes out
        const float SlowestStream = .25f;      // metres per second at the nozzle with a light squeeze...
        const float FastestStream = .8f;       // ...and with a full one
        const float BareHandSqueeze = .6f;     // squeeze used when a bare hand tips the bottle
        const float PouringTilt = .35f;        // bare hand: how far below level the nozzle must point (sine of the angle, about 20 degrees)
        const float StreamStep = .02f;         // seconds of flight between two points of the drawn stream
        const int StreamPoints = 26;           // the stream is followed for StreamStep * (StreamPoints - 1) seconds, about a metre of fall
        // ---- Tuning: roller ----
        const float RollerLoad = .035f;        // square metres of film the roller can carry: a little more than one rubber sheet needs
        const float RollerLooksCoatedAt = .008f;   // square metres of film on the roller at which it looks fully white
        static readonly Color GlueWhite = new Color(.96f, .95f, .91f);
        static readonly int BaseColour = Shader.PropertyToID("_BaseColor");
        // ---- Tuning: feedback ----
        const float PulseEvery = .11f;         // seconds between the ticks of sound and vibration while a tool works

        HeldState held;
        AudioSource audioSource;
        AudioClip contactClip;
        float nextPulse;
        CapsuleCollider rollerHead;             // roller only: its head, a cylinder lying across the handle
        float glueOnRoller;                     // roller only: square metres of film it carries
        float shownGlueOnRoller;                // roller only: the amount its colour currently shows
        Color rollerColour;                     // roller only: its own colour, without glue
        MaterialPropertyBlock rollerTint;
        readonly Vector3[] streamPath = new Vector3[StreamPoints];

        void Awake()
        {
            held = HeldState.For(gameObject);
            audioSource = GetComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1;
            audioSource.minDistance = .3f;
            audioSource.maxDistance = 4;
            audioSource.dopplerLevel = 0;
            contactClip = CreateContactClip();
            if (kind == ToolKind.Roller && !TryGetComponent(out rollerHead))
                Debug.LogWarning("[MetaTT] The roller has no CapsuleCollider for its head, so it cannot spread glue.", this);
            if (rollerSurface != null && rollerSurface.sharedMaterial != null && rollerSurface.sharedMaterial.HasProperty(BaseColour))
                rollerColour = rollerSurface.sharedMaterial.GetColor(BaseColour);
            else rollerSurface = null;      // nothing to tint
            HideStream();
        }

        // A tenth of a second of filtered noise with a tone that differs per tool. No audio asset to credit.
        AudioClip CreateContactClip()
        {
            const int sampleRate = 24000;
            var samples = new float[2400];
            float pitch = kind == ToolKind.Roller ? 110 : kind == ToolKind.Glue ? 380 : 1350;
            uint state = 4523;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)sampleRate;
                state = 1664525u * state + 1013904223u;
                float noise = (state >> 8) / 8388607.5f - 1;
                float tone = Mathf.Sin(2 * Mathf.PI * pitch * t);
                samples[i] = (.1f * noise + .04f * tone) * Mathf.Sin(Mathf.PI * i / samples.Length);
            }
            var clip = AudioClip.Create(kind + " contact", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnDestroy() { if (contactClip != null) Destroy(contactClip); }

        void OnDisable() => HideStream();

        void Update()
        {
            if (tip == null || station == null) return;
            if (!held.IsHeld)
            {
                HideStream();       // a bottle that is put down stops pouring
                return;
            }
            if (!Work() || Time.time <= nextPulse) return;
            nextPulse = Time.time + PulseEvery;
            audioSource.PlayOneShot(contactClip, .45f);
            held.Pulse(.12f, .025f);
        }

        // Does this frame's work. Returns true if the tool did something the hand should feel.
        bool Work()
        {
            switch (kind)
            {
                case ToolKind.Glue: return SqueezeGlue();
                case ToolKind.Roller: return RollGlue();
                default: return Cut();
            }
        }

        // ---- Glue bottle ----

        bool SqueezeGlue()
        {
            float squeeze = Squeeze();
            if (squeeze <= 0f)
            {
                HideStream();
                return false;
            }
            int points = FollowStream(squeeze, out bool landed);
            if (landed) station.PourGlue(streamPath[points - 1], GlueRate * squeeze * Time.deltaTime);
            DrawStream(points);
            return true;
        }

        // How hard the bottle is squeezed, 0 to 1.
        float Squeeze()
        {
            if (held.ControllerInHand) return Mathf.InverseLerp(SqueezeFrom, 1f, held.TriggerValue);
            return NozzleDirection.y < -PouringTilt ? BareHandSqueeze : 0f;
        }

        // The bottle's origin is the middle of its base, so the nozzle points away from it.
        Vector3 NozzleDirection => (tip.position - transform.position).normalized;

        // Follows the glue from the nozzle, falling under gravity, until it lands or has fallen out of view.
        // Fills streamPath and returns how many of its points are used; the last one is where the glue ends.
        int FollowStream(float squeeze, out bool landed)
        {
            Vector3 position = tip.position;
            Vector3 velocity = NozzleDirection * Mathf.Lerp(SlowestStream, FastestStream, squeeze);
            streamPath[0] = position;
            int points = 1;
            landed = false;
            while (points < StreamPoints && !landed)
            {
                Vector3 next = position + velocity * StreamStep + Physics.gravity * (.5f * StreamStep * StreamStep);
                velocity += Physics.gravity * StreamStep;
                landed = station.CatchesGlue(position, ref next) || HitsSomething(position, ref next);
                streamPath[points++] = next;
                position = next;
            }
            return points;
        }

        // True if something solid lies between the two points; "to" then becomes the point where it is hit.
        bool HitsSomething(Vector3 from, ref Vector3 to)
        {
            if (!Physics.Linecast(from, to, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            if (hit.collider.transform.IsChildOf(transform)) return false;      // the bottle does not catch its own glue
            to = hit.point;
            return true;
        }

        void DrawStream(int points)
        {
            if (stream == null) return;
            stream.enabled = true;
            stream.positionCount = points;
            stream.SetPositions(streamPath);
        }

        void HideStream()
        {
            if (stream != null) stream.enabled = false;
        }

        // ---- Roller ----

        bool RollGlue()
        {
            if (rollerHead == null) return false;
            Transform head = rollerHead.transform;
            Vector3 centre = head.TransformPoint(rollerHead.center);
            Vector3 axis = head.TransformDirection(AxisOf(rollerHead));
            bool spread = station.SpreadGlue(centre, axis, rollerHead.height * .5f, rollerHead.radius, ref glueOnRoller, RollerLoad);
            ShowGlueOnRoller();
            return spread;
        }

        // The roller's head goes from its own colour to glue-white as it picks glue up, and back as it lays it down.
        void ShowGlueOnRoller()
        {
            if (rollerSurface == null || Mathf.Approximately(glueOnRoller, shownGlueOnRoller)) return;
            shownGlueOnRoller = glueOnRoller;
            rollerTint ??= new MaterialPropertyBlock();     // a property block leaves the shared material untouched
            rollerSurface.GetPropertyBlock(rollerTint);
            rollerTint.SetColor(BaseColour, Color.Lerp(rollerColour, GlueWhite, Mathf.Clamp01(glueOnRoller / RollerLooksCoatedAt)));
            rollerSurface.SetPropertyBlock(rollerTint);
        }

        // CapsuleCollider.direction: 0, 1, 2 for the local x, y, z axis.
        static Vector3 AxisOf(CapsuleCollider capsule)
            => capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;

        // ---- Knife ----

        bool Cut()
        {
            bool cutting = held.TriggerHeld || !held.ControllerInHand;
            return cutting && station.Trim(tip.position, Time.deltaTime);
        }
    }
}
