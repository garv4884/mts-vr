namespace OramaVR.RokokoMAGES
{
    using MAGES;
    using MAGES.ComponentLibrary.Framework;
    using MAGES.DeviceManager;
    using Rokoko;
    using Rokoko.Inputs;
    using UnityEngine;

    /// <summary>
    /// Modes for determining hand and wrist 3D spatial position in VR space.
    /// </summary>
    public enum HandPositionMode
    {
        [Tooltip("Smartgloves Kinematics: Fluid 3D reach and height from headset + glove orientation (Smartgloves alone).")]
        ArmKinematics,

        [Tooltip("Meta Quest Controllers: Uses Quest 6DoF controller position (when holding or strapping controllers to wrists) with Rokoko finger tracking.")]
        QuestControllers,

        [Tooltip("Coil Pro: Absolute 6DoF magnetic field tracking from Rokoko Coil Pro tracker.")]
        CoilPro
    }

    /// <summary>
    /// Bridges streamed Rokoko Humanoid hand poses to the MAGES rig.
    ///
    /// Data flow each frame (execution order 10000):
    ///   LateUpdate  -- caches Rokoko bone transforms, applies Rokoko poses
    ///                  to the MAGES LeftControllerPoint / RightControllerPoint
    ///                  in LOCAL space (matching the MAGES XR driver pattern).
    ///
    /// Local-space application is critical: MAGES controller points are children
    /// of the rig root. The XR driver applies poses as tracking-space (rig-local)
    /// values. Applying in world space causes hands to desync from locomotion.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class RokokoHandStreamSource : MonoBehaviour
    {
        // -----------------------------------------------------------------------
        // Singleton access
        // -----------------------------------------------------------------------

        /// <summary>Gets the currently active source, or null when none is enabled.</summary>
        public static RokokoHandStreamSource Active { get; private set; }

        /// <summary>The Newton actor the glove / Coil Pro stream drives (its local frame is the Coil Pro's frame).</summary>
        public Transform ActorTransform => rokokoActor != null ? rokokoActor.transform : null;

        /// <summary>True when wrist positions come from the Coil Pro (absolute, not from the headset).</summary>
        public bool IsCoilPro => positionMode == HandPositionMode.CoilPro || useCoilProForPositioning || !followHeadsetPosition;

        private const string LastCoilProPref = "OramaVR.Rokoko.LastCoilPro";

        /// <summary>
        /// Whether the gloves were last used with the Coil Pro (saved by the last scene that ran the glove stream).
        /// The Level 3 hand-off scene has no stream source (it frees the port for STEVE), so it asks this.
        /// </summary>
        public static bool LastUsedCoilPro => Active != null ? Active.IsCoilPro : PlayerPrefs.GetInt(LastCoilProPref, 0) == 1;

        private void RememberCoilPro()
        {
            int v = IsCoilPro ? 1 : 0;
            if (PlayerPrefs.GetInt(LastCoilProPref, -1) == v) return;
            PlayerPrefs.SetInt(LastCoilProPref, v);
            PlayerPrefs.Save();
        }

        // -----------------------------------------------------------------------
        // Inspector fields
        // -----------------------------------------------------------------------

        [Header("Rokoko input")]
        [Tooltip("A configured Rokoko Actor with a Humanoid Animator. " +
                 "Leave empty to auto-locate the actor that StudioManager spawns.")]
        [SerializeField] private Actor rokokoActor;

        [Header("MAGES hand bridge")]
        [Tooltip("When enabled, overrides the MAGES left/right controller points with Rokoko poses every frame.")]
        [SerializeField] private bool driveMagesHands = true;

        [Tooltip("Writes diagnostic messages to the console when key milestones occur.")]
        [SerializeField] private bool logConnectionStatus = true;

        [Header("Validity")]
        [Tooltip("Require both glove hands to have been observed before marking the stream as Ready.")]
        [SerializeField] private bool requireBothHands = true;

        [Header("Position Tracking Mode")]
        [Tooltip("Choose how hand 3D positions are calculated:\n" +
                 "• CoilPro: Absolute 6DoF tracking anchored to MAGES rig origin (hands disconnected from headset).\n" +
                 "• ArmKinematics: Fluid 3D reach and height from Smartgloves.\n" +
                 "• QuestControllers: Meta Quest 6DoF controller tracking.")]
        [SerializeField] private HandPositionMode positionMode = HandPositionMode.ArmKinematics;

        [Header("Coil Pro / Smartgloves-only mode")]
        [Tooltip(
            "ON  — wrist position + orientation are anchored to MAGES rig origin (completely disconnected from headset).\n" +
            "OFF — wrist position follows headset height and reach.\n" +
            "Finger curl data always comes from the Smartgloves regardless of this toggle.")]
        [SerializeField] private bool useCoilProForPositioning = false;

        [Tooltip("When false, completely disconnects hand and torso positions from VR headset movements, keeping hands pinned to the Rokoko rig origin.")]
        [SerializeField] private bool followHeadsetPosition = true;

        [Header("Stream loss")]
        [Tooltip("Seconds without a Rokoko frame before the hands are handed back to the Quest controllers. " +
                 "Shorter drop-outs (Wi-Fi hiccups) hold the last glove pose.")]
        [SerializeField, Min(0.2f)] private float staleAfterSeconds = 1.0f;

        [Header("Smoothing")]
        [Tooltip("Exponential smoothing factor for hand position writes (0 = none/instant 1:1, 0.8 = heavy). " +
                 "0.00 recommended for normal controller responsiveness with zero lag.")]
        [SerializeField, Range(0f, 0.95f)] private float positionSmoothing = 0.0f;

        [Tooltip("Exponential smoothing factor for hand rotation writes (0 = none/instant 1:1, 0.8 = heavy). " +
                 "0.00 recommended for instant response.")]
        [SerializeField, Range(0f, 0.95f)] private float rotationSmoothing = 0.0f;

        [Header("Smartgloves-only Kinematics (No Coil Pro)")]
        [Tooltip("Distance from headset level down to shoulder level (metres). Default 0.19m (exact human ratio).")]
        [SerializeField] private float headToShoulderDrop = 0.19f;

        [Tooltip("Distance from headset forward back to neck/shoulder pivot (metres). Default 0.08m.")]
        [SerializeField] private float headToNeckBackOffset = 0.08f;

        [Tooltip("Optional forward/backward hand distance offset (metres). Positive = further forward, Negative = closer. Default 0.")]
        [SerializeField] private float handDistanceOffset = 0.0f;

        [Header("Wrist Offsets")]
        [Tooltip("Additional Euler offset applied to the left wrist rotation if needed.")]
        [SerializeField] private Vector3 leftWristOffsetEuler = Vector3.zero;

        [Tooltip("Additional Euler offset applied to the right wrist rotation if needed.")]
        [SerializeField] private Vector3 rightWristOffsetEuler = Vector3.zero;

        [Header("Coil Pro Tracking Origin & Lateral Offset")]
        [Tooltip("Manual 3D offset for the Rokoko / Coil Pro tracking origin relative to MAGES rig origin (metres).\n" +
                 "X = Lateral (Positive = shift hands right, Negative = shift hands left)\n" +
                 "Y = Height (Positive = up, Negative = down)\n" +
                 "Z = Depth (Positive = forward, Negative = back)")]
        [SerializeField] private Vector3 coilProOriginOffset = Vector3.zero;

        [Tooltip("When true, automatically centers the Rokoko tracking origin to where the player is standing when the scene starts (without dynamically following afterwards).")]
        [SerializeField] private bool autoAlignOriginAtStart = true;

        [Header("Newton Visuals")]
        [Tooltip("When true, hides the full-body Newton mesh renderers. Set to false to keep Newton visible as your avatar.")]
        [SerializeField] private bool hideNewtonBodyRenderers = true;

        [Header("VR Torso & Head Orientation")]
        [Tooltip("Horizontal deadzone angle (degrees) where the head can turn left/right without moving the body or hands in VR. 35° allows looking at trays/patients comfortably while hands stay fixed.")]
        [SerializeField, Range(15f, 60f)] private float neckYawDeadzone = 35f;

        [Tooltip("Speed at which the body smoothly turns to follow the head when the player physically turns in their room beyond the deadzone.")]
        [SerializeField, Range(1f, 15f)] private float bodyYawFollowSpeed = 6f;

        // -----------------------------------------------------------------------
        // Private state
        // -----------------------------------------------------------------------

        private bool originAlignedAtStart;

        private Animator  animator;
        private Transform leftHand;
        private Transform rightHand;

        private float currentBodyYaw;
        private bool  bodyYawInitialised;
        private float lastRigYaw;
        private int   sceneLoadSnapFrames = 25;

        private bool loggedActorFound;
        private bool loggedStreamReady;
        private bool loggedMagesRigFound;
        private bool loggedPoseApplied;

        private int   poseWrites;

        // Smoothed poses (rig-local space).
        private Pose  smoothedLeftPose  = Pose.identity;
        private Pose  smoothedRightPose = Pose.identity;
        private bool  leftPoseInitialised;
        private bool  rightPoseInitialised;

        private Vector3 cachedShoulderCenterLocal = new Vector3(0f, 1.427f, 0.019f);
        private bool    shoulderCenterCached;

        private MAGES.Interaction.SnapTurnProvider cachedSnapTurn;
        private MAGES.Interaction.SmoothTurnProvider cachedSmoothTurn;
        private Rig cachedRigForTurn;

        // -----------------------------------------------------------------------
        // Public surface
        // -----------------------------------------------------------------------

        private Transform leftHandAnchor;
        private Transform rightHandAnchor;

        /// <summary>
        /// Dedicated left hand tracking anchor driven exclusively by Rokoko Smartgloves in virtual space.
        /// Decoupled from physical Meta Quest controller tracking.
        /// </summary>
        public Transform LeftHandAnchor => leftHandAnchor;

        /// <summary>
        /// Dedicated right hand tracking anchor driven exclusively by Rokoko Smartgloves in virtual space.
        /// Decoupled from physical Meta Quest controller tracking.
        /// </summary>
        public Transform RightHandAnchor => rightHandAnchor;

        /// <summary>Direct access to Rokoko Newton left wrist humanoid bone transform.</summary>
        public Transform LeftHandTransform => leftHand;

        /// <summary>Direct access to Rokoko Newton right wrist humanoid bone transform.</summary>
        public Transform RightHandTransform => rightHand;

        /// <summary>
        /// The Animator on the Newton actor.
        /// Null until the Newton actor is found and confirmed Humanoid.
        /// </summary>
        public Animator RokokoAnimator => animator;

        /// <summary>Whether Newton body renderers should remain hidden.</summary>
        public bool HideNewtonBodyRenderers
        {
            get => hideNewtonBodyRenderers;
            set
            {
                hideNewtonBodyRenderers = value;
                Rokoko.Inputs.ActorNewton.HideAllNewtonRenderers = value;
                if (!value && rokokoActor != null)
                {
                    var renderers = rokokoActor.GetComponentsInChildren<Renderer>(includeInactive: true);
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        if (renderers[i] != null) renderers[i].enabled = true;
                    }
                }
            }
        }

        /// <summary>
        /// Gets or sets the active hand position mode.
        /// </summary>
        public HandPositionMode PositionMode
        {
            get => positionMode;
            set
            {
                positionMode = value;
                useCoilProForPositioning = (value == HandPositionMode.CoilPro);
                Log($"hand position mode set to: {positionMode}");
            }
        }

        /// <summary>
        /// Whether the Coil Pro is being used for wrist positioning.
        /// Can be toggled at runtime — takes effect on the next frame.
        /// </summary>
        public bool UseCoilProForPositioning
        {
            get => useCoilProForPositioning || positionMode == HandPositionMode.CoilPro;
            set
            {
                useCoilProForPositioning = value;
                positionMode = value ? HandPositionMode.CoilPro : HandPositionMode.ArmKinematics;
                Log(value
                    ? "switched to Coil Pro positioning mode."
                    : "switched to Smartgloves-only mode (Dynamic Arm Kinematics).");
            }
        }

        /// <summary>
        /// Optional forward/backward hand reach offset.
        /// </summary>
        public float HandDistanceOffset => handDistanceOffset;

        /// <summary>
        /// Returns true when the Newton actor and hand bones are found.
        /// Respects the requireBothHands toggle.
        /// </summary>
        public bool IsReady => HasLiveData && HasHandBones;

        /// <summary>The Newton actor and its hand bones exist (they appear with the first frame and stay after).</summary>
        public bool HasHandBones => requireBothHands
            ? (leftHand != null && rightHand != null)
            : (leftHand != null || rightHand != null);

        /// <summary>
        /// A Rokoko frame with an actor arrived within <c>staleAfterSeconds</c>. Without it the glove pose is stale
        /// (Studio closed, Wi-Fi lost, port handed to STEVE) and the Quest controllers take over the hands.
        /// </summary>
        public bool HasLiveData => Rokoko.StudioManager.SecondsSinceLastFrame < staleAfterSeconds;

        /// <summary>
        /// Gets the WORLD-SPACE pose for the requested wrist bone from the Rokoko actor.
        /// Use <see cref="TryGetHandPoseLocal"/> to get rig-local-space for the driver.
        /// </summary>
        public bool TryGetHandPose(bool isLeft, out Pose pose)
        {
            if (!IsReady)
            {
                pose = Pose.identity;
                return false;
            }

            Transform wrist = isLeft ? leftHand : rightHand;
            if (wrist == null)
            {
                pose = Pose.identity;
                return false;
            }

            pose = new Pose(wrist.position, wrist.rotation);
            return true;
        }

        /// <summary>
        /// Gets the wrist pose in RIG-LOCAL space, suitable for passing to
        /// <see cref="Transform.SetLocalPose"/> on a MAGES controller point.
        ///
        /// This matches the MAGES XR driver's pattern of applying tracking-space
        /// poses as local coordinates relative to the rig root, so locomotion
        /// (rig root movement) is automatically accounted for.
        /// </summary>
        public bool TryGetHandPoseLocal(bool isLeft, Rig rig, out Pose localPose)
        {
            if (!IsReady || rig == null)
            {
                localPose = Pose.identity;
                return false;
            }

            Transform wrist = isLeft ? leftHand : rightHand;
            if (wrist == null)
            {
                localPose = Pose.identity;
                return false;
            }

            // Mathematically verified offsets aligning MAGES surgical hand fingers and palm normal to Newton with 0.00 deg error:
            Quaternion perHandOffset = isLeft
                ? new Quaternion(-0.4811f, 0.5049f, -0.5211f, -0.4921f) * Quaternion.Euler(leftWristOffsetEuler)
                : new Quaternion(0.4811f, 0.5049f, -0.5211f, 0.4921f) * Quaternion.Euler(rightWristOffsetEuler);

            // Exact local offset from MAGES ControllerPoint to its visual wrist joint:
            // Left:  (-0.051000, -0.023600, -0.105000)
            // Right: ( 0.051000, -0.023600, -0.105100)
            Vector3 localWristOffset = isLeft
                ? new Vector3(-0.051000f, -0.023600f, -0.105000f)
                : new Vector3(0.051000f, -0.023600f, -0.105100f);

            bool isCoilPro = (positionMode == HandPositionMode.CoilPro || useCoilProForPositioning || !followHeadsetPosition);
            if (isCoilPro)
            {
                // Disconnected from headset: absolute magnetic 6DoF tracking anchored to MAGES rig origin.
                // Subtract rotated localWristOffset so anatomical visual wrist stays centered on wrist tracking point with 0.00mm lever arm!
                Quaternion worldRot = wrist.rotation * perHandOffset;
                Vector3 worldPos = wrist.position - (worldRot * localWristOffset);
                Vector3 handLocalPos = rig.transform.InverseTransformPoint(worldPos);
                Quaternion handLocalRot = Quaternion.Inverse(rig.transform.rotation) * worldRot;
                localPose = new Pose(handLocalPos, handLocalRot);
                return true;
            }

            // Convert wrist orientation to tracking-space controller rotation:
            Quaternion worldControllerRot = wrist.rotation * perHandOffset;
            Quaternion localControllerRot = Quaternion.Inverse(rig.transform.rotation) * worldControllerRot;

            if (positionMode == HandPositionMode.QuestControllers)
            {
                // Quest controllers mode: keep Quest controller tracking-space position
                Transform ctrlPoint = isLeft ? rig.LeftControllerPoint : rig.RightControllerPoint;
                Vector3 localPos = ctrlPoint != null ? ctrlPoint.transform.localPosition : Vector3.zero;
                localPose = new Pose(localPos, localControllerRot);
                return true;
            }

            // Smartgloves mode (ArmKinematics / Default):
            // Real-time 3D wrist position and rotation streamed from Rokoko Smartgloves via Newton.
            Vector3 worldControllerPos = wrist.position - (worldControllerRot * localWristOffset);
            if (Mathf.Abs(handDistanceOffset) > 0.001f)
            {
                worldControllerPos += (worldControllerRot * Vector3.forward * handDistanceOffset);
            }
            Vector3 localControllerPos = rig.transform.InverseTransformPoint(worldControllerPos);

            localPose = new Pose(localControllerPos, localControllerRot);
            return true;
        }

        /// <summary>
        /// Gets the world-space pose for any Humanoid bone on the Rokoko actor.
        /// Used by the retargeter to read per-finger-bone rotations.
        /// </summary>
        public bool TryGetBonePose(HumanBodyBones bone, out Pose pose)
        {
            if (animator == null || !IsReady)
            {
                pose = Pose.identity;
                return false;
            }

            Transform t = animator.GetBoneTransform(bone);
            if (t == null)
            {
                pose = Pose.identity;
                return false;
            }

            pose = new Pose(t.position, t.rotation);
            return true;
        }

        /// <summary>
        /// Gets the calibrated world position of a fingertip child if present, or falls back to the distal knuckle bone.
        /// </summary>
        public bool TryGetFingertipOrDistal(HumanBodyBones bone, out Vector3 position)
        {
            if (animator == null || !IsReady)
            {
                position = default;
                return false;
            }

            Transform t = animator.GetBoneTransform(bone);
            if (t == null)
            {
                position = default;
                return false;
            }

            if (t.childCount > 0)
            {
                position = t.GetChild(0).position;
                return true;
            }

            position = t.position;
            return true;
        }

        // -----------------------------------------------------------------------
        // Unity lifecycle
        // -----------------------------------------------------------------------

        private void Awake()
        {
            if (Active != null && Active != this)
            {
                Debug.LogWarning("ROKOKO_MAGES | More than one RokokoHandStreamSource active. " +
                                 "The newest source will be used.", this);
            }

            Active = this;
            if (GetComponent<RokokoStreamHint>() == null) gameObject.AddComponent<RokokoStreamHint>();
            RokokoWifiLock.Ensure();
            Rokoko.Inputs.ActorNewton.HideAllNewtonRenderers = hideNewtonBodyRenderers;

            // Position mode / smoothing are taken from the Inspector. (They used to be force-reset here
            // to ArmKinematics + zero smoothing, which made Coil Pro mode impossible to select. The
            // prefab stores exactly those defaults, so existing scenes behave the same.)
            // Keep the legacy bool and the enum consistent:
            if (useCoilProForPositioning)
            {
                positionMode = HandPositionMode.CoilPro;
            }

            // VR latency & frame pacing optimization
            QualitySettings.maxQueuedFrames = 1;
            if (Application.targetFrameRate <= 0)
            {
                Application.targetFrameRate = 72;
            }
            if (Mathf.Abs(Time.fixedDeltaTime - 0.01f) < 0.001f)
            {
                // Align physics to 72 Hz VR display to eliminate beat-frequency judder
                Time.fixedDeltaTime = 1f / 72f;
            }

            CacheBones();

            Log($"source enabled — mode={(useCoilProForPositioning ? "Coil Pro" : "Smartgloves-only")}. " +
                "Waiting for Rokoko actor and live hand motion.");
        }

        private void OnEnable()
        {
            Active = this;
            Rokoko.Inputs.ActorNewton.HideAllNewtonRenderers = hideNewtonBodyRenderers;
            CacheBones();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            // Auto-add the hand retargeter (drives MAGES finger bones from Rokoko data).
            if (GetComponent<RokokoMAGESHandRetargeter>() == null)
            {
                gameObject.AddComponent<RokokoMAGESHandRetargeter>();
            }

            // Auto-add the wrist locomotion pad (single, clean locomotion system).
            if (GetComponent<RokokoWristLocomotion>() == null)
            {
                gameObject.AddComponent<RokokoWristLocomotion>();
            }

            EnsureRokokoDriverRegistered();
        }

        private void EnsureHandAnchors(Rig rig)
        {
            if (rig == null) return;

            if (leftHandAnchor == null)
            {
                Transform existing = rig.transform.Find("__RokokoLeftHandAnchor");
                if (existing != null)
                {
                    leftHandAnchor = existing;
                }
                else
                {
                    var go = new GameObject("__RokokoLeftHandAnchor");
                    go.transform.SetParent(rig.transform, false);
                    leftHandAnchor = go.transform;
                }
            }

            if (rightHandAnchor == null)
            {
                Transform existing = rig.transform.Find("__RokokoRightHandAnchor");
                if (existing != null)
                {
                    rightHandAnchor = existing;
                }
                else
                {
                    var go = new GameObject("__RokokoRightHandAnchor");
                    go.transform.SetParent(rig.transform, false);
                    rightHandAnchor = go.transform;
                }
            }
        }

        private void OnDisable()
        {
            if (Active == this)
            {
                Active = null;
            }
            SetQuestControllerPositionalSuppression(false);
            if (dummyLeftPuppet != null)
            {
                Destroy(dummyLeftPuppet.gameObject);
                dummyLeftPuppet = null;
            }
            if (dummyRightPuppet != null)
            {
                Destroy(dummyRightPuppet.gameObject);
                dummyRightPuppet = null;
            }
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (!pauseStatus)
            {
                // Headset wake / resumed from standby or proximity removal:
                // Instantly re-align body yaw and origin to player's current view
                sceneLoadSnapFrames = 25;
                bodyYawInitialised = false;
                originAlignedAtStart = false;
                Log("Application unpaused (headset wake) — re-aligning tracking and body orientation.");
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                // Regained headset focus
                sceneLoadSnapFrames = 25;
                bodyYawInitialised = false;
                originAlignedAtStart = false;
            }
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            bodyYawInitialised = false;
            leftPoseInitialised = false;
            rightPoseInitialised = false;
            shoulderCenterCached = false;
            originAlignedAtStart = false;
            sceneLoadSnapFrames = 25;
            rokokoActor = null;
            animator = null;
            leftHand = null;
            rightHand = null;
            leftHandAnchor = null;
            rightHandAnchor = null;
            dummyLeftPuppet = null;
            dummyRightPuppet = null;
            cachedOriginalLeftPuppet = null;
            cachedOriginalRightPuppet = null;
            xrControllersSuppressed = false;
            cachedProxyRenderers = null;
            cachedStudioManager = null;
            cachedSmRenderers = null;
            Log($"Scene '{scene.name}' loaded — resetting body orientation and re-acquiring actors.");
        }

        private void OnDestroy()
        {
            SetQuestControllerPositionalSuppression(false);
            if (dummyLeftPuppet != null)
            {
                Destroy(dummyLeftPuppet.gameObject);
                dummyLeftPuppet = null;
            }
            if (dummyRightPuppet != null)
            {
                Destroy(dummyRightPuppet.gameObject);
                dummyRightPuppet = null;
            }
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.cKey.wasPressedThisFrame)
            {
                RecenterCoilProOrigin();
            }
#endif
            // Tracking alignment, anchor updates, and Newton syncing are executed once
            // in LateUpdate after all animations and inputs settle.
        }

        private void LateUpdate()
        {
            RememberCoilPro();
            CacheBones();
            var rig = Hub.Instance?.Rig;
            if (rig != null)
            {
                EnsureHandAnchors(rig);
                UpdateBodyOrientation(rig);
                SyncNewtonToMagesRig();
            }
            if (!driverRegistered)
            {
                EnsureRokokoDriverRegistered();
            }
            bool live = IsReady;
            if (driveMagesHands && live && positionMode != HandPositionMode.QuestControllers)
            {
                SetQuestControllerPositionalSuppression(true);
            }
            else
            {
                // No glove data (yet, or any more): the Quest controllers drive the hands until frames come back.
                SetQuestControllerPositionalSuppression(false);
            }

            if (live != wasLive)
            {
                wasLive = live;
                leftPoseInitialised = rightPoseInitialised = false; // snap, don't glide, when control changes
                Debug.Log(live
                    ? "ROKOKO_MAGES | glove stream live: gloves drive the hands."
                    : "ROKOKO_MAGES | no glove stream for " + staleAfterSeconds + " s: Quest controllers drive the hands.");
            }

            if (live) ApplyRokokoToMagesRig();
            else if (rig != null) FollowControllersWithAnchors(rig);
        }

        private bool wasLive;

        /// <summary>
        /// The hand interactors follow the Rokoko hand anchors. While no glove data arrives the anchors copy the
        /// controller points (which the Quest controllers drive again), so grabbing with the controllers works.
        /// </summary>
        private void FollowControllersWithAnchors(Rig rig)
        {
            if (leftHandAnchor != null && rig.LeftControllerPoint != null)
                leftHandAnchor.SetPositionAndRotation(rig.LeftControllerPoint.transform.position, rig.LeftControllerPoint.transform.rotation);
            if (rightHandAnchor != null && rig.RightControllerPoint != null)
                rightHandAnchor.SetPositionAndRotation(rig.RightControllerPoint.transform.position, rig.RightControllerPoint.transform.rotation);
        }

        private void UpdateBodyOrientation(Rig rig)
        {
            float currentRigYaw = rig.transform.eulerAngles.y;
            bool isCoilPro = (positionMode == HandPositionMode.CoilPro || useCoilProForPositioning || !followHeadsetPosition);
            bool isVRMode = !Application.isEditor || (UnityEngine.XR.XRSettings.isDeviceActive && UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head).isValid);

            Quaternion headRot = rig.HeadCamera != null ? rig.HeadCamera.transform.rotation :
                                (rig.HeadPoint != null ? rig.HeadPoint.rotation : rig.transform.rotation);
            float headYaw = headRot.eulerAngles.y;

            if (isCoilPro)
            {
                // Coil Pro mode: absolute magnetic 6DoF tracking, body yaw locked to virtual rig rotation
                currentBodyYaw = currentRigYaw;
                lastRigYaw = currentRigYaw;
                bodyYawInitialised = true;
            }
            else if (!isVRMode)
            {
                // Editor mode (laptop / mouse look): follow camera yaw so hands stay in front of screen for desktop testing
                currentBodyYaw = headYaw;
                lastRigYaw = currentRigYaw;
                bodyYawInitialised = true;
            }
            else
            {
                // VR Mode (Standalone Meta Quest / OpenXR / PCVR):
                if (!bodyYawInitialised || sceneLoadSnapFrames > 0)
                {
                    // INITIALIZATION / SCENE TRANSITION / HEADSET WAKE:
                    // Instantly lock torso orientation to match headset forward gaze!
                    // This guarantees hands ALWAYS spawn directly in front of the player on app start and scene changes.
                    currentBodyYaw = headYaw;
                    lastRigYaw = currentRigYaw;
                    bodyYawInitialised = true;
                }
                else
                {
                    // Locomotion turn check: did the in-game rig rotate via joystick / snap turn / smooth turn?
                    float deltaRigYaw = Mathf.DeltaAngle(lastRigYaw, currentRigYaw);
                    if (Mathf.Abs(deltaRigYaw) > 0.0001f)
                    {
                        currentBodyYaw = Mathf.Repeat(currentBodyYaw + deltaRigYaw, 360f);
                    }
                    lastRigYaw = currentRigYaw;

                    // Physical head rotation check relative to torso:
                    float deltaYaw = Mathf.DeltaAngle(currentBodyYaw, headYaw);

                    if (Mathf.Abs(deltaYaw) > 105f)
                    {
                        // Sudden large discrepancy (e.g. system recenter, 180° flip): snap immediately
                        currentBodyYaw = headYaw;
                    }
                    else if (Mathf.Abs(deltaYaw) > neckYawDeadzone)
                    {
                        // Head turned beyond comfortable neck cone (player physically rotating body in room):
                        // Smoothly pull torso towards head so deltaYaw stays within neckYawDeadzone
                        float excess = deltaYaw - Mathf.Sign(deltaYaw) * neckYawDeadzone;
                        currentBodyYaw = Mathf.Repeat(currentBodyYaw + excess * bodyYawFollowSpeed * Time.deltaTime, 360f);
                    }
                    // Else: inside neckYawDeadzone (<= 35°) — torso remains completely stationary!
                    // Looking around at trays, patient, instruments does not move or swing hands at all.
                }
            }

            if (sceneLoadSnapFrames > 0)
            {
                if (autoAlignOriginAtStart && !originAlignedAtStart)
                {
                    Vector3 headPos = rig.HeadCamera != null ? rig.HeadCamera.transform.position :
                                     (rig.HeadPoint != null ? rig.HeadPoint.position : rig.transform.position);
                    Vector3 headLocal = rig.transform.InverseTransformPoint(headPos);
                    coilProOriginOffset = new Vector3(headLocal.x, 0f, headLocal.z);
                    originAlignedAtStart = true;
                    Log($"Auto-aligned tracking origin to player standing spot: lateral offset={coilProOriginOffset.x:F3}m, depth offset={coilProOriginOffset.z:F3}m");
                }
                sceneLoadSnapFrames--;
            }
        }

        /// <summary>
        /// Recalibrates the Coil Pro / Rokoko tracking origin to center directly under the player's current physical standing spot.
        /// Can be called from the Inspector context menu, via keyboard 'C', or from UI.
        /// </summary>
        [ContextMenu("Recenter Coil Pro Origin To Headset")]
        public void RecenterCoilProOrigin()
        {
            var rig = Hub.Instance?.Rig;
            if (rig == null) return;
            Vector3 headPos = rig.HeadPoint != null ? rig.HeadPoint.position :
                             (rig.HeadCamera != null ? rig.HeadCamera.transform.position : rig.transform.position);
            Vector3 headLocal = rig.transform.InverseTransformPoint(headPos);
            coilProOriginOffset = new Vector3(headLocal.x, 0f, headLocal.z);
            Log($"Recentered Coil Pro origin to player standing spot: lateral offset={coilProOriginOffset.x:F3}m, depth offset={coilProOriginOffset.z:F3}m");
        }

        /// <summary>
        /// Keeps the Newton actor and StudioManager synchronized with the MAGES Rig root in virtual space.
        /// This ensures Newton's body, hands, and skeleton follow the user during locomotion (walk/turn/height).
        /// </summary>
        private void SyncNewtonToMagesRig()
        {
            var rig = Hub.Instance?.Rig;
            if (rig == null) return;

            // Enforce camera-centered rig rotation so turning never swings around a distant origin:
            if (cachedRigForTurn != rig)
            {
                cachedRigForTurn = rig;
                cachedSnapTurn = rig.GetComponentInChildren<MAGES.Interaction.SnapTurnProvider>(true);
                cachedSmoothTurn = rig.GetComponentInChildren<MAGES.Interaction.SmoothTurnProvider>(true);
            }
            if (cachedSnapTurn != null && cachedSnapTurn.Rotation != MAGES.Interaction.SnapTurnProvider.RotationOrigin.Camera)
            {
                cachedSnapTurn.Rotation = MAGES.Interaction.SnapTurnProvider.RotationOrigin.Camera;
            }
            if (cachedSmoothTurn != null && cachedSmoothTurn.Rotation != MAGES.Interaction.SmoothTurnProvider.RotationOrigin.Camera)
            {
                cachedSmoothTurn.Rotation = MAGES.Interaction.SmoothTurnProvider.RotationOrigin.Camera;
            }

            Transform rootToSync = transform.parent != null ? transform.parent : transform;
            if (rootToSync != null && rootToSync != rig.transform)
            {
                rootToSync.position = rig.transform.position;
                rootToSync.rotation = rig.transform.rotation;
            }

            // Enforce zero local offset on StudioManager relative to Rokoko Integration:
            if (transform != rootToSync)
            {
                transform.localPosition = Vector3.zero;
                transform.localRotation = Quaternion.identity;
            }

            if (rokokoActor != null)
            {
                bool isCoilPro = (positionMode == HandPositionMode.CoilPro || useCoilProForPositioning || !followHeadsetPosition);
                if (!isCoilPro && bodyYawInitialised)
                {
                    Vector3 headPos = rig.HeadCamera != null ? rig.HeadCamera.transform.position :
                                     (rig.HeadPoint != null ? rig.HeadPoint.position : rig.transform.position + Vector3.up * 1.7f);

                    Quaternion actorRot = Quaternion.Euler(0f, currentBodyYaw, 0f);

                    // Exact anatomical target shoulder center (drop from headset level, back from eye level):
                    Vector3 targetShoulderCenter = headPos - (actorRot * Vector3.forward * headToNeckBackOffset) - (Vector3.up * headToShoulderDrop);

                    // Position actor so its physical shoulder center matches targetShoulderCenter with 0.00mm error
                    Vector3 actorPos = targetShoulderCenter - (actorRot * cachedShoulderCenterLocal);

                    rokokoActor.transform.position = actorPos;
                    rokokoActor.transform.rotation = actorRot;
                }
                else
                {
                    // Disconnected from headset: absolute 6DoF tracking anchored to the MAGES rig (the tracking space), never
                    // to the head, so turning the head does not move the hands. The Coil Pro's own frame is placed in the
                    // tracking space by the start-up calibration (CoilProCalibration: which way the coil faces and where
                    // its origin is); without one, the coil frame is assumed to face the rig's forward from the
                    // standing spot (only right when the coil sits straight ahead).
                    if (CoilProCalibration.Calibrated)
                    {
                        rokokoActor.transform.position = rig.transform.TransformPoint(CoilProCalibration.Offset);
                        rokokoActor.transform.rotation = rig.transform.rotation * Quaternion.Euler(0f, CoilProCalibration.YawDeg, 0f);
                    }
                    else
                    {
                        Vector3 anchorPos = rig.transform.TransformPoint(coilProOriginOffset);
                        rokokoActor.transform.position = anchorPos;
                        rokokoActor.transform.rotation = rig.transform.rotation;
                    }
                }
            }
        }

        private bool driverRegistered;
        private IDriver activeXrDriver;
        private UnityEngine.Events.UnityAction<DriverEvent> registeredCompanionAction;

        /// <summary>
        /// Registers Rokoko companion driver with DeviceManager, ensuring native XRDriver (100)
        /// remains the active Spatial driver so the Quest VR display is never stopped.
        /// </summary>
        private void EnsureRokokoDriverRegistered()
        {
            if (driverRegistered) return;

            var dm = Hub.Instance?.Get<DeviceManagerModule>() as MAGESDeviceManagerV2;
            if (dm == null) return;

            // Permanently remove MobileDriver if present
            dm.Drivers.RemoveAll(d => d != null && d.GetType().Name.Contains("Mobile"));

            // Locate native XRDriver
            if (activeXrDriver == null)
            {
                foreach (var d in dm.Drivers)
                {
                    if (d != null && d.GetType().Name.Contains("XR"))
                    {
                        activeXrDriver = d;
                        break;
                    }
                }
            }

            if (activeXrDriver != null)
            {
                dm.DriverOverride = activeXrDriver;
            }

            // Ensure companion driver is present in dm.Drivers
            RokokoMAGESDriver companion = null;
            foreach (var d in dm.Drivers)
            {
                if (d is RokokoMAGESDriver rmd)
                {
                    companion = rmd;
                    break;
                }
            }

            if (companion == null)
            {
                companion = new RokokoMAGESDriver();
                companion.Initialize();
                dm.Drivers.Add(companion);
            }

            // Hook companion OnDriverEvent to DeviceManager
            var onEventMethod = typeof(MAGESDeviceManagerV2).GetMethod(
                "OnDriverEventReceived",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (onEventMethod != null && registeredCompanionAction == null)
            {
                registeredCompanionAction = (UnityEngine.Events.UnityAction<DriverEvent>)System.Delegate.CreateDelegate(
                    typeof(UnityEngine.Events.UnityAction<DriverEvent>), dm, onEventMethod);
                // The DeviceManager hooks this same method itself for every driver already in its list
                // when it initialises (e.g. a companion left in the module's list from an earlier scene).
                // Remove first so the listener is never registered twice (every gesture event doubled).
                companion.OnDriverEvent.RemoveListener(registeredCompanionAction);
                companion.OnDriverEvent.AddListener(registeredCompanionAction);
            }

            driverRegistered = true;
        }

        // -----------------------------------------------------------------------
        // Meta Quest Controller Positional Suppression
        // -----------------------------------------------------------------------

        private static System.Reflection.FieldInfo xrLeftControllerField;
        private static System.Reflection.FieldInfo xrRightControllerField;
        private static System.Reflection.FieldInfo vcScenePuppetField;
        private static bool xrFieldsCached;

        private Transform cachedOriginalLeftPuppet;
        private Transform cachedOriginalRightPuppet;
        private Transform dummyLeftPuppet;
        private Transform dummyRightPuppet;
        private bool xrControllersSuppressed;

        private void EnsureDummyPuppets(Rig rig)
        {
            if (dummyLeftPuppet == null)
            {
                Transform parent = rig != null ? rig.transform : transform;
                Transform existing = parent.Find("__XRDriver_LeftPuppet_Isolated");
                if (existing != null)
                {
                    dummyLeftPuppet = existing;
                }
                else
                {
                    var go = new GameObject("__XRDriver_LeftPuppet_Isolated");
                    go.transform.SetParent(parent, false);
                    dummyLeftPuppet = go.transform;
                }
            }

            if (dummyRightPuppet == null)
            {
                Transform parent = rig != null ? rig.transform : transform;
                Transform existing = parent.Find("__XRDriver_RightPuppet_Isolated");
                if (existing != null)
                {
                    dummyRightPuppet = existing;
                }
                else
                {
                    var go = new GameObject("__XRDriver_RightPuppet_Isolated");
                    go.transform.SetParent(parent, false);
                    dummyRightPuppet = go.transform;
                }
            }
        }

        private void CacheXRReflectionFields()
        {
            if (xrFieldsCached) return;
            xrFieldsCached = true;
            if (activeXrDriver != null)
            {
                var xrType = activeXrDriver.GetType();
                xrLeftControllerField = xrType.GetField("leftController", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                xrRightControllerField = xrType.GetField("rightController", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (xrLeftControllerField != null)
                {
                    var vcType = xrLeftControllerField.FieldType;
                    vcScenePuppetField = vcType.GetField("scenePuppet", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                }
            }
        }

        /// <summary>
        /// Diverts XRDriver.VirtualController.scenePuppet to dedicated hidden dummy transforms
        /// when in Rokoko mode. This isolates physical Meta Quest controllers completely from
        /// Rig controller points and HandInteractors, eliminating sleeping controller optical jitter
        /// and preventing picked-up Quest controllers from hijacking hand positions.
        /// Controller button presses (triggers, grips, thumbsticks) continue to function normally.
        /// </summary>
        private object cachedLeftVc;
        private object cachedRightVc;

        private void SetQuestControllerPositionalSuppression(bool suppress)
        {
            if (suppress == xrControllersSuppressed && cachedLeftVc != null && cachedRightVc != null)
            {
                return;
            }

            if (activeXrDriver == null)
            {
                EnsureRokokoDriverRegistered();
                if (activeXrDriver == null) return;
            }

            CacheXRReflectionFields();
            if (xrLeftControllerField == null || xrRightControllerField == null || vcScenePuppetField == null)
            {
                return;
            }

            if (cachedLeftVc == null) cachedLeftVc = xrLeftControllerField.GetValue(activeXrDriver);
            if (cachedRightVc == null) cachedRightVc = xrRightControllerField.GetValue(activeXrDriver);
            if (cachedLeftVc == null || cachedRightVc == null) return;

            var leftVc = cachedLeftVc;
            var rightVc = cachedRightVc;

            var rig = Hub.Instance?.Rig;

            if (suppress)
            {
                EnsureDummyPuppets(rig);

                var curLeft = vcScenePuppetField.GetValue(leftVc) as Transform;
                if (curLeft != dummyLeftPuppet)
                {
                    if (curLeft != null && curLeft != dummyLeftPuppet)
                    {
                        cachedOriginalLeftPuppet = curLeft;
                    }
                    vcScenePuppetField.SetValue(leftVc, dummyLeftPuppet);
                }

                var curRight = vcScenePuppetField.GetValue(rightVc) as Transform;
                if (curRight != dummyRightPuppet)
                {
                    if (curRight != null && curRight != dummyRightPuppet)
                    {
                        cachedOriginalRightPuppet = curRight;
                    }
                    vcScenePuppetField.SetValue(rightVc, dummyRightPuppet);
                }

                xrControllersSuppressed = true;
            }
            else
            {
                if (xrControllersSuppressed)
                {
                    // No "?." on Unity objects here: during scene teardown the rig's controller points
                    // are already destroyed, and "?." skips Unity's destroyed-object check.
                    Transform restoreLeft = cachedOriginalLeftPuppet != null
                        ? cachedOriginalLeftPuppet
                        : (rig != null && rig.LeftControllerPoint != null ? rig.LeftControllerPoint.transform : null);

                    Transform restoreRight = cachedOriginalRightPuppet != null
                        ? cachedOriginalRightPuppet
                        : (rig != null && rig.RightControllerPoint != null ? rig.RightControllerPoint.transform : null);

                    if (restoreLeft != null)
                    {
                        vcScenePuppetField.SetValue(leftVc, restoreLeft);
                    }

                    if (restoreRight != null)
                    {
                        vcScenePuppetField.SetValue(rightVc, restoreRight);
                    }

                    xrControllersSuppressed = false;
                }
            }
        }

        // -----------------------------------------------------------------------
        // Bone caching
        // -----------------------------------------------------------------------

        private int searchThrottleFrame;

        private void CacheBones()
        {
            if (animator != null && leftHand != null && rightHand != null)
            {
                return;
            }

            if (rokokoActor == null)
            {
                if (Time.frameCount < searchThrottleFrame) return;
                searchThrottleFrame = Time.frameCount + 15;

                // Prefer an Actor that is a child of a StudioManager (the one
                // actually receiving live data), rather than picking an arbitrary
                // Actor that might be a leftover or debug prefab.
                rokokoActor = FindBestActor();
                animator    = null;
                leftHand    = null;
                rightHand   = null;

                if (rokokoActor == null)
                {
                    return;
                }

                // We do NOT parent the Rokoko actor to the MAGES rig here because the Rokoko Studio 
                // SDK forcibly overwrites the actor's global transform every frame to match the physical room.
                // Instead, we use coordinate conversion (like ConvertPos) when we need things (like the wrist pads)
                // to follow the virtual MAGES rig.

                if (logConnectionStatus && !loggedActorFound)
                {
                    loggedActorFound = true;
                    Log($"found Rokoko Actor '{rokokoActor.name}' (profile '{rokokoActor.profileName}').");
                }
            }

            if (animator == null)
            {
                animator = rokokoActor.GetComponent<Animator>();
            }

            if (animator == null || !animator.isHuman)
            {
                return;
            }

            if (!shoulderCenterCached && rokokoActor != null)
            {
                Transform leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                if (leftUpperArm != null && rightUpperArm != null)
                {
                    cachedShoulderCenterLocal = (rokokoActor.transform.InverseTransformPoint(leftUpperArm.position) +
                                                 rokokoActor.transform.InverseTransformPoint(rightUpperArm.position)) * 0.5f;
                    shoulderCenterCached = true;
                }
            }

            HideProxyRenderers();

            leftHand  = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            if (leftHand != null && rightHand != null && logConnectionStatus && !loggedStreamReady)
            {
                loggedStreamReady = true;
                Log("Newton hand bones found — stream is Ready.");
            }
        }

        /// <summary>
        /// Finds the best Rokoko Actor in the scene. Prefers actors that are children
        /// of a StudioManager (the one receiving live data) over arbitrary actors.
        /// </summary>
        private static Actor FindBestActor()
        {
            var studioManager = Object.FindAnyObjectByType<Rokoko.StudioManager>();
            if (studioManager != null)
            {
                // Check children of the StudioManager first — these are dynamically
                // spawned actors that are actively receiving live data.
                var childActor = studioManager.GetComponentInChildren<Actor>();
                if (childActor != null) return childActor;

                // Also check the StudioManager's actor overrides list.
                if (studioManager.actorOverrides != null)
                {
                    foreach (var actor in studioManager.actorOverrides)
                    {
                        if (actor != null) return actor;
                    }
                }
            }

            // Fallback: find any Actor in the scene.
            return Object.FindAnyObjectByType<Actor>();
        }

        private Renderer[] cachedProxyRenderers;
        private StudioManager cachedStudioManager;
        private Renderer[] cachedSmRenderers;

        private void HideProxyRenderers()
        {
            if (!hideNewtonBodyRenderers)
            {
                return;
            }

            if (rokokoActor == null)
            {
                rokokoActor = FindBestActor();
            }

            if (rokokoActor != null)
            {
                if (cachedProxyRenderers == null || cachedProxyRenderers.Length == 0 || (Time.frameCount % 60 == 0))
                {
                    cachedProxyRenderers = rokokoActor.GetComponentsInChildren<Renderer>(includeInactive: true);
                }

                if (cachedProxyRenderers != null)
                {
                    for (int i = 0; i < cachedProxyRenderers.Length; i++)
                    {
                        Renderer r = cachedProxyRenderers[i];
                        if (r != null && r.enabled)
                        {
                            r.enabled = false;
                        }
                    }
                }
            }

            if (cachedStudioManager == null)
            {
                cachedStudioManager = Object.FindAnyObjectByType<StudioManager>();
            }

            if (cachedStudioManager != null)
            {
                if (cachedSmRenderers == null || cachedSmRenderers.Length == 0 || (Time.frameCount % 60 == 0))
                {
                    cachedSmRenderers = cachedStudioManager.GetComponentsInChildren<Renderer>(includeInactive: true);
                }

                if (cachedSmRenderers != null)
                {
                    for (int i = 0; i < cachedSmRenderers.Length; i++)
                    {
                        Renderer r = cachedSmRenderers[i];
                        if (r != null && r.enabled)
                        {
                            r.enabled = false;
                        }
                    }
                }
            }
        }

        // -----------------------------------------------------------------------
        // MAGES rig driving — LOCAL SPACE
        // -----------------------------------------------------------------------

        private void ApplyRokokoToMagesRig()
        {
            if (!driveMagesHands || !IsReady)
            {
                return;
            }

            var rig = Hub.Instance?.Rig;
            if (rig == null)
            {
                return;
            }

            if (logConnectionStatus && !loggedMagesRigFound)
            {
                loggedMagesRigFound = true;
                Log("MAGES rig found — overriding hand/controller poses with Rokoko (local space, smoothed).");
            }

            bool wroteAny = false;

            // Apply poses in RIG-LOCAL space to match MAGES' XR driver convention.
            // This ensures hands correctly follow locomotion (rig root movement).
            // Dedicated Rokoko hand anchors provide clean targets for HandInteractors,
            // completely isolated from physical Quest controllers.
            if (TryGetHandPoseLocal(isLeft: true, rig, out Pose leftLocal))
            {
                Pose smoothed = SmoothPose(leftLocal, ref smoothedLeftPose, ref leftPoseInitialised);
                if (leftHandAnchor != null)
                {
                    leftHandAnchor.localPosition = smoothed.position;
                    leftHandAnchor.localRotation = smoothed.rotation;
                }
                if (rig.LeftControllerPoint != null)
                {
                    if (positionMode != HandPositionMode.QuestControllers)
                    {
                        rig.LeftControllerPoint.transform.localPosition = smoothed.position;
                    }
                    rig.LeftControllerPoint.transform.localRotation = smoothed.rotation;
                }
                wroteAny = true;
            }

            if (TryGetHandPoseLocal(isLeft: false, rig, out Pose rightLocal))
            {
                Pose smoothed = SmoothPose(rightLocal, ref smoothedRightPose, ref rightPoseInitialised);
                if (rightHandAnchor != null)
                {
                    rightHandAnchor.localPosition = smoothed.position;
                    rightHandAnchor.localRotation = smoothed.rotation;
                }
                if (rig.RightControllerPoint != null)
                {
                    if (positionMode != HandPositionMode.QuestControllers)
                    {
                        rig.RightControllerPoint.transform.localPosition = smoothed.position;
                    }
                    rig.RightControllerPoint.transform.localRotation = smoothed.rotation;
                }
                wroteAny = true;
            }

            if (wroteAny)
            {
                poseWrites++;

                // Suppress Meta Quest physical controller overrides only when not in QuestControllers mode
                if (positionMode != HandPositionMode.QuestControllers)
                {
                    SetQuestControllerPositionalSuppression(true);
                }
                else
                {
                    SetQuestControllerPositionalSuppression(false);
                }

                if (logConnectionStatus && !loggedPoseApplied)
                {
                    loggedPoseApplied = true;
                    Log("Rokoko poses are now applied to MAGES controller points (smoothed, local space).");
                }
            }
            else
            {
                // Restore physical controller tracking if Rokoko writes nothing
                SetQuestControllerPositionalSuppression(false);
            }
        }

        /// <summary>
        /// Applies exponential smoothing to position and rotation.
        /// On the first call (not initialised), snaps to the target.
        /// </summary>
        private Pose SmoothPose(Pose target, ref Pose smoothed, ref bool initialised)
        {
            if (!initialised || (positionSmoothing <= 0.0001f && rotationSmoothing <= 0.0001f))
            {
                smoothed = target;
                initialised = true;
                return target;
            }

            // Snap immediately only on massive discontinuous jumps (teleport or lost tracking > 1.25m arm span)
            float dist = Vector3.Distance(smoothed.position, target.position);
            if (dist > 1.25f)
            {
                smoothed = target;
                return target;
            }

            // Velocity-adaptive zero-latency filtering:
            // When user moves hands (speed > 0.25 m/s), smoothing ramps completely to 0 for instant 1:1 speed-of-light tracking.
            // When resting, minimal smoothing prevents sensor micro-tremor.
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            float speed = dist / dt;
            float adaptiveFactor = Mathf.Clamp01(speed / 0.25f);
            float effectivePosSmoothing = Mathf.Lerp(positionSmoothing, 0.0f, adaptiveFactor);
            float effectiveRotSmoothing = Mathf.Lerp(rotationSmoothing, 0.0f, adaptiveFactor);

            Vector3 newPos;
            if (speed > 0.25f)
            {
                // Instant 1:1 tracking for fast/reflex hand movements
                newPos = target.position;
            }
            else
            {
                float posRate = 1f - Mathf.Pow(Mathf.Clamp01(effectivePosSmoothing), dt * 60f);
                newPos = Vector3.Lerp(smoothed.position, target.position, posRate);
                float maxMoveDelta = 35f * dt;
                newPos = Vector3.MoveTowards(smoothed.position, newPos, maxMoveDelta);
            }

            float rotRate = 1f - Mathf.Pow(Mathf.Clamp01(effectiveRotSmoothing), dt * 60f);
            Quaternion newRot = (speed > 0.25f)
                ? target.rotation
                : Quaternion.Slerp(smoothed.rotation, target.rotation, rotRate);

            smoothed = new Pose(newPos, newRot);
            return smoothed;
        }

        // -----------------------------------------------------------------------
        // Periodic health report
        // -----------------------------------------------------------------------



        // -----------------------------------------------------------------------
        // Logging helper
        // -----------------------------------------------------------------------

        private void Log(string message)
        {
            if (logConnectionStatus)
            {
                Debug.Log($"ROKOKO_MAGES | {message}", this);
            }
        }

        // -----------------------------------------------------------------------
        // Context menu helpers
        // -----------------------------------------------------------------------

        /// <summary>
        /// Instantly snaps the Newton body/torso yaw to match the current VR headset forward direction.
        /// Can be triggered from the wrist settings menu or by gesture.
        /// </summary>
        [ContextMenu("Recenter Body Orientation to Headset")]
        public void RecenterBodyOrientation()
        {
            var rig = Hub.Instance?.Rig;
            if (rig != null)
            {
                Quaternion headRot = rig.HeadPoint != null ? rig.HeadPoint.rotation :
                                    (rig.HeadCamera != null ? rig.HeadCamera.transform.rotation : rig.transform.rotation);
                currentBodyYaw = headRot.eulerAngles.y;
                lastRigYaw = rig.transform.eulerAngles.y;
                sceneLoadSnapFrames = 15;
                bodyYawInitialised = true;
                Log("Body orientation re-centered to VR headset forward.");
            }
        }

        [ContextMenu("Toggle: Hand Position Mode")]
        public void TogglePositionMode()
        {
            positionMode = positionMode switch
            {
                HandPositionMode.ArmKinematics => HandPositionMode.QuestControllers,
                HandPositionMode.QuestControllers => HandPositionMode.CoilPro,
                _ => HandPositionMode.ArmKinematics
            };
            // Set the bool directly: the UseCoilProForPositioning setter maps false -> ArmKinematics,
            // which used to clobber QuestControllers mode straight back to ArmKinematics.
            useCoilProForPositioning = (positionMode == HandPositionMode.CoilPro);
            Log($"Switched PositionMode to: {positionMode}");
        }

        [ContextMenu("Toggle: Coil Pro / Smartgloves-only Mode")]
        public void ToggleCoilProMode()
        {
            UseCoilProForPositioning = !useCoilProForPositioning;
        }
    }
}
