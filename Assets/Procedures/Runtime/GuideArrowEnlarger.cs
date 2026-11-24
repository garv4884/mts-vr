namespace OramaVR.Procedures
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// MAGES' guidance arrow (ArrowGuide, shown at each step to point at the next object) is small and easy to
    /// miss. This enlarges every instance in every scene without touching the MAGES package. If MAGES
    /// re-sets the arrow's scale (e.g. an animation), the enlargement is re-applied on top of it.
    /// </summary>
    public sealed class GuideArrowEnlarger : MonoBehaviour
    {
        public static float Factor = 4f;

        private static GuideArrowEnlarger instance;
        private readonly Dictionary<Transform, Vector3> applied = new Dictionary<Transform, Vector3>();
        private readonly List<Transform> dead = new List<Transform>();
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[GuideArrowEnlarger]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<GuideArrowEnlarger>();
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.3f;
                foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                {
                    var t = canvas.transform;
                    if (!applied.ContainsKey(t) && t.name.StartsWith("ArrowGuide")) applied[t] = new Vector3(float.NaN, 0f, 0f);
                }
            }

            dead.Clear();
            foreach (var kv in applied)
            {
                var t = kv.Key;
                if (t == null)
                {
                    dead.Add(t);
                    continue;
                }

                // Scale we set last frame still in place: nothing to do. Otherwise MAGES changed it: enlarge that.
                if (t.localScale == kv.Value) continue;
                dead.Add(t); // re-insert below with the new value
            }

            foreach (var t in dead)
            {
                if (t == null)
                {
                    applied.Remove(t);
                    continue;
                }

                t.localScale *= Factor;
                applied[t] = t.localScale;

                // Bigger arrow must not block clicks on panels behind it (e.g. Exit App on the Session End panel).
                foreach (var g in t.GetComponentsInChildren<UnityEngine.UI.Graphic>(true)) g.raycastTarget = false;
            }
        }
    }
}
