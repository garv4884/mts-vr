namespace OramaVR.RokokoMAGES
{
    using MAGES;
    using MAGES.Interaction.Interactors;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Wrist-mounted holographic settings dashboard and virtual locomotion pads.
    ///
    /// Features:
    /// ─────────
    /// 1. Locomotion Joystick Pads:
    ///    - Move Pad (Cyan): Drives translation in virtual space (strafe/forward/backward).
    ///    - Turn Pad (Amber): Drives rotation (Smooth turn or Snap 45° turn).
    ///
    /// 2. Settings Controls:
    ///    - Ray Distance Grab Toggle: Enables/disables raycast distance grabbing so tools
    ///      and interactables can be grabbed from afar across ray lines.
    ///    - Hand Rays Toggle: Shows or hides the ray interactors and laser lines on the surgical hands.
    ///    - Turn Mode: Toggles smooth turning or 45-degree snap turning.
    ///    - Close Button (✕): Dismisses the dashboard immediately.
    ///
    /// 3. Activation Triggers:
    ///    - 'Yo' Gesture (🤘/🤟): Strict toggle (makes it appear, doing it again makes it disappear).
    ///      No auto-hide timer; stays open until toggled off or closed.
    ///    - Natural Glance: Can also bring up the dashboard when looking at the dorsal watch face.
    ///    - Interaction: Interacts precisely with the right index fingertip with held-object anti-jitter.
    /// </summary>
    [DefaultExecutionOrder(10003)]
    public sealed class RokokoWristLocomotion : MonoBehaviour
    {
        // ──────────────────────────────────────────────────────────────────────────
        // Inspector Settings
        // ──────────────────────────────────────────────────────────────────────────

        [Header("Dashboard Dimensions")]
        [Tooltip("Width of the translucent obsidian dashboard panel (metres).")]
        [SerializeField, Min(0.10f)] private float panelWidth = 0.200f;

        [Tooltip("Height of the translucent obsidian dashboard panel (metres).")]
        [SerializeField, Min(0.08f)] private float panelHeight = 0.170f;

        [Header("Locomotion Pads")]
        [Tooltip("Radius of each joystick pad (metres). Default 0.026m = 2.6cm.")]
        [SerializeField, Min(0.01f)] private float padRadius = 0.026f;

        [Tooltip("Deadzone radius at pad center (metres). Finger movements within this circle output 0.")]
        [SerializeField, Min(0.002f)] private float deadzoneRadius = 0.006f;

        [Header("Turn & Height Locomotion")]
        [Tooltip("Rotation speed in degrees/second when in smooth turn mode.")]
        [SerializeField, Range(30f, 150f)] private float smoothTurnSpeed = 75f;

        [Tooltip("Angle in degrees per snap turn.")]
        [SerializeField, Range(15f, 90f)] private float snapTurnAngle = 45f;

        [Tooltip("Vertical height adjustment speed (metres/second).")]
        [SerializeField, Range(0.2f, 2.0f)] private float heightAdjustmentSpeed = 0.85f;

        [Header("Wrist Attachment (Dorsal Watch Face)")]
        [Tooltip("Local offset from MAGES left wrist anchor to the holographic display (positioned on dorsal watch face).")]
        [SerializeField] private Vector3 displayOffset = new Vector3(-0.020f, 0.072f, -0.035f);

        [Tooltip("Mathematically verified Euler rotation aligning display normal straight out of dorsal wrist face towards eyes.")]
        [SerializeField] private Vector3 displayRotationEuler = new Vector3(90f, 270f, 0f);

        [Header("Activation Triggers")]
        [Tooltip("When true, naturally glancing at your left wrist like a wristwatch opens the menu.")]
        [SerializeField] private bool enableGlanceActivation = false;

        [Tooltip("Facing threshold toward the VR headset (dot product). 0.35 ≈ within 69° of facing your eyes.")]
        [SerializeField, Range(0.1f, 0.9f)] private float lookAtHeadThreshold = 0.35f;

        [Tooltip("When true, the 'Yo' gesture (🤘/🤟 rock-on sign) on the left hand toggles and pins the menu.")]
        [SerializeField] private bool enableYoGestureTrigger = true;

        [Header("Touch & Interaction")]
        [Tooltip("Max perpendicular distance (height) from the pad face to detect finger touch (metres).")]
        [SerializeField, Range(0.01f, 0.08f)] private float maxTouchPlaneDistance = 0.035f;

        [Header("Visual Colors")]
        [SerializeField] private Color movePadColor      = new Color(0.0f, 0.88f, 1.0f, 0.95f);  // Bright Cyan
        [SerializeField] private Color turnPadColor      = new Color(1.0f, 0.62f, 0.12f, 0.95f); // Bright Amber
        [SerializeField] private Color cursorColor       = new Color(1.0f, 1.0f, 1.0f, 1.0f);    // Pure White
        [SerializeField] private Color panelBorderColor  = new Color(0.0f, 0.82f, 1.0f, 0.75f);  // Glowing Cyan Frame
        [SerializeField] private Color panelBgColor      = new Color(0.035f, 0.050f, 0.080f, 0.92f); // Translucent Obsidian

        // ──────────────────────────────────────────────────────────────────────────
        // Internal Types
        // ──────────────────────────────────────────────────────────────────────────

        private sealed class VirtualPad
        {
            public Transform anchor;
            public LineRenderer outerRing;
            public LineRenderer deadzoneRing;
            public LineRenderer cursorDot;
            public TMP_Text labelMesh;
            public TMP_Text tagMesh;
            public bool isTouching;
            public Vector2 axis;
        }

        private sealed class VirtualButton
        {
            public Transform anchor;
            public Vector2 center;
            public Vector2 size;
            public TMP_Text textMesh;
            public LineRenderer border;
            public MeshRenderer background;
            public System.Action onClick;
            public Color normalColor;
            public Color highlightColor;
            public bool isHovered;
            public bool isPressed;
            public float pressCooldown;

            public void UpdateVisual(bool active)
            {
                Color target = isPressed ? highlightColor : normalColor;
                if (border != null)
                {
                    border.material.SetColor(border.material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", target);
                }
                if (textMesh != null)
                {
                    textMesh.color = isPressed ? Color.white : (active ? target : new Color(0.6f, 0.65f, 0.75f, 0.85f));
                }
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // State
        // ──────────────────────────────────────────────────────────────────────────

        private GameObject padsRoot;
        private VirtualPad movePad;
        private VirtualPad turnPad;

        private VirtualButton quitButton;
        private VirtualButton turnModeButton;
        private VirtualButton handRaysButton;

        private bool isVisible;
        private bool wasTouchingPlane;
        private bool isInitialised;
        private bool isInteracting;
        private bool isPanelToggledOn;
        private float manualCloseCooldown;

        private bool snapTurnMode;
        private bool snapTurnLatched;
        private bool isConfirmingQuit;
        private float confirmQuitTimer;

        private float yoGestureTime;
        private float yoGestureReleaseTime;
        private float gestureToggleCooldown;
        private bool yoGestureLatch;
        private bool menuButtonLatch;

        private Material sharedLineMaterial;
        private Material sharedBgMaterial;
        private readonly System.Collections.Generic.List<Material> createdMaterials = new System.Collections.Generic.List<Material>();
        private readonly System.Collections.Generic.List<Mesh> createdMeshes = new System.Collections.Generic.List<Mesh>();

        private Material TrackMaterial(Material mat)
        {
            if (mat != null) createdMaterials.Add(mat);
            return mat;
        }

        private Mesh TrackMesh(Mesh m)
        {
            if (m != null) createdMeshes.Add(m);
            return m;
        }

        private void CleanupDashboard()
        {
            if (padsRoot != null)
            {
                Destroy(padsRoot);
                padsRoot = null;
            }

            for (int i = 0; i < createdMaterials.Count; i++)
            {
                if (createdMaterials[i] != null)
                {
                    Destroy(createdMaterials[i]);
                }
            }
            createdMaterials.Clear();

            for (int i = 0; i < createdMeshes.Count; i++)
            {
                if (createdMeshes[i] != null)
                {
                    Destroy(createdMeshes[i]);
                }
            }
            createdMeshes.Clear();

            sharedLineMaterial = null;
            sharedBgMaterial = null;
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Public Accessors (Read by RokokoMAGESDriver)
        // ──────────────────────────────────────────────────────────────────────────

        public static RokokoWristLocomotion Instance { get; private set; }

        private bool isContinuousTurnActive;
        private float latchedTurnSign;

        public Vector2 MoveAxis => (isVisible && movePad != null) ? movePad.axis : Vector2.zero;
        public Vector2 TurnAxis => (isVisible && turnPad != null) ? turnPad.axis : Vector2.zero;

        // ──────────────────────────────────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────────────────────────────────

        private void Awake()
        {
            Instance = this;
        }

        private void OnEnable()
        {
            Instance = this;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
            SetPadsVisible(false);
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            CleanupDashboard();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            CleanupDashboard();
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            isInitialised = false;
            isVisible = false;
            isInteracting = false;
            isPanelToggledOn = false;
            isConfirmingQuit = false;
            confirmQuitTimer = 0f;
            manualCloseCooldown = 0f;
            yoGestureTime = 0f;
            yoGestureReleaseTime = 0f;
            gestureToggleCooldown = 0f;
            yoGestureLatch = false;
            CleanupDashboard();
        }

        private void LateUpdate()
        {
            if (!isInitialised || padsRoot == null)
            {
                isInitialised = false;
                TryInitialize();
                return;
            }

            if (isConfirmingQuit)
            {
                confirmQuitTimer -= Time.deltaTime;
                if (confirmQuitTimer <= 0f)
                {
                    isConfirmingQuit = false;
                    UpdateButtonsVisualState();
                }
            }

            UpdateAnchorAttachment();
            UpdateActivationTriggers();
            UpdateTouchInteraction();
            ApplyLocomotionDirect();
        }

        /// <summary>
        /// Directly executes height (vertical) and rotation (turn) locomotion from the wrist joystick.
        /// Up/Down deflections increase/decrease player height.
        /// Left/Right deflections turn the player via 45° Snap turn or fluid Smooth turn.
        /// </summary>
        private void ApplyLocomotionDirect()
        {
            if (!isVisible || turnPad == null || !turnPad.isTouching)
            {
                snapTurnLatched = false;
                return;
            }

            var rig = Hub.Instance?.Rig;
            if (rig == null) return;

            // The pad is small and does two jobs, so only its dominant direction acts: a sideways push turns,
            // an up/down push changes height. Before, a turn with a little vertical wobble also lifted the trainee.
            bool vertical = Mathf.Abs(turnPad.axis.y) > Mathf.Abs(turnPad.axis.x);

            // 1. Vertical Height Locomotion (Joystick Y Axis)
            float rawY = vertical ? turnPad.axis.y : 0f;
            if (Mathf.Abs(rawY) > 0.10f)
            {
                float deltaY = rawY * heightAdjustmentSpeed * Time.deltaTime;
                rig.transform.position += Vector3.up * deltaY;
            }

            // 2. Turn Locomotion (Joystick X Axis: Smooth turn or 45-deg Snap turn)
            float rawX = vertical ? 0f : turnPad.axis.x;
            Transform head = rig.HeadCamera != null ? rig.HeadCamera.transform :
                            (rig.HeadPoint != null ? rig.HeadPoint.transform : rig.transform);
            Vector3 pivot = head.position;

            if (snapTurnMode)
            {
                if (Mathf.Abs(rawX) > 0.40f)
                {
                    if (!snapTurnLatched)
                    {
                        snapTurnLatched = true;
                        float sign = Mathf.Sign(rawX);
                        rig.transform.RotateAround(pivot, Vector3.up, sign * snapTurnAngle);
                    }
                }
                else if (Mathf.Abs(rawX) < 0.20f)
                {
                    snapTurnLatched = false;
                }
            }
            else
            {
                // Smooth Turn Mode
                if (Mathf.Abs(rawX) > 0.15f)
                {
                    float deltaYaw = rawX * smoothTurnSpeed * Time.deltaTime;
                    rig.transform.RotateAround(pivot, Vector3.up, deltaYaw);
                }
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Initialization & Hierarchy
        // ──────────────────────────────────────────────────────────────────────────

        private Transform GetTargetAnchor()
        {
            var source = RokokoHandStreamSource.Active;
            if (source != null && source.LeftHandAnchor != null)
            {
                return source.LeftHandAnchor;
            }

            var rig = Hub.Instance?.Rig;
            if (rig?.LeftControllerPoint != null)
            {
                return rig.LeftControllerPoint.transform;
            }

            var retargeter = RokokoMAGESHandRetargeter.Active;
            if (retargeter != null)
            {
                Transform ctrl = retargeter.GetControllerPoint(isLeft: true);
                if (ctrl != null) return ctrl;
            }

            return null;
        }

        private void TryInitialize()
        {
            Transform targetWrist = GetTargetAnchor();
            if (targetWrist == null)
            {
                return; // Wait until MAGES hands are spawned and ready
            }

            CleanupDashboard();

            // Create shared emissive unlit material for line art
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit")
                              ?? Shader.Find("Unlit/Color")
                              ?? Shader.Find("Sprites/Default");

            if (unlitShader == null)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                unlitShader = temp.GetComponent<Renderer>()?.sharedMaterial?.shader;
                Destroy(temp);
            }

            if (unlitShader == null)
            {
                Debug.LogError("RokokoWristLocomotion: Unable to locate any compatible unlit shader for dashboard.");
                return;
            }

            sharedLineMaterial = TrackMaterial(new Material(unlitShader)
            {
                renderQueue = 3200 // Transparent overlay
            });

            // Create translucent obsidian material for background panel
            sharedBgMaterial = TrackMaterial(new Material(unlitShader)
            {
                renderQueue = 3100
            });
            sharedBgMaterial.SetFloat("_Surface", 1); // Transparent in URP
            sharedBgMaterial.SetFloat("_Blend", 0);   // Alpha blend
            sharedBgMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            sharedBgMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            sharedBgMaterial.SetInt("_ZWrite", 0);
            sharedBgMaterial.SetColor(sharedBgMaterial.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", panelBgColor);

            if (displayOffset.y < 0.065f)
            {
                displayOffset = new Vector3(-0.020f, 0.072f, -0.035f);
            }

            // Build root container
            padsRoot = new GameObject("RokokoWristDashboard_Display");
            padsRoot.transform.SetParent(targetWrist, worldPositionStays: false);
            padsRoot.transform.localPosition = displayOffset;
            padsRoot.transform.localRotation = Quaternion.Euler(displayRotationEuler);
            padsRoot.transform.localScale = Vector3.one;

            if (panelHeight < 0.165f)
            {
                panelHeight = 0.170f;
            }
            if (panelWidth < 0.195f)
            {
                panelWidth = 0.200f;
            }

            // Build Translucent Obsidian Backdrop Panel with Glowing Neon Border
            BuildDashboardPanel(padsRoot.transform);

            // Build Header
            BuildHeader(padsRoot.transform);

            // Build Locomotion Move and Turn Pads (Upper row)
            float padY = 0.022f;
            movePad = CreatePad("MovePad", padsRoot.transform, -0.048f, padY, movePadColor, "MOVE", "WALK / STRAFE");
            turnPad = CreatePad("TurnPad", padsRoot.transform,  0.048f, padY, turnPadColor, "TURN", "TURN / HEIGHT");

            // Build Settings Buttons (Lower row: Quit | Turn Mode | Hand Rays)
            // Shifted down to -0.063f (17mm lower) so the buttons sit comfortably near the bottom border without overlapping text
            float btnY = -0.063f;
            float btnW = 0.058f;
            float btnH = 0.024f;

            quitButton = CreateButton("QuitBtn", padsRoot.transform,
                new Vector2(-0.062f, btnY), new Vector2(btnW, btnH),
                "QUIT", new Color(0.95f, 0.28f, 0.28f, 0.95f), OnClickQuit);

            turnModeButton = CreateButton("TurnModeBtn", padsRoot.transform,
                new Vector2(0.000f, btnY), new Vector2(btnW, btnH),
                "TURN: SMOOTH", turnPadColor, OnToggleTurnMode);

            handRaysButton = CreateButton("HandRaysBtn", padsRoot.transform,
                new Vector2(0.062f, btnY), new Vector2(btnW, btnH),
                "RAYS: ON", new Color(0.2f, 0.9f, 0.5f, 0.95f), OnClickHandRaysOrCancel);

            UpdateButtonsVisualState();

            padsRoot.SetActive(false);
            isVisible = false;
            isInitialised = true;
        }

        private void BuildDashboardPanel(Transform parent)
        {
            var panelGo = new GameObject("ObsidianPanel");
            panelGo.transform.SetParent(parent, worldPositionStays: false);
            panelGo.transform.localPosition = Vector3.zero;
            panelGo.transform.localRotation = Quaternion.identity;

            // Mesh Quad
            var mf = panelGo.AddComponent<MeshFilter>();
            var mr = panelGo.AddComponent<MeshRenderer>();
            mr.material = sharedBgMaterial;

            float hw = panelWidth * 0.5f;
            float hh = panelHeight * 0.5f;

            var mesh = TrackMesh(new Mesh { name = "DashboardQuad" });
            mesh.vertices = new Vector3[]
            {
                new Vector3(-hw, -hh, 0.001f),
                new Vector3( hw, -hh, 0.001f),
                new Vector3( hw,  hh, 0.001f),
                new Vector3(-hw,  hh, 0.001f)
            };
            mesh.triangles = new int[] { 0, 2, 1, 0, 3, 2 };
            mesh.uv = new Vector2[]
            {
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1)
            };
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;

            // Glowing Neon Frame
            var borderLr = panelGo.AddComponent<LineRenderer>();
            borderLr.loop = true;
            borderLr.useWorldSpace = false;
            borderLr.startWidth = borderLr.endWidth = 0.0022f;
            borderLr.positionCount = 4;
            borderLr.material = TrackMaterial(new Material(sharedLineMaterial));
            borderLr.material.SetColor(borderLr.material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", panelBorderColor);
            borderLr.SetPositions(new Vector3[]
            {
                new Vector3(-hw, -hh, -0.0005f),
                new Vector3( hw, -hh, -0.0005f),
                new Vector3( hw,  hh, -0.0005f),
                new Vector3(-hw,  hh, -0.0005f)
            });
        }

        private void BuildHeader(Transform parent)
        {
            // Title (TextMeshPro SDF with large bold font centered across the top)
            var titleGo = new GameObject("HeaderTitle");
            titleGo.transform.SetParent(parent, worldPositionStays: false);
            titleGo.transform.localPosition = new Vector3(0f, 0.063f, -0.003f);
            titleGo.transform.localScale = Vector3.one * 0.001f;

            var titleTm = titleGo.AddComponent<TextMeshPro>();
            titleTm.text = "ROKOKO VR CONTROLS";
            titleTm.enableAutoSizing = true;
            titleTm.fontSizeMin = 50f;
            titleTm.fontSizeMax = 130f;
            titleTm.fontSize = 100f;
            titleTm.fontStyle = FontStyles.Bold;
            titleTm.color = movePadColor;
            titleTm.alignment = TextAlignmentOptions.Center;
            titleTm.enableWordWrapping = false;
            titleTm.overflowMode = TextOverflowModes.Overflow;
            titleTm.rectTransform.sizeDelta = new Vector2(185f, 26f);

            if (titleTm.fontMaterial != null)
            {
                var mat = TrackMaterial(new Material(titleTm.fontMaterial));
                mat.renderQueue = 3300;
                titleTm.fontMaterial = mat;
            }
        }

        private VirtualPad CreatePad(string name, Transform parent, float localX, float localY, Color color, string label, string subTag)
        {
            var padGo = new GameObject(name);
            padGo.transform.SetParent(parent, worldPositionStays: false);
            padGo.transform.localPosition = new Vector3(localX, localY, -0.001f);
            padGo.transform.localRotation = Quaternion.identity;

            var pad = new VirtualPad
            {
                anchor = padGo.transform,
                outerRing = CreateRing(padGo.transform, "OuterRing", padRadius, color, 0.0035f, 32),
                deadzoneRing = CreateRing(padGo.transform, "DeadzoneRing", deadzoneRadius, new Color(color.r, color.g, color.b, 0.35f), 0.0018f, 16),
                cursorDot = CreateRing(padGo.transform, "CursorDot", padRadius * 0.22f, cursorColor, 0.0032f, 12)
            };

            // Add directional tick lines
            CreateTick(padGo.transform, Vector3.up * padRadius * 0.65f, Vector3.up * padRadius * 0.95f, color);
            CreateTick(padGo.transform, Vector3.down * padRadius * 0.65f, Vector3.down * padRadius * 0.95f, color);
            CreateTick(padGo.transform, Vector3.left * padRadius * 0.65f, Vector3.left * padRadius * 0.95f, color);
            CreateTick(padGo.transform, Vector3.right * padRadius * 0.65f, Vector3.right * padRadius * 0.95f, color);

            // Primary Label directly below pad (e.g. "MOVE", "TURN")
            var lblGo = new GameObject("PadLabel");
            lblGo.transform.SetParent(padGo.transform, worldPositionStays: false);
            lblGo.transform.localPosition = new Vector3(0f, -padRadius - 0.0065f, -0.003f);
            lblGo.transform.localScale = Vector3.one * 0.001f;

            var tm = lblGo.AddComponent<TextMeshPro>();
            tm.text = label;
            tm.enableAutoSizing = true;
            tm.fontSizeMin = 45f;
            tm.fontSizeMax = 110f;
            tm.fontSize = 85f;
            tm.fontStyle = FontStyles.Bold;
            tm.color = new Color(color.r, color.g, color.b, 0.98f);
            tm.alignment = TextAlignmentOptions.Center;
            tm.enableWordWrapping = false;
            tm.overflowMode = TextOverflowModes.Overflow;
            tm.rectTransform.sizeDelta = new Vector2(85f, 18f);

            if (tm.fontMaterial != null)
            {
                var mat = TrackMaterial(new Material(tm.fontMaterial));
                mat.renderQueue = 3300;
                tm.fontMaterial = mat;
            }

            // Prominent use-case sub-tag underneath joystick (e.g. "WALK / STRAFE", "ROTATE VIEW")
            var tagGo = new GameObject("PadSubTag");
            tagGo.transform.SetParent(padGo.transform, worldPositionStays: false);
            tagGo.transform.localPosition = new Vector3(0f, -padRadius - 0.0165f, -0.003f);
            tagGo.transform.localScale = Vector3.one * 0.001f;

            var tagTm = tagGo.AddComponent<TextMeshPro>();
            tagTm.text = subTag;
            tagTm.enableAutoSizing = true;
            tagTm.fontSizeMin = 36f;
            tagTm.fontSizeMax = 75f;
            tagTm.fontSize = 60f;
            tagTm.fontStyle = FontStyles.Bold;
            tagTm.color = new Color(0.88f, 0.94f, 1.0f, 0.95f);
            tagTm.alignment = TextAlignmentOptions.Center;
            tagTm.enableWordWrapping = false;
            tagTm.overflowMode = TextOverflowModes.Overflow;
            tagTm.rectTransform.sizeDelta = new Vector2(95f, 16f);

            if (tagTm.fontMaterial != null)
            {
                var mat = TrackMaterial(new Material(tagTm.fontMaterial));
                mat.renderQueue = 3300;
                tagTm.fontMaterial = mat;
            }

            pad.labelMesh = tm;
            pad.tagMesh = tagTm;
            pad.cursorDot.gameObject.SetActive(false);
            return pad;
        }

        private VirtualButton CreateButton(string name, Transform parent, Vector2 center, Vector2 size, string label, Color color, System.Action action)
        {
            var btnGo = new GameObject(name);
            btnGo.transform.SetParent(parent, worldPositionStays: false);
            btnGo.transform.localPosition = new Vector3(center.x, center.y, -0.0015f);
            btnGo.transform.localRotation = Quaternion.identity;

            float hw = size.x * 0.5f;
            float hh = size.y * 0.5f;

            // Background quad
            var bgGo = new GameObject("BtnBg");
            bgGo.transform.SetParent(btnGo.transform, worldPositionStays: false);
            bgGo.transform.localPosition = Vector3.zero;
            var mf = bgGo.AddComponent<MeshFilter>();
            var mr = bgGo.AddComponent<MeshRenderer>();
            mr.material = TrackMaterial(new Material(sharedBgMaterial));
            mr.material.SetColor(mr.material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", new Color(0.08f, 0.12f, 0.18f, 0.85f));
            mr.material.renderQueue = 3210;

            var mesh = TrackMesh(new Mesh { name = name + "_Quad" });
            mesh.vertices = new Vector3[]
            {
                new Vector3(-hw, -hh, 0.0005f),
                new Vector3( hw, -hh, 0.0005f),
                new Vector3( hw,  hh, 0.0005f),
                new Vector3(-hw,  hh, 0.0005f)
            };
            mesh.triangles = new int[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;

            // Outline border
            var lr = btnGo.AddComponent<LineRenderer>();
            lr.loop = true;
            lr.useWorldSpace = false;
            lr.startWidth = lr.endWidth = 0.0018f;
            lr.positionCount = 4;
            lr.material = TrackMaterial(new Material(sharedLineMaterial));
            lr.material.SetColor(lr.material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", color);
            lr.SetPositions(new Vector3[]
            {
                new Vector3(-hw, -hh, -0.0005f),
                new Vector3( hw, -hh, -0.0005f),
                new Vector3( hw,  hh, -0.0005f),
                new Vector3(-hw,  hh, -0.0005f)
            });

            // Text (TextMeshPro SDF with large bold font for crystal-clear readability)
            var txtGo = new GameObject("BtnText");
            txtGo.transform.SetParent(btnGo.transform, worldPositionStays: false);
            txtGo.transform.localPosition = new Vector3(0f, 0f, -0.003f);
            txtGo.transform.localScale = Vector3.one * 0.001f;

            var tm = txtGo.AddComponent<TextMeshPro>();
            tm.text = label;
            tm.enableAutoSizing = true;
            tm.fontSizeMin = 40f;
            tm.fontSizeMax = 80f;
            tm.fontSize = 65f;
            tm.fontStyle = FontStyles.Bold;
            tm.color = Color.white;
            tm.alignment = TextAlignmentOptions.Center;
            tm.enableWordWrapping = false;
            tm.overflowMode = TextOverflowModes.Overflow;
            tm.rectTransform.sizeDelta = new Vector2(size.x * 1000f - 4f, size.y * 1000f - 4f);

            if (tm.fontMaterial != null)
            {
                var mat = TrackMaterial(new Material(tm.fontMaterial));
                mat.renderQueue = 3500;
                mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                tm.fontMaterial = mat;
            }

            return new VirtualButton
            {
                anchor = btnGo.transform,
                center = center,
                size = size,
                textMesh = tm,
                border = lr,
                background = mr,
                onClick = action,
                normalColor = color,
                highlightColor = Color.white
            };
        }

        private LineRenderer CreateRing(Transform parent, string name, float radius, Color color, float width, int segments)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, worldPositionStays: false);

            var lr = go.AddComponent<LineRenderer>();
            lr.loop = true;
            lr.useWorldSpace = false;
            lr.startWidth = lr.endWidth = width;
            lr.positionCount = segments;
            lr.material = TrackMaterial(new Material(sharedLineMaterial));
            lr.material.SetColor(lr.material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", color);

            var pts = new Vector3[segments];
            for (int i = 0; i < segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                pts[i] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
            }
            lr.SetPositions(pts);
            return lr;
        }

        private void CreateTick(Transform parent, Vector3 start, Vector3 end, Color color)
        {
            var go = new GameObject("Tick");
            go.transform.SetParent(parent, worldPositionStays: false);

            var lr = go.AddComponent<LineRenderer>();
            lr.loop = false;
            lr.useWorldSpace = false;
            lr.startWidth = lr.endWidth = 0.0022f;
            lr.positionCount = 2;
            lr.material = TrackMaterial(new Material(sharedLineMaterial));
            lr.material.SetColor(lr.material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", new Color(color.r, color.g, color.b, 0.6f));
            lr.SetPositions(new Vector3[] { start, end });
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Wrist Tracking Attachment
        // ──────────────────────────────────────────────────────────────────────────

        private void UpdateAnchorAttachment()
        {
            if (padsRoot == null) return;

            Transform target = GetTargetAnchor();
            if (target != null && padsRoot.transform.parent != target)
            {
                padsRoot.transform.SetParent(target, worldPositionStays: false);
                padsRoot.transform.localPosition = displayOffset;
                padsRoot.transform.localRotation = Quaternion.Euler(displayRotationEuler);
                padsRoot.transform.localScale = Vector3.one;
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Activation Triggers (Glance + 'Yo' Gesture + Manual Fallback)
        // ──────────────────────────────────────────────────────────────────────────

        private void UpdateActivationTriggers()
        {
            if (padsRoot == null) return;

            var rig = Hub.Instance?.Rig;
            Transform head = rig?.HeadCamera != null ? rig.HeadCamera.transform :
                            (rig?.HeadPoint != null ? rig.HeadPoint.transform : null);

            // 1. Fallback / Emergency Trigger (Keyboard 'M' or Left Controller Menu Button)
            bool fallbackPressed = false;
            if (Input.GetKeyDown(KeyCode.M))
            {
                fallbackPressed = true;
            }
            var leftCtrl = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
            if (leftCtrl.isValid && leftCtrl.TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool menuBtn) && menuBtn)
            {
                if (!menuButtonLatch)
                {
                    menuButtonLatch = true;
                    fallbackPressed = true;
                }
            }
            else
            {
                menuButtonLatch = false;
            }

            if (fallbackPressed)
            {
                ToggleDashboard();
                return;
            }

            // 2. Check 'Yo' Gesture (Rock-on 🤘/🤟 on left hand) — STRICT TOGGLE WITH DEBOUNCING
            var retargeter = RokokoMAGESHandRetargeter.Active;
            bool isMakingYo = enableYoGestureTrigger && retargeter != null && retargeter.IsLeftHandMakingYoGesture();

            if (gestureToggleCooldown > 0f)
            {
                gestureToggleCooldown -= Time.deltaTime;
            }

            if (isMakingYo)
            {
                yoGestureTime += Time.deltaTime;
                yoGestureReleaseTime = 0f;

                // Require holding the gesture deliberately for at least 0.28s to prevent transient trigger
                if (yoGestureTime >= 0.28f && !yoGestureLatch && gestureToggleCooldown <= 0f)
                {
                    yoGestureLatch = true;
                    gestureToggleCooldown = 0.85f; // 850ms cooldown prevents double-toggle when opening hand
                    ToggleDashboard();
                }
            }
            else
            {
                yoGestureReleaseTime += Time.deltaTime;
                // Only clear the latch after hand has stayed out of the gesture for at least 0.20s
                if (yoGestureReleaseTime >= 0.20f)
                {
                    yoGestureTime = 0f;
                    yoGestureLatch = false;
                }
            }

            // 3. Glance Trigger (only when explicitly enabled via inspector and not toggled by user)
            if (manualCloseCooldown > 0f)
            {
                manualCloseCooldown -= Time.deltaTime;
            }

            if (!isPanelToggledOn && enableGlanceActivation && manualCloseCooldown <= 0f && head != null)
            {
                Vector3 padFaceNormal = -padsRoot.transform.forward;
                Vector3 toHead = (head.position - padsRoot.transform.position).normalized;
                float facingHead = Vector3.Dot(padFaceNormal, toHead);
                float distToHead = Vector3.Distance(head.position, padsRoot.transform.position);

                bool isGlancing = (facingHead >= lookAtHeadThreshold) && (distToHead >= 0.15f && distToHead <= 0.85f);
                if (isGlancing && !isVisible)
                {
                    SetPadsVisible(true);
                }
                else if (!isGlancing && isVisible && !isInteracting)
                {
                    SetPadsVisible(false);
                }
            }
        }

        private void SetPadsVisible(bool visible)
        {
            if (isVisible == visible) return;
            isVisible = visible;

            if (padsRoot != null)
            {
                padsRoot.SetActive(visible);
            }

            if (!visible)
            {
                ReleasePad(movePad);
                ReleasePad(turnPad);
                isInteracting = false;
            }
            else
            {
                UpdateButtonsVisualState();
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // 3D Touch Interaction (Right Index Fingertip & Anti-Jitter)
        // ──────────────────────────────────────────────────────────────────────────

        private void UpdateTouchInteraction()
        {
            if (!isVisible)
            {
                ReleasePad(movePad);
                ReleasePad(turnPad);
                isInteracting = false;
                wasTouchingPlane = false;
                return;
            }

            Vector3 worldIndexTip = Vector3.zero;
            bool tipFound = false;

            // 1. Exact physical fingertip (extends past DIP joint to pad tip)
            var retargeter = RokokoMAGESHandRetargeter.Active;
            if (retargeter != null && retargeter.TryGetExactIndexFingertip(isLeft: false, out worldIndexTip))
            {
                tipFound = true;
            }

            if (!tipFound)
            {
                var source = RokokoHandStreamSource.Active;
                if (source != null && source.IsReady)
                {
                    tipFound = source.TryGetFingertipOrDistal(HumanBodyBones.RightIndexDistal, out worldIndexTip);
                }
            }

            if (!tipFound)
            {
                ReleasePad(movePad);
                ReleasePad(turnPad);
                isInteracting = false;
                wasTouchingPlane = false;
                return;
            }

            // Transform finger tip into dashboard root coordinate space
            Vector3 localFinger = padsRoot.transform.InverseTransformPoint(worldIndexTip);
            float planeHeight = Mathf.Abs(localFinger.z);
            Vector2 surfacePos = new Vector2(localFinger.x, localFinger.y);

            bool touchingPlane = (planeHeight <= maxTouchPlaneDistance);

            // Suppress physical collisions with held objects to prevent vibration/jitter.
            // Physics.IgnoreCollision pairs persist, so this only needs to run when the finger first
            // reaches the pad (it used to collect every collider and rebuild all pairs EVERY frame).
            if (touchingPlane && !wasTouchingPlane)
            {
                SuppressHeldObjectCollisions();
            }
            wasTouchingPlane = touchingPlane;

            // Update Joysticks
            ProcessPadTouch(movePad, surfacePos, touchingPlane);
            ProcessPadTouch(turnPad, surfacePos, touchingPlane);

            // Update Buttons
            ProcessButtonTouch(quitButton, surfacePos, touchingPlane);
            ProcessButtonTouch(turnModeButton, surfacePos, touchingPlane);
            ProcessButtonTouch(handRaysButton, surfacePos, touchingPlane);

            isInteracting = (movePad != null && movePad.isTouching) ||
                            (turnPad != null && turnPad.isTouching) ||
                            (quitButton != null && quitButton.isPressed) ||
                            (turnModeButton != null && turnModeButton.isPressed) ||
                            (handRaysButton != null && handRaysButton.isPressed);
        }

        /// <summary>
        /// Prevents hand vibration/jitter when touching the wrist dashboard while holding an object.
        /// Ignores physical contact collisions between both hand hierarchies and held interactables.
        /// </summary>
        private void SuppressHeldObjectCollisions()
        {
            var retargeter = RokokoMAGESHandRetargeter.Active;
            if (retargeter == null) return;

            Transform leftHand = retargeter.GetControllerPoint(isLeft: true);
            Transform rightHand = retargeter.GetControllerPoint(isLeft: false);

            if (leftHand == null || rightHand == null) return;

            var leftColliders = leftHand.GetComponentsInChildren<Collider>(true);
            var rightColliders = rightHand.GetComponentsInChildren<Collider>(true);

            for (int i = 0; i < leftColliders.Length; i++)
            {
                if (leftColliders[i] == null) continue;
                for (int j = 0; j < rightColliders.Length; j++)
                {
                    if (rightColliders[j] == null) continue;
                    Physics.IgnoreCollision(leftColliders[i], rightColliders[j], true);
                }
            }

            // Also ignore collision between any held interactables and both hands + panel
            var leftInteractor = leftHand.GetComponentInChildren<HandInteractor>();
            var rightInteractor = rightHand.GetComponentInChildren<HandInteractor>();

            void IgnoreInteractableCollisions(HandInteractor interactor)
            {
                if (interactor == null || !interactor.HasSelection || interactor.SelectedInteractable == null) return;
                var heldColliders = (interactableToComponent(interactor.SelectedInteractable))?.GetComponentsInChildren<Collider>(true);
                if (heldColliders == null) return;

                for (int h = 0; h < heldColliders.Length; h++)
                {
                    if (heldColliders[h] == null) continue;
                    for (int i = 0; i < leftColliders.Length; i++)
                    {
                        if (leftColliders[i] != null) Physics.IgnoreCollision(heldColliders[h], leftColliders[i], true);
                    }
                    for (int j = 0; j < rightColliders.Length; j++)
                    {
                        if (rightColliders[j] != null) Physics.IgnoreCollision(heldColliders[h], rightColliders[j], true);
                    }
                }
            }

            Component interactableToComponent(object obj) => obj as Component;

            IgnoreInteractableCollisions(leftInteractor);
            IgnoreInteractableCollisions(rightInteractor);
        }

        private void ProcessPadTouch(VirtualPad pad, Vector2 surfacePos, bool touchingPlane)
        {
            if (pad?.anchor == null) return;

            Vector2 padCenter = new Vector2(pad.anchor.localPosition.x, pad.anchor.localPosition.y);
            Vector2 delta = surfacePos - padCenter;
            float surfaceDist = delta.magnitude;

            bool isTouching = touchingPlane && (surfaceDist <= padRadius * 1.35f);

            if (isTouching)
            {
                pad.isTouching = true;

                Vector2 targetAxis = Vector2.zero;
                if (surfaceDist > deadzoneRadius)
                {
                    float normalizedMag = Mathf.Clamp01((surfaceDist - deadzoneRadius) / (padRadius - deadzoneRadius));
                    targetAxis = delta.normalized * normalizedMag;
                }

                // Smooth axis to eliminate rig locomotion jitter feedback:
                pad.axis = Vector2.MoveTowards(pad.axis, targetAxis, Time.deltaTime * 14f);

                if (pad.cursorDot != null)
                {
                    pad.cursorDot.gameObject.SetActive(true);
                    pad.cursorDot.transform.localPosition = new Vector3(delta.x, delta.y, -0.002f);
                }
            }
            else
            {
                ReleasePad(pad);
            }
        }

        private void ProcessButtonTouch(VirtualButton btn, Vector2 surfacePos, bool touchingPlane)
        {
            if (btn == null) return;

            if (btn.pressCooldown > 0f)
            {
                btn.pressCooldown -= Time.deltaTime;
            }

            float hw = btn.size.x * 0.5f;
            float hh = btn.size.y * 0.5f;

            bool inside = touchingPlane &&
                          (surfacePos.x >= btn.center.x - hw && surfacePos.x <= btn.center.x + hw) &&
                          (surfacePos.y >= btn.center.y - hh && surfacePos.y <= btn.center.y + hh);

            if (inside)
            {
                if (!btn.isPressed && btn.pressCooldown <= 0f)
                {
                    btn.isPressed = true;
                    btn.pressCooldown = 0.35f; // debounce
                    btn.onClick?.Invoke();
                    btn.UpdateVisual(true);
                }
            }
            else
            {
                if (btn.isPressed)
                {
                    btn.isPressed = false;
                    btn.UpdateVisual(true);
                }
            }
        }

        private void ReleasePad(VirtualPad pad)
        {
            if (pad == null) return;
            pad.isTouching = false;
            pad.axis = Vector2.zero;
            if (pad.cursorDot != null)
            {
                pad.cursorDot.gameObject.SetActive(false);
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Settings Button Callbacks
        // ──────────────────────────────────────────────────────────────────────────

        [ContextMenu("Show Dashboard")]
        public void ForceShowDashboard()
        {
            isPanelToggledOn = true;
            SetPadsVisible(true);
        }

        [ContextMenu("Toggle Dashboard")]
        public void ToggleDashboard()
        {
            isPanelToggledOn = !isPanelToggledOn;
            SetPadsVisible(isPanelToggledOn);
        }

        public static void OpenMenu()
        {
            if (Instance != null) Instance.ForceShowDashboard();
        }

        private void OnClickQuit()
        {
            string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool isEmptyScene = string.Equals(currentScene, "EmptyScene", System.StringComparison.OrdinalIgnoreCase);

            if (isEmptyScene)
            {
                // On empty scene: quit the application directly
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                return;
            }

            // On clinical/training scenes: require confirmation
            if (!isConfirmingQuit)
            {
                isConfirmingQuit = true;
                confirmQuitTimer = 5.0f;
                UpdateButtonsVisualState();
            }
            else
            {
                isConfirmingQuit = false;
                UnityEngine.SceneManagement.SceneManager.LoadScene("EmptyScene");
            }
        }

        private void OnToggleTurnMode()
        {
            if (isConfirmingQuit)
            {
                // Ignore while confirming quit
                return;
            }

            snapTurnMode = !snapTurnMode;

            var rig = Hub.Instance?.Rig;
            if (rig != null)
            {
                var snap = rig.GetComponentInChildren<MAGES.Interaction.SnapTurnProvider>(true);
                var smooth = rig.GetComponentInChildren<MAGES.Interaction.SmoothTurnProvider>(true);
                if (snap != null) snap.enabled = snapTurnMode;
                if (smooth != null) smooth.enabled = !snapTurnMode;
            }

            UpdateButtonsVisualState();
        }

        private void OnClickHandRaysOrCancel()
        {
            if (isConfirmingQuit)
            {
                // Tapping CANCEL aborts confirmation
                isConfirmingQuit = false;
                confirmQuitTimer = 0f;
                UpdateButtonsVisualState();
                return;
            }

            var retargeter = RokokoMAGESHandRetargeter.Active;
            if (retargeter != null)
            {
                retargeter.HandRaysActive = !retargeter.HandRaysActive;
                UpdateButtonsVisualState();
            }
        }

        private void UpdateButtonsVisualState()
        {
            var retargeter = RokokoMAGESHandRetargeter.Active;

            if (isConfirmingQuit)
            {
                // Confirmation State:
                // 1. Quit button -> bright red CONFIRM
                if (quitButton != null && quitButton.textMesh != null)
                {
                    quitButton.textMesh.text = "CONFIRM";
                    quitButton.normalColor = new Color(1.0f, 0.20f, 0.20f, 1.0f);
                    quitButton.UpdateVisual(true);
                }

                // 2. Middle button -> explanatory label
                if (turnModeButton != null && turnModeButton.textMesh != null)
                {
                    turnModeButton.textMesh.text = "MAIN MENU";
                    turnModeButton.normalColor = new Color(1.0f, 0.75f, 0.25f, 0.95f);
                    turnModeButton.UpdateVisual(true);
                }

                // 3. Right button -> CANCEL
                if (handRaysButton != null && handRaysButton.textMesh != null)
                {
                    handRaysButton.textMesh.text = "CANCEL";
                    handRaysButton.normalColor = new Color(0.2f, 0.88f, 1.0f, 0.95f);
                    handRaysButton.UpdateVisual(true);
                }
                return;
            }

            // Normal State:
            // 1. Quit Button
            if (quitButton != null && quitButton.textMesh != null)
            {
                quitButton.textMesh.text = "QUIT";
                quitButton.normalColor = new Color(0.95f, 0.28f, 0.28f, 0.95f);
                quitButton.UpdateVisual(true);
            }

            // 2. Turn Mode Button
            if (turnModeButton != null && turnModeButton.textMesh != null)
            {
                turnModeButton.textMesh.text = snapTurnMode ? "TURN: SNAP" : "TURN: SMOOTH";
                turnModeButton.normalColor = turnPadColor;
                turnModeButton.UpdateVisual(true);
            }

            // 3. Hand Rays Button
            if (handRaysButton != null && handRaysButton.textMesh != null)
            {
                bool raysActive = retargeter != null && retargeter.HandRaysActive;
                handRaysButton.textMesh.text = raysActive ? "RAYS: ON" : "RAYS: OFF";
                handRaysButton.normalColor = raysActive ? new Color(0.2f, 0.9f, 0.5f, 0.95f) : new Color(0.5f, 0.55f, 0.65f, 0.85f);
                handRaysButton.UpdateVisual(raysActive);
            }
        }
    }
}
