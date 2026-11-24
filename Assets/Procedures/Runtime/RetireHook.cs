namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES;
    using MAGES.Interaction.Interactables;
    using UnityEngine;

    /// <summary>
    /// Attached script for an item that is finished with once its step is done (the BP inflation bulb after
    /// inflating, a tied suture knot). As soon as the trainee lets go of it, it becomes scenery: its colliders
    /// and grab component are switched off, so it can no longer be grabbed by mistake and does not block the
    /// hand from the next item right next to it (the bulb's release valve, the next stitch, the trim spots).
    /// </summary>
    public class RetireHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data)
        {
        }

        public void ActionPerformed(BaseActionData data) => Retire(ProcedureHookUtil.GetSpawnedInteractable(data), this);

        /// <summary>Retires <paramref name="item"/> once it is released (runs on the item: the hook may be removed).</summary>
        public static void Retire(GameObject item, MonoBehaviour fallbackHost)
        {
            if (item == null) return;
            MonoBehaviour host = item.GetComponent<ToolRest>();
            (host != null ? host : fallbackHost).StartCoroutine(RetireWhenReleased(item));
        }

        private static IEnumerator RetireWhenReleased(GameObject item)
        {
            var interactable = item.GetComponent<BaseInteractable>();
            while (item != null && interactable != null && interactable.IsSelected) yield return null;
            if (item == null) yield break;
            yield return new WaitForSeconds(0.5f); // let it settle back in its place first
            foreach (var c in item.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            if (interactable != null) interactable.enabled = false;
        }
    }
}
