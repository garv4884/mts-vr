namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Attached script: shows the temperature reading on the vitals monitor when the action is performed.</summary>
    public class VitalsTempHook : MonoBehaviour
    {
        public void ActionPerformed(BaseActionData data) => VitalsMonitor.Show(VitalsMonitor.Reading.Temperature);
    }
}
