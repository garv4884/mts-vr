namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>
    /// Attached script: keeps the action's interactable fixed in place while the action runs (e.g. a roller
    /// clamp or bulb on the patient side). The prefab is already kinematic (ProcedureBuilder Props.Anchor);
    /// this also stops MAGES from making it dynamic when it is grabbed. It is not released on perform:
    /// a kept object would otherwise drop from the pole / bed.
    /// </summary>
    public class FreezeInPlaceHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data) => ProcedureHookUtil.SetFrozen(ProcedureHookUtil.GetSpawnedInteractable(data), true);

        public void ActionPerformed(BaseActionData data)
        {
        }
    }
}
