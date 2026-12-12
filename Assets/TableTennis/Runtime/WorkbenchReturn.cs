using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Puts a dropped tool or part back where it started on the bench once it reaches the floor.
    /// The home pose is kept relative to the parent, because in mixed reality the whole station is
    /// moved after the scene has started: to the player, or onto a real table.
    /// </summary>
    public sealed class WorkbenchReturn : MonoBehaviour
    {
        const float FloorBand = .25f;   // metres above the floor that count as "dropped"
        Vector3 homePosition;
        Quaternion homeRotation;
        Rigidbody body;
        HeldState held;

        void Start()
        {
            RememberHome();
            body = GetComponent<Rigidbody>();
            held = HeldState.For(gameObject);
        }

        /// <summary>Makes the current pose the one to come back to. Used when the layout is rearranged.</summary>
        public void RememberHome()
        {
            homePosition = transform.localPosition;
            homeRotation = transform.localRotation;
        }

        void Update()
        {
            if (body == null || held.IsHeld || transform.position.y > FloorBand) return;
            Transform parent = transform.parent;
            Vector3 position = parent != null ? parent.TransformPoint(homePosition) : homePosition;
            Quaternion rotation = parent != null ? parent.rotation * homeRotation : homeRotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
