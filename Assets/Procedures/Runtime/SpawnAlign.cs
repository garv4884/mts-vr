namespace OramaVR.Procedures
{
    using System.Collections;
    using System.Collections.Generic;
    using MAGES;
    using MAGES.ComponentLibrary.Framework;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.XR;

    /// <summary>
    /// Makes the trainee start where each scene is authored for: standing on the MAGES spawn point and facing its
    /// direction, so the start menu, the question panels and the patient are where they were placed.
    /// MAGES puts the rig root on the spawn point, but on a headset the head's own yaw and offset inside the play
    /// area add to it: someone facing a different way in their room started turned away from the start menu.
    /// Runs after every scene load and again when the trainee recenters the headset (Meta button hold).
    /// </summary>
    public sealed class SpawnAlign : MonoBehaviour
    {
        private static SpawnAlign instance;
        private readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
        private Coroutine running;

        // The head camera's settings while the view is blacked out (restored even if the coroutine is stopped).
        private Camera dark;
        private int darkMask;
        private CameraClearFlags darkFlags;
        private Color darkBg;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[SpawnAlign]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SpawnAlign>();
            SceneManager.sceneLoaded += (s, m) => instance.Align();
            instance.Align();
        }

        private void OnEnable()
        {
            SubsystemManager.GetSubsystems(inputs);
            foreach (var i in inputs) i.trackingOriginUpdated += OnRecenter;
        }

        private void OnDisable()
        {
            foreach (var i in inputs) i.trackingOriginUpdated -= OnRecenter;
        }

        private void OnRecenter(XRInputSubsystem s) => Align();

        private void Align()
        {
            if (running != null) StopCoroutine(running); // a stopped coroutine skips its finally: restore here
            Restore();
            running = StartCoroutine(AlignWhenReady());
        }

        private IEnumerator AlignWhenReady()
        {
            // Wait for MAGES' rig and the scene's spawn point.
            Rig rig = null;
            Transform spawn = null;
            for (float t = 0f; t < 10f; t += Time.unscaledDeltaTime)
            {
                rig = Hub.Instance != null ? Hub.Instance.Rig : null;
                spawn = SpawnPoint.GetDefault();
                if (rig != null && rig.HeadCamera != null && rig.RootTransform != null && spawn != null) break;
                yield return null;
            }

            if (rig == null || rig.HeadCamera == null || rig.RootTransform == null || spawn == null) yield break;
            if (!XRSettings.isDeviceActive) { running = null; yield break; } // desktop / Editor: the camera already faces the spawn

            // Until the trainee is turned to the scene, show black: before, they saw the room from wherever they
            // happened to face, and 2-3 s later it jumped round to the menu.
            var cam = rig.HeadCamera;
            dark = cam;
            darkMask = cam.cullingMask;
            darkFlags = cam.clearFlags;
            darkBg = cam.backgroundColor;
            cam.cullingMask = 0;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            try
            {
                Transform root = rig.RootTransform, head = cam.transform;

                // Real head pose: the first frames report a zero pose. No fixed delay; align on the first tracked frame.
                for (float t = 0f; t < 3f && !HeadTracked(head); t += Time.unscaledDeltaTime) yield return null;

                // Align, then keep the alignment for a moment: MAGES places the rig on its spawn point itself, and if
                // that lands after us it undoes the turn (the late "snap" when the trainee moved their head).
                Vector3 lastPos = Vector3.zero;
                Quaternion lastRot = Quaternion.identity;
                float stable = 0f;
                for (float t = 0f; t < 2.5f && stable < 0.35f; t += Time.unscaledDeltaTime)
                {
                    bool moved = t == 0f || (root.position - lastPos).sqrMagnitude > 1e-6f || Quaternion.Angle(root.rotation, lastRot) > 0.5f;
                    if (moved) { TurnToSpawn(root, head, spawn); stable = 0f; }
                    else stable += Time.unscaledDeltaTime;
                    lastPos = root.position;
                    lastRot = root.rotation;
                    yield return null;
                }
            }
            finally
            {
                Restore();
                running = null;
            }
        }

        private void Restore()
        {
            if (dark != null)
            {
                dark.cullingMask = darkMask;
                dark.clearFlags = darkFlags;
                dark.backgroundColor = darkBg;
            }

            dark = null;
        }

        private static bool HeadTracked(Transform head)
        {
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked) return true;
            return head.localPosition.sqrMagnitude > 1e-6f;
        }

        // Turn about the head (yaw only), then slide so the head stands over the spawn point. Height is untouched
        // (floor tracking gives the trainee's real eye height).
        private static void TurnToSpawn(Transform root, Transform head, Transform spawn)
        {
            Vector3 have = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Vector3 want = Vector3.ProjectOnPlane(spawn.forward, Vector3.up);
            if (have.sqrMagnitude < 1e-4f || want.sqrMagnitude < 1e-4f) return;
            float yaw = Vector3.SignedAngle(have, want, Vector3.up);
            root.RotateAround(head.position, Vector3.up, yaw);
            Vector3 offset = spawn.position - head.position;
            offset.y = 0f;
            root.position += offset;
            Debug.Log("[SpawnAlign] turned " + yaw.ToString("F0") + " deg, moved " + offset.magnitude.ToString("F2") + " m to the spawn point in " + SceneManager.GetActiveScene().name);
        }
    }
}
