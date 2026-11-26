namespace OramaVR.RokokoMAGES
{
    using System.Collections;
    using System.Collections.Generic;
    using MAGES;
    using MAGES.ComponentLibrary.Framework;
    using TMPro;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.XR;

    /// <summary>
    /// Start-up calibration for the Rokoko Coil Pro (absolute hand positions).
    ///
    /// The Coil Pro reports the hands in its own frame: its forward is whichever way the coil faces, its origin is the
    /// coil. The headset reports the head in the Quest's floor space. Nothing related the two, so with the coil on a
    /// side table the virtual hands (and the Newton body) came out turned and shifted against the trainee's view.
    ///
    /// This measures that relation once: the trainee stands where they will work and holds both arms straight out in
    /// front, palms down. Then the fingers (wrist -> middle knuckle, in the coil frame) point where the head looks
    /// (in the floor space) -> the coil's yaw; and the wrists are about half a metre ahead of the eyes -> the coil's
    /// origin. The result places the coil frame in the tracking space (the MAGES rig), NOT on the head: turning the head
    /// never moves the hands. Stored in PlayerPrefs and reused while the coil stays put.
    ///
    /// When it runs: the first Coil Pro scene of each app launch (saved values are used meanwhile), after a Quest
    /// recenter (the floor space turned), and on <see cref="Request"/> (keyboard C in the Editor).
    /// The yaw is also handed to STEVE in the launch link, so Level 3 needs no second calibration.
    /// </summary>
    public sealed class CoilProCalibration : MonoBehaviour
    {
        private const string Pref = "OramaVR.CoilPro.Calibration";
        private const float CountdownSeconds = 4f;
        private const float SampleSeconds = 0.6f;
        private const float ReachAhead = 0.48f;   // eyes -> wrists, arms straight out (m)

        private static CoilProCalibration instance;
        private static bool doneThisLaunch;
        private readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
        private Coroutine running;
        private TextMeshPro panel;

        /// <summary>
        /// Master switch. OFF while the team tests with gloves only / controllers (no Coil Pro), 2026-11-25:
        /// no calibration prompt ever appears and no saved calibration is used. Set to true to bring it back.
        /// </summary>
        public static bool Enabled = false;

        /// <summary>A calibration is known (this launch or saved).</summary>
        public static bool Calibrated { get => Enabled && calibrated; private set => calibrated = value; }

        private static bool calibrated;

        /// <summary>Coil frame yaw relative to the rig / tracking space (degrees about up).</summary>
        public static float YawDeg { get; private set; }

        /// <summary>Coil frame origin in rig-local coordinates (height 0: the coil's floor from Rokoko Studio).</summary>
        public static Vector3 Offset { get; private set; }

        /// <summary>The calibration is running (hands are being measured).</summary>
        public static bool Running => instance != null && instance.running != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[CoilProCalibration]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CoilProCalibration>();
            Load();
            SceneManager.sceneLoaded += (s, m) => instance.Schedule(false);
            instance.Schedule(false);
        }

        /// <summary>Measure again (e.g. the coil was moved).</summary>
        public static void Request()
        {
            if (instance != null) instance.Schedule(true);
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

        // The floor space turned: the stored relation no longer holds.
        private void OnRecenter(XRInputSubsystem s)
        {
            if (Calibrated) Schedule(true);
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.cKey.wasPressedThisFrame) Request();
#endif
        }

        private void Schedule(bool force)
        {
            if (!Enabled) return;
            if (!force && doneThisLaunch) return;
            if (running != null) StopCoroutine(running);
            HidePanel();
            running = StartCoroutine(Run(force));
        }

        private IEnumerator Run(bool force)
        {
            // Wait for the scene, the rig and the glove stream (Coil Pro mode only).
            yield return new WaitForSecondsRealtime(1.5f);
            RokokoHandStreamSource src = null;
            Rig rig = null;
            for (float t = 0f; t < 20f; t += Time.unscaledDeltaTime)
            {
                src = RokokoHandStreamSource.Active;
                rig = Hub.Instance != null ? Hub.Instance.Rig : null;
                if (src != null && rig != null && rig.HeadCamera != null && src.IsCoilPro && Streaming(src)) break;
                yield return null;
            }

            if (src == null || rig == null || rig.HeadCamera == null || !src.IsCoilPro || !Streaming(src))
            {
                running = null;
                yield break; // not in Coil Pro mode, or no gloves: nothing to calibrate
            }

            for (int attempt = 0; attempt < 3; attempt++)
            {
                for (float t = CountdownSeconds; t > 0f; t -= Time.unscaledDeltaTime)
                {
                    Show(rig, "<b>Coil Pro calibration</b>\nStand where you will work.\nHold both arms straight out in front of you,\npalms down, fingers pointing ahead.\n\n<size=140%>" + Mathf.CeilToInt(t) + "</size>");
                    yield return null;
                }

                // Average a short window (the hands are never perfectly still).
                Vector3 fwdSum = Vector3.zero, midSum = Vector3.zero, headFwdSum = Vector3.zero, headPosSum = Vector3.zero;
                int n = 0;
                string problem = null;
                for (float t = 0f; t < SampleSeconds; t += Time.unscaledDeltaTime)
                {
                    Show(rig, "<b>Coil Pro calibration</b>\nHold still...");
                    if (Measure(src, out Vector3 f, out Vector3 m, out problem))
                    {
                        fwdSum += f;
                        midSum += m;
                        headFwdSum += Vector3.ProjectOnPlane(rig.HeadCamera.transform.forward, Vector3.up);
                        headPosSum += rig.HeadCamera.transform.position;
                        n++;
                    }

                    yield return null;
                }

                if (n > 5 && fwdSum.sqrMagnitude > 1e-6f && headFwdSum.sqrMagnitude > 1e-6f)
                {
                    Solve(rig, src, fwdSum.normalized, midSum / n, headFwdSum.normalized, headPosSum / n);
                    Show(rig, "<b>Coil Pro calibrated</b>\nYour hands now match where you are facing.");
                    doneThisLaunch = true;
                    yield return new WaitForSecondsRealtime(1.5f);
                    HidePanel();
                    running = null;
                    yield break;
                }

                Show(rig, "<b>Coil Pro calibration</b>\n" + (problem ?? "Hands not seen") + "\nLet's try again.");
                yield return new WaitForSecondsRealtime(2f);
            }

            // Three failed tries: keep the saved (or default) relation, do not block the procedure.
            Show(rig, "<b>Coil Pro calibration skipped</b>\nUsing the last calibration.");
            doneThisLaunch = true;
            yield return new WaitForSecondsRealtime(2f);
            HidePanel();
            running = null;
        }

        // Fingers direction and wrists midpoint, both in the Coil Pro (actor) frame.
        private static bool Measure(RokokoHandStreamSource src, out Vector3 fwd, out Vector3 mid, out string problem)
        {
            fwd = mid = Vector3.zero;
            problem = null;
            var actor = src.ActorTransform;
            var an = src.RokokoAnimator;
            if (actor == null || an == null) { problem = "Gloves not connected"; return false; }
            var lw = an.GetBoneTransform(HumanBodyBones.LeftHand);
            var rw = an.GetBoneTransform(HumanBodyBones.RightHand);
            var lk = an.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var rk = an.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            if (lw == null || rw == null || lk == null || rk == null) { problem = "Hands not seen"; return false; }

            Vector3 lf = Vector3.ProjectOnPlane(actor.InverseTransformDirection(lk.position - lw.position), Vector3.up);
            Vector3 rf = Vector3.ProjectOnPlane(actor.InverseTransformDirection(rk.position - rw.position), Vector3.up);
            if (lf.sqrMagnitude < 1e-6f || rf.sqrMagnitude < 1e-6f) { problem = "Point your fingers ahead, palms down"; return false; }
            if (Vector3.Angle(lf, rf) > 40f) { problem = "Point both hands the same way"; return false; }

            Vector3 l = actor.InverseTransformPoint(lw.position), r = actor.InverseTransformPoint(rw.position);
            float apart = Vector3.Distance(l, r);
            if (apart < 0.12f || apart > 0.9f) { problem = "Hold your hands shoulder-width apart"; return false; }

            fwd = (lf.normalized + rf.normalized).normalized;
            mid = (l + r) * 0.5f;
            return true;
        }

        private static void Solve(Rig rig, RokokoHandStreamSource src, Vector3 fingersCoil, Vector3 wristsCoil, Vector3 headFwdWorld, Vector3 headPosWorld)
        {
            Transform root = rig.transform;
            // Yaw: turn the coil frame so the fingers point where the head looks (both measured about the vertical).
            Vector3 headFwdRig = Vector3.ProjectOnPlane(Quaternion.Inverse(root.rotation) * headFwdWorld, Vector3.up).normalized;
            float yaw = Vector3.SignedAngle(fingersCoil, headFwdRig, Vector3.up);

            // Origin: the wrists sit ReachAhead in front of the eyes (horizontally). Height stays the coil's own.
            Quaternion rot = root.rotation * Quaternion.Euler(0f, yaw, 0f);
            Vector3 wristsTarget = headPosWorld + headFwdWorld * ReachAhead;
            Vector3 scale = src.ActorTransform != null ? src.ActorTransform.lossyScale : Vector3.one; // actor-local -> metres
            Vector3 actorPos = wristsTarget - rot * Vector3.Scale(scale, wristsCoil);
            Vector3 local = root.InverseTransformPoint(actorPos);
            local.y = 0f;

            YawDeg = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            Offset = local;
            Calibrated = true;
            PlayerPrefs.SetString(Pref, YawDeg.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ";" +
                                        Offset.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ";" +
                                        Offset.z.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
            Debug.Log("[CoilProCalibration] coil yaw " + YawDeg.ToString("F1") + " deg, origin " + Offset.ToString("F3") + " (rig space)");
        }

        private static void Load()
        {
            var parts = PlayerPrefs.GetString(Pref, string.Empty).Split(';');
            if (parts.Length != 3) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (float.TryParse(parts[0], System.Globalization.NumberStyles.Float, inv, out float y) &&
                float.TryParse(parts[1], System.Globalization.NumberStyles.Float, inv, out float x) &&
                float.TryParse(parts[2], System.Globalization.NumberStyles.Float, inv, out float z))
            {
                YawDeg = y;
                Offset = new Vector3(x, 0f, z);
                Calibrated = true;
            }
        }

        // The glove stream is live when the wrists move a little over a short time (a dead stream freezes them).
        private readonly Vector3[] lastWrist = new Vector3[2];
        private float lastMoveTime = -100f;

        private bool Streaming(RokokoHandStreamSource src)
        {
            var an = src.RokokoAnimator;
            if (an == null) return false;
            var l = an.GetBoneTransform(HumanBodyBones.LeftHand);
            var r = an.GetBoneTransform(HumanBodyBones.RightHand);
            if (l == null || r == null) return false;
            var a = src.ActorTransform;
            Vector3 lp = a != null ? a.InverseTransformPoint(l.position) : l.position;
            Vector3 rp = a != null ? a.InverseTransformPoint(r.position) : r.position;
            if ((lp - lastWrist[0]).sqrMagnitude > 1e-8f || (rp - lastWrist[1]).sqrMagnitude > 1e-8f) lastMoveTime = Time.unscaledTime;
            lastWrist[0] = lp;
            lastWrist[1] = rp;
            return Time.unscaledTime - lastMoveTime < 1f;
        }

        // ------------------------------------------------------------------ panel (follows the view, ahead of the head)

        private void Show(Rig rig, string text)
        {
            if (panel == null)
            {
                var go = new GameObject("[CoilProCalibrationPanel]");
                DontDestroyOnLoad(go);
                panel = go.AddComponent<TextMeshPro>();
                panel.fontSize = 0.6f;
                panel.alignment = TextAlignmentOptions.Center;
                panel.color = Color.white;
                panel.outlineWidth = 0.2f;
                panel.outlineColor = new Color32(0, 0, 0, 220);
                panel.rectTransform.sizeDelta = new Vector2(1.4f, 0.7f);
                panel.textWrappingMode = TextWrappingModes.Normal;
                go.transform.localScale = Vector3.one * 0.6f;
            }

            var head = rig.HeadCamera.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 want = head.position + fwd * 1.1f + Vector3.up * 0.1f;
            var t = panel.transform;
            t.position = Vector3.Lerp(t.position == Vector3.zero ? want : t.position, want, 0.15f);
            t.rotation = Quaternion.LookRotation(t.position - head.position, Vector3.up);
            panel.text = text;
        }

        private void HidePanel()
        {
            if (panel != null) Destroy(panel.gameObject);
            panel = null;
        }
    }
}
