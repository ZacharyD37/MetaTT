using System.Collections.Concurrent;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TableTennis
{
    /// <summary>
    /// A regulation-size ball using PhysX contacts, quadratic air drag, spin lift, and positional sound.
    /// Lift is a bounded gameplay approximation, not a calibrated model of a specific ball or rubber.
    /// Use a uniformly scaled 40 mm sphere and a non-trigger SphereCollider.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider), typeof(AudioSource))]
    public sealed class TableTennisBall : MonoBehaviour
    {
        public const float DiameterMetres = 0.04f;
        public const float MassKilograms = 0.0027f;
        public const float AirDensity = 1.225f;
        public const float DefaultDragCoefficient = 0.47f;
        public const float DefaultSpinLift = 0.6f;
        public const float MaximumLiftCoefficient = 0.35f;
        public const float RecommendedRestitution = 0.90f;
        public const float RecommendedFixedDeltaTime = 1f / 180f;
        // The fastest the engine may push a ball out of something it overlaps, m/s (the project's
        // default is 10). A ball caught between the racket and the table, or overlapped by a racket
        // that tracking moved onto it, then comes clear gently instead of being shot out.
        public const float FastestPushOut = 2f;

        [Tooltip("Optional reset location. Without one, the initial scene pose is used.")]
        public Transform resetPoint;
        [Tooltip("A ball outside this volume returns to its reset position. Held balls are excluded.")]
        public Bounds recoveryBounds = new Bounds(new Vector3(0f, 4f, 0f), new Vector3(30f, 10f, 30f));
        [Range(0f, 1.2f)] public float dragCoefficient = DefaultDragCoefficient;
        [Tooltip("Spin-to-flight strength. Zero disables lift; contact spin still uses PhysX friction.")]
        [Range(0f, 1.2f)] public float spinLift = DefaultSpinLift;
        [Range(0f, 1f)] public float impactVolume = 0.65f;

        Rigidbody body;
        HeldState held;
        AudioSource impactSource;
        AudioClip generatedImpact;
        AudioClip generatedRubberImpact;
        AudioClip generatedBrush;
        // Rubber sliding across the ball is heard from this speed on, and at full strength by the second, m/s.
        const float BrushHeardFrom = 2f, BrushFullAt = 10f;

        // ---- How loud a contact is ----
        // The sounds are placed at the ball. Up to this distance from the ears they are heard at
        // full strength, beyond it they fall off with the distance: a bounce on the player's half
        // is loud, one on the far half clearly quieter. (Until build 20 this was 0.4 m, which left
        // a bounce one metre away at an eighth of its strength: too quiet to notice in the headset.)
        const float FullStrengthWithin = 1.2f, HeardUpTo = 15f;
        const float Loudness = 1.5f;                // multiplies impactVolume (0.65 in the scenes), so a hard contact plays at full volume
        const float QuietestContact = .3f;          // share of full volume a contact that only just counts is played at
        const float TableLoudAt = 3.5f, RubberLoudAt = 6f;     // m/s into the surface at which a contact is at full volume
        const float ClipPeak = .95f;                // the generated clips are scaled to this peak
        const float SlowestHeard = .15f;            // m/s: slower contacts (a ball rolling to rest) make no sound
        const float ShortestBetweenSounds = .025f;  // seconds
        const int SoundsReported = 8;               // this many sounds per run are written to the log, to check them from a headset log
        static int soundsReported;
        int colliderId;
        static readonly ConcurrentDictionary<int, byte> ballColliders = new ConcurrentDictionary<int, byte>();

        public static bool IsBallCollider(int id) => ballColliders.ContainsKey(id);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearContactRegistry()
        {
            ballColliders.Clear();
            soundsReported = 0;
        }

        void OnEnable()
        {
            colliderId = GetComponent<SphereCollider>().GetInstanceID();
            ballColliders.TryAdd(colliderId, 0);
            ClearFloorContact();
            IgnorePlayerBodyCollisions();
        }

        void OnDisable() => ballColliders.TryRemove(colliderId, out _);
        Vector3 initialPosition;
        Quaternion initialRotation;
        float lastImpactTime = -1f;

        public bool IsHeld => held != null && held.IsHeld;
        public bool HasTouchedFloor { get; private set; }
        public float FirstFloorContactTime { get; private set; }

        public void ClearFloorContact()
        {
            HasTouchedFloor = false;
            FirstFloorContactTime = float.PositiveInfinity;
        }

        void IgnorePlayerBodyCollisions()
        {
            // The player's rig carries invisible solid colliders (the locomotion capsule, for one).
            // None of them may act as a backstop for serves. Reapply whenever a pooled ball is
            // enabled. All physical equipment still collides.
            var sphere = GetComponent<SphereCollider>();
            PhysicsScene world = gameObject.scene.GetPhysicsScene();
            foreach (var rig in FindObjectsByType<OVRCameraRig>(FindObjectsSortMode.None))
                foreach (var part in rig.GetComponentsInChildren<Collider>())
                    if (part.enabled && !part.isTrigger && part.gameObject.scene.GetPhysicsScene() == world)
                        Physics.IgnoreCollision(sphere, part, true);
            foreach (var capsule in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                if (capsule.enabled && capsule.gameObject.scene.GetPhysicsScene() == world)
                    Physics.IgnoreCollision(sphere, capsule, true);
        }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            held = HeldState.For(gameObject);
            impactSource = GetComponent<AudioSource>();
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            ConfigureRigidbody(body);
            if (!TryGetComponent<ContinuousContactFriction>(out _))
                gameObject.AddComponent<ContinuousContactFriction>();
            // Collider contact offsets are runtime settings; keep the 40 mm ball's margin at 1 mm.
            GetComponent<SphereCollider>().contactOffset = 0.001f;

            generatedImpact = CreateImpactClip();
            generatedRubberImpact = CreateImpactClip(true);
            generatedBrush = CreateBrushClip();
            impactSource.playOnAwake = false;
            impactSource.spatialBlend = 1f;
            impactSource.rolloffMode = AudioRolloffMode.Logarithmic;
            impactSource.minDistance = FullStrengthWithin;
            impactSource.maxDistance = HeardUpTo;
            impactSource.dopplerLevel = 0f;
        }

        void FixedUpdate()
        {
            if (IsHeld || body.isKinematic)
                return;

            if (!recoveryBounds.Contains(body.position))
            {
                ResetBall();
                return;
            }

            ApplyAirDrag(body, dragCoefficient);
            ApplySpinLift(body, spinLift);
        }

        public static void ConfigureRigidbody(Rigidbody target)
        {
            target.mass = MassKilograms;
            // A table-tennis ball is a thin hollow shell, not Unity's solid sphere.
            float radius = DiameterMetres * .5f;
            target.inertiaTensor = Vector3.one * ((2f / 3f) * MassKilograms * radius * radius);
            target.inertiaTensorRotation = Quaternion.identity;
            target.useGravity = true;
            target.linearDamping = 0f;
            target.angularDamping = 0.05f;
            target.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            target.interpolation = RigidbodyInterpolation.Interpolate;
            target.solverIterations = 12;
            target.solverVelocityIterations = 12;
            // Preserve strong brushing spin instead of clipping it on the next physics step.
            target.maxAngularVelocity = 1000f;
            target.maxDepenetrationVelocity = FastestPushOut;
            target.sleepThreshold = 0.003f;
        }

        // F = -0.5 rho Cd A |v| v. ForceMode.Force applies the actual 2.7 g body mass.
        public static void ApplyAirDrag(Rigidbody target, float coefficient = DefaultDragCoefficient)
        {
            if (target.isKinematic || target.IsSleeping())
                return;

            Vector3 velocity = target.linearVelocity;
            float area = Mathf.PI * DiameterMetres * DiameterMetres * 0.25f;
            target.AddForce(-0.5f * AirDensity * coefficient * area * velocity.magnitude * velocity,
                ForceMode.Force);
        }

        // Friction supplies spin during contact. In flight, omega cross velocity gives
        // topspin dip, backspin lift, and sidespin curve without applying a second hit impulse.
        public static Vector3 CalculateSpinLift(Vector3 velocity, Vector3 angularVelocity,
            float strength = DefaultSpinLift)
        {
            float speed = velocity.magnitude;
            if (speed < 0.1f || strength <= 0f)
                return Vector3.zero;

            Vector3 direction = velocity / speed;
            Vector3 transverseSpin = angularVelocity - Vector3.Dot(angularVelocity, direction) * direction;
            Vector3 liftAxis = Vector3.Cross(transverseSpin, direction);
            float spinRate = liftAxis.magnitude;
            if (spinRate < 0.001f)
                return Vector3.zero;

            float radius = DiameterMetres * 0.5f;
            float spinRatio = spinRate * radius / speed;
            float liftCoefficient = Mathf.Min(MaximumLiftCoefficient, strength * spinRatio);
            float area = Mathf.PI * radius * radius;
            return (0.5f * AirDensity * area * speed * speed * liftCoefficient) * (liftAxis / spinRate);
        }

        public static void ApplySpinLift(Rigidbody target, float strength = DefaultSpinLift)
        {
            if (target.isKinematic || target.IsSleeping())
                return;
            target.AddForce(CalculateSpinLift(target.linearVelocity, target.angularVelocity, strength),
                ForceMode.Force);
        }

        public void SetResetPose(Vector3 position, Quaternion rotation)
        {
            initialPosition = position;
            initialRotation = rotation;
        }

        [ContextMenu("Reset ball")]
        public void ResetBall()
        {
            if (!Application.isPlaying || IsHeld)
                return;
            if (body == null)
                body = GetComponent<Rigidbody>();

            Vector3 position = resetPoint != null ? resetPoint.position : initialPosition;
            Quaternion rotation = resetPoint != null ? resetPoint.rotation : initialRotation;
            ClearFloorContact();
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            body.WakeUp();
        }

        void OnCollisionEnter(Collision collision)
        {
            // Room floor and its thin locomotion surfaces are at world Y=0. Table contacts
            // must not start the pool return timer, and a downward wall contact is not a floor hit.
            if (!HasTouchedFloor && !IsHeld)
                for (int i = 0; i < collision.contactCount; i++)
                {
                    var contact = collision.GetContact(i);
                    if (contact.normal.y > .5f && Mathf.Abs(contact.point.y) < .04f)
                    {
                        HasTouchedFloor = true;
                        FirstFloorContactTime = Time.time;
                        break;
                    }
                }

            float speed = collision.relativeVelocity.magnitude;
            TableTennisRacket racket = collision.rigidbody != null
                ? collision.rigidbody.GetComponent<TableTennisRacket>() : null;
            bool rubber = racket != null;
            // A brush stroke and a hit immediately after a table bounce still need feedback.
            // The sound cooldown is independent of the racket's per-contact haptic handling.
            if (rubber) racket.NotifyBallImpact(speed);
            float normalSpeed = collision.contactCount > 0
                ? Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(0).normal)) : speed;
            PlayContact(rubber, speed, normalSpeed, rubber ? "racket" : collision.collider.name);
        }

        /// <summary>
        /// The sound of a stroke that the physics engine does not see (the opponent's racket is only
        /// shown): the click of the hit, by the speed the ball met the rubber with, and the hiss of
        /// the brush, by the speed the rubber slid across the ball. Both in m/s.
        /// </summary>
        public void PlayStruck(float hitSpeed, float slipSpeed)
        {
            PlayContact(true, hitSpeed, hitSpeed, "opponent's racket");
            PlayBrush(slipSpeed);
        }

        /// <summary>The click of a racket hit the rubber model answered, by the speed the ball came into the rubber with, m/s.</summary>
        public void PlayRubberHit(float approachSpeed) => PlayContact(true, approachSpeed, approachSpeed, "racket (rubber model)");

        // The click of a contact: on rubber or on anything else (the table, the net, the floor).
        // Harder contacts are louder and a little higher.
        void PlayContact(bool rubber, float speed, float normalSpeed, string on)
        {
            if (speed < SlowestHeard || Time.unscaledTime - lastImpactTime < ShortestBetweenSounds || generatedImpact == null)
                return;

            lastImpactTime = Time.unscaledTime;
            float hardness = Mathf.Clamp01(normalSpeed / (rubber ? RubberLoudAt : TableLoudAt));
            float volume = Mathf.Clamp01(Loudness * impactVolume * Mathf.Lerp(QuietestContact, 1f, hardness));
            impactSource.pitch = rubber ? Mathf.Clamp(.98f + normalSpeed * .015f, .98f, 1.15f)
                : Mathf.Clamp(.94f + speed * .025f, .94f, 1.25f);
            impactSource.PlayOneShot(rubber ? generatedRubberImpact : generatedImpact, volume);
            ReportSound(on, normalSpeed, volume);
        }

        // The first few sounds of a run go to the log with their volume and their distance from the
        // ears, so that "no sound" in the headset can be told apart from "not played".
        void ReportSound(string on, float normalSpeed, float volume)
        {
            if (soundsReported >= SoundsReported) return;
            soundsReported++;
            var ears = FindAnyObjectByType<AudioListener>();
            string distance = ears != null ? $"{Vector3.Distance(ears.transform.position, transform.position):0.0} m from the ears" : "no AudioListener found";
            Debug.Log($"[MetaTT] Ball sound {soundsReported}/{SoundsReported}: on {on}, {normalSpeed:0.0} m/s, volume {volume:0.00}, {distance}.");
        }

        /// <summary>
        /// The short hiss of rubber sliding across the ball, added to the click of a hit: louder the
        /// faster the slide (m/s), silent for a flat hit.
        /// </summary>
        public void PlayBrush(float slipSpeed)
        {
            float brush = Mathf.InverseLerp(BrushHeardFrom, BrushFullAt, slipSpeed);
            if (brush <= 0f || generatedBrush == null || IsHeld) return;
            impactSource.PlayOneShot(generatedBrush, Mathf.Clamp01(Loudness * impactVolume * Mathf.Lerp(.25f, 1f, brush)));
        }

        // Noise with the low tones taken out, rising quickly and dying away over about a tenth of a second.
        static AudioClip CreateBrushClip()
        {
            const int sampleRate = 44100;
            const int sampleCount = 6174;       // 0.14 s
            var samples = new float[sampleCount];
            uint noiseState = 40503;
            float lastNoise = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float time = (float)i / sampleRate;
                noiseState = 1664525u * noiseState + 1013904223u;
                float noise = (noiseState >> 8) / 8388607.5f - 1f;
                float hiss = noise - .9f * lastNoise;       // the difference of neighbours keeps the high tones
                lastNoise = noise;
                float attack = Mathf.Min(1f, time / .006f);
                samples[i] = .22f * hiss * attack * Mathf.Exp(-time * 30f);
            }
            ScaleToPeak(samples, ClipPeak * .8f);       // a hiss carries further than a click of the same peak
            AudioClip clip = AudioClip.Create("Original rubber brush", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        static AudioClip CreateImpactClip(bool rubber = false)
        {
            const int sampleRate = 44100;
            const int sampleCount = 2646;
            var samples = new float[sampleCount];
            uint noiseState = 15853;
            for (int i = 0; i < sampleCount; i++)
            {
                float time = (float)i / sampleRate;
                noiseState = 1664525u * noiseState + 1013904223u;
                float noise = (noiseState >> 8) / 8388607.5f - 1f;
                float tone = Mathf.Sin(2f * Mathf.PI * (rubber ? 1050f : 1850f) * time)
                    + (rubber ? .2f : .35f) * Mathf.Sin(2f * Mathf.PI * (rubber ? 2100f : 3200f) * time);
                float attack = Mathf.Min(1f, i / (rubber ? 66f : 10f));
                samples[i] = attack * (.42f * tone * Mathf.Exp(-time * (rubber ? 130f : 100f))
                    + (rubber ? .07f : .16f) * noise * Mathf.Exp(-time * 280f));
            }
            ScaleToPeak(samples, ClipPeak);
            AudioClip clip = AudioClip.Create(rubber ? "Original rubber contact" : "Original table-tennis contact", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // Makes the largest sample of the clip the given size, so the clip is as loud as it can be without distortion.
        static void ScaleToPeak(float[] samples, float peak)
        {
            float largest = 0f;
            for (int i = 0; i < samples.Length; i++) largest = Mathf.Max(largest, Mathf.Abs(samples[i]));
            if (largest < 1e-6f) return;
            float gain = peak / largest;
            for (int i = 0; i < samples.Length; i++) samples[i] *= gain;
        }

        void OnDestroy()
        {
            if (generatedImpact != null)
                Destroy(generatedImpact);
            if (generatedRubberImpact != null)
                Destroy(generatedRubberImpact);
            if (generatedBrush != null)
                Destroy(generatedBrush);
        }
    }
}
