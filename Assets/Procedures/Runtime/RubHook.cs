namespace OramaVR.Procedures
{
    using System.Collections;
    using System.Collections.Generic;
    using MAGES;
    using MAGES.Interaction.Interactables;
    using MAGES.SceneGraph;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Makes "clean / disinfect / wipe" steps interactive. Before, the trainee only had to hold the swab inside
    /// the zone while a timer filled. Now a few glowing spots appear on the area to clean; each one fades when
    /// the swab, cotton ball or gauze is rubbed over it, with a "Wiped 3 / 6" counter above the area. The step
    /// completes when every spot is wiped.
    ///
    /// Attached script on Use steps (generated procedures and the Vaccine sample's disinfect steps). The MAGES
    /// zone stays as the visual marker, but its trigger is switched off so MAGES' own timer never runs.
    ///
    /// Spot positions: if the zone prefab has children named "Spot..." (sampled on the patient's skin by the
    /// procedure builder) those are used, in order; otherwise a ring is laid out on the bottom of the zone.
    /// Subclasses (<see cref="TraceHook"/>) turn this into an ordered trace: cut along a line, mark an ellipse,
    /// dissect around a cyst - only the next spot counts, and it must be touched with the tool's "Tip".
    /// </summary>
    public class RubHook : MonoBehaviour
    {
        /// <summary>Spots still to touch in the running step, in order (read by the Editor auto-player).</summary>
        public static readonly List<Transform> ActiveSpots = new List<Transform>();

        /// <summary>The point of the tool that must touch the spots (tool "Tip" child), or null for the whole tool.</summary>
        public static Transform ActiveTip;

        /// <summary>The running step wants a squeeze on each spot (read by the Editor auto-player).</summary>
        public static bool ActiveRequiresSqueeze;

        private const float WipeRadius = 0.022f;
        private const float TipRadius = 0.013f;

        private readonly List<Transform> spots = new List<Transform>();
        private readonly List<Vector3> traced = new List<Vector3>();
        private BaseActionData action;
        private BaseInteractable tool;
        private Collider[] toolColliders;
        private Transform tip;
        private TextMeshPro counter;
        private LineRenderer line;
        private int total;
        private bool done;
        private bool wasSqueezed;

        // ------------------------------------------------------------------ overridable behaviour

        /// <summary>Only the next spot can be touched (trace along a path).</summary>
        protected virtual bool Ordered => false;

        /// <summary>Counter text: "Wiped 2 / 6".</summary>
        protected virtual string Verb => "Wiped";

        protected virtual string DoneText => "Clean";

        /// <summary>Colour of the line drawn through touched spots; alpha 0 = no line.</summary>
        protected virtual Color LineColor => Color.clear;

        protected virtual float LineWidth => 0.0025f;

        protected virtual float SpotSize => 0.012f;

        /// <summary>
        /// A spot only counts when the tool is squeezed (trigger / glove index squeeze) while its tip is on it,
        /// e.g. closing the scissors on a suture end, rather than by merely touching it.
        /// </summary>
        protected virtual bool RequiresSqueeze => false;

        // ------------------------------------------------------------------ MAGES callbacks

        public void ActionInitialized(BaseActionData data)
        {
            action = data;
            var go = ProcedureHookUtil.GetSpawnedInteractable(data);
            tool = go != null ? go.GetComponent<BaseInteractable>() : null;
            toolColliders = go != null ? go.GetComponentsInChildren<Collider>() : new Collider[0];
            tip = go != null ? FindDeep(go.transform, "Tip") : null;
            ActiveTip = tip;
            ActiveRequiresSqueeze = RequiresSqueeze;
            StartCoroutine(Setup(data));
        }

        public void ActionPerformed(BaseActionData data) => Cleanup();

        private void OnDestroy() => Cleanup();

        // ------------------------------------------------------------------ setup

        private IEnumerator Setup(BaseActionData data)
        {
            // The use zones are spawned by MAGES right after initialisation.
            List<GameObject> zones = null;
            for (int i = 0; i < 30 && (zones == null || zones.Count == 0); i++)
            {
                zones = ZoneObjects(data);
                if (zones.Count == 0) yield return null;
            }

            if (zones == null || zones.Count == 0) yield break;
            var zoneGo = zones[0];
            var colliders = new List<Collider>();
            foreach (var z in zones) colliders.AddRange(z.GetComponentsInChildren<Collider>());
            if (colliders.Count == 0) yield break;
            Bounds b = colliders[0].bounds;
            foreach (var c in colliders) c.enabled = false; // only the spots complete the step

            var conform = zoneGo.GetComponent<SkinConform>();
            if (conform != null) conform.Apply(); // anchors on the surface before they are read
            var ups = new List<Vector3>();
            var points = AnchorPoints(zoneGo.transform, ups);
            if (points.Count == 0 && zoneGo.transform.parent != null) points = AnchorPoints(zoneGo.transform.parent, ups);
            if (points.Count == 0) points = RingPoints(b);

            var mat = SpotMaterial();
            Vector3 centre = Vector3.zero;
            for (int k = 0; k < points.Count; k++)
            {
                var p = points[k];
                centre += p;
                var s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(s.GetComponent<Collider>());
                s.name = "[RubSpot]";
                // Flat on the skin: the anchor's up axis is the skin normal there (BodyMarkerFit), so a spot on the
                // side of the forearm or the round of the shoulder lies on it instead of floating or sinking in.
                Vector3 up = k < ups.Count ? ups[k] : Vector3.up;
                s.transform.SetPositionAndRotation(p + up * 0.0006f, Quaternion.FromToRotation(Vector3.up, up));
                s.transform.localScale = new Vector3(SpotSize, 0.0008f, SpotSize);
                var r = s.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                spots.Add(s.transform);
                ActiveSpots.Add(s.transform);
            }

            centre /= points.Count;
            total = spots.Count;

            if (LineColor.a > 0f)
            {
                var lgo = new GameObject("[TraceLine]");
                line = lgo.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.widthMultiplier = LineWidth;
                line.numCapVertices = 2;
                line.positionCount = 0;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                var lm = new Material(shader);
                lm.SetColor("_BaseColor", LineColor);
                lm.color = LineColor;
                line.sharedMaterial = lm;
            }

            var label = new GameObject("[RubCounter]");
            label.transform.position = centre + Vector3.up * 0.14f;
            counter = label.AddComponent<TextMeshPro>();
            counter.fontSize = 0.16f;
            counter.alignment = TextAlignmentOptions.Center;
            counter.color = new Color(0.55f, 1f, 0.65f);
            counter.outlineWidth = 0.25f;
            counter.outlineColor = new Color32(0, 0, 0, 200);
            counter.rectTransform.sizeDelta = new Vector2(0.4f, 0.08f);
            UpdateCounter();
        }

        private static List<Vector3> AnchorPoints(Transform zone, List<Vector3> ups)
        {
            var result = new List<Vector3>();
            ups.Clear();
            for (int i = 0; i < zone.childCount; i++)
            {
                var c = zone.GetChild(i);
                if (!c.name.StartsWith("Spot")) continue;
                result.Add(c.position);
                ups.Add(c.up);
            }

            return result;
        }

        private static List<Vector3> RingPoints(Bounds b)
        {
            var result = new List<Vector3>();
            float radius = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * 0.32f, 0.008f, 0.05f);
            int count = radius < 0.015f ? 3 : (radius < 0.03f ? 5 : 6);
            Vector3 centre = new Vector3(b.center.x, b.min.y + 0.004f, b.center.z);
            for (int i = 0; i < count; i++)
            {
                result.Add(i == 0 ? centre : centre + Quaternion.Euler(0f, 360f * (i - 1) / (count - 1), 0f) * new Vector3(radius, 0f, 0f));
            }

            return result;
        }

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            if (done || spots.Count == 0) return;

            float pulse = 1f + 0.25f * Mathf.Sin(Time.time * 6f);
            bool held = tool != null && tool.IsSelected;
            bool squeezed = tool != null && tool.IsActivated;
            bool squeezeEdge = squeezed && !wasSqueezed;   // the moment the jaws close
            wasSqueezed = squeezed;
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                var s = spots[i];
                bool next = !Ordered || i == 0;
                float size = next ? SpotSize * pulse : SpotSize * 0.45f;
                s.localScale = new Vector3(size, 0.0008f, size);
                if (!next || !held || !Touches(s.position)) continue;
                if (RequiresSqueeze && !squeezeEdge) continue;
                spots.RemoveAt(i);
                ActiveSpots.Remove(s);
                traced.Add(s.position + Vector3.up * 0.0006f);
                if (line != null)
                {
                    line.positionCount = traced.Count;
                    line.SetPositions(traced.ToArray());
                }

                StartCoroutine(Fade(s));
                UpdateCounter();
                if (Ordered) break; // one spot per frame, in order
            }

            if (counter != null)
            {
                var cam = Camera.main;
                if (cam != null) counter.transform.rotation = Quaternion.LookRotation(counter.transform.position - cam.transform.position);
            }

            if (spots.Count == 0) StartCoroutine(Complete());
        }

        private bool Touches(Vector3 p)
        {
            if (tip != null) return (tip.position - p).sqrMagnitude < TipRadius * TipRadius;
            foreach (var c in toolColliders)
            {
                if (c == null || !c.enabled) continue;
                Vector3 q = c.ClosestPoint(p); // works for box / sphere / capsule / convex colliders
                if ((q - p).sqrMagnitude < WipeRadius * WipeRadius) return true;
            }

            return false;
        }

        private IEnumerator Complete()
        {
            done = true;
            if (counter != null) counter.text = DoneText;
            yield return new WaitForSeconds(0.4f);
            var sg = Hub.Instance != null ? Hub.Instance.Get<SceneGraphModule>() as MAGESSceneGraph : null;
            if (sg != null && action != null && sg.ActiveActions.Contains(action)) sg.PerformAction(action);
        }

        private IEnumerator Fade(Transform s)
        {
            Vector3 from = s.localScale;
            for (float t = 0f; t < 1f && s != null; t += Time.deltaTime / 0.25f)
            {
                s.localScale = Vector3.Lerp(from, new Vector3(0f, from.y, 0f), t);
                yield return null;
            }

            if (s != null) Destroy(s.gameObject);
        }

        private void UpdateCounter()
        {
            if (counter != null) counter.text = Verb + " " + (total - spots.Count) + " / " + total;
        }

        private void Cleanup()
        {
            foreach (var s in spots)
            {
                ActiveSpots.Remove(s);
                if (s != null) Destroy(s.gameObject);
            }

            spots.Clear();
            if (ActiveTip == tip) ActiveTip = null;
            ActiveRequiresSqueeze = false;
            if (counter != null) Destroy(counter.gameObject);
            counter = null;
            if (line != null) Destroy(line.gameObject);
            line = null;
        }

        // ------------------------------------------------------------------ helpers

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var t = FindDeep(root.GetChild(i), name);
                if (t != null) return t;
            }

            return null;
        }

        private static List<GameObject> ZoneObjects(BaseActionData data)
        {
            var result = new List<GameObject>();
            var prop = data.GetType().GetProperty("UseCollidersSpawned");
            if (prop != null && prop.GetValue(data) is IEnumerable list)
            {
                foreach (var o in list)
                {
                    var go = o as GameObject ?? (o as Component)?.gameObject;
                    if (go != null) result.Add(go);
                }
            }

            return result;
        }

        private static Material spotMat;

        private static Material SpotMaterial()
        {
            if (spotMat != null) return spotMat;
            spotMat = Resources.Load<Material>("OramaVRRubSpot"); // generated by the Level 1 build (kept in player builds)
            if (spotMat != null) return spotMat;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            spotMat = new Material(shader);
            var c = new Color(1f, 0.82f, 0.2f);
            spotMat.SetColor("_BaseColor", c);
            spotMat.color = c;
            return spotMat;
        }
    }
}
