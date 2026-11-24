namespace OramaVR.Procedures
{
    using System.Collections.Generic;
    using MAGES.Interaction.Interactables;
    using UnityEngine;

    /// <summary>
    /// On the equipment trays: shows look-alike copies of every tool from the start of the procedure, and hides
    /// each copy as soon as MAGES spawns the real (grabbable) tool, which appears in exactly the same spot.
    /// Copies are children named <see cref="GhostPrefix"/> + the tool prefab's name.
    /// </summary>
    public sealed class TrayPreview : MonoBehaviour
    {
        public const string GhostPrefix = "TrayCopy_";

        private readonly List<KeyValuePair<string, GameObject>> ghosts = new List<KeyValuePair<string, GameObject>>();
        private float next;

        private void Start()
        {
            foreach (Transform c in transform)
            {
                if (c.name.StartsWith(GhostPrefix)) ghosts.Add(new KeyValuePair<string, GameObject>(c.name.Substring(GhostPrefix.Length), c.gameObject));
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < next || ghosts.Count == 0) return;
            next = Time.unscaledTime + 0.2f;

            var interactables = FindObjectsByType<BaseInteractable>(FindObjectsSortMode.None);
            for (int i = ghosts.Count - 1; i >= 0; i--)
            {
                string name = ghosts[i].Key;
                foreach (var it in interactables)
                {
                    if (it == null || !it.isActiveAndEnabled || !it.name.StartsWith(name)) continue;
                    string rest = it.name.Substring(name.Length);
                    if (rest.Length > 0 && !rest.StartsWith("(") && !rest.StartsWith(" ")) continue; // "Swab" must not match "SwabPack"
                    ghosts[i].Value.SetActive(false);
                    ghosts.RemoveAt(i);
                    break;
                }
            }
        }
    }
}
