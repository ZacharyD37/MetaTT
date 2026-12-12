using System;
using UnityEngine;

namespace TableTennis
{
    /// <summary>What the match ball touched.</summary>
    public enum BallTouch { PlayerHalf, OpponentHalf, Net, PlayerRacket, Other }

    /// <summary>
    /// The one ball of a match against the opponent. It reports what it touches, in the terms the
    /// referee needs, and can be put into play, carried by a hand, and put away.
    /// The table's two halves are told apart in the table's own space: the player's half is z below 0.
    /// Setup: on a copy of a serving-machine ball, with the table, its playing-surface collider and
    /// the net's colliders filled in (the Editor menu MetaTT > Setup > Set Up Match does it).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(TableTennisBall))]
    public sealed class MatchBall : MonoBehaviour
    {
        const float FlatEnough = .5f;       // a contact whose normal points up at least this much is on top of the table, not on its edge

        [Tooltip("The table's root. Its local space is table space: x across, z along, the player at z below 0.")]
        public Transform table;
        public Collider playingSurface;
        [Tooltip("The net and its posts.")]
        public Collider[] net;

        /// <summary>Raised when the ball starts touching something.</summary>
        public event Action<BallTouch> Touched;

        // Looked up on first use: the ball is switched off between points, and may be asked about before it has ever been on.
        Rigidbody body;
        TableTennisBall ball;
        Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();
        TableTennisBall Ball => ball != null ? ball : ball = GetComponent<TableTennisBall>();

        public bool IsInPlay => gameObject.activeSelf;
        /// <summary>True while a hand has grabbed the ball itself.</summary>
        public bool IsGrabbed => Ball.IsHeld;
        public Vector3 Position => table.InverseTransformPoint(Body.position);
        public Vector3 Velocity => table.InverseTransformDirection(Body.linearVelocity);
        public Vector3 Spin => table.InverseTransformDirection(Body.angularVelocity);

        // ---- Moving the ball: positions and velocities in table space ----

        /// <summary>Puts the ball at a place and sends it off.</summary>
        public void Launch(Vector3 position, Vector3 velocity, Vector3 spin)
        {
            Show(position);
            Body.detectCollisions = true;
            Body.useGravity = true;
            Body.linearVelocity = table.TransformDirection(velocity);
            Body.angularVelocity = table.TransformDirection(spin);
            Body.WakeUp();
        }

        /// <summary>Holds the ball still at a place (a hand carries it): no gravity, touching nothing. Call every frame.</summary>
        public void Carry(Vector3 position)
        {
            Show(position);
            Body.detectCollisions = false;
            Body.useGravity = false;
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
        }

        public void PutAway() => gameObject.SetActive(false);

        /// <summary>
        /// The sound of a stroke made without a physical racket (the opponent's): the hit by the
        /// speed the ball met the rubber with, the brush by the speed the rubber slid across it, m/s.
        /// </summary>
        public void SoundOfStroke(float hitSpeed, float slipSpeed) => Ball.PlayStruck(hitSpeed, slipSpeed);

        void Show(Vector3 position)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Vector3 world = table.TransformPoint(position);
            Body.position = world;
            transform.position = world;
            Ball.ClearFloorContact();
        }

        // ---- What it touches ----

        void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount > 0) Touched?.Invoke(Classify(collision));
        }

        BallTouch Classify(Collision collision)
        {
            Collider other = collision.collider;
            ContactPoint contact = collision.GetContact(0);
            if (other == playingSurface)
            {
                if (Mathf.Abs(contact.normal.y) < FlatEnough) return BallTouch.Other;       // the edge of the table top
                return table.InverseTransformPoint(contact.point).z < 0f ? BallTouch.PlayerHalf : BallTouch.OpponentHalf;
            }
            if (Array.IndexOf(net, other) >= 0) return BallTouch.Net;
            Rigidbody struckBy = collision.rigidbody;
            // A racket lying on the table is an obstacle, not a stroke.
            if (struckBy != null && struckBy.TryGetComponent(out TableTennisRacket _) && HeldState.For(struckBy.gameObject).IsHeld)
                return BallTouch.PlayerRacket;
            return BallTouch.Other;
        }
    }
}
