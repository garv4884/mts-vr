namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Attached script: shows pulse oximeter readings (SpO2 + heart rate) on the vitals monitor when the action is performed.</summary>
    public class VitalsSpO2Hook : MonoBehaviour
    {
        public void ActionPerformed(BaseActionData data) => VitalsMonitor.Show(VitalsMonitor.Reading.SpO2);
    }
}
