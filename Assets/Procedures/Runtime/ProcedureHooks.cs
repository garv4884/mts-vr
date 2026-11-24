// Runtime helpers for the generated Level 1 nursing procedures.
//
// MAGES "attached scripts": a node lists class names in BaseActionData.attachedScripts; MAGES adds the
// component at runtime and calls ActionInitialized(BaseActionData) / ActionPerformed(BaseActionData)
// on it (same pattern as the Vaccine sample's PreparationForSyringeActivate).
// Keep ONE MonoBehaviour per file-named class for player builds: each hook class below is tiny and
// lives in its own file.
namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Shared helpers used by the hook components.</summary>
    public static class ProcedureHookUtil
    {
        /// <summary>
        /// Returns the object an action spawned for the trainee to interact with
        /// (ActivateObjectSpawned, RemoveObjectSpawned, UseObjectSpawned, InsertObjectSpawned ...).
        /// </summary>
        public static GameObject GetSpawnedInteractable(BaseActionData data)
        {
            if (data == null) return null;
            string[] names = { "ActivateObjectSpawned", "RemoveObjectSpawned", "UseObjectSpawned", "InsertObjectSpawned", "RotateObjectSpawned" };
            var type = data.GetType();
            for (int i = 0; i < names.Length; i++)
            {
                var prop = type.GetProperty(names[i]);
                if (prop != null && prop.PropertyType == typeof(GameObject))
                {
                    var go = prop.GetValue(data) as GameObject;
                    if (go != null) return go;
                }
            }
            return null;
        }

        /// <summary>The first collider of a Use action's spawned zone (bin opening, cleaning area), or null.</summary>
        public static Collider GetUseZone(BaseActionData data)
        {
            var prop = data != null ? data.GetType().GetProperty("UseCollidersSpawned") : null;
            if (!(prop?.GetValue(data) is System.Collections.IEnumerable list)) return null;
            foreach (var o in list)
            {
                var go = o as GameObject ?? (o as Component)?.gameObject;
                var c = go != null ? go.GetComponentInChildren<Collider>(true) : null;
                if (c != null) return c;
            }

            return null;
        }

        /// <summary>Locks/unlocks an interactable in place (still activatable, cannot be carried off).</summary>
        public static void SetFrozen(GameObject go, bool frozen)
        {
            if (go == null) return;
            var rb = go.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = frozen;
                rb.constraints = frozen ? RigidbodyConstraints.FreezeAll : RigidbodyConstraints.None;
            }

            if (go.TryGetComponent<ToolRest>(out var rest)) rest.Fixed = frozen;
            var interaction = Hub.Instance != null ? Hub.Instance.Get<InteractionSystemModule>() : null;
            var grabbable = interaction != null ? interaction.GetGrabbable(go) : null;
            if (grabbable != null)
            {
                grabbable.DisableKinematicOnSelectEnter = !frozen;
            }
        }
    }
}
