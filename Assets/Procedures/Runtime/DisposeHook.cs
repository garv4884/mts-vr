namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES;
    using MAGES.Interaction.Interactables;
    using UnityEngine;

    /// <summary>
    /// Attached to "dispose in the bin / sharps container / specimen pot" steps.
    /// - While the step runs the item keeps normal physics (Remove objects are otherwise kept kinematic by MAGES
    ///   and hung in the air when let go) and <see cref="ToolRest"/> is suspended, so a released item falls.
    /// - When the item reaches the opening MAGES completes the step and removes the item. Instead of vanishing
    ///   from the hand, a copy of it drops into the container (<see cref="DiscardDrop"/>); a specimen settles
    ///   in the pot and the lid closes over it.
    /// </summary>
    public class DisposeHook : MonoBehaviour
    {
        private BaseInteractable target;
        private Rigidbody body;
        private GameObject item;
        private Collider zone;

        public void ActionInitialized(BaseActionData data)
        {
            item = ProcedureHookUtil.GetSpawnedInteractable(data);
            if (item == null) return;
            target = item.GetComponent<BaseInteractable>();
            body = item.GetComponent<Rigidbody>();
            if (item.TryGetComponent<ToolRest>(out var rest)) rest.Suspended = true;
            StartCoroutine(FindZone(data));
            Apply();
        }

        public void ActionPerformed(BaseActionData data)
        {
            if (item != null) DiscardDrop.Drop(item, zone);
            target = null;
            item = null;
        }

        private IEnumerator FindZone(BaseActionData data)
        {
            // The use zone is spawned by MAGES around the same time as the hook is initialised.
            for (int i = 0; i < 30 && zone == null; i++)
            {
                zone = ProcedureHookUtil.GetUseZone(data);
                if (zone == null) yield return null;
            }
        }

        private void Update()
        {
            if (target != null) Apply();
        }

        private void Apply()
        {
            target.DisableKinematicOnSelectEnter = true;
            target.EnableKinematicOnSelectExit = false;
            if (body != null && !target.IsSelected && body.isKinematic)
            {
                body.constraints = RigidbodyConstraints.None;
                body.useGravity = true;
                body.isKinematic = false;
            }
        }
    }
}
