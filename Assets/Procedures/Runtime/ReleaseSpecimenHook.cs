namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES;
    using UnityEngine;

    /// <summary>
    /// Attached script on "place the specimen in the pot": the forceps are brought over the specimen pot and the
    /// specimen in their jaws drops into the formalin (lid closes). The forceps stay in the hand.
    /// </summary>
    public sealed class ReleaseSpecimenHook : MonoBehaviour
    {
        private BaseActionData action;

        public void ActionInitialized(BaseActionData data) => action = data;

        public void ActionPerformed(BaseActionData data)
        {
            var forceps = ProcedureHookUtil.GetSpawnedInteractable(data);
            if (forceps == null) return;
            foreach (var t in forceps.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith(GraspSpecimenHook.CarriedPrefix)) continue;
                DiscardDrop.Drop(t.gameObject, ProcedureHookUtil.GetUseZone(data));
                Destroy(t.gameObject);
                break;
            }
        }
    }
}
