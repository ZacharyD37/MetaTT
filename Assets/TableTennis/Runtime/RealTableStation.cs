using System;
using System.Collections;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace TableTennis
{
    /// <summary>
    /// Mixed reality: puts the racket assembly station on a real table instead of the virtual bench.
    /// The table comes from the headset's room scan (MR Utility Kit anchors labelled TABLE). The
    /// station goes to the table edge nearest the player and faces them. The virtual worktop, legs
    /// and shelf are switched off, the parts and tools are laid out within arm's reach (a desk is
    /// much narrower than the 2.4 m bench), and the real tabletop gets an invisible collider so the
    /// parts rest on it.
    /// Positions are in "bench space": the station root's local space, in which the work surface is
    /// at benchTopHeight and the player stands on the +Z side, so the player's right is -X.
    /// If there is no room scan, or no table of a usable size, nothing here changes anything and
    /// RoomStartPose brings the virtual bench to the player as before.
    /// </summary>
    [DefaultExecutionOrder(-10000)]   // Awake must run before MR Utility Kit's, which reads its data source there
    [DisallowMultipleComponent]
    public sealed class RealTableStation : MonoBehaviour
    {
        public enum Column { Centre, PlayerLeft, PlayerRight }

        [Serializable]
        public struct Spot
        {
            public Transform item;
            [Tooltip("Where the item starts on a real table, in bench space.")]
            public Vector3 benchPosition;
            [Tooltip("Turn around the vertical axis, in bench space.")]
            public float yaw;
            [Tooltip("Side columns slide towards the centre when the table is narrow.")]
            public Column column;
        }

        [Header("Station")]
        [Tooltip("Root of the assembly station. Its local space is bench space.")]
        public Transform station;
        [Tooltip("Height of the work surface in bench space.")]
        public float benchTopHeight = .9f;
        [Tooltip("Switched off on a real table: the virtual bench itself and whatever needs more room than a desk has.")]
        public GameObject[] benchOnly;
        [Tooltip("Parts and tools that get a new starting place on a real table.")]
        public Spot[] spots;
        [Tooltip("Slides towards the player on a shallow table so it stays above the table.")]
        public Transform tutorialPanel;

        [Header("Real table")]
        [Tooltip("Bench-space Z that lands on the table edge nearest the player.")]
        public float nearEdge = .265f;
        [Tooltip("Table depth the layout needs, from the near edge.")]
        public float depthNeeded = .56f;
        [Tooltip("Width the layout needs to the player's left and right of the station centre.")]
        public float leftNeeded = .59f;
        public float rightNeeded = .56f;
        [Tooltip("How far each side column may slide towards the centre on a narrow table.")]
        public float leftSlack = .175f;
        public float rightSlack = .05f;
        [Tooltip("Seconds to wait for the room scan before the virtual bench is used. The table is still taken if the scan arrives later.")]
        public float waitForRoomSeconds = 4f;

        /// <summary>True once the station sits on a real table.</summary>
        public bool OnRealTable { get; private set; }

        const float SurfaceThickness = .06f;
        const float MinTableHeight = .3f, MaxTableHeight = 1.4f;

        OVRCameraRig rig;
        BoxCollider surface;
        float panelBenchZ;

        struct Edge
        {
            public MRUKAnchor anchor;
            public Vector3 localTop;      // centre of the top face, in the anchor's space
            public Vector2 localHalf;     // half size of the top face, in the anchor's space
            public Vector3 middle;        // middle of this edge, on the surface
            public Vector3 outward;       // level, from the table towards the player's side
            public Vector3 right;         // level, the player's right when facing the table
            public float halfLength, depth, playerAlong, playerDistance;
        }

        void Awake()
        {
            if (tutorialPanel != null && station != null)
                panelBenchZ = station.InverseTransformPoint(tutorialPanel.position).z;
#if !UNITY_EDITOR
            // On the headset only the real room counts. The sample-room fallback the MR Utility Kit
            // object has for Editor Play mode would put the station on a table that is not there.
            var kit = FindAnyObjectByType<MRUK>();
            if (kit != null && kit.SceneSettings != null) kit.SceneSettings.DataSource = MRUK.SceneDataSource.Device;
#endif
        }

        static bool RoomIsLoaded => MRUK.Instance != null && MRUK.Instance.IsInitialized;

        /// <summary>
        /// Waits for the room scan, for at most waitForRoomSeconds, and moves the station onto a
        /// real table if there is one. The caller checks OnRealTable afterwards.
        /// </summary>
        public IEnumerator PlaceWhenRoomIsKnown(OVRCameraRig cameraRig)
        {
            rig = cameraRig;
            float giveUpAt = Time.unscaledTime + waitForRoomSeconds;
            while (!RoomIsLoaded && Time.unscaledTime < giveUpAt) yield return null;
            if (RoomIsLoaded)
            {
                PlaceOnNearestTable();
                yield break;
            }
            Debug.Log("[MetaTT] No room scan after " + waitForRoomSeconds + " s. Using the virtual bench until one arrives.");
            StartCoroutine(PlaceWhenRoomArrives());
        }

        // The scan can arrive late, for example after the player answers the spatial data prompt.
        IEnumerator PlaceWhenRoomArrives()
        {
            while (!RoomIsLoaded) yield return null;
            if (!OnRealTable) PlaceOnNearestTable();
        }

        /// <summary>Moves the station to the usable table edge nearest the player's head. False if there is none.</summary>
        public bool PlaceOnNearestTable()
        {
            if (station == null || rig == null || !RoomIsLoaded) return false;
            Vector3 head = rig.centerEyeAnchor.position;
            if (!NearestEdge(head, out Edge edge, out string why))
            {
                Debug.Log("[MetaTT] Real table not used: " + why);
                return false;
            }

            // A narrow table: slide the side columns in, the roomier left one first.
            float width = edge.halfLength * 2f;
            float missing = Mathf.Max(0f, leftNeeded + rightNeeded - width);
            float leftShift = Mathf.Min(leftSlack, missing);
            float rightShift = Mathf.Min(rightSlack, missing - leftShift);
            float lowest = -edge.halfLength + leftNeeded - leftShift;
            float highest = edge.halfLength - (rightNeeded - rightShift);
            float along = lowest <= highest ? Mathf.Clamp(edge.playerAlong, lowest, highest) : (lowest + highest) * .5f;

            // Bench space +Z looks from the table at the player; the point (0, top, nearEdge) lands on the edge.
            Quaternion rotation = Quaternion.LookRotation(edge.outward, Vector3.up);
            Vector3 onEdge = edge.middle + edge.right * along;
            station.SetPositionAndRotation(onEdge - rotation * new Vector3(0f, benchTopHeight, nearEdge), rotation);

            foreach (GameObject part in benchOnly)
                if (part != null) part.SetActive(false);

            foreach (Spot spot in spots)
            {
                if (spot.item == null) continue;
                Vector3 place = spot.benchPosition;
                if (spot.column == Column.PlayerLeft) place.x -= leftShift;
                else if (spot.column == Column.PlayerRight) place.x += rightShift;
                Move(spot.item, station.TransformPoint(place), rotation * Quaternion.Euler(0f, spot.yaw, 0f));
            }

            if (tutorialPanel != null)
            {
                Vector3 panel = station.InverseTransformPoint(tutorialPanel.position);
                panel.z = Mathf.Max(panelBenchZ, nearEdge - (edge.depth - .03f));
                tutorialPanel.position = station.TransformPoint(panel);
            }

            CoverSurface(edge);
            Physics.SyncTransforms();
            OnRealTable = true;
            Debug.Log($"[MetaTT] Station on a real table: {width:0.00} m wide, {edge.depth:0.00} m deep, top at {edge.middle.y:0.00} m, "
                      + $"{edge.playerDistance:0.00} m from the player. Columns moved in by {leftShift:0.00} (left) and {rightShift:0.00} (right).");
            return true;
        }

        // Every edge of every scanned table that the layout fits on; the one nearest the player wins.
        bool NearestEdge(Vector3 head, out Edge best, out string why)
        {
            best = default;
            best.playerDistance = float.MaxValue;
            float minWidth = leftNeeded + rightNeeded - leftSlack - rightSlack;
            float floor = rig.trackingSpace.position.y;
            int tables = 0;
            Vector2 largest = Vector2.zero;
            foreach (MRUKRoom room in MRUK.Instance.Rooms)
            {
                if (room == null) continue;
                foreach (MRUKAnchor anchor in room.Anchors)
                {
                    if (anchor == null || !anchor.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE)) continue;
                    if (!TopFace(anchor, out Vector3 localTop, out Vector2 localHalf)) continue;
                    Transform t = anchor.transform;
                    Vector3 centre = t.TransformPoint(localTop);
                    float height = centre.y - floor;
                    if (height < MinTableHeight || height > MaxTableHeight) continue;
                    tables++;
                    Vector3 scale = t.lossyScale;
                    float halfA = localHalf.x * Mathf.Abs(scale.x), halfB = localHalf.y * Mathf.Abs(scale.y);
                    if (halfA * halfB > largest.x * largest.y * .25f) largest = new Vector2(Mathf.Max(halfA, halfB), Mathf.Min(halfA, halfB)) * 2f;
                    Vector3 axisA = Level(t.right), axisB = Level(t.up);
                    for (int i = 0; i < 4; i++)
                    {
                        bool alongA = i < 2;
                        Vector3 outward = (alongA ? axisA : axisB) * (i % 2 == 0 ? 1f : -1f);
                        float depth = (alongA ? halfA : halfB) * 2f;
                        float halfLength = alongA ? halfB : halfA;
                        if (depth < depthNeeded || halfLength * 2f < minWidth) continue;
                        Vector3 middle = centre + outward * (depth * .5f);
                        Vector3 right = Vector3.Cross(Vector3.up, -outward);
                        float playerAlong = Vector3.Dot(head - middle, right);
                        Vector3 nearest = middle + right * Mathf.Clamp(playerAlong, -halfLength, halfLength);
                        float distance = Vector3.ProjectOnPlane(head - nearest, Vector3.up).magnitude;
                        if (distance >= best.playerDistance) continue;
                        best = new Edge
                        {
                            anchor = anchor, localTop = localTop, localHalf = localHalf, middle = middle, outward = outward, right = right,
                            halfLength = halfLength, depth = depth, playerAlong = playerAlong, playerDistance = distance
                        };
                    }
                }
            }
            if (best.anchor != null)
            {
                why = null;
                return true;
            }
            why = tables == 0
                ? "the room scan has no table."
                : $"{tables} table(s) in the room scan, but none is at least {minWidth:0.00} m wide and {depthNeeded:0.00} m deep (largest: {largest.x:0.00} x {largest.y:0.00} m).";
            return false;
        }

        // A table anchor sits on its top face with its forward axis pointing up; the volume hangs below it.
        static bool TopFace(MRUKAnchor anchor, out Vector3 localTop, out Vector2 localHalf)
        {
            localTop = default;
            localHalf = default;
            if (Vector3.Dot(anchor.transform.forward, Vector3.up) < .95f) return false;
            if (anchor.VolumeBounds.HasValue)
            {
                Bounds volume = anchor.VolumeBounds.Value;
                localTop = new Vector3(volume.center.x, volume.center.y, volume.max.z);
                localHalf = new Vector2(volume.extents.x, volume.extents.y);
                return true;
            }
            if (anchor.PlaneRect.HasValue)
            {
                Rect plane = anchor.PlaneRect.Value;
                localTop = new Vector3(plane.center.x, plane.center.y, 0f);
                localHalf = plane.size * .5f;
                return true;
            }
            return false;
        }

        static Vector3 Level(Vector3 direction) => Vector3.ProjectOnPlane(direction, Vector3.up).normalized;

        static void Move(Transform item, Vector3 position, Quaternion rotation)
        {
            if (item.TryGetComponent(out Rigidbody body))
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.position = position;
                body.rotation = rotation;
            }
            item.SetPositionAndRotation(position, rotation);
            if (item.TryGetComponent(out WorkbenchReturn home)) home.RememberHome();
        }

        // An invisible slab under the real tabletop, attached to the table's anchor so it follows the scan.
        void CoverSurface(Edge edge)
        {
            if (surface == null)
            {
                var slab = new GameObject("Real table surface");
                slab.layer = station.gameObject.layer;
                surface = slab.AddComponent<BoxCollider>();
            }
            Transform t = surface.transform;
            t.SetParent(edge.anchor.transform, false);
            t.localPosition = edge.localTop - new Vector3(0f, 0f, SurfaceThickness * .5f);
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            surface.size = new Vector3(edge.localHalf.x * 2f, edge.localHalf.y * 2f, SurfaceThickness);
        }
    }
}
