namespace OramaVR.Procedures
{
    using System.Collections.Generic;
    using MAGES.Interaction.Interactables;
    using UnityEngine;

    /// <summary>
    /// Lays a step marker onto whatever is on the patient at the moment it appears: the skin, the gown, the drape or
    /// a raised abscess / cyst. Used on use-zone prefabs (added by the editor's BodyMarkerFit):
    /// - every "Ring" segment of the green target ring sits on that surface, tilted to its slope (a flat ring on a
    ///   round forearm or shoulder floated on one side and sank into the arm on the other);
    /// - "Spot_" anchors get the surface normal as their up axis (RubHook lays each yellow spot flat along it), and,
    ///   when <see cref="snapSpots"/>, their position on the surface too.
    /// The surface is found with raycasts against temporary colliders on the meshes around the zone, which exist only
    /// inside <see cref="Apply"/> (no physics step runs while they exist, so nothing can touch them).
    /// </summary>
    public class SkinConform : MonoBehaviour
    {
        [Tooltip("Move the Spot_ anchors onto the surface (false: only turn them to its normal, e.g. suture ends).")]
        public bool snapSpots;

        private const float Lift = 0.0012f;
        private bool applied;

        private void Awake() => Apply();

        /// <summary>Idempotent: RubHook calls it before reading the anchors, in case it runs first.</summary>
        public void Apply()
        {
            if (applied) return;
            applied = true;

            var rings = new List<Transform>();
            var spots = new List<Transform>();
            for (int i = 0; i < transform.childCount; i++)
            {
                var c = transform.GetChild(i);
                if (c.name == "Ring") rings.Add(c);
                else if (c.name.StartsWith("Spot_")) spots.Add(c);
            }

            if (rings.Count == 0 && spots.Count == 0) return;

            var col = transform.Find("Collider");
            var box = col != null ? col.GetComponent<BoxCollider>() : null;
            Vector3 centre = box != null ? col.TransformPoint(box.center) : transform.position;
            Vector3 bottom = box != null ? centre - Vector3.up * box.size.y * col.lossyScale.y * 0.5f : transform.position;

            using (var probe = SurfaceProbe.Around(centre, 0.15f, transform))
            {
                if (probe == null) return;

                // The surface under the zone centre and its normal (averaged over a small patch: single triangles
                // are noisy). The ring and spots are then dropped onto the surface along that normal, so the ring
                // drapes over a round limb as one piece.
                if (!probe.Find(new Vector3(centre.x, bottom.y, centre.z), bottom, out var c0, out var n0)) return;
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 o = Quaternion.Euler(0f, 90f * i, 0f) * new Vector3(0.008f, 0f, 0f);
                    if (probe.Find(c0 + o, bottom, out _, out var nn)) sum += nn;
                }

                if (sum.sqrMagnitude > 1e-6f) n0 = (sum + n0).normalized;
                var frame = Quaternion.FromToRotation(Vector3.up, n0);

                float r = box != null ? Mathf.Min(box.size.x * col.lossyScale.x, box.size.z * col.lossyScale.z) * 0.5f : 0.03f;
                for (int i = 0; i < rings.Count; i++)
                {
                    var seg = rings[i];
                    float a = 360f * i / rings.Count; // as Props.Zone lays them out
                    Vector3 radial = frame * (Quaternion.Euler(0f, a, 0f) * Vector3.right);
                    Vector3 tangentGuess = frame * (Quaternion.Euler(0f, a, 0f) * Vector3.forward);
                    if (!probe.Drop(c0 + radial * r, n0, out var p, out var n))
                    {
                        seg.gameObject.SetActive(false); // off the edge of the limb: no floating piece of ring
                        continue;
                    }

                    Vector3 tangent = Vector3.ProjectOnPlane(tangentGuess, n);
                    seg.SetPositionAndRotation(p + n * Lift, Quaternion.LookRotation(tangent.normalized, n));
                    seg.gameObject.SetActive(true);
                }

                foreach (var sp in spots)
                {
                    Vector3 planar = sp.position - Vector3.Dot(sp.position - c0, n0) * n0;
                    if (!probe.Drop(planar, n0, out var p, out var n)) continue;
                    if (snapSpots) sp.SetPositionAndRotation(p, Quaternion.FromToRotation(Vector3.up, n));
                    else if (Vector3.Distance(p, sp.position) < 0.012f) sp.rotation = Quaternion.FromToRotation(Vector3.up, n);
                }
            }
        }
    }

    /// <summary>
    /// Raycasts against the visible meshes around a point (the patient's skinned body, gown, drape, dressings...),
    /// through colliders that live only while the probe is open. Meshes are baked once and cached per renderer.
    /// </summary>
    public sealed class SurfaceProbe : System.IDisposable
    {
        private static int layer = -1;
        private static readonly Dictionary<int, Mesh> Cache = new Dictionary<int, Mesh>();
        private readonly List<GameObject> temp = new List<GameObject>();

        public static SurfaceProbe Around(Vector3 centre, float radius, Transform exclude)
        {
            if (layer < 0)
            {
                for (int l = 31; l >= 8 && layer < 0; l--) if (string.IsNullOrEmpty(LayerMask.LayerToName(l))) layer = l;
                if (layer < 0) return null;
            }

            var probe = new SurfaceProbe();
            var area = new Bounds(centre, Vector3.one * radius * 2f);
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || !r.bounds.Intersects(area) || !Visible(r, exclude)) continue;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr)
                {
                    // The patient lies still: one bake per renderer is enough.
                    if (!Cache.TryGetValue(smr.GetInstanceID(), out mesh) || mesh == null)
                    {
                        mesh = new Mesh();
                        smr.BakeMesh(mesh, true);
                        Cache[smr.GetInstanceID()] = mesh;
                    }
                }
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf))
                {
                    mesh = mf.sharedMesh;
                }

                if (mesh == null || mesh.vertexCount == 0 || !mesh.isReadable) continue;
                var go = new GameObject("[SurfaceProbe]") { layer = layer, hideFlags = HideFlags.HideAndDontSave };
                if (r is SkinnedMeshRenderer)
                {
                    // BakeMesh(useScale: true): world = position + rotation * v.
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                }
                else
                {
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                    go.transform.localScale = r.transform.lossyScale;
                }

                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                probe.temp.Add(go);
            }

            Physics.SyncTransforms();
            return probe;
        }

        private static bool Visible(Renderer r, Transform exclude)
        {
            var t = r.transform;
            if (exclude != null && t.IsChildOf(exclude)) return false;
            if (r.name.StartsWith("[") || r.name == "Ring") return false;                   // markers, spots, labels
            if (r.GetComponent<TMPro.TMP_Text>() != null || r is LineRenderer || r is ParticleSystemRenderer) return false;
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return false;
            var it = r.GetComponentInParent<BaseInteractable>();
            if (it != null && (it.IsSelected || (it.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic))) return false; // tools in hand / loose
            if (r.GetComponentInParent<MAGES.Interaction.Interactors.BaseInteractor>() != null) return false; // hands
            return true;
        }

        /// <summary>
        /// The surface at a marker point: straight down onto it, or in from the side where a limb curves away.
        /// </summary>
        public bool Find(Vector3 p, Vector3 zoneBottom, out Vector3 point, out Vector3 normal)
        {
            int mask = 1 << layer;
            if (Physics.Raycast(p + Vector3.up * 0.05f, Vector3.down, out var hit, 0.10f, mask, QueryTriggerInteraction.Collide) && Mathf.Abs(hit.point.y - p.y) < 0.03f)
            {
                point = hit.point;
                normal = Facing(hit.normal, Vector3.up);
                return true;
            }

            Vector3 radial = Vector3.ProjectOnPlane(p - zoneBottom, Vector3.up);
            if (radial.sqrMagnitude > 1e-6f)
            {
                radial.Normalize();
                if (Physics.Raycast(p + radial * 0.05f + Vector3.down * 0.01f, -radial, out hit, 0.08f, mask, QueryTriggerInteraction.Collide))
                {
                    point = hit.point;
                    normal = Facing(hit.normal, radial);
                    return true;
                }
            }

            point = p;
            normal = Vector3.up;
            return false;
        }

        /// <summary>The surface under a point, looking down along -<paramref name="n"/> (within 3 cm either side).</summary>
        public bool Drop(Vector3 p, Vector3 n, out Vector3 point, out Vector3 normal)
        {
            if (Physics.Raycast(p + n * 0.03f, -n, out var hit, 0.06f, 1 << layer, QueryTriggerInteraction.Collide))
            {
                point = hit.point;
                normal = Facing(hit.normal, n);
                return true;
            }

            point = p;
            normal = n;
            return false;
        }

        // Single-sided meshes (drapes) can report the back face's normal.
        private static Vector3 Facing(Vector3 n, Vector3 towards) => Vector3.Dot(n, towards) < 0f ? -n : n;

        public void Dispose()
        {
            foreach (var g in temp) if (g != null) Object.DestroyImmediate(g);
            temp.Clear();
        }
    }
}
