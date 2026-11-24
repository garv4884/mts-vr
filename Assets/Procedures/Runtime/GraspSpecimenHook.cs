namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES;
    using UnityEngine;

    /// <summary>
    /// Tissue never leaves the wound in the trainee's fingers: excised specimens (lesion, cyst, lymph node) are
    /// grasped with toothed tissue forceps and carried to the specimen pot in their jaws.
    /// Attached script on the "grasp" Hold step: its zone is named "GraspZone__&lt;Carry&gt;"; after the step the
    /// builder spawns the &lt;Carry&gt; specimen at the wound, and this hook moves it into the forceps' jaws (their Tip),
    /// where it stays while the trainee carries the forceps.
    /// </summary>
    public sealed class GraspSpecimenHook : MonoBehaviour
    {
        public const string CarriedPrefix = "[InForceps] ";

        private GameObject forceps;
        private string carryName;

        public void ActionInitialized(BaseActionData data)
        {
            forceps = ProcedureHookUtil.GetSpawnedInteractable(data);
            var zone = ProcedureHookUtil.GetUseZone(data);
            string n = zone != null ? (zone.transform.parent != null ? zone.transform.parent.name : zone.name) : "";
            int i = n.IndexOf("GraspZone__", System.StringComparison.Ordinal);
            carryName = i >= 0 ? n.Substring(i + "GraspZone__".Length).Replace("(Clone)", "") : null;
        }

        public void ActionPerformed(BaseActionData data)
        {
            if (forceps == null || string.IsNullOrEmpty(carryName)) return;
            MonoBehaviour host = forceps.GetComponent<ToolRest>();
            (host != null ? host : this).StartCoroutine(Attach(forceps, carryName));
        }

        private static IEnumerator Attach(GameObject forceps, string baseName)
        {
            // The specimen is spawned by the step's after-perform spawn; wait for it.
            GameObject carry = null;
            for (float t = 0f; t < 2f && carry == null; t += Time.deltaTime)
            {
                carry = GameObject.Find(baseName) ?? GameObject.Find(baseName + "(Clone)");
                if (carry == null) yield return null;
            }

            if (carry == null || forceps == null) yield break;
            Transform tip = null;
            foreach (var t in forceps.GetComponentsInChildren<Transform>(true)) if (t.name == "Tip") tip = t;
            if (tip == null) tip = forceps.transform;

            // Centre the specimen between the jaws and keep it there.
            var b = new Bounds(carry.transform.position, Vector3.zero);
            foreach (var r in carry.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            carry.transform.position += tip.position - b.center;
            carry.transform.SetParent(tip, true);
            carry.name = CarriedPrefix + baseName;
        }
    }
}
