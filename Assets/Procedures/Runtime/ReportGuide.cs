namespace OramaVR.Procedures
{
    using MAGES.ComponentLibrary;
    using UnityEngine;

    /// <summary>
    /// When a procedure ends, MAGES puts the Session Overview (score, time, errors, report) on the room's back
    /// wall, which is behind the trainee. This gives the report MAGES' own guidance arrow (the same arrow
    /// that points to the next object during the steps, enlarged by <see cref="GuideArrowEnlarger"/>). It
    /// shows in front of the trainee pointing towards the report until they look at it.
    ///
    /// Created automatically in every scene (Level 1, Vaccine, Neuromonitoring); does nothing until a
    /// Session Overview appears. Skipped when the report already spawns in front of the trainee.
    /// </summary>
    public sealed class ReportGuide : MonoBehaviour
    {
        // MAGES names them per theme: SessionOverviewMedical / SessionOverviewNeuromonitoring.
        private const string OverviewPrefix = "SessionOverview";

        private const float MaxSideAngle = 70f;

        private static ReportGuide instance;
        private GameObject handled;
        private Transform target;
        private float nextCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[ReportGuide]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ReportGuide>();
        }

        private void LateUpdate()
        {
            if (target != null)
            {
                // Report closed (Close Window destroys it) or scene changed: remove the arrow.
                if (handled == null || !handled.activeInHierarchy)
                {
                    Destroy(target.gameObject);
                    target = null;
                    return;
                }

                FollowTurn();
                return;
            }

            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.25f;

            var overview = FindRoot(OverviewPrefix);
            if (overview == null || overview == handled) return;
            handled = overview;

            var head = Head();
            if (head != null && Vector3.Dot(Flat(overview.transform.position - head.position), Flat(head.forward)) > 0.8f) return;

            // MAGES' arrow points straight at its object. With the report almost directly behind, the
            // arrow would point backwards and be seen edge-on. Instead it points at a target off to the side
            // (the way to turn) and switches onto the report once it is within 70 degrees of the view.
            target = new GameObject("[ReportArrowTarget]").transform;
            FollowTurn();
            target.gameObject.AddComponent<ArrowGuide>();
        }

        private void FollowTurn()
        {
            var head = Head();
            Vector3 report = handled.transform.position;
            if (head == null)
            {
                target.position = report;
                return;
            }

            Vector3 toReport = report - head.position;
            Vector3 fwd = Flat(head.forward);
            Vector3 dir = Flat(toReport);
            if (Vector3.Angle(fwd, dir) <= MaxSideAngle)
            {
                target.position = report;
                return;
            }

            // Turn the same way as the shortest turn towards the report.
            float sign = Mathf.Sign(Vector3.Cross(fwd, dir).y);
            if (sign == 0f) sign = 1f;
            // Level with the arrow (which MAGES keeps about 1.5 m ahead) and off to the side, so the arrow
            // points flat sideways across the view instead of tilting into the screen.
            Vector3 side = Quaternion.AngleAxis(sign * 90f, Vector3.up) * fwd;
            target.position = head.position + fwd * 1.5f + side * 1.2f;
        }

        private static Transform Head()
        {
            var rig = MAGES.Hub.Instance != null ? MAGES.Hub.Instance.Rig : null;
            return rig != null && rig.HeadCamera != null ? rig.HeadCamera.transform : (Camera.main != null ? Camera.main.transform : null);
        }

        private static GameObject FindRoot(string prefix)
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var go in scene.GetRootGameObjects())
                {
                    if (go.activeInHierarchy && go.name.StartsWith(prefix) && go.name.EndsWith("(Clone)")) return go;
                }
            }

            return null;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized;
        }
    }
}
