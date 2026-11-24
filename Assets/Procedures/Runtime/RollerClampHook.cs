namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>
    /// Attached script on the roller clamp's close / open steps. The same clamp object is used for both, and
    /// stays on the tubing: when the step is performed its wheel rolls to the other end of the clamp body
    /// (down = closed, up = open), instead of the clamp being swapped for a static copy.
    /// </summary>
    public class RollerClampHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data)
        {
        }

        public void ActionPerformed(BaseActionData data)
        {
            var clamp = ProcedureHookUtil.GetSpawnedInteractable(data);
            var wheel = clamp != null ? FindDeep(clamp.transform, "Wheel") : null;
            if (wheel == null) return;
            var p = wheel.localPosition;
            p.y = -p.y;
            wheel.localPosition = p;
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }

            return null;
        }
    }
}
