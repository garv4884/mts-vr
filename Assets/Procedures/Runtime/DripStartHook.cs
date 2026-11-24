namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Attached script: starts the IV drip animation when the action is performed (roller clamp opened).</summary>
    public class DripStartHook : MonoBehaviour
    {
        public void ActionPerformed(BaseActionData data) => IVDrip.SetFlowAll(true);
    }
}
