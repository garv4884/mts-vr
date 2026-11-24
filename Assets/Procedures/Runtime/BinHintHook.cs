namespace OramaVR.Procedures
{
    using System.Collections;
    using System.Reflection;
    using MAGES;
    using MAGES.ComponentLibrary;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// "Drop it in the bin" steps: MAGES only shows the step label on the object while it is not held, so a
    /// trainee who kept holding the swab after cleaning never saw the instruction. This puts the instruction
    /// above the bin / sharps container itself, with a pulsing marker and MAGES' guidance arrow pointing at it,
    /// for as long as the step runs.
    /// </summary>
    public class BinHintHook : MonoBehaviour
    {
        private GameObject hint;

        public void ActionInitialized(BaseActionData data) => StartCoroutine(Show(data));

        public void ActionPerformed(BaseActionData data) => Hide();

        private void OnDestroy() => Hide();

        private IEnumerator Show(BaseActionData data)
        {
            Bounds? zone = null;
            for (int i = 0; i < 30 && zone == null; i++)
            {
                zone = ZoneBounds(data);
                if (zone == null) yield return null;
            }

            if (zone == null) yield break;
            Bounds b = zone.Value;
            string text = LabelText(data);
            if (string.IsNullOrEmpty(text)) text = "Drop it here";

            hint = new GameObject("[BinHint]");
            hint.transform.position = new Vector3(b.center.x, b.max.y + 0.22f, b.center.z);
            var tmp = new GameObject("Text").AddComponent<TextMeshPro>();
            tmp.transform.SetParent(hint.transform, false);
            tmp.text = text + "\n<size=150%>▼</size>";
            tmp.fontSize = 0.32f;
            tmp.alignment = TextAlignmentOptions.Bottom;
            tmp.color = Color.white;
            tmp.outlineWidth = 0.25f;
            tmp.outlineColor = new Color32(0, 0, 0, 220);
            tmp.rectTransform.sizeDelta = new Vector2(0.9f, 0.3f);
            tmp.rectTransform.pivot = new Vector2(0.5f, 0f);
            hint.AddComponent<ArrowGuide>();
        }

        private void Update()
        {
            if (hint == null) return;
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 d = hint.transform.position - cam.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-4f) hint.transform.rotation = Quaternion.LookRotation(d);
            }

            hint.transform.GetChild(0).localPosition = new Vector3(0f, 0.015f * Mathf.Sin(Time.time * 4f), 0f);
        }

        private void Hide()
        {
            if (hint != null) Destroy(hint);
            hint = null;
        }

        private static Bounds? ZoneBounds(BaseActionData data)
        {
            var prop = data.GetType().GetProperty("UseCollidersSpawned");
            if (prop == null || !(prop.GetValue(data) is IEnumerable list)) return null;
            Bounds? result = null;
            foreach (var o in list)
            {
                var go = o as GameObject ?? (o as Component)?.gameObject;
                if (go == null) continue;
                foreach (var c in go.GetComponentsInChildren<Collider>())
                {
                    if (result == null) result = c.bounds;
                    else
                    {
                        var r = result.Value;
                        r.Encapsulate(c.bounds);
                        result = r;
                    }
                }
            }

            return result;
        }

        // The node's own one-line label ("Used swab - drop in the bin"), found by field name.
        private static string LabelText(object root)
        {
            return Find(root, 0);

            string Find(object o, int depth)
            {
                if (o == null || depth > 5) return null;
                var t = o.GetType();
                if (t.IsPrimitive || o is string || (o is Object && depth > 0)) return null; // never walk into other nodes / scene objects
                for (var type = t; type != null && type != typeof(object) && type != typeof(ScriptableObject); type = type.BaseType)
                {
                    foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        object v;
                        try { v = f.GetValue(o); } catch { continue; }
                        if (f.Name == "interactableItemLabel" && v is string s && s.Length > 0) return s;
                        if (v is IEnumerable e && !(v is string))
                        {
                            foreach (var item in e)
                            {
                                var r = Find(item, depth + 1);
                                if (r != null) return r;
                            }
                        }
                        else if (v != null && !f.FieldType.IsValueType && !(v is string))
                        {
                            var r = Find(v, depth + 1);
                            if (r != null) return r;
                        }
                    }
                }

                return null;
            }
        }
    }
}
