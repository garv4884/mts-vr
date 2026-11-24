namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES;
    using MAGES.SceneGraph;
    using UnityEngine;

    /// <summary>
    /// MAGES question panels spawn with a fixed rotation made for the Vaccine room. In the operating theatre that
    /// rotation shows the back of the panel (mirrored text). Attached to question steps of theatre procedures:
    /// once the panel appears it is turned (yaw only) to face the trainee.
    /// </summary>
    public class QuestionFaceHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data) => StartCoroutine(Face());

        public void ActionPerformed(BaseActionData data)
        {
        }

        private IEnumerator Face()
        {
            QuestionBehavior qb = null;
            for (float t = 0f; t < 4f && qb == null; t += Time.deltaTime)
            {
                qb = FindAnyObjectByType<QuestionBehavior>();
                if (qb == null) yield return null;
            }

            var cam = Camera.main;
            if (qb == null || cam == null) yield break;

            var root = qb.transform;
            while (root.parent != null) root = root.parent;

            // Turn (yaw only) so the panel's canvas forward points at the trainee - the way it is set up in the
            // Vaccine room, where the panels read correctly (measured: canvas forward . to-panel = -0.98).
            var canvas = root.GetComponentInChildren<Canvas>(true);
            Transform face = canvas != null ? canvas.transform : root;
            Vector3 want = Flat(cam.transform.position - face.position);
            Vector3 have = Flat(face.forward);
            if (want == Vector3.zero || have == Vector3.zero) yield break;
            root.RotateAround(face.position, Vector3.up, Vector3.SignedAngle(have, want, Vector3.up));
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.zero : v.normalized;
        }
    }
}
