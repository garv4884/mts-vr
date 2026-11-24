namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Attached script: stops the IV drip animation when the action is performed (roller clamp closed).</summary>
    public class DripStopHook : MonoBehaviour
    {
        public void ActionPerformed(BaseActionData data) => IVDrip.SetFlowAll(false);
    }
}
