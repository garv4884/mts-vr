namespace OramaVR.RokokoMAGES
{
    using System.Collections.Generic;
    using MAGES;
    using MAGES.Interaction.Interactors;
    using UnityEngine;
    using UnityEngine.SceneManagement;

    /// <summary>
    /// Hands never physically collide - they only fire triggers (grab / hover / insert / use detection).
    ///
    /// 1. Keeps every hand interactor collider in trigger mode (works in Gloves and Controllers mode alike).
    ///    Colliders stay enabled: hover / grab detection depends on them.
    /// 2. While an object is held, MAGES attaches the hand to it, so a held tool hitting the table or the
    ///    patient used to stop the hand as well. Held objects therefore pass through the static environment
    ///    (colliders without a rigidbody) until released; triggers, other props and MAGES targets still
    ///    register. On release collisions come back and the object
    ///    is eased out of anything it was dropped inside (low depenetration speed: no launching).
    ///
    /// Created automatically for every scene; lives outside the Rokoko Integration prefab on purpose.
    /// </summary>
    [DefaultExecutionOrder(10050)]
    public sealed class HandCollisionPolicy : MonoBehaviour
    {
        /// <summary>Global switch (e.g. for debugging physical hands).</summary>
        public static bool Enabled = true;

        private const float ReleasedDepenetrationSpeed = 0.5f;
        private const float InteractorRescanSeconds = 1f;

        private static HandCollisionPolicy instance;

        private readonly List<BaseInteractor> interactors = new List<BaseInteractor>();
        private readonly List<Collider[]> interactorColliders = new List<Collider[]>();
        private readonly Dictionary<Component, List<Collider[]>> held = new Dictionary<Component, List<Collider[]>>();
        private readonly HashSet<Component> heldNow = new HashSet<Component>();
        private readonly List<Component> scratch = new List<Component>();
        private float nextInteractorScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[HandCollisionPolicy]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<HandCollisionPolicy>();
        }

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            interactors.Clear();
            interactorColliders.Clear();
            held.Clear();
            nextInteractorScan = 0f;
        }

        private void Update()
        {
            if (!Enabled || Hub.Instance == null) return;

            // NOTE: do not use InteractionSystemModule.InteractorsCollisionMode = Nothing - it disables the
            // hand colliders entirely, which also kills hover / grab detection. Trigger mode is enough.
            RefreshInteractors();

            heldNow.Clear();
            for (int i = 0; i < interactors.Count; i++)
            {
                var interactor = interactors[i];
                if (interactor == null)
                {
                    nextInteractorScan = 0f;
                    continue;
                }

                // Hands: trigger-only, always (MAGES re-enables solid hand colliders around grab/release).
                var cols = interactorColliders[i];
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null && !cols[c].isTrigger) cols[c].isTrigger = true;
                }

                if (interactor.HasSelection && interactor.SelectedInteractable is Component sel && sel != null)
                {
                    heldNow.Add(sel);
                }
            }

            foreach (var obj in heldNow)
            {
                if (!held.ContainsKey(obj)) BeginHold(obj);
            }

            scratch.Clear();
            foreach (var kv in held)
            {
                if (!heldNow.Contains(kv.Key)) scratch.Add(kv.Key);
            }

            for (int i = 0; i < scratch.Count; i++) EndHold(scratch[i]);
        }

        private void RefreshInteractors()
        {
            if (Time.unscaledTime < nextInteractorScan && interactors.Count > 0) return;
            nextInteractorScan = Time.unscaledTime + InteractorRescanSeconds;

            var found = FindObjectsByType<BaseInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (found.Length == interactors.Count)
            {
                bool same = true;
                for (int i = 0; i < found.Length && same; i++) same = interactors.Contains(found[i]);
                if (same) return;
            }

            interactors.Clear();
            interactorColliders.Clear();
            for (int i = 0; i < found.Length; i++)
            {
                interactors.Add(found[i]);
                interactorColliders.Add(found[i].GetComponentsInChildren<Collider>(true));
            }
        }

        // Held object vs every solid collider in the scene (other than itself): ignored while held.
        private void BeginHold(Component obj)
        {
            var own = SolidColliders(obj);
            var pairs = new List<Collider[]>();
            held[obj] = pairs;
            if (own.Count == 0) return;

            var all = FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                var other = all[i];
                if (other == null || other.isTrigger || !other.enabled) continue;
                if (other.transform.IsChildOf(obj.transform)) continue;

                // Interactable props and MAGES action objects keep colliding - some Use actions complete on a
                // solid collision (e.g. the vaccine's alcohol bottle onto the cotton ball). Everything else
                // (table, bed, patient, bins, walls - static or kinematic) is passed through.
                if (IsProcedureObject(other)) continue;
                for (int k = 0; k < own.Count; k++)
                {
                    Physics.IgnoreCollision(own[k], other, true);
                    pairs.Add(new[] { own[k], other });
                }
            }
        }

        private void EndHold(Component obj)
        {
            if (held.TryGetValue(obj, out var pairs))
            {
                for (int i = 0; i < pairs.Count; i++)
                {
                    if (pairs[i][0] != null && pairs[i][1] != null) Physics.IgnoreCollision(pairs[i][0], pairs[i][1], false);
                }
            }

            held.Remove(obj);
            if (obj == null) return;

            // Dropped while inside the table / patient: push it out gently instead of launching it.
            var rb = obj.GetComponentInParent<Rigidbody>();
            if (rb != null) rb.maxDepenetrationVelocity = ReleasedDepenetrationSpeed;
        }

        private static System.Type managedObjectType;
        private static bool managedObjectTypeResolved;

        private static bool IsProcedureObject(Collider c)
        {
            if (c.GetComponentInParent<MAGES.Interaction.Interactables.BaseInteractable>() != null) return true;
            if (!managedObjectTypeResolved)
            {
                managedObjectTypeResolved = true;
                foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    managedObjectType = asm.GetType("MAGES.SceneGraph.ManagedObject");
                    if (managedObjectType != null) break;
                }
            }

            return managedObjectType != null && c.GetComponentInParent(managedObjectType) != null;
        }

        private static List<Collider> SolidColliders(Component obj)
        {
            var result = new List<Collider>();
            if (obj == null) return result;
            var cols = obj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && !cols[i].isTrigger) result.Add(cols[i]);
            }

            return result;
        }
    }
}
