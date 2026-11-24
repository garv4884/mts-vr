namespace OramaVR.Procedures
{
    using System.Collections;
    using UnityEngine;

    /// <summary>
    /// A look-alike copy (meshes only) of an item being thrown away. It takes the item's place the moment MAGES
    /// removes it and drops into the bin or sharps container (then is removed, out of sight inside), or settles
    /// into the specimen pot, whose lid is then closed. See <see cref="DisposeHook"/>.
    /// </summary>
    public sealed class DiscardDrop : MonoBehaviour
    {
        private const float FallDistance = 0.45f;
        private const float FallSeconds = 0.45f;

        private Vector3 opening;     // centre of the container opening (bottom of the MAGES zone)
        private bool specimen;

        /// <summary>Copies <paramref name="item"/>'s visible meshes and drops the copy into <paramref name="zone"/>.</summary>
        public static void Drop(GameObject item, Collider zone)
        {
            var root = new GameObject("[Discarded] " + item.name);
            root.transform.SetPositionAndRotation(item.transform.position, item.transform.rotation);
            foreach (var mf in item.GetComponentsInChildren<MeshFilter>())
            {
                var src = mf.GetComponent<MeshRenderer>();
                if (src == null || !src.enabled || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
                var part = new GameObject(mf.name);
                part.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                part.transform.localScale = mf.transform.lossyScale;
                part.transform.SetParent(root.transform, true);
                part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = part.AddComponent<MeshRenderer>();
                r.sharedMaterials = src.sharedMaterials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                src.enabled = false; // MAGES destroys the original at the end of this frame
            }

            var drop = root.AddComponent<DiscardDrop>();
            drop.specimen = zone != null && zone.name.Contains("Specimen") || zone != null && zone.transform.root.name.Contains("Specimen");
            drop.opening = zone != null
                ? new Vector3(zone.bounds.center.x, zone.bounds.min.y, zone.bounds.center.z)
                : item.transform.position + Vector3.down * 0.1f;
        }

        private IEnumerator Start()
        {
            Vector3 p0 = transform.position;
            if (specimen)
            {
                // Into the formalin, then the lid goes on.
                var pot = GameObject.Find("SpecimenPot");
                Vector3 inside = pot != null ? pot.transform.position + Vector3.up * 0.03f : opening + Vector3.down * 0.1f;
                Vector3 above = new Vector3(inside.x, Mathf.Max(p0.y, inside.y + 0.08f), inside.z);
                yield return Move(p0, above, 0.25f);
                yield return Move(above, inside, 0.35f);
                var lid = pot != null ? pot.transform.Find("Lid") : null;
                if (lid != null)
                {
                    Vector3 l0 = lid.localPosition;
                    Vector3 l1 = new Vector3(0f, 0.0735f, 0f);
                    Vector3 lMid = new Vector3(l0.x * 0.5f, 0.11f, l0.z * 0.5f);
                    for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
                    {
                        float k = Mathf.SmoothStep(0f, 1f, t);
                        lid.localPosition = k < 0.5f ? Vector3.Lerp(l0, lMid, k * 2f) : Vector3.Lerp(lMid, l1, k * 2f - 1f);
                        yield return null;
                    }

                    lid.localPosition = l1;
                }

                yield break; // the specimen stays in the closed pot
            }

            // Bin / sharps container: over the opening, then fall in under gravity and disappear inside.
            Vector3 entry = new Vector3(opening.x, Mathf.Max(opening.y, Mathf.Min(p0.y, opening.y + 0.1f)), opening.z);
            yield return Move(p0, entry, 0.12f);
            float v = 0f, fallen = 0f;
            while (fallen < FallDistance)
            {
                v += 9.81f * Time.deltaTime;
                float step = v * Time.deltaTime;
                transform.position += Vector3.down * step;
                fallen += step;
                yield return null;
            }

            Destroy(gameObject);
        }

        private IEnumerator Move(Vector3 a, Vector3 b, float seconds)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                transform.position = Vector3.Lerp(a, b, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }

            transform.position = b;
        }
    }
}
