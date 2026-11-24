namespace OramaVR.Procedures
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    using UnityEngine;

    /// <summary>
    /// MAGES puts each step's "Item - instruction" label on a RotatingLabel that circles the tool at tool
    /// height, so on a tray the large words cut through the tray and the other instruments (Quest feedback).
    /// This lifts every label clear above its tool and makes the text about a third smaller. Auto-created;
    /// changes each label once.
    /// </summary>
    public sealed class LabelTidy : MonoBehaviour
    {
        private const float LiftMetres = 0.10f;
        private const float TextScale = 0.65f;

        private static LabelTidy instance;
        private Type rotatingLabel;
        private FieldInfo extraHeight, layoutInvalidated, textObject;
        private readonly HashSet<int> done = new HashSet<int>();
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[LabelTidy]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<LabelTidy>();
        }

        private void Start()
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = a.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                foreach (var t in types)
                {
                    if (t == null || t.Name != "RotatingLabel" || !typeof(Component).IsAssignableFrom(t)) continue;
                    rotatingLabel = t;
                    const BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    extraHeight = t.GetField("extraHeight", bf);
                    layoutInvalidated = t.GetField("layoutInvalidated", bf);
                    textObject = t.GetField("textGameObject", bf);
                    return;
                }
            }

            enabled = false; // no MAGES labels in this build
        }

        private void Update()
        {
            if (rotatingLabel == null || Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            foreach (var o in FindObjectsByType(rotatingLabel, FindObjectsSortMode.None))
            {
                var c = o as Component;
                if (c == null) continue;
                // The text object is created by the label itself; wait until it exists, then change it once.
                var text = textObject != null ? textObject.GetValue(c) as GameObject : null;
                if (textObject != null && text == null) continue;
                Reword(text != null ? text : c.gameObject, c);
                if (done.Contains(c.GetInstanceID())) continue;
                done.Add(c.GetInstanceID());
                TightenBounds(c.transform);
                if (extraHeight != null) extraHeight.SetValue(c, Mathf.Max((float)extraHeight.GetValue(c), LiftMetres));
                if (text != null) text.transform.localScale *= TextScale;
                layoutInvalidated?.SetValue(c, true);
            }
        }

        /// <summary>
        /// The label sizes its orbit from the tool's renderer bounds. A spray or pour effect that has not emitted yet
        /// (hand-rub bottle, alcohol bottle) reports its bounds at the world origin, so the "tool" spanned from the
        /// room origin to the bottle and the label floated ~1 m away, by the cabinet or the bin. Such renderers get
        /// a small box at their emitter instead (also the box Unity culls them by, which still covers the spray).
        /// </summary>
        private static void TightenBounds(Transform tool)
        {
            foreach (var r in tool.GetComponentsInChildren<Renderer>(true))
            {
                bool effect = r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer;
                bool stray = r.bounds.extents.sqrMagnitude < 1e-8f; // empty renderer: Unity reports it at the origin
                if (effect || stray) r.bounds = new Bounds(r.transform.position, Vector3.one * 0.12f);
            }
        }

        // Authored (controller) wording of each label text, and what we last wrote into it.
        private readonly Dictionary<int, string> authored = new Dictionary<int, string>();
        private readonly Dictionary<int, string> written = new Dictionary<int, string>();

        /// <summary>
        /// Puts the label's instruction in the current input mode's words (<see cref="InputWording"/>): the glove
        /// wearer reads "bend your index finger", the controller user "pull the trigger". Checked on every scan, so
        /// a label MAGES refills, or a mode switched from the menu, is reworded again.
        /// </summary>
        private void Reword(GameObject root, Component label)
        {
            foreach (var t in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
            {
                int id = t.GetInstanceID();
                string now = t.text;
                if (!written.TryGetValue(id, out var last) || now != last) authored[id] = now; // new or refilled text
                string want = InputWording.ForCurrentMode(authored[id]);
                if (now != want)
                {
                    t.text = want;
                    layoutInvalidated?.SetValue(label, true);
                }

                written[id] = want;
            }
        }
    }
}
