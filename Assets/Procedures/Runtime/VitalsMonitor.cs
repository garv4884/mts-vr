namespace OramaVR.Procedures
{
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Bedside vitals display (world-space TextMeshPro on the room TV). Readings appear one by one as the
    /// trainee completes each measurement step; the attached hook scripts call <see cref="Show"/>.
    /// The values are fixed teaching values chosen so the final question has one clearly abnormal finding.
    /// </summary>
    public class VitalsMonitor : MonoBehaviour
    {
        public enum Reading { SpO2, BloodPressure, Temperature }

        [SerializeField] private TMP_Text text;
        [SerializeField] private string patientLine = "PATIENT: J. DOE   BED 1";
        [SerializeField] private string spo2 = "SpO2   97 %        HR   88 bpm";
        [SerializeField] private string bloodPressure = "NIBP   152 / 96 mmHg";
        [SerializeField] private string temperature = "TEMP   37.1 °C";

        private static VitalsMonitor instance;
        private bool showSpO2, showBP, showTemp;

        public static void Show(Reading reading)
        {
            if (instance == null) instance = FindAnyObjectByType<VitalsMonitor>();
            if (instance == null) return;
            switch (reading)
            {
                case Reading.SpO2: instance.showSpO2 = true; break;
                case Reading.BloodPressure: instance.showBP = true; break;
                case Reading.Temperature: instance.showTemp = true; break;
            }
            instance.Refresh();
        }

        private void Awake()
        {
            instance = this;
            if (text == null) text = GetComponentInChildren<TMP_Text>();
            Refresh();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void Refresh()
        {
            if (text == null) return;
            text.text =
                "<b>" + patientLine + "</b>\n\n" +
                (showSpO2 ? spo2 : "SpO2   ---        HR   ---") + "\n" +
                (showBP ? bloodPressure : "NIBP   --- / ---") + "\n" +
                (showTemp ? temperature : "TEMP   ---");
        }
    }
}
