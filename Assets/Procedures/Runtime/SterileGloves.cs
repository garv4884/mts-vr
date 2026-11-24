namespace OramaVR.Procedures
{
    using System.Collections.Generic;
    using MAGES.Interaction.Interactors;
    using UnityEngine;

    /// <summary>
    /// The trainee's hands wear cream sterile surgical gloves for the rest of the procedure (the default MAGES
    /// hands are blue). Created by <see cref="GloveHook"/> as a scene object, so leaving the procedure scene
    /// destroys it and the original hand materials come back. Re-checks the hands regularly because the
    /// Gloves/Controllers toggle can recreate them.
    /// </summary>
    public sealed class SterileGloves : MonoBehaviour
    {
        private static readonly Color Latex = new Color(0.92f, 0.86f, 0.72f, 1f);

        private readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
        private readonly List<Material> created = new List<Material>();
        private float next;

        public static void PutOn()
        {
            if (FindAnyObjectByType<SterileGloves>() != null) return;
            new GameObject("[SterileGloves]").AddComponent<SterileGloves>();
        }

        private void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.5f;
            foreach (var hand in FindObjectsByType<HandInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (var r in hand.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r == null || originals.ContainsKey(r)) continue;
                    var mats = r.sharedMaterials;
                    originals[r] = mats;
                    var gloved = new Material[mats.Length];
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null) continue;
                        var m = new Material(mats[i]) { name = mats[i].name + " (sterile glove)" };
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Latex);
                        if (m.HasProperty("_Color")) m.SetColor("_Color", Latex);
                        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.55f);
                        created.Add(m);
                        gloved[i] = m;
                    }

                    r.sharedMaterials = gloved;
                }
            }
        }

        private void OnDestroy()
        {
            foreach (var kv in originals)
            {
                if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
            }

            foreach (var m in created) Destroy(m);
        }
    }
}
