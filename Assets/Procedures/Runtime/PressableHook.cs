namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Attached script on Activate steps of generated procedures: makes the object a <see cref="PressableTool"/>.</summary>
    public class PressableHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data) => PressableTool.Attach(ProcedureHookUtil.GetSpawnedInteractable(data));

        public void ActionPerformed(BaseActionData data)
        {
        }
    }
}
