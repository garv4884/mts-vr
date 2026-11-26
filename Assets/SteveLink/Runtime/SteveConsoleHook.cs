namespace OramaVR.SteveLink
{
    using System.Collections;
    using System.Globalization;
    using MAGES;
    using MAGES.Interaction.Interactables;
    using MAGES.SceneGraph;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Attached script on the Level 3 "Robotic console" step. When the step starts it tells the trainee what
    /// happens, frees the Rokoko port and opens STEVE (deep link). The step completes when STEVE's result comes
    /// back: the score goes into the MAGES report (<see cref="OramaVR.Procedures.ReportScoreFix.ScoreOverride"/>)
    /// and <see cref="SteveReportPanel"/> shows the metrics beside it.
    /// Pressing the console prop opens STEVE again (e.g. after the trainee backed out of it).
    /// </summary>
    public sealed class SteveConsoleHook : MonoBehaviour
    {
        /// <summary>Editor / desktop only: simulate a result after this many seconds if STEVE does not answer (0 = wait).</summary>
        public static float EditorSimulateAfterSeconds = 8f;

        private const float CountdownSeconds = 3f;

        private BaseActionData action;
        private BaseInteractable console;
        private TextMeshPro panel;
        private bool wasActivated;
        private bool done;
        private float launchedAt = -1f;

        // Did STEVE take over the headset after the last launch (this app lost focus / was paused)?
        private bool leftApp;
        private int autoRetries;
        private const float RetryAfterSeconds = 5f;
        private const int MaxAutoRetries = 2;

        public void ActionInitialized(BaseActionData data)
        {
            action = data;
            var go = OramaVR.Procedures.ProcedureHookUtil.GetSpawnedInteractable(data);
            console = go != null ? go.GetComponent<BaseInteractable>() : null;
            OramaVR.Procedures.ReportScoreFix.ScoreOverride = null;
            OramaVR.Procedures.ReportScoreFix.DurationOverride = null;
            SteveLink.ResultArrived += OnResult;
            StartCoroutine(Run());
        }

        public void ActionPerformed(BaseActionData data) => Cleanup();

        private void OnDestroy() => Cleanup();

        private IEnumerator Run()
        {
            yield return null;

            // Back from STEVE (the result is already here): straight to the report, no panel, countdown or relaunch.
            var waiting = SteveLink.Result;
            if (waiting != null)
            {
                Finish(waiting);
                yield break;
            }

            BuildPanel();

            for (float t = CountdownSeconds; t > 0f; t -= Time.deltaTime)
            {
                Show("<b>Robotic console</b>\n" + TaskTitle(SteveLink.SelectedTask) +
                     "\n\nThe da Vinci console opens in " + Mathf.CeilToInt(t) + "...\n<size=60%>" + DriveHint() + " Finish the task to return here for your report.</size>");
                yield return null;
            }

            LaunchSteve();
        }

        // Same rule as the input sent to STEVE: gloves only when Rokoko Studio is actually streaming to this headset.
        private static string DriveHint() =>
            OramaVR.RokokoMAGES.RokokoInputMode.GlovesEnabled && Rokoko.StudioManager.SecondsSinceLastFrame <= 10f
                ? "Your gloves drive the robot arms."
                : "Your controllers drive the robot arms (trigger closes the jaws).";

        private void LaunchSteve()
        {
            if (done) return;
            RokokoPortRelease.Release();
            if (!SteveLink.Launch(out _))
            {
                RokokoPortRelease.Reclaim();
                StartCoroutine(NotInstalled());
                return;
            }

            launchedAt = Time.unscaledTime;
            leftApp = false;
            Show("<b>Robotic console</b>\n" + TaskTitle(SteveLink.SelectedTask) +
                 "\n\nOpening STEVE...\n<size=60%>" +
                 OramaVR.Procedures.InputWording.ForCurrentMode("Press the console to open it again if you came back early.") + "</size>");
        }

        private IEnumerator NotInstalled()
        {
            Show("<b>The STEVE robotic console is not installed on this headset.</b>\n<size=60%>Install the STEVE app to run Level 3. The step is recorded as not attempted.</size>");
            yield return new WaitForSeconds(6f);
            SteveLink.Cancel();
            Finish(new SteveResult { task = SteveLink.SelectedTask, status = "unavailable", score = 0f });
        }

        private void Update()
        {
            if (done || action == null) return;

            // Pressing the console re-opens STEVE.
            bool activated = console != null && console.IsActivated;
            if (activated && !wasActivated && launchedAt >= 0f && Time.unscaledTime - launchedAt > 2f) LaunchSteve();
            wasActivated = activated;

#if UNITY_ANDROID && !UNITY_EDITOR
            // STEVE did not come up (the launch went nowhere): open it again, as the console press would.
            if (launchedAt >= 0f && !leftApp && autoRetries < MaxAutoRetries && Time.unscaledTime - launchedAt > RetryAfterSeconds && SteveLink.Result == null)
            {
                autoRetries++;
                Debug.Log("[SteveLink] STEVE did not take over after " + RetryAfterSeconds + " s: launching again (" + autoRetries + ")");
                LaunchSteve();
            }
#endif

#if UNITY_EDITOR || UNITY_STANDALONE
            // Simulate only when no STEVE (Editor in Play mode, or desktop player) picked up the launch file.
            if (launchedAt >= 0f && EditorSimulateAfterSeconds > 0f && Time.unscaledTime - launchedAt > EditorSimulateAfterSeconds && SteveLink.Result == null
                && System.IO.File.Exists(SteveLinkProtocol.LaunchFile))
            {
                System.IO.File.Delete(SteveLinkProtocol.LaunchFile);
                Debug.Log("[SteveLink] STEVE did not answer in the Editor: simulating a result.");
                launchedAt = float.PositiveInfinity;
                SteveLink.Simulate();
            }
#endif
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) leftApp = true;
            else BackWithoutResult();
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus && launchedAt >= 0f) leftApp = true;
            else if (focus) BackWithoutResult();
        }

        // The trainee came back before STEVE sent a result (backed out, or switched apps): take the gloves back so
        // the hands work here (e.g. to press the console again). If STEVE still holds the port, the receiver keeps
        // retrying until it closes. A result arriving now reclaims the port anyway.
        private void BackWithoutResult()
        {
            if (done || !leftApp || launchedAt < 0f || SteveLink.Result != null) return;
            RokokoPortRelease.Reclaim();
        }

        private void OnResult(SteveResult r)
        {
            if (!done) StartCoroutine(Arrived(r));
        }

        private IEnumerator Arrived(SteveResult r)
        {
            yield return null; // the deep link can arrive outside the frame loop: complete the step on the next frame
            Finish(r);
        }

        private void Finish(SteveResult r)
        {
            if (done) return;
            done = true;
            // Score into the report and complete the step. The pending session and stored result are cleared by
            // SteveReportPanel once the report actually shows them.
            SteveLink.CompleteConsoleStep(Hub.Instance != null ? Hub.Instance.Get<SceneGraphModule>() : null, action, r);
        }

        private void Cleanup()
        {
            SteveLink.ResultArrived -= OnResult;
            if (panel != null) Destroy(panel.gameObject);
            panel = null;
        }

        // ------------------------------------------------------------------ panel

        private void BuildPanel()
        {
            if (panel != null) return;
            var cam = Camera.main;
            var go = new GameObject("[SteveConsolePanel]");
            if (cam != null)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                // 1 m ahead at eye level: in front of the theatre's hanging monitor arm (which starts 1.1 m ahead).
                go.transform.position = cam.transform.position + fwd * 1.0f + Vector3.up * 0.02f;
                go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            }

            go.transform.localScale = Vector3.one * 0.72f;

            panel = go.AddComponent<TextMeshPro>();
            panel.fontSize = 0.55f;
            panel.alignment = TextAlignmentOptions.Center;
            panel.color = Color.white;
            panel.outlineWidth = 0.2f;
            panel.outlineColor = new Color32(0, 0, 0, 220);
            panel.rectTransform.sizeDelta = new Vector2(1.3f, 0.6f);
            panel.textWrappingMode = TextWrappingModes.Normal;

            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(back.GetComponent<Collider>());
            back.name = "Backdrop";
            back.transform.SetParent(go.transform, false);
            back.transform.localPosition = new Vector3(0f, 0f, 0.01f);
            back.transform.localScale = new Vector3(1.45f, 0.72f, 1f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(shader);
            var c = new Color(0.05f, 0.08f, 0.12f, 1f);
            m.SetColor("_BaseColor", c);
            m.color = c;
            back.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        private void Show(string text)
        {
            if (panel != null) panel.text = text;
        }

        /// <summary>Human title of a STEVE task scene.</summary>
        public static string TaskTitle(string task)
        {
            switch (task)
            {
                case "Training1": return "Trajectory following";
                case "Training1_LR": return "Two-arm control";
                case "Training2": return "Wrist dexterity";
                case "Training3": return "Peg transfer (steady hand)";
                case "Training4": return "Visual abstraction";
                case "Suturing": return "Robotic suturing";
                case "Thymectomy": return "Robotic thymectomy";
                case "Nephrectomy": return "Robotic nephrectomy";
                case "LiverResection": return "Robotic liver resection";
                case "Playground": return "Free practice";
                default: return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(task ?? "");
            }
        }
    }
}
