namespace OramaVR.Procedures.EditorTools
{
    using System.Collections.Generic;
    using UnityEditor.SceneManagement;
    using UnityEngine;

    /// <summary>
    /// The patient's skin as triangles in world space (baked from NXT_Patient_Body in the Vaccine room the
    /// procedure scenes are copied from). Used at build time to put cut lines, spots, drapes and dressings
    /// exactly on the curved skin of the forearm, upper arm and shin.
    /// </summary>
    public static class SkinSurface
    {
        private static Vector3[] tris; // 3 world points per triangle

        public static bool Loaded => tris != null;

        /// <summary>Opens the Vaccine room (unsaved changes in the open scene are discarded) and bakes the body.</summary>
        public static void Load() => Load(PB.VaccineScene, "NXT_Patient_Body");

        /// <summary>
        /// Opens <paramref name="scenePath"/> and bakes the renderer called <paramref name="rendererName"/> (skinned or
        /// static mesh) into world-space triangles. Theatre: the "skin" of the neck under the drape window.
        /// </summary>
        public static void Load(string scenePath, string rendererName)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Renderer found = null;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (r.name == rendererName && r.enabled) { found = r; break; }
            }

            if (found == null) throw new System.Exception("SkinSurface: renderer " + rendererName + " not found in " + scenePath);
            var tr = found.transform;
            var list = new List<Vector3>();
            if (found is SkinnedMeshRenderer smr)
            {
                var mesh = new Mesh();
                smr.BakeMesh(mesh, true); // vertices already scaled: world = position + rotation * v
                var v = mesh.vertices;
                foreach (int i in mesh.triangles) list.Add(tr.position + tr.rotation * v[i]);
                Object.DestroyImmediate(mesh);
            }
            else
            {
                var mesh = found.GetComponent<MeshFilter>().sharedMesh;
                var v = mesh.vertices;
                foreach (int i in mesh.triangles) list.Add(tr.TransformPoint(v[i]));
            }

            tris = list.ToArray();
        }

        /// <summary>Nearest hit of a ray with the skin (Moller-Trumbore over all triangles).</summary>
        public static bool Raycast(Vector3 origin, Vector3 dir, float maxDist, out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            float best = maxDist;
            bool hit = false;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = tris[i], b = tris[i + 1], c = tris[i + 2];
                Vector3 e1 = b - a, e2 = c - a;
                Vector3 p = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det;
                Vector3 s = origin - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float w = Vector3.Dot(dir, q) * inv;
                if (w < 0f || u + w > 1f) continue;
                float t = Vector3.Dot(e2, q) * inv;
                if (t <= 0f || t >= best) continue;
                best = t;
                hit = true;
                point = origin + dir * t;
                normal = Vector3.Cross(e1, e2).normalized;
                if (Vector3.Dot(normal, dir) > 0f) normal = -normal;
            }

            return hit;
        }

        /// <summary>Highest skin point under (x, z).</summary>
        public static bool Down(float x, float z, out Vector3 point, out Vector3 normal) =>
            Raycast(new Vector3(x, 2f, z), Vector3.down, 2f, out point, out normal);

        /// <summary>
        /// The top ridge of a limb at <paramref name="x"/>: the highest skin point for z in [zMin, zMax].
        /// </summary>
        public static Vector3 Ridge(float x, float zMin, float zMax)
        {
            Vector3 best = new Vector3(x, -1f, zMin);
            for (float z = zMin; z <= zMax; z += 0.002f)
            {
                if (Down(x, z, out var p, out _) && p.y > best.y) best = p;
            }

            if (best.y < 0f) throw new System.Exception("SkinSurface: no skin at x=" + x + " z=" + zMin + ".." + zMax);
            return best;
        }

        /// <summary>A working site at the skin under (x, z); <paramref name="alongHint"/> sets the incision direction.</summary>
        public static Site SiteAt(float x, float z, Vector3 alongHint)
        {
            if (!Down(x, z, out var c, out var n)) throw new System.Exception("SkinSurface: no skin at x=" + x + " z=" + z);
            Vector3 sum = Vector3.zero;
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                if (Down(x + i * 0.006f, z + j * 0.006f, out _, out var nn)) sum += nn;
            }

            if (sum.sqrMagnitude > 1e-6f) n = sum.normalized;
            return new Site(c, n, Vector3.ProjectOnPlane(alongHint, n).normalized);
        }

        /// <summary>A working site on a limb: centre on the ridge, limb axis and skin normal.</summary>
        public static Site SiteOnLimb(float x, float zMin, float zMax, float axisSign = 1f)
        {
            Vector3 c = Ridge(x, zMin, zMax);
            Vector3 a = Ridge(x - 0.03f, zMin, zMax);
            Vector3 b = Ridge(x + 0.03f, zMin, zMax);
            Vector3 along = (b - a) * axisSign;
            Down(c.x, c.z, out _, out var n);
            // Average the normal over a small patch (single triangles are noisy).
            Vector3 sum = Vector3.zero;
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                if (Down(c.x + i * 0.006f, c.z + j * 0.006f, out _, out var nn)) sum += nn;
            }

            if (sum.sqrMagnitude > 1e-6f) n = sum.normalized;
            along = Vector3.ProjectOnPlane(along, n).normalized;
            return new Site(c, n, along);
        }
    }

    /// <summary>A local frame on the skin: Along the limb, Across it, Normal out of the skin.</summary>
    public readonly struct Site
    {
        public readonly Vector3 Centre, Normal, Along, Across;

        public Site(Vector3 centre, Vector3 normal, Vector3 along)
        {
            Centre = centre;
            Normal = normal;
            Along = along;
            Across = Vector3.Cross(normal, along).normalized;
        }

        /// <summary>Rotation with +Z along the limb and +Y out of the skin.</summary>
        public Quaternion Rotation => Quaternion.LookRotation(Along, Normal);

        /// <summary>Skin point at (a along, b across), lifted <paramref name="lift"/> metres off the skin.</summary>
        public Vector3 At(float a, float b, float lift = 0f) => At(a, b, lift, out _);

        public Vector3 At(float a, float b, float lift, out Vector3 normal)
        {
            Vector3 guess = Centre + Along * a + Across * b;
            if (SkinSurface.Raycast(guess + Normal * 0.06f, -Normal, 0.12f, out var p, out normal))
            {
                return p + normal * lift;
            }

            normal = Normal;
            return guess + Normal * lift;
        }
    }
}
