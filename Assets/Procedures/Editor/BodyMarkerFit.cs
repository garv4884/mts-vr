namespace OramaVR.Procedures.EditorTools
{
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;

    /// <summary>
    /// Lays the step markers that sit on the patient onto the curved skin, inside the existing prefabs (no scenegraph
    /// rebuild, so no MAGES login):
    /// - the green target ring of a use zone (<see cref="Props.Zone"/>) was a flat horizontal circle at the bottom of
    ///   the zone box; on a round forearm, shoulder or shin half of it floated and half sank into the arm. Every ring
    ///   segment now sits on the skin, tilted to its slope; a segment with no skin under it is hidden.
    /// - the yellow rub spots of a zone without "Spot_" anchors were laid out by RubHook on the same flat circle. Zones
    ///   on the skin now carry "Spot_" anchors on the skin (same pattern), with the skin normal as their up axis, which
    ///   RubHook uses to lay each spot flat on the skin.
    /// - existing "Spot_" anchors on the skin get the skin normal as their rotation (position unchanged: some, like
    ///   suture ends, are meant to stand off the skin).
    /// Run("") = fix; Run("audit") = only report the gaps.
    /// </summary>
    public static class BodyMarkerFit
    {
        private const float Lift = 0.0012f; // ring segment centre above the skin (segments are 2 mm thick)

        [MenuItem("Tools/OramaVR Procedures/Fit body markers to skin")]
        public static void Menu() => Debug.Log(Run(string.Empty));

        public static string Run(string mode)
        {
            bool audit = mode == "audit";
            string previous = EditorSceneManager.GetActiveScene().path;
            var log = new StringBuilder();
            try
            {
                SkinSurface.Load();
                foreach (var f in new[] { "L1_IMInjection", "L1_IVCannulation", "L1_IVDripChange", "L1_VitalSigns", "L1_WoundDressing", "L2_AbscessDrainage", "L2_LacerationRepair", "L2_LesionExcision" })
                    Folder(f, audit, log);
                SkinSurface.Load(RoomTemplate.Theatre.ScenePath, "skin");
                foreach (var f in new[] { "L2_CystExcision", "L2_NodeBiopsy" })
                    Folder(f, audit, log);
                if (!audit) AssetDatabase.SaveAssets();
            }
            finally
            {
                if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            }

            return log.ToString();
        }

        private static void Folder(string folder, bool audit, StringBuilder log)
        {
            string dir = PB.Gen + "/" + folder + "/Prefabs";
            if (!Directory.Exists(dir)) return;
            foreach (var path in Directory.GetFiles(dir, "*.prefab"))
            {
                string p = path.Replace('\\', '/');
                var root = PrefabUtility.LoadPrefabContents(p);
                try
                {
                    string r = Fit(root.transform, audit);
                    if (r == null) continue;
                    log.AppendLine(folder + "/" + Path.GetFileNameWithoutExtension(p) + ": " + r);
                    if (!audit) PrefabUtility.SaveAsPrefabAsset(root, p);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        /// <summary>Null when the prefab has no markers on the skin.</summary>
        private static string Fit(Transform root, bool audit)
        {
            var rings = new List<Transform>();
            var spots = new List<Transform>();
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == "Ring") rings.Add(c);
                else if (c.name.StartsWith("Spot_")) spots.Add(c);
            }

            if (rings.Count == 0 && spots.Count == 0) return null;
            var col = root.Find("Collider");
            BoxCollider box = col != null ? col.GetComponent<BoxCollider>() : null;
            Vector3 centre = box != null ? col.TransformPoint(box.center) : root.position;
            Vector3 bottom = box != null ? centre - Vector3.up * box.size.y * 0.5f : root.position;

            var sb = new StringBuilder();
            if (rings.Count > 0)
            {
                // A zone is "on the body" when most ring segments have skin within reach.
                int onSkin = 0;
                float worst = 0f;
                var fits = new List<(Transform t, bool ok, Vector3 pos, Vector3 n)>();
                foreach (var s in rings)
                {
                    bool ok = OnSkin(s.position, bottom, out var h, out var n);
                    if (ok) { onSkin++; worst = Mathf.Max(worst, Mathf.Abs(Vector3.Dot(s.position - h, n)) - Lift); }
                    fits.Add((s, ok, h, n));
                }

                if (onSkin * 4 < rings.Count * 3) return null; // mostly off the skin (e.g. the cannula port): leave it
                sb.Append("ring " + onSkin + "/" + rings.Count + " on skin, worst gap " + (worst * 1000f).ToString("F0") + " mm");
                if (!audit)
                {
                    foreach (var f in fits)
                    {
                        if (!f.ok) { f.t.gameObject.SetActive(false); continue; }
                        Vector3 tangent = Vector3.ProjectOnPlane(f.t.forward, f.n);
                        if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.ProjectOnPlane(Vector3.forward, f.n);
                        f.t.SetPositionAndRotation(f.pos + f.n * Lift, Quaternion.LookRotation(tangent.normalized, f.n));
                        f.t.gameObject.SetActive(true);
                    }
                }

                // Rub spots for this zone, on the skin (RubHook otherwise lays them on a flat circle).
                if (spots.Count == 0 && box != null)
                {
                    Vector3 size = Vector3.Scale(box.size, col.lossyScale);
                    float radius = Mathf.Clamp(Mathf.Min(size.x, size.z) * 0.32f, 0.008f, 0.05f);
                    int count = radius < 0.015f ? 3 : (radius < 0.03f ? 5 : 6);
                    int made = 0;
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 g = new Vector3(centre.x, bottom.y, centre.z);
                        if (i > 0) g += Quaternion.Euler(0f, 360f * (i - 1) / (count - 1), 0f) * new Vector3(radius, 0f, 0f);
                        if (!OnSkin(g, bottom, out var h, out var n)) continue;
                        if (!audit)
                        {
                            var a = new GameObject("Spot_" + made.ToString("00")).transform;
                            a.SetParent(root, false);
                            a.SetPositionAndRotation(h, Quaternion.FromToRotation(Vector3.up, n));
                        }

                        made++;
                    }

                    sb.Append(", rub spots on skin " + made + "/" + count);
                }

                // At run time the ring and spots are laid on whatever covers the skin then (drape, gown, abscess).
                if (!audit)
                {
                    var sc = root.GetComponent<SkinConform>() ?? root.gameObject.AddComponent<SkinConform>();
                    sc.snapSpots = spots.Count == 0;
                }
            }

            if (spots.Count > 0)
            {
                int tilted = 0;
                float worst = 0f;
                foreach (var s in spots)
                {
                    if (!SkinSurface.Raycast(s.position + Vector3.up * 0.03f, Vector3.down, 0.06f, out var h, out var n)) continue;
                    if (Vector3.Distance(h, s.position) > 0.01f) continue; // not on the skin (e.g. a suture end)
                    worst = Mathf.Max(worst, Vector3.Distance(h, s.position));
                    if (!audit) s.rotation = Quaternion.FromToRotation(Vector3.up, n);
                    tilted++;
                }

                if (tilted > 0 && !audit && rings.Count == 0 && root.GetComponent<SkinConform>() == null)
                    root.gameObject.AddComponent<SkinConform>().snapSpots = false;
                if (tilted > 0) sb.Append((sb.Length > 0 ? ", " : string.Empty) + "anchors on skin " + tilted + "/" + spots.Count + " (worst " + (worst * 1000f).ToString("F1") + " mm)");
            }

            return sb.Length > 0 ? sb.ToString() : null;
        }

        /// <summary>The skin at a marker point: straight down onto the limb, or in from the side where the limb curves away.</summary>
        private static bool OnSkin(Vector3 p, Vector3 zoneBottom, out Vector3 hit, out Vector3 normal)
        {
            if (SkinSurface.Raycast(p + Vector3.up * 0.05f, Vector3.down, 0.10f, out hit, out normal) && Mathf.Abs(hit.y - p.y) < 0.03f)
                return true;

            Vector3 radial = Vector3.ProjectOnPlane(p - zoneBottom, Vector3.up);
            if (radial.sqrMagnitude > 1e-6f)
            {
                radial.Normalize();
                if (SkinSurface.Raycast(p + radial * 0.05f + Vector3.down * 0.01f, -radial, 0.08f, out hit, out normal)) return true;
            }

            return false;
        }

        /// <summary>
        /// The IV cannula in situ sat 17 mm above the forearm with its whole catheter showing (the hard-coded entry
        /// point was above the skin). Slides the cannula and everything tied to its pose along the insertion line until
        /// the catheter enters the skin just ahead of the hub; same shift for the pre-placed cannula in IV drip change.
        /// Returns the shift; run "Refresh Level 1 on-body props" afterwards to re-fit the dressing film.
        /// </summary>
        public static string ShiftIVCannula()
        {
            string previous = EditorSceneManager.GetActiveScene().path;
            var sb = new StringBuilder();
            try
            {
                SkinSurface.Load();
                string dir = PB.Gen + "/L1_IVCannulation/Prefabs/";
                var cannula = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "CannulaInSitu.prefab").transform;
                Vector3 p0 = cannula.position, fwd = cannula.forward;
                Quaternion rot = cannula.rotation;

                // The catheter (local z 0.008..0.044) should enter the skin at z = 0.016 (hub just above the skin).
                float best = 0f, bestErr = float.MaxValue;
                for (float d = -0.01f; d <= 0.05f; d += 0.0005f)
                {
                    Vector3 q = p0 + fwd * d + rot * new Vector3(0f, 0f, 0.016f);
                    if (!SkinSurface.Raycast(q + Vector3.up * 0.06f, Vector3.down, 0.15f, out var h, out _)) continue;
                    float err = Mathf.Abs(q.y - h.y);
                    if (err < bestErr) { bestErr = err; best = d; }
                }

                Vector3 shift = fwd * best;
                sb.Append("shift " + (best * 1000f).ToString("F1") + " mm along the cannula (residual " + (bestErr * 1000f).ToString("F1") + " mm); ");
                foreach (var name in new[] { "IVCannulaTarget", "CannulaInSitu", "CannulaNeedle", "NeedleInSitu", "IVDressingTarget", "IVDressingOn", "CannulaPortZone", "SalineFlushTarget" })
                {
                    string path = dir + name + ".prefab";
                    if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { sb.Append(name + " missing; "); continue; }
                    var root = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        if (Vector3.Distance(root.transform.position, p0) > 0.15f) { sb.Append(name + " not near the cannula, left; "); continue; }
                        root.transform.position += shift;
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        sb.Append(name + "; ");
                    }
                    finally { PrefabUtility.UnloadPrefabContents(root); }
                }

                // IV drip change: the cannula, its dressing and the end of the giving set are scene objects.
                var scene = EditorSceneManager.OpenScene(PB.Gen + "/L1_IVDripChange/IVDripChange.unity", OpenSceneMode.Single);
                int moved = 0;
                foreach (var go in scene.GetRootGameObjects())
                {
                    if ((go.name == "CannulaInSitu" || go.name == "IVDressingOn") && Vector3.Distance(go.transform.position, p0) < 0.15f) { go.transform.position += shift; moved++; }
                    var lr = go.GetComponent<LineRenderer>();
                    if (go.name == "GivingSetTubing" && lr != null)
                    {
                        for (int i = 0; i < lr.positionCount; i++)
                            if (Vector3.Distance(lr.GetPosition(i), p0) < 0.06f) { lr.SetPosition(i, lr.GetPosition(i) + shift); moved++; }
                    }
                }

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                sb.Append("IVDripChange objects moved: " + moved);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            }

            return sb.ToString();
        }
    }
}
