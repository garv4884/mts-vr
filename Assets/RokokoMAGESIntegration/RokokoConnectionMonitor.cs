namespace OramaVR.RokokoMAGES
{
    using UnityEngine;
    using UnityEngine.UI;

    /// <summary>
    /// Lightweight runtime HUD that renders a Rokoko connection status overlay using
    /// a World Space Canvas. Visible on standalone VR headsets like the Meta Quest.
    ///
    /// Attach this component to any persistent GameObject in the scene.
    /// Disable or destroy it once the integration is verified in production.
    /// </summary>
    [DefaultExecutionOrder(10010)]
    public sealed class RokokoConnectionMonitor : MonoBehaviour
    {
        // ──────────────────────────────────────────────────────────────────────────
        // Inspector fields
        // ──────────────────────────────────────────────────────────────────────────

        [Header("Display")]
        [Tooltip("Show the overlay while in the Unity Editor (Game view).")]
        [SerializeField] private bool showInEditor = true;

        [Tooltip("Show the overlay in standalone Quest builds. " +
                 "Disable before shipping the final application.")]
        [SerializeField] private bool showOnDevice = true;

        [Header("Update rate")]
        [Tooltip("How often the cached status string is refreshed (seconds). " +
                 "Higher values reduce CPU overhead; lower values show changes faster.")]
        [SerializeField, Min(0.1f)] private float refreshInterval = 0.5f;

        // ──────────────────────────────────────────────────────────────────────────
        // Private state
        // ──────────────────────────────────────────────────────────────────────────

        private float nextRefreshTime;

        // Canvas & UI components
        private Canvas canvas;
        private Text statusText;

        // Tracked values for the display.
        private bool   actorFound;
        private bool   humanoidOk;
        private bool   handsFound;
        private int    fingerBoneCount;
        private bool   streamLive;
        private bool   magesRigFound;
        private bool   drivingHands;
        private string actorName;
        private int    poseWriteCount;
        private bool   coilProMode = true;
        private Rokoko.Inputs.Actor cachedActor;
        private Animator cachedAnim;

        // ──────────────────────────────────────────────────────────────────────────
        // Unity lifecycle
        // ──────────────────────────────────────────────────────────────────────────

        private void Start()
        {
            if (!ShouldShow())
            {
                enabled = false;
                return;
            }

            SetupWorldSpaceCanvas();
        }

        private void Update()
        {
            if (canvas == null)
            {
                SetupWorldSpaceCanvas();
                if (canvas == null) return;
            }

            if (Time.unscaledTime >= nextRefreshTime)
            {
                nextRefreshTime = Time.unscaledTime + refreshInterval;
                RefreshStatus();
                UpdateUI();
            }
        }



        private void SetupWorldSpaceCanvas()
        {
            Camera mainCam = MAGES.Hub.Instance?.Rig?.HeadCamera;
            if (mainCam == null) mainCam = Camera.main;
            if (mainCam == null) mainCam = Object.FindFirstObjectByType<Camera>();
            if (mainCam == null) return;

            GameObject canvasGO = new GameObject("RokokoConnectionMonitor_Canvas");
            canvasGO.transform.SetParent(mainCam.transform, false);
            canvasGO.transform.localPosition = new Vector3(-0.3f, -0.1f, 0.8f);
            canvasGO.transform.localRotation = Quaternion.identity;
            canvasGO.transform.localScale    = Vector3.one * 0.001f;

            canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = mainCam;
            canvasGO.AddComponent<CanvasScaler>();

            GameObject bgGO = new GameObject("Background");
            bgGO.transform.SetParent(canvasGO.transform, false);
            Image bg = bgGO.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.85f);
            bg.rectTransform.sizeDelta = new Vector2(400, 340);

            GameObject textGO = new GameObject("StatusText");
            textGO.transform.SetParent(bgGO.transform, false);
            statusText = textGO.AddComponent<Text>();
            statusText.font           = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            statusText.fontSize        = 18;
            statusText.color           = Color.white;
            statusText.alignment       = TextAnchor.UpperLeft;
            statusText.supportRichText = true;
            statusText.rectTransform.sizeDelta     = new Vector2(380, 320);
            statusText.rectTransform.localPosition = new Vector3(10, -10, 0);

            statusText.text = "<b><color=#66D9FF>ROKOKO + MAGES</color></b>\nInitialising...";
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Status refresh
        // ──────────────────────────────────────────────────────────────────────────

        private void RefreshStatus()
        {
            var source = RokokoHandStreamSource.Active;

            if (source == null)
            {
                actorFound     = false;
                humanoidOk     = false;
                handsFound     = false;
                fingerBoneCount = 0;
                streamLive     = false;
                magesRigFound  = false;
                drivingHands   = false;
                actorName      = "—";
                return;
            }

            streamLive    = source.HasLiveData;
            drivingHands  = streamLive;
            coilProMode   = source.UseCoilProForPositioning;

            magesRigFound = MAGES.Hub.Instance?.Rig != null;

            if (streamLive && magesRigFound)
            {
                poseWriteCount++;
            }

            if (streamLive)
            {
                actorFound      = true;
                humanoidOk      = true;
                handsFound      = true;
                actorName       = "Newton (live)";
                TryCountFingerBones(source);
            }
            else
            {
                if (cachedActor == null)
                {
                    cachedActor = Object.FindAnyObjectByType<Rokoko.Inputs.Actor>();
                    cachedAnim = cachedActor != null ? cachedActor.GetComponent<Animator>() : null;
                }
                var actor = cachedActor;
                if (actor != null)
                {
                    actorFound = true;
                    actorName  = actor.name;

                    var anim = cachedAnim != null ? cachedAnim : actor.GetComponent<Animator>();
                    humanoidOk = anim != null && anim.isHuman;

                    if (humanoidOk)
                    {
                        handsFound = anim.GetBoneTransform(HumanBodyBones.LeftHand)  != null
                                  && anim.GetBoneTransform(HumanBodyBones.RightHand) != null;

                        TryCountFingerBonesFromAnimator(anim);
                    }
                    else
                    {
                        handsFound      = false;
                        fingerBoneCount = 0;
                    }
                }
                else
                {
                    actorFound      = false;
                    actorName       = "—";
                    humanoidOk      = false;
                    handsFound      = false;
                    fingerBoneCount = 0;
                }
            }
        }

        private void TryCountFingerBones(RokokoHandStreamSource source)
        {
            bool hasFirst = source.TryGetBonePose(HumanBodyBones.LeftThumbProximal,  out _);
            bool hasLast  = source.TryGetBonePose(HumanBodyBones.RightLittleDistal,  out _);
            fingerBoneCount = (hasFirst && hasLast) ? 30 : hasFirst ? 15 : 0;
        }

        private void TryCountFingerBonesFromAnimator(Animator anim)
        {
            int count = 0;
            for (int b = (int)HumanBodyBones.LeftThumbProximal;
                     b <= (int)HumanBodyBones.RightLittleDistal; b++)
            {
                if (anim.GetBoneTransform((HumanBodyBones)b) != null)
                {
                    count++;
                }
            }

            fingerBoneCount = count;
        }

        private void UpdateUI()
        {
            if (statusText == null) return;

            string colorFormat(string text, string hex) => $"<color={hex}>{text}</color>";
            string green(string t) => colorFormat(t, "#00FF00");
            string red(string t) => colorFormat(t, "#FF0000");
            string yellow(string t) => colorFormat(t, "#FFFF00");
            string cyan(string t) => colorFormat(t, "#00FFFF");
            string gray(string t) => colorFormat(t, "#AAAAAA");

            string cActor        = actorFound ? green(actorName) : red("NOT FOUND");
            string cHumanoid     = humanoidOk ? green("OK") : red("NOT HUMAN");
            string cHands        = handsFound ? green("L + R") : red("MISSING");
            string cFingers      = fingerBoneCount >= 30 ? green($"{fingerBoneCount}/30") : (fingerBoneCount > 0 ? yellow($"{fingerBoneCount}/30") : red($"{fingerBoneCount}/30"));
            string cPositioning  = coilProMode ? green("CoilPro") : yellow("Gloves Only");
            float age = Rokoko.StudioManager.SecondsSinceLastFrame;
            string cStream       = streamLive ? green($"LIVE ({Rokoko.StudioManager.FramesReceived} frames)")
                                 : yellow(float.IsInfinity(age) ? $"WAITING on {RokokoStreamHint.LocalIp()}" : $"LOST {age:0}s ago");
            string cMagesRig     = magesRigFound ? green("OK") : red("NOT FOUND");
            string cDriving      = drivingHands ? green("YES") : gray("NO");

            statusText.text = 
                $"<b><color=#66D9FF>ROKOKO + MAGES</color></b>\n\n" +
                $"<b>Actor:</b> {cActor}\n" +
                $"<b>Humanoid:</b> {cHumanoid}\n" +
                $"<b>Hands:</b> {cHands}\n" +
                $"<b>Finger bones:</b> {cFingers}\n" +
                $"<b>Positioning:</b> {cPositioning}\n" +
                $"<b>Stream:</b> {cStream}\n" +
                $"<b>MAGES rig:</b> {cMagesRig}\n" +
                $"<b>Driving hands:</b> {cDriving}\n" +
                $"<b>Pose writes:</b> {cyan(poseWriteCount.ToString())}";
        }

        private bool ShouldShow()
        {
#if UNITY_EDITOR
            return showInEditor;
#else
            return showOnDevice;
#endif
        }
    }
}
