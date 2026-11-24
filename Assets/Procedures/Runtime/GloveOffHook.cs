namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES;
    using UnityEngine;

    /// <summary>
    /// Attached script on the closing hand-hygiene step: the gloves come off (into clinical waste) before the
    /// hand rub, as in WHO moment 3/4 (after body-fluid exposure / after patient contact).
    /// </summary>
    public sealed class GloveOffHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data)
        {
            foreach (var g in FindObjectsByType<SterileGloves>(FindObjectsSortMode.None)) Destroy(g.gameObject);
        }

        public void ActionPerformed(BaseActionData data)
        {
        }
    }
}
