namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Attached script: shows the blood pressure reading on the vitals monitor when the action is performed.</summary>
    public class VitalsBPHook : MonoBehaviour
    {
        public void ActionPerformed(BaseActionData data) => VitalsMonitor.Show(VitalsMonitor.Reading.BloodPressure);
    }
}
