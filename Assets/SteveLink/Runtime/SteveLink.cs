namespace OramaVR.SteveLink
{
    using System;
    using UnityEngine;
    using UnityEngine.SceneManagement;

    /// <summary>
    /// MAGES side of the STEVE hand-off (Level 3 robotic surgery).
    /// - <see cref="Launch"/> opens STEVE with a fresh session id, remembered in PlayerPrefs.
    /// - Results arrive as deep links (<c>oramavrmedical://steve-result?...</c>) through
    ///   <see cref="Application.deepLinkActivated"/>, or <see cref="Application.absoluteURL"/> on a cold start.
    ///   In the Editor / on desktop they arrive as a file in <see cref="SteveLinkProtocol.ExchangeDir"/>.
    /// - A result for the pending session is kept until the Robotic Surgery scene consumes it. If Android killed
    ///   this app while STEVE ran, the menu reopens that scene so the trainee lands on the report.
    /// </summary>
    public sealed class SteveLink : MonoBehaviour
    {
        /// <summary>The MAGES scene that hosts the hand-off step and the report.</summary>
        public const string RoboticScene = "RoboticSurgery";

        /// <summary>The main menu scene.</summary>
        public const string MenuScene = "EmptyScene";

        private const string PrefSession = "OramaVR.Steve.Session";
        private const string PrefTask = "OramaVR.Steve.Task";
        private const string PrefResult = "OramaVR.Steve.Result";
        private const string PrefLaunchScene = "OramaVR.Steve.LaunchScene"; // MAGES scene whose report shows the result

        private static SteveLink instance;
        private float nextPoll;

        /// <summary>The STEVE task chosen on the Level 3 page (scene name in STEVE).</summary>
        public static string SelectedTask
        {
            get => PlayerPrefs.GetString(PrefTask, "Training1_LR");
            set
            {
                PlayerPrefs.SetString(PrefTask, string.IsNullOrEmpty(value) ? "Training1_LR" : value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Session id of the launch that is waiting for its result, or empty.</summary>
        public static string PendingSession => PlayerPrefs.GetString(PrefSession, "");

        /// <summary>The result for the pending session, once it has arrived (survives app restarts).</summary>
        public static SteveResult Result
        {
            get
            {
                string uri = PlayerPrefs.GetString(PrefResult, "");
                return uri.Length > 0 ? SteveResult.FromUri(uri) : null;
            }
        }

        /// <summary>The result shown in the last report (kept for the report panel after the step consumed it).</summary>
        public static SteveResult LastShown { get; private set; }

        /// <summary>Raised on the main thread when a result for the pending session arrives.</summary>
        public static event Action<SteveResult> ResultArrived;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[SteveLink]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SteveLink>();
            Application.deepLinkActivated += OnDeepLink;
            if (!string.IsNullOrEmpty(Application.absoluteURL)) OnDeepLink(Application.absoluteURL);
        }

        /// <summary>Starts a STEVE session for <see cref="SelectedTask"/>. False when STEVE is not installed.</summary>
        public static bool Launch(out string session)
        {
            session = SteveLinkProtocol.NewSessionId();
            if (!SteveLinkProtocol.CanOpen(SteveLinkProtocol.SteveScheme)) return false;

            PlayerPrefs.SetString(PrefSession, session);
            PlayerPrefs.SetString(PrefLaunchScene, SceneManager.GetActiveScene().name);
            PlayerPrefs.DeleteKey(PrefResult);
            PlayerPrefs.Save();
            var request = new SteveLaunchRequest
            {
                session = session,
                task = SelectedTask,
                input = InputForSteve(),
                // STEVE turns the glove rotations into its operator frame with this (no second calibration there).
                // Only with the Coil Pro: without it the glove rotations are not in the coil's frame.
                coilYaw = OramaVR.RokokoMAGES.CoilProCalibration.Calibrated && OramaVR.RokokoMAGES.RokokoInputMode.GlovesEnabled && OramaVR.RokokoMAGES.RokokoHandStreamSource.LastUsedCoilPro
                    ? OramaVR.RokokoMAGES.CoilProCalibration.YawDeg : float.NaN,
            };
            Debug.Log("[SteveLink] launching STEVE: " + request.ToUri());
            return SteveLinkProtocol.Send(request.ToUri(), SteveLinkProtocol.LaunchFile);
        }

        /// <summary>
        /// Gloves with the Coil Pro: "coilpro", so STEVE takes the wrist positions from the glove stream (the Quest's
        /// cameras often cannot see hands inside the gloves, and then the arms froze while only the jaws moved).
        /// Gloves alone: "gloves" (positions from Quest hand tracking). Otherwise "controllers".
        /// </summary>
        private static string InputForSteve()
        {
            if (!OramaVR.RokokoMAGES.RokokoInputMode.GlovesEnabled) return "controllers";
            // Gloves chosen but Rokoko Studio is not streaming to this headset: STEVE would wait for glove data
            // that never comes, so send it controllers (the hands here fell back to the controllers too).
            if (Rokoko.StudioManager.SecondsSinceLastFrame > 10f)
            {
                Debug.Log("[SteveLink] gloves mode but no Rokoko frames for 10 s: STEVE input = controllers");
                return "controllers";
            }
            return OramaVR.RokokoMAGES.RokokoHandStreamSource.LastUsedCoilPro ? "coilpro" : "gloves";
        }

        /// <summary>
        /// Called once the report shows the result (<see cref="SteveReportPanel"/>): clears the pending session and the
        /// stored result, so a later app start does not open an old report.
        /// </summary>
        public static void Consume(SteveResult r)
        {
            LastShown = r;
            PlayerPrefs.DeleteKey(PrefSession);
            PlayerPrefs.DeleteKey(PrefResult);
            PlayerPrefs.DeleteKey(PrefLaunchScene);
            PlayerPrefs.Save();
        }

        /// <summary>The result the report is about to show (kept in PlayerPrefs until the report has shown it).</summary>
        public static void MarkForReport(SteveResult r) => LastShown = r;

        /// <summary>Gives up on the pending session (trainee cancelled, or STEVE is missing).</summary>
        public static void Cancel()
        {
            PlayerPrefs.DeleteKey(PrefSession);
            PlayerPrefs.DeleteKey(PrefResult);
            PlayerPrefs.Save();
        }

        /// <summary>Editor / desktop stand-in when STEVE is not running: a plausible, clearly marked result.</summary>
        public static void Simulate()
        {
            var r = new SteveResult
            {
                session = PendingSession,
                task = SelectedTask,
                status = "completed",
                timeSeconds = 142f,
                targetsReached = 6,
                targetsTotal = 6,
                pathLeft = 1.84f,
                pathRight = 2.37f,
                clutches = 9,
                grasps = 7,
                drops = 1,
                contacts = 2,
                score = 82f,
                simulated = true,
            };
            OnDeepLink(r.ToUri());
        }

        private static void OnDeepLink(string uri)
        {
            var r = SteveResult.FromUri(uri);
            if (r == null) return;
            string pending = PendingSession;
            if (pending.Length == 0 || r.session != pending)
            {
                Debug.LogWarning("[SteveLink] ignoring result for session '" + r.session + "' (waiting for '" + pending + "')");
                return;
            }

            Debug.Log("[SteveLink] result: " + uri);
            PlayerPrefs.SetString(PrefResult, uri);
            PlayerPrefs.Save();
            ResultArrived?.Invoke(r);
            instance?.BeginReturnToReport();
        }

        private void Start()
        {
            // Cold start with a result waiting (it may have arrived before any scene was loaded).
            if (Result != null && PendingSession.Length > 0) BeginReturnToReport();
        }

        private Coroutine returning;

        private void BeginReturnToReport()
        {
            if (returning == null) returning = StartCoroutine(ReturnToReport());
        }

        /// <summary>
        /// Takes the trainee straight to the report of the Robotic Surgery procedure, from wherever the result found
        /// the app (still in the "Robotic console" step, or a fresh start after Quest killed it).
        /// MAGES has no call that opens its Session Overview on its own: the analytics module shows it when the
        /// procedure's End action becomes active. So the actions before End are completed here with
        /// <c>SceneGraphModule.PerformAction</c> (the same call a trainee's action ends with, so analytics scores them
        /// as done, not skipped): Start (no menu press needed; its panel is removed on perform) and "Robotic console"
        /// with STEVE's score. Nothing waits on the trainee, and no countdown or STEVE launch runs again.
        /// </summary>
        private System.Collections.IEnumerator ReturnToReport()
        {
            // Let the first scene finish loading and MAGES start up.
            while (!SceneManager.GetActiveScene().isLoaded) yield return null;
            yield return new WaitForSecondsRealtime(0.3f);

            if (Result == null) { returning = null; yield break; }
            string target = PlayerPrefs.GetString(PrefLaunchScene, RoboticScene);
            if (string.IsNullOrEmpty(target) || target == MenuScene) target = RoboticScene;
            if (SceneManager.GetActiveScene().name != target)
            {
                Debug.Log("[SteveLink] opening " + target + " for the STEVE report");
                SceneManager.LoadScene(target);
                while (SceneManager.GetActiveScene().name != target) yield return null;
            }

            var tried = new System.Collections.Generic.Dictionary<MAGES.BaseActionData, float>();
            for (float t = 0f; t < 30f; t += Time.unscaledDeltaTime)
            {
                var result = Result ?? LastShown;
                var sg = MAGES.Hub.Instance != null ? MAGES.Hub.Instance.Get<MAGES.SceneGraphModule>() : null;
                if (sg == null || result == null) { yield return null; continue; }

                // One attempt per action per second (MAGES refuses actions while, e.g., its licence check is pending).
                bool due = true;
                foreach (var a in sg.ActiveActions)
                    if (tried.TryGetValue(a, out float last) && Time.unscaledTime - last < 1f) due = false;
                if (!due) { yield return null; continue; }
                foreach (var a in sg.ActiveActions) tried[a] = Time.unscaledTime;

                bool atEnd = false;
                foreach (var a in new System.Collections.Generic.List<MAGES.BaseActionData>(sg.ActiveActions))
                {
                    if (a is MAGES.SceneGraph.EndActionData) { atEnd = true; break; }
                    if (a is MAGES.SceneGraph.StartActionData) sg.PerformAction(a);
                    else CompleteConsoleStep(sg, a, result);
                }

                if (atEnd)
                {
                    Debug.Log("[SteveLink] report reached for session " + result.session);
                    break;
                }

                yield return null;
            }

            returning = null;
        }

        /// <summary>Completes the "Robotic console" step with a STEVE result: score into the report, then perform.</summary>
        internal static void CompleteConsoleStep(MAGES.SceneGraphModule sg, MAGES.BaseActionData action, SteveResult r)
        {
            RokokoPortRelease.Reclaim();
            OramaVR.Procedures.ReportScoreFix.ScoreOverride = r.Completed || r.score > 0f ? r.score : 0f;
            OramaVR.Procedures.ReportScoreFix.DurationOverride = r.status == "unavailable" ? (float?)null : r.timeSeconds;
            MarkForReport(r);
            if (sg != null && action != null && sg.ActiveActions.Contains(action)) sg.PerformAction(action);
        }

        private void Update()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            // Desktop transport: STEVE (another Editor or player on this PC) drops its result URI in a file.
            if (Time.unscaledTime < nextPoll || PendingSession.Length == 0) return;
            nextPoll = Time.unscaledTime + 0.5f;
            string uri = SteveLinkProtocol.TakeFile(SteveLinkProtocol.ResultFile);
            if (uri != null) OnDeepLink(uri);
#endif
        }
    }
}
