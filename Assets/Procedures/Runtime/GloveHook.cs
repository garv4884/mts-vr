namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>Attached script on "put on sterile gloves" steps: the hands turn into gloved hands (<see cref="SterileGloves"/>).</summary>
    public class GloveHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data)
        {
        }

        public void ActionPerformed(BaseActionData data) => SterileGloves.PutOn();
    }
}
