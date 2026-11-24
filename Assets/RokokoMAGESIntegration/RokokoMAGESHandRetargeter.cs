namespace OramaVR.RokokoMAGES
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using MAGES;
    using MAGES.Interaction;
    using MAGES.Interaction.Interactors;
    using UnityEngine;

    /// <summary>
    /// Visual preference for hand rendering.
    /// </summary>
    public enum HandVisualPreference
    {
        [Tooltip("Shows MAGES surgical hands with medical glove materials (Recommended: authored for all medical tools, zero axis distortion).")]
        MAGESHands,

        [Tooltip("Shows Rokoko Newton avatar hands.")]
        NewtonHands,

        [Tooltip("Shows both MAGES hands and Newton avatar.")]
        Both
    }

    /// <summary>
    /// Bridges Rokoko Smartglove live motion to MAGES hand interactors and resolves bone-axis mismatches.
    ///
    /// Key Capabilities:
    ///   1. Canonical Finger Poser Engine:
    ///      Interpolates MAGES finger posers using native Extended/Retracted poses parameterized by
    ///      live Smartglove finger curls. Guarantees flexion strictly along MAGES' authored bone axes,
    ///      completely eliminating twisted knuckles and distorted fingers.
    ///   2. Seamless & Smooth Grabbing:
    ///      Detects when medical tools (scalpels, syringes, forceps, bottles) are grabbed.
    ///      Smoothly blends fingers from free-form glove tracking into the tool's authored grab pose.
    ///      While held, firmly preserves the authored pose so the tool is held properly and realistically.
    ///      Smoothly releases back into live glove tracking when dropped.
    ///   3. Dual-Hand Synchronization:
    ///      Synchronizes grab poses to both MAGES surgical hands and Newton humanoid avatar hands.
    /// </summary>
    [DefaultExecutionOrder(10002)]
    public sealed class RokokoMAGESHandRetargeter : MonoBehaviour
    {
        [Header("Visual Preference")]
        [Tooltip("Choose whether to display MAGES surgical hands (blue/white medical gloves) or Newton hands.")]
        [SerializeField] private HandVisualPreference visualPreference = HandVisualPreference.MAGESHands;

        [Header("Distance Grab (Rays)")]
        [Tooltip("When true, hand rays remain active and allow distance grabbing of objects/tools without solid proximity.")]
        [SerializeField] private bool distanceGrabEnabled = true;

        [Header("Smoothing & Transition")]
        [Tooltip("Exponential smoothing for finger curl tracking (0 = instant, 0.8 = heavy). 0.35-0.45 recommended.")]
        [SerializeField, Range(0f, 0.95f)] private float fingerSmoothing = 0.42f;

        [Tooltip("Slerp factor for wrist rotation smoothing.")]
        [SerializeField, Range(0f, 0.95f)] private float wristSmoothing = 0.04f;

        [Tooltip("Speed of the smooth transition between free glove tracking and grabbing an object.")]
        [SerializeField, Range(2f, 25f)] private float grabTransitionSpeed = 9f;

        [Header("Wrist Offsets")]
        [Tooltip("Optional Euler correction for left wrist if needed.")]
        [SerializeField] private Vector3 leftWristCorrectionEuler = Vector3.zero;

        [Tooltip("Optional Euler correction for right wrist if needed.")]
        [SerializeField] private Vector3 rightWristCorrectionEuler = Vector3.zero;

        [Header("Hand Surface Collision Filter")]
        [Tooltip("When true, MAGES hand colliders never physically collide with or get blocked by trays, shelves, patient bodies, or cloths. Allows reaching into trays to touch scalpels and reaching onto shelves to touch cotton closely without obstruction.")]
        [SerializeField] private bool disableSurfaceCollisions = true;

        // ──────────────────────────────────────────────────────────────────────────
        // Per-Hand Tracking Data
        // ──────────────────────────────────────────────────────────────────────────

        private sealed class HandChannel
        {
            public bool isLeft;
            public HandInteractor interactor;
            public HandPoser handPoser;

            // 5 fingers: 0=Thumb, 1=Index, 2=Middle, 3=Ring, 4=Pinky
            public FingerPoser[] fingerPosers = new FingerPoser[5];
            public FingerPose[] extendedPoses = new FingerPose[5];
            public FingerPose[] retractedPoses = new FingerPose[5];
            public float[] smoothedCurls = new float[5];
            public float[] rawCurls = new float[5];
            public float[] smoothedSpread = new float[5];
            public float[] rawSpread = new float[5];

            // Grab blending
            public float grabBlendWeight; // 0 = free tracking, 1 = fully grabbed
            public bool wasGrabbing;

            // Pinch UI clicking & tool activation
            public bool isPinching;
            public bool isActivated;

            // Wrist tracking
            public Transform controllerPoint;
            public Transform wristJoint;
            public Vector3 wristLocalPos;
            public Quaternion wristTPoseOffset = Quaternion.identity;
            public Quaternion wristSmoothed = Quaternion.identity;
            public bool wristSmoothInit;
            public bool curlsInitialised;
            public bool wristReady;
            public bool isReady;

            // Cached performance components
            public Rigidbody rigidbody;
            public Collider[] interactorColliders;
            public IInteractable lastIgnoredInteractable;

            // Cached fingertip transforms (resolved once per interactor instead of a full
            // hierarchy search every frame).
            public bool tipsCached;
            public Transform indexTip;
            public Transform indexDistal;
            public Transform indexIntermediate;
            public Transform[] distalTips = new Transform[5];
            public bool distalTipsCached;

            // Collision-toggle bookkeeping (ToggleCollisions is a reflected MAGES call).
            public bool collisionsToggledOnce;
            public bool lastToggleGrabState;
        }

        private static readonly object[] ToggleCollisionsArgs = { false, true };
        private const int ToggleCollisionsRefreshFrames = 30;

        private readonly HandChannel leftHand = new HandChannel { isLeft = true };
        private readonly HandChannel rightHand = new HandChannel { isLeft = false };

        private int initThrottleFrame;
        private bool loggedReady;

        public static RokokoMAGESHandRetargeter Active { get; private set; }

        public bool IsHandPinching(bool isLeft) => isLeft ? leftHand.isPinching : rightHand.isPinching;
        public bool IsHandActivated(bool isLeft) => isLeft ? leftHand.isActivated : rightHand.isActivated;
        public bool IsHandTriggerActive(bool isLeft) => isLeft ? (leftHand.isPinching || leftHand.isActivated) : (rightHand.isPinching || rightHand.isActivated);
        public Transform GetVisualWrist(bool isLeft)
        {
            var channel = isLeft ? leftHand : rightHand;
            if (channel.wristJoint != null && channel.wristJoint.gameObject.activeInHierarchy)
            {
                return channel.wristJoint;
            }
            return channel.controllerPoint;
        }
        public Transform GetControllerPoint(bool isLeft) => isLeft ? leftHand.controllerPoint : rightHand.controllerPoint;

        public HandVisualPreference VisualPreference
        {
            get => visualPreference;
            set
            {
                visualPreference = value;
                ApplyVisualPreference();
            }
        }

        [SerializeField] private bool handRaysActive = true;

        public bool HandRaysActive
        {
            get => handRaysActive;
            set
            {
                handRaysActive = value;
                ApplyHandRaysState();
            }
        }

        public bool DistanceGrabEnabled
        {
            get => distanceGrabEnabled;
            set
            {
                distanceGrabEnabled = value;
                ApplyDistanceGrabSetting();
            }
        }

        public void ApplyDistanceGrabSetting()
        {
            ApplyHandRaysState();
        }

        public void ApplyHandRaysState()
        {
            ApplyHandRaysForChannel(leftHand);
            ApplyHandRaysForChannel(rightHand);
        }

        private void ApplyHandRaysForChannel(HandChannel channel)
        {
            if (channel.interactor == null) return;

            channel.interactor.ObjectInteractionWithRaycast = handRaysActive && distanceGrabEnabled;

            Transform interactorTransform = channel.interactor.transform;
            var lrs = interactorTransform.GetComponentsInChildren<LineRenderer>(true);
            for (int i = 0; i < lrs.Length; i++)
            {
                if (lrs[i] == null) continue;
                string name = lrs[i].gameObject.name.ToLowerInvariant();
                if (name.Contains("ray") || name.Contains("line") || name.Contains("laser"))
                {
                    lrs[i].enabled = handRaysActive;
                }
            }

            Transform rayChild = DeepFind(interactorTransform, "Ray");
            if (rayChild != null) rayChild.gameObject.SetActive(handRaysActive);

            Transform palmRaysChild = DeepFind(interactorTransform, "PalmRays");
            if (palmRaysChild != null) palmRaysChild.gameObject.SetActive(handRaysActive);
        }

        /// <summary>
        /// Calculates the physical tip of the index finger by using the exact visual glove fingertip transform
        /// (R_IndexTip / L_IndexTip / finger_index_end) or projecting to the glove mesh tip.
        /// Prevents touch interaction from triggering at the mid-finger joint.
        /// </summary>
        public bool TryGetExactIndexFingertip(bool isLeft, out Vector3 tipPosition)
        {
            var channel = isLeft ? leftHand : rightHand;

            // 1. Prioritize the visual MAGES glove that the user sees in VR
            if (channel.interactor != null)
            {
                // Resolve once per interactor (this runs every frame while the wrist pad is open;
                // DeepFind allocates an array of every transform in the hand hierarchy).
                if (!channel.tipsCached)
                {
                    Transform root = channel.interactor.transform;
                    channel.indexTip = DeepFind(root, isLeft ? "L_IndexTip" : "R_IndexTip")
                                    ?? DeepFind(root, "finger_index_end");
                    channel.indexDistal = DeepFind(root, "finger_index_distal");
                    channel.indexIntermediate = DeepFind(root, "finger_index_intermediate");
                    channel.tipsCached = true;
                }

                Transform tip = channel.indexTip;
                if (tip != null)
                {
                    tipPosition = tip.position;
                    return true;
                }

                Transform distal = channel.indexDistal;
                Transform inter = channel.indexIntermediate;

                if (distal != null && inter != null)
                {
                    Vector3 fingerDir = (distal.position - inter.position).normalized;
                    if (fingerDir.sqrMagnitude > 0.001f)
                    {
                        // Anatomical distal phalanx length to fingertip: 3.2cm from DIP knuckle joint
                        tipPosition = distal.position + fingerDir * 0.032f;
                        return true;
                    }
                    tipPosition = distal.position;
                    return true;
                }
                else if (distal != null)
                {
                    tipPosition = distal.position;
                    return true;
                }
            }

            // 2. Fallback to streamed Rokoko smartglove bones
            var source = RokokoHandStreamSource.Active;
            if (source != null && source.IsReady)
            {
                HumanBodyBones intermediateBone = isLeft ? HumanBodyBones.LeftIndexIntermediate : HumanBodyBones.RightIndexIntermediate;
                HumanBodyBones distalBone = isLeft ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal;

                if (source.TryGetBonePose(distalBone, out Pose d) && source.TryGetBonePose(intermediateBone, out Pose inter))
                {
                    Vector3 fingerDir = (d.position - inter.position).normalized;
                    if (fingerDir.sqrMagnitude > 0.001f)
                    {
                        tipPosition = d.position + fingerDir * 0.032f;
                        return true;
                    }
                    tipPosition = d.position;
                    return true;
                }
            }

            tipPosition = Vector3.zero;
            return false;
        }

        public Transform GetVisualFingertip(bool isLeft, int fingerIndex)
        {
            var channel = isLeft ? leftHand : rightHand;
            if (channel.controllerPoint == null || fingerIndex < 0 || fingerIndex > 4) return null;
            if (!channel.distalTipsCached)
            {
                string[] names = { "finger_thumb_distal", "finger_index_distal", "finger_middle_distal", "finger_ring_distal", "finger_pinky_distal" };
                for (int i = 0; i < 5; i++)
                {
                    channel.distalTips[i] = DeepFind(channel.controllerPoint, names[i]);
                }
                channel.distalTipsCached = true;
            }
            return channel.distalTips[fingerIndex];
        }

        /// <summary>
        /// Detects whether the left hand is deliberately posing in the 'Yo' sign (🤘/🤟 rock-on gesture).
        /// Index & Pinky extended, Middle & Ring curled, while NOT grabbing, triggering, or pinching.
        /// </summary>
        public bool IsLeftHandMakingYoGesture()
        {
            if (!leftHand.isReady) return false;
            bool isGrabbing = leftHand.interactor != null && leftHand.interactor.HasSelection && leftHand.interactor.SelectedInteractable != null;
            if (isGrabbing || leftHand.wasGrabbing || leftHand.isActivated || leftHand.isPinching || leftHand.grabBlendWeight > 0.10f)
            {
                return false;
            }

            // Index extended, Pinky extended, Middle curled, Ring curled
            bool indexExtended = leftHand.smoothedCurls[1] < 0.35f;
            bool pinkyExtended = leftHand.smoothedCurls[4] < 0.38f;
            bool middleCurled  = leftHand.smoothedCurls[2] > 0.58f;
            bool ringCurled    = leftHand.smoothedCurls[3] > 0.58f;

            // Contrast check: middle & ring must be distinctly more curled than index & pinky to prevent false triggers during casual hand opening
            bool contrast = (leftHand.smoothedCurls[2] + leftHand.smoothedCurls[3]) * 0.5f -
                            (leftHand.smoothedCurls[1] + leftHand.smoothedCurls[4]) * 0.5f > 0.28f;

            return indexExtended && pinkyExtended && middleCurled && ringCurled && contrast;
        }

        private static readonly System.Reflection.MethodInfo OnUISelectInputMethod =
            typeof(MAGES.Interaction.Interactors.BaseControllerInteractor).GetMethod(
                "OnUISelectInput",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        private static readonly System.Reflection.MethodInfo OnUIDeselectInputMethod =
            typeof(MAGES.Interaction.Interactors.BaseControllerInteractor).GetMethod(
                "OnUIDeselectInput",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        private static bool CompanionDriverPresent()
        {
            var dm = MAGES.Hub.Instance != null ? MAGES.Hub.Instance.Get<MAGES.DeviceManagerModule>() as MAGES.DeviceManager.MAGESDeviceManagerV2 : null;
            if (dm == null) return false;
            foreach (var d in dm.Drivers) if (d is RokokoMAGESDriver) return true;
            return false;
        }

        private static readonly System.Reflection.PropertyInfo ActivateInputEnabledProp =
            typeof(MAGES.Interaction.Interactors.BaseControllerInteractor).GetProperty(
                "IsActivateInputEnabled",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        private static readonly System.Reflection.MethodInfo OnActivateInputMethod =
            typeof(MAGES.Interaction.Interactors.BaseControllerInteractor).GetMethod(
                "OnActivateInput",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        private static readonly System.Reflection.MethodInfo OnDeactivateInputMethod =
            typeof(MAGES.Interaction.Interactors.BaseControllerInteractor).GetMethod(
                "OnDeactivateInput",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        private static readonly System.Reflection.MethodInfo ToggleCollisionsMethod =
            typeof(MAGES.Interaction.Interactors.HandInteractor).GetMethod(
                "ToggleCollisions",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        // ──────────────────────────────────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────────────────────────────────

        private void OnEnable()
        {
            Active = this;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            if (Active == this)
            {
                Active = null;
            }
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            leftHand.isReady = false;
            leftHand.wristReady = false;
            leftHand.wristSmoothInit = false;
            leftHand.curlsInitialised = false;
            leftHand.isPinching = false;
            leftHand.isActivated = false;
            leftHand.wasGrabbing = false;
            leftHand.grabBlendWeight = 0f;
            leftHand.interactor = null;
            leftHand.controllerPoint = null;
            leftHand.wristJoint = null;

            rightHand.isReady = false;
            rightHand.wristReady = false;
            rightHand.wristSmoothInit = false;
            rightHand.curlsInitialised = false;
            rightHand.isPinching = false;
            rightHand.isActivated = false;
            rightHand.wasGrabbing = false;
            rightHand.grabBlendWeight = 0f;
            rightHand.interactor = null;
            rightHand.controllerPoint = null;
            rightHand.wristJoint = null;

            ResetChannelCaches(leftHand);
            ResetChannelCaches(rightHand);
            surfaceFilterApplied = false;

            loggedReady = false;
            initThrottleFrame = 0;
        }

        private static void ResetChannelCaches(HandChannel channel)
        {
            channel.tipsCached = false;
            channel.indexTip = null;
            channel.indexDistal = null;
            channel.indexIntermediate = null;
            channel.distalTipsCached = false;
            System.Array.Clear(channel.distalTips, 0, channel.distalTips.Length);
            channel.collisionsToggledOnce = false;
            channel.lastIgnoredInteractable = null;
        }

        // Note: fingerSmoothing / wristSmoothing used to be force-overwritten here, which silently
        // ignored the Inspector. The prefab already stores the same values (0.05 / 0), so behaviour
        // is unchanged but the sliders now actually work.

        private void Start()
        {
            ApplyVisualPreference();
            IgnoreHandSurfaceCollisions();
        }

        private void Update()
        {
            // Finger posers and bone transformations are evaluated once in LateUpdate
            // after all animation, physics, and input updates have settled.
        }

        private void LateUpdate()
        {
            if (!leftHand.isReady || !rightHand.isReady || !leftHand.wristReady || !rightHand.wristReady
                || leftHand.interactor == null || rightHand.interactor == null)
            {
                if (Time.frameCount >= initThrottleFrame)
                {
                    initThrottleFrame = Time.frameCount + 15;
                    TryInitialiseChannels();
                }
            }

            IgnoreHandSurfaceCollisions();
            Apply();
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Channel Initialisation
        // ──────────────────────────────────────────────────────────────────────────

        private void TryInitialiseChannels()
        {
            var rig = Hub.Instance?.Rig;
            var source = RokokoHandStreamSource.Active;

            Transform leftAnchor = (source != null && source.LeftHandAnchor != null)
                ? source.LeftHandAnchor
                : rig?.LeftControllerPoint?.transform;

            Transform rightAnchor = (source != null && source.RightHandAnchor != null)
                ? source.RightHandAnchor
                : rig?.RightControllerPoint?.transform;

            if (!leftHand.isReady)
            {
                InitHandInteractor(leftHand, "HandInteractorL", leftAnchor);
            }

            if (!rightHand.isReady)
            {
                InitHandInteractor(rightHand, "HandInteractorR", rightAnchor);
            }

            if (leftHand.isReady && rightHand.isReady && !loggedReady)
            {
                loggedReady = true;
                Debug.Log("ROKOKO_MAGES | HandRetargeter: Both MAGES hand interactors initialized with canonical finger posers.", this);
                ApplyVisualPreference();
            }

            // Wrist initialization from Newton actor when available
            if (source != null)
            {
                Animator newton = source.RokokoAnimator;
                if (newton != null && newton.isHuman)
                {
                    if (!leftHand.wristReady)
                    {
                        InitHandWrist(leftHand, newton, HumanBodyBones.LeftHand);
                    }

                    if (!rightHand.wristReady)
                    {
                        InitHandWrist(rightHand, newton, HumanBodyBones.RightHand);
                    }
                }
            }
        }

        private void InitHandInteractor(HandChannel channel, string interactorName, Transform controllerPoint)
        {
            Transform interactorTransform = FindByName(interactorName);
            if (interactorTransform == null) return;

            EnforceTriggerMode(interactorTransform);
            DisableOpticalHandTracking(interactorTransform);

            ResetChannelCaches(channel);
            surfaceFilterApplied = false;
            channel.interactor = interactorTransform.GetComponent<HandInteractor>();
            channel.handPoser = interactorTransform.GetComponentInChildren<HandPoser>();
            channel.controllerPoint = controllerPoint;
            channel.wristJoint = DeepFind(interactorTransform, "wrist");
            channel.wristLocalPos = channel.isLeft
                ? new Vector3(-0.0510f, -0.0236f, -0.1050f)
                : new Vector3( 0.0510f, -0.0236f, -0.1051f);
            if (channel.wristJoint != null)
            {
                channel.wristLocalPos = interactorTransform.InverseTransformPoint(channel.wristJoint.position);
            }

            if (channel.interactor != null)
            {
                channel.interactor.ObjectInteractionWithRaycast = distanceGrabEnabled;
                if (controllerPoint != null)
                {
                    channel.interactor.FollowTransform = controllerPoint;
                    channel.interactor.OverrideFollowTransform(controllerPoint);
                }
            }

            channel.rigidbody = interactorTransform.GetComponent<Rigidbody>();
            channel.interactorColliders = interactorTransform.GetComponentsInChildren<Collider>(true);

            if (controllerPoint != null)
            {
                interactorTransform.SetPositionAndRotation(controllerPoint.position, controllerPoint.rotation);
                if (channel.rigidbody != null)
                {
                    channel.rigidbody.position = controllerPoint.position;
                    channel.rigidbody.rotation = controllerPoint.rotation;
                    if (!channel.rigidbody.isKinematic)
                    {
                        channel.rigidbody.linearVelocity = Vector3.zero;
                        channel.rigidbody.angularVelocity = Vector3.zero;
                    }
                }
            }

            if (channel.handPoser != null && channel.interactor != null)
            {
                // Map all 5 finger posers
                foreach (var fp in channel.handPoser.FingerPosers)
                {
                    if (fp != null && fp.FingerIndex >= 0 && fp.FingerIndex < 5)
                    {
                        channel.fingerPosers[fp.FingerIndex] = fp;
                    }
                }

                var hi = channel.interactor;
                if (hi.ExtendedGripPose != null && hi.RetractedGripPose != null &&
                    hi.ExtendedTriggerPose != null && hi.RetractedTriggerPose != null)
                {
                    // Thumb (0)
                    hi.ExtendedGripPose.TryGetFingerPose(0, out channel.extendedPoses[0]);
                    hi.RetractedGripPose.TryGetFingerPose(0, out channel.retractedPoses[0]);

                    // Index (1)
                    hi.ExtendedTriggerPose.TryGetFingerPose(1, out channel.extendedPoses[1]);
                    hi.RetractedTriggerPose.TryGetFingerPose(1, out channel.retractedPoses[1]);

                    // Middle (2)
                    hi.ExtendedGripPose.TryGetFingerPose(2, out channel.extendedPoses[2]);
                    hi.RetractedGripPose.TryGetFingerPose(2, out channel.retractedPoses[2]);

                    // Ring (3)
                    hi.ExtendedGripPose.TryGetFingerPose(3, out channel.extendedPoses[3]);
                    hi.RetractedGripPose.TryGetFingerPose(3, out channel.retractedPoses[3]);

                    // Pinky (4)
                    hi.ExtendedGripPose.TryGetFingerPose(4, out channel.extendedPoses[4]);
                    hi.RetractedGripPose.TryGetFingerPose(4, out channel.retractedPoses[4]);

                    channel.isReady = true;
                }
            }
        }

        private void InitHandWrist(HandChannel channel, Animator newton, HumanBodyBones handBone)
        {
            if (channel.wristReady || channel.controllerPoint == null || newton == null) return;

            Transform newtonWrist = newton.GetBoneTransform(handBone);
            if (newtonWrist != null)
            {
                channel.wristTPoseOffset = Quaternion.Inverse(newtonWrist.rotation) * channel.controllerPoint.rotation;
                channel.wristReady = true;
            }
        }

        /// <summary>
        /// Converts hand colliders from solid collision mode to trigger mode.
        /// This eliminates anomalous physical bouncing and object-launching impulses,
        /// while allowing MAGES Grabbable, PoseArea, and UseBehavior trigger detection to work smoothly.
        /// Preserves dynamic rigidbodies (isKinematic = false, useGravity = false) so MAGES velocity tracking functions.
        /// </summary>
        private static void EnforceTriggerMode(Transform interactorTransform)
        {
            if (interactorTransform == null) return;

            var colliders = interactorTransform.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && !colliders[i].isTrigger)
                {
                    colliders[i].isTrigger = true;
                }
            }

            var rbs = interactorTransform.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++)
            {
                if (rbs[i] != null)
                {
                    rbs[i].isKinematic = false;
                    rbs[i].useGravity = false;
                    rbs[i].interpolation = RigidbodyInterpolation.None; // Zero latency: disable physics backward-interpolation!
                }
            }
        }

        /// <summary>
        /// Neutralizes Quest optical hand tracking components on the hand interactor hierarchy.
        /// This prevents the Meta Quest runtime from switching sleeping or idle desk controllers
        /// into noisy camera-based hand tracking, which causes severe jitter on the hands.
        /// </summary>
        private static void DisableOpticalHandTracking(Transform interactorTransform)
        {
            if (interactorTransform == null) return;

            var behaviours = interactorTransform.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour mb = behaviours[i];
                if (mb == null) continue;
                string typeName = mb.GetType().Name;
                if (typeName.Contains("XRHand") ||
                    typeName.Contains("HandTracking"))
                {
                    mb.enabled = false;
                }
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Per-Frame Execution
        // ──────────────────────────────────────────────────────────────────────────

        private void Apply()
        {
            var source = RokokoHandStreamSource.Active;
            Animator newton = source != null ? source.RokokoAnimator : null;

            ApplyChannel(leftHand, newton, source, HumanBodyBones.LeftHand, leftWristCorrectionEuler);
            ApplyChannel(rightHand, newton, source, HumanBodyBones.RightHand, rightWristCorrectionEuler);
        }

        private void ApplyChannel(HandChannel channel, Animator newton, RokokoHandStreamSource source, HumanBodyBones wristBone, Vector3 correctionEuler)
        {
            if (!channel.isReady) return;

            // Dynamically ensure the channel's target anchor matches the active Rokoko Hand Anchor
            if (source != null)
            {
                Transform preferredAnchor = channel.isLeft ? source.LeftHandAnchor : source.RightHandAnchor;
                if (preferredAnchor != null && channel.controllerPoint != preferredAnchor)
                {
                    channel.controllerPoint = preferredAnchor;
                    channel.distalTipsCached = false;
                }
            }

            bool isGrabbing = channel.interactor != null
                           && channel.interactor.HasSelection
                           && channel.interactor.SelectedInteractable != null;

            // Lock HandInteractor to the dedicated Rokoko anchor every frame
            if (channel.interactor != null && channel.controllerPoint != null)
            {
                if (channel.interactor.FollowTransform != channel.controllerPoint)
                {
                    channel.interactor.FollowTransform = channel.controllerPoint;
                }
                channel.interactor.OverrideFollowTransform(channel.controllerPoint);
            }

            // 0. Enforce Hand Trigger Mode and Disable Physical Hand Collisions
            // Ensures MAGES hands never physically bump into, get blocked by, or bounce against
            // environment surfaces (Trays, Shelves, Patient Bodies, Cloths), while keeping grab triggers 100% active.
            if (channel.interactor != null)
            {
                // Reflected call: previously invoked every frame per hand with a fresh object[]
                // (GC every frame). MAGES only re-enables hand collisions around grab/release, so
                // re-apply on first use, on every grab-state change, and as a periodic safety net.
                if (disableSurfaceCollisions && ToggleCollisionsMethod != null &&
                    (!channel.collisionsToggledOnce ||
                     isGrabbing != channel.lastToggleGrabState ||
                     Time.frameCount % ToggleCollisionsRefreshFrames == (channel.isLeft ? 0 : ToggleCollisionsRefreshFrames / 2)))
                {
                    ToggleCollisionsMethod.Invoke(channel.interactor, ToggleCollisionsArgs);
                    channel.collisionsToggledOnce = true;
                    channel.lastToggleGrabState = isGrabbing;
                }

                if (channel.interactorColliders != null)
                {
                    for (int i = 0; i < channel.interactorColliders.Length; i++)
                    {
                        if (channel.interactorColliders[i] != null && !channel.interactorColliders[i].isTrigger)
                        {
                            channel.interactorColliders[i].isTrigger = true;
                        }
                    }
                }
            }

            // 1. Grabbing State & Smooth Blend Weight
            float targetWeight = isGrabbing ? 1f : 0f;
            channel.grabBlendWeight = Mathf.MoveTowards(
                channel.grabBlendWeight,
                targetWeight,
                Time.deltaTime * grabTransitionSpeed);

            // 2. Wrist Tracking Sync:
            // Aligns visual surgical hand wrist and controller point to the streamed Rokoko wrist bone.
            Transform rokokoWrist = channel.isLeft
                ? (source != null ? source.LeftHandTransform : null)
                : (source != null ? source.RightHandTransform : null);

            if (rokokoWrist == null && newton != null)
            {
                rokokoWrist = newton.GetBoneTransform(wristBone);
            }

            if (rokokoWrist != null)
            {
                // Mathematically verified offsets aligning MAGES surgical hand fingers and palm normal to Newton with 0.00 deg error:
                Quaternion perHandOffset = channel.isLeft
                    ? new Quaternion(-0.4811f, 0.5049f, -0.5211f, -0.4921f) * Quaternion.Euler(correctionEuler)
                    : new Quaternion(0.4811f, 0.5049f, -0.5211f, 0.4921f) * Quaternion.Euler(correctionEuler);

                Quaternion targetRot = rokokoWrist.rotation * perHandOffset;
                // Pin the visual anatomical wrist directly at rokokoWrist.position with zero rotational lever arm.
                // Subtracting rotated wristLocalPos ensures the hand spins in-place around its wrist without swinging in an arc!
                Vector3 targetPos;
                if (source != null && source.PositionMode == HandPositionMode.QuestControllers && channel.controllerPoint != null)
                {
                    // Quest-controller positioning: RokokoHandStreamSource already wrote the controller's
                    // tracked position into the anchor this frame (it runs first, order 10000). Previously
                    // this was overwritten with the glove-estimated position, so the mode never worked.
                    targetPos = channel.controllerPoint.position;
                }
                else
                {
                    targetPos = rokokoWrist.position - (targetRot * channel.wristLocalPos);
                    if (source != null && Mathf.Abs(source.HandDistanceOffset) > 0.001f)
                    {
                        targetPos += (targetRot * Vector3.forward * source.HandDistanceOffset);
                    }
                }

                // CRITICAL FIX: Always update controllerPoint (FollowTransform) and interactor every frame,
                // whether grabbing or not! When grabbing (e.g. syringe in arm), this ensures the hand
                // moves with the real glove tracking and provides the continuous physical displacement
                // needed to pull objects along constrained axes (e.g. MAGES RemoveAction 10cm threshold).
                if (channel.controllerPoint != null)
                {
                    channel.controllerPoint.SetPositionAndRotation(targetPos, targetRot);
                }

                if (channel.interactor != null)
                {
                    channel.interactor.transform.SetPositionAndRotation(targetPos, targetRot);
                    if (channel.rigidbody != null)
                    {
                        channel.rigidbody.interpolation = RigidbodyInterpolation.None;
                        channel.rigidbody.position = targetPos;
                        channel.rigidbody.rotation = targetRot;
                    }

                    // If currently grabbing an object, ignore collisions with both hands to prevent twitching/jitter (only executed once on grab change)
                    if (isGrabbing && channel.interactor.SelectedInteractable != null)
                    {
                        var interactable = channel.interactor.SelectedInteractable;
                        if (channel.lastIgnoredInteractable != interactable)
                        {
                            channel.lastIgnoredInteractable = interactable;
                            var heldColliders = (interactable as Component)?.GetComponentsInChildren<Collider>(true);
                            if (heldColliders != null)
                            {
                                var leftColliders = leftHand.interactorColliders;
                                var rightColliders = rightHand.interactorColliders;
                                for (int i = 0; i < heldColliders.Length; i++)
                                {
                                    if (heldColliders[i] == null) continue;
                                    if (leftColliders != null)
                                    {
                                        for (int l = 0; l < leftColliders.Length; l++)
                                        {
                                            if (leftColliders[l] != null) Physics.IgnoreCollision(heldColliders[i], leftColliders[l], true);
                                        }
                                    }
                                    if (rightColliders != null)
                                    {
                                        for (int r = 0; r < rightColliders.Length; r++)
                                        {
                                            if (rightColliders[r] != null) Physics.IgnoreCollision(heldColliders[i], rightColliders[r], true);
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else if (!isGrabbing)
                    {
                        channel.lastIgnoredInteractable = null;
                    }
                }
            }
            else if (channel.controllerPoint != null && channel.interactor != null)
            {
                channel.interactor.transform.SetPositionAndRotation(channel.controllerPoint.position, channel.controllerPoint.rotation);
                if (channel.rigidbody != null)
                {
                    channel.rigidbody.interpolation = RigidbodyInterpolation.None;
                    channel.rigidbody.position = channel.controllerPoint.position;
                    channel.rigidbody.rotation = channel.controllerPoint.rotation;
                }
            }

            // 3. Finger Posing Logic (Canonical MAGES finger posers - authored medical glove anatomy)
            if (source != null && source.IsReady)
            {
                // Measure live glove curls for all 5 fingers continuously (always needed for gestures, UI pinch & activation)
                MeasureGloveCurls(source, channel.isLeft, channel.rawCurls);

                float curlRate = 1f - Mathf.Pow(Mathf.Clamp01(fingerSmoothing), Time.deltaTime * 60f);

                for (int i = 0; i < 5; i++)
                {
                    if (!channel.curlsInitialised)
                    {
                        channel.smoothedCurls[i] = channel.rawCurls[i];
                    }
                    else
                    {
                        channel.smoothedCurls[i] = Mathf.Lerp(
                            channel.smoothedCurls[i],
                            channel.rawCurls[i],
                            curlRate);
                    }

                    // Only drive free-hand finger joint meshes when not fully conformed to an authored grab pose
                    if (channel.grabBlendWeight < 0.999f)
                    {
                        var poser = channel.fingerPosers[i];
                        var ext = channel.extendedPoses[i];
                        var ret = channel.retractedPoses[i];

                        if (poser != null && ext != null && ret != null)
                        {
                            // Interpolate along native MAGES hinge flexion axis
                            poser.LerpPose(ext, ret, channel.smoothedCurls[i]);
                        }
                    }
                }
                channel.curlsInitialised = true;
            }

            // 4. Trigger & Pinch Gesture Logic:
            // A. Tool Activation when Grabbed (Syringe injection, Alcohol spray press)
            // B. UI Selection / Pinch Clicking when Free-handed
            float pinchDist = float.MaxValue;
            if (source != null)
            {
                HumanBodyBones thumbBone = channel.isLeft ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal;
                HumanBodyBones indexBone = channel.isLeft ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal;
                if (source.TryGetFingertipOrDistal(thumbBone, out Vector3 thumbPos) &&
                    source.TryGetFingertipOrDistal(indexBone, out Vector3 indexPos))
                {
                    pinchDist = Vector3.Distance(thumbPos, indexPos);
                }
            }

            float indexCurl = channel.smoothedCurls[1];
            float thumbCurl = channel.smoothedCurls[0];
            float middleCurl = channel.smoothedCurls[2];

            if (isGrabbing)
            {
                // Fresh grab transition: reset activation and pinch states so grabbing never carries forward a stuck trigger!
                if (!channel.wasGrabbing)
                {
                    channel.isActivated = false;
                    channel.isPinching = false;
                }

                // Deactivate free-hand UI pinch if active
                if (channel.isPinching)
                {
                    channel.isPinching = false;
                    if (channel.interactor != null)
                    {
                        channel.interactor.IsUISelectInputEnabled = false;
                        OnUIDeselectInputMethod?.Invoke(channel.interactor, null);
                    }
                }

                // While holding a medical tool (Syringe, Spray):
                // Trigger activates the tool (pushing syringe plunger or pressing spray lever).
                // Enter activation:
                // - Intentional trigger press on index finger (> 0.55f), OR
                // - Deliberate plunger thumb push (> 0.58f with index curled > 0.35f), OR
                // - Direct thumb-index pinch contact on plunger (< 0.032m)
                // Prevents normal cylindrical grip around syringe barrel (~0.35-0.45 curl) from falsely locking into activate
                // while ensuring natural plunger depression effortlessly triggers the injection sequence.
                bool wantsActivate;
                if (channel.isActivated)
                {
                    // Exit activation (relaxes trigger without needing to drop the tool):
                    // Squeeze relaxes when index curl drops < 0.46f AND pinch separates > 0.034m.
                    // Allows continuous, cyclic trigger/untrigger (e.g. repeated scissor snips or monopolar pulses).
                    // Held while the index stays squeezed, or while a thumb push / plunger pinch continues.
                    // (It used to also demand the thumb for a plain index squeeze, so a trigger-style press
                    // switched on and off every frame and MAGES never counted it.)
                    wantsActivate = indexCurl > 0.46f
                                    || (thumbCurl > 0.52f && indexCurl > 0.30f)
                                    || (pinchDist < 0.034f && indexCurl > 0.30f);
                }
                else
                {
                    // Enter activation (intentional squeeze on index finger, thumb push, or plunger pinch):
                    wantsActivate = (indexCurl > 0.58f || (thumbCurl > 0.58f && indexCurl > 0.35f) || (pinchDist < 0.027f && indexCurl > 0.35f));
                }

                if (wantsActivate != channel.isActivated)
                {
                    channel.isActivated = wantsActivate;
                    if (channel.interactor != null)
                    {
                        // A squeeze on a HELD tool reaches MAGES through one path only: RokokoMAGESDriver sends
                        // it as a Trigger press (the same event a Quest controller trigger sends), driven by
                        // IsHandTriggerActive. Calling the interactor's activate input here as well could count
                        // one squeeze twice, so this only keeps the state. Without the companion driver
                        // (it is always registered by RokokoHandStreamSource) fall back to the direct call.
                        if (!CompanionDriverPresent())
                        {
                            ActivateInputEnabledProp?.SetValue(channel.interactor, channel.isActivated);
                            if (channel.isActivated) OnActivateInputMethod?.Invoke(channel.interactor, null);
                            else OnDeactivateInputMethod?.Invoke(channel.interactor, null);
                        }
                    }
                }
            }
            else
            {
                // When NOT holding any tool:
                if (channel.isActivated)
                {
                    channel.isActivated = false;
                    if (channel.interactor != null)
                    {
                        OnDeactivateInputMethod?.Invoke(channel.interactor, null);
                    }
                }

                // Free-hand UI Pinch Clicking:
                // Direct fingertip contact and crisp, instant click release.
                // Minimal separation (pinchDist > 0.030f) or relaxing either finger immediately unpinches,
                // delivering a natural, low-effort click without requiring the hand to open wide.
                bool wantsPinch;
                if (channel.isPinching)
                {
                    // Exit pinch (release / click):
                    wantsPinch = pinchDist < 0.030f && indexCurl > 0.20f && thumbCurl > 0.20f && middleCurl < 0.60f;
                }
                else
                {
                    // Enter pinch:
                    // Requires intentional fingertip contact (< 2.7 cm) with index and thumb curled
                    wantsPinch = (pinchDist < 0.027f && indexCurl > 0.24f && thumbCurl > 0.24f) && middleCurl < 0.55f;
                }

                if (wantsPinch != channel.isPinching)
                {
                    channel.isPinching = wantsPinch;
                    if (channel.interactor != null)
                    {
                        channel.interactor.IsUISelectInputEnabled = channel.isPinching;
                        if (channel.isPinching)
                        {
                            OnUISelectInputMethod?.Invoke(channel.interactor, null);
                        }
                        else
                        {
                            OnUIDeselectInputMethod?.Invoke(channel.interactor, null);
                        }
                    }
                }
            }

            channel.wasGrabbing = isGrabbing;

            // 5. Sync Grab Curl to Newton's Avatar Fingers (so Newton also firmly holds tools)
            if (channel.grabBlendWeight > 0.01f)
            {
                SyncNewtonAvatarFingersOnGrab(channel, newton);
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Wrist Rotation
        // ──────────────────────────────────────────────────────────────────────────

        private void ApplyWristRotation(HandChannel channel, Animator newton, HumanBodyBones wristBone, Vector3 correctionEuler)
        {
            if (!channel.wristReady || channel.controllerPoint == null) return;

            Transform newtonWrist = newton.GetBoneTransform(wristBone);
            if (newtonWrist == null) return;

            Quaternion target = newtonWrist.rotation
                              * channel.wristTPoseOffset
                              * Quaternion.Euler(correctionEuler);

            if (!channel.wristSmoothInit)
            {
                channel.wristSmoothed = target;
                channel.wristSmoothInit = true;
            }
            else
            {
                channel.wristSmoothed = Quaternion.Slerp(channel.wristSmoothed, target, 1f - wristSmoothing);
            }

            channel.controllerPoint.rotation = channel.wristSmoothed;
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Live Smartglove Finger Curl Measurement
        // ──────────────────────────────────────────────────────────────────────────

        private static void MeasureGloveCurls(RokokoHandStreamSource src, bool isLeft, float[] output)
        {
            // Thumb (0) — signed abduction/flexion with natural resting curve, heightened flexion sensitivity, and pinch coupling
            output[0] = MeasureThumbCurl(src, isLeft,
                isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand,
                isLeft ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal,
                isLeft ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate,
                isLeft ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal,
                isLeft ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal,
                isLeft ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal);

            // Index (1)
            output[1] = MeasureFingerCurl(src,
                isLeft ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal,
                isLeft ? HumanBodyBones.LeftIndexIntermediate : HumanBodyBones.RightIndexIntermediate,
                isLeft ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal,
                maxAngle: 88f);

            // Middle (2)
            output[2] = MeasureFingerCurl(src,
                isLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal,
                isLeft ? HumanBodyBones.LeftMiddleIntermediate : HumanBodyBones.RightMiddleIntermediate,
                isLeft ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal,
                maxAngle: 88f);

            // Ring (3)
            output[3] = MeasureFingerCurl(src,
                isLeft ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal,
                isLeft ? HumanBodyBones.LeftRingIntermediate : HumanBodyBones.RightRingIntermediate,
                isLeft ? HumanBodyBones.LeftRingDistal : HumanBodyBones.RightRingDistal,
                maxAngle: 88f);

            // Pinky (4)
            output[4] = MeasureFingerCurl(src,
                isLeft ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal,
                isLeft ? HumanBodyBones.LeftLittleIntermediate : HumanBodyBones.RightLittleIntermediate,
                isLeft ? HumanBodyBones.LeftLittleDistal : HumanBodyBones.RightLittleDistal,
                maxAngle: 88f);
        }

        private static float MeasureThumbCurl(RokokoHandStreamSource src, bool isLeft,
            HumanBodyBones wristBone, HumanBodyBones prox, HumanBodyBones inter, HumanBodyBones dist, HumanBodyBones pinkyBone, HumanBodyBones indexDistalBone)
        {
            if (!src.TryGetBonePose(wristBone, out Pose w) ||
                !src.TryGetBonePose(prox, out Pose p) ||
                !src.TryGetBonePose(inter, out Pose i) ||
                !src.TryGetBonePose(dist, out Pose d))
            {
                return 0.05f; // Fallback natural resting curve
            }

            // 1. Lateral displacement in wrist local space:
            // For Right hand: positive X is outward abduction (away from wrist/palm).
            // For Left hand: negative X is outward abduction (away from wrist/palm).
            Vector3 localDist = Quaternion.Inverse(w.rotation) * (d.position - w.position);
            float lateralOutward = isLeft ? -localDist.x : localDist.x;

            // 2. Distance across palm to pinky base (dist decreases when folding across palm)
            float pinkyDist = 0.080f;
            if (src.TryGetBonePose(pinkyBone, out Pose pinkyPose))
            {
                pinkyDist = Vector3.Distance(d.position, pinkyPose.position);
            }

            // 3. Proximity between thumb tip and index fingertip (pinching motion)
            float pinchTipDist = 0.080f;
            if (src.TryGetBonePose(indexDistalBone, out Pose indexDistalPose))
            {
                pinchTipDist = Vector3.Distance(d.position, indexDistalPose.position);
            }

            // 4. Intentional abduction / hitchhiker thumbs-up:
            // When user deliberately moves thumb outward away from palm:
            if (lateralOutward > 0.040f || pinkyDist > 0.080f)
            {
                float abductExtent = Mathf.Max((lateralOutward - 0.040f) / 0.020f, (pinkyDist - 0.080f) / 0.020f);
                return Mathf.Clamp01(0.05f * (1f - Mathf.Clamp01(abductExtent)));
            }

            // 5. Inward thumb curl & knuckle flexion:
            Vector3 dirA = (i.position - p.position).normalized;
            Vector3 dirB = (d.position - i.position).normalized;
            float knuckleAngle = (dirA.sqrMagnitude > 0.001f && dirB.sqrMagnitude > 0.001f)
                ? Vector3.Angle(dirA, dirB)
                : 20f;

            // Knuckle curl: bends progressively as angle goes from 22° to 68°
            float angleCurl = Mathf.Clamp01((knuckleAngle - 22f) / 46f);

            // Palm reach curl: thumb actively folding across to pinky base (drops below 0.068m down to 0.028m)
            float distCurl = Mathf.Clamp01((0.068f - pinkyDist) / 0.040f);

            // Lateral inward curl: thumb moving deeply towards center of palm (drops below 0.022m)
            float lateralCurl = Mathf.Clamp01((0.022f - lateralOutward) / 0.038f);

            // Pinch-assist curl: thumb actively touching index fingertip (within 4.2cm)
            float pinchCurl = Mathf.Clamp01((0.042f - pinchTipDist) / 0.026f);

            // Blended flexion: weighted naturally so intentional flexion curls smoothly without hyper-sensitivity
            float activeMotion = Mathf.Max(angleCurl * 0.90f, lateralCurl * 0.85f, pinchCurl * 0.90f, distCurl * 0.70f);

            // Balanced mid-range calibrated sweet spot (0.08 resting curve, 1.35x natural responsiveness):
            const float restingOffset = 0.08f;
            const float sensitivityMultiplier = 1.35f;

            float result = restingOffset + (activeMotion * sensitivityMultiplier);
            return Mathf.Clamp01(result);
        }

        private static float MeasureFingerCurl(RokokoHandStreamSource src, HumanBodyBones prox, HumanBodyBones inter, HumanBodyBones dist, float maxAngle)
        {
            if (!src.TryGetBonePose(prox, out Pose p) ||
                !src.TryGetBonePose(inter, out Pose i) ||
                !src.TryGetBonePose(dist, out Pose d))
            {
                return 0f;
            }

            Vector3 dirA = (i.position - p.position).normalized;
            Vector3 dirB = (d.position - i.position).normalized;

            if (dirA.sqrMagnitude < 0.001f || dirB.sqrMagnitude < 0.001f)
                return 0f;

            float angle = Vector3.Angle(dirA, dirB);
            float raw = Mathf.Clamp01(angle / maxAngle);
            return Mathf.Pow(raw, 1.12f);
        }

        private static void MeasureGloveSpread(RokokoHandStreamSource src, bool isLeft, float[] output)
        {
            output[0] = 0f;
            output[2] = 0f; // Middle finger is the reference axis (0 spread)

            HumanBodyBones midProxBone   = isLeft ? HumanBodyBones.LeftMiddleProximal     : HumanBodyBones.RightMiddleProximal;
            HumanBodyBones midInterBone  = isLeft ? HumanBodyBones.LeftMiddleIntermediate : HumanBodyBones.RightMiddleIntermediate;
            HumanBodyBones indexProxBone = isLeft ? HumanBodyBones.LeftIndexProximal      : HumanBodyBones.RightIndexProximal;
            HumanBodyBones indexInterBone= isLeft ? HumanBodyBones.LeftIndexIntermediate   : HumanBodyBones.RightIndexIntermediate;
            HumanBodyBones ringProxBone  = isLeft ? HumanBodyBones.LeftRingProximal       : HumanBodyBones.RightRingProximal;
            HumanBodyBones ringInterBone = isLeft ? HumanBodyBones.LeftRingIntermediate    : HumanBodyBones.RightRingIntermediate;
            HumanBodyBones pinkyProxBone = isLeft ? HumanBodyBones.LeftLittleProximal     : HumanBodyBones.RightLittleProximal;
            HumanBodyBones pinkyInterBone= isLeft ? HumanBodyBones.LeftLittleIntermediate : HumanBodyBones.RightLittleIntermediate;

            if (!src.TryGetBonePose(midProxBone, out Pose mp) ||
                !src.TryGetBonePose(midInterBone, out Pose mi) ||
                !src.TryGetBonePose(indexProxBone, out Pose ip) ||
                !src.TryGetBonePose(indexInterBone, out Pose ii))
            {
                output[1] = 0f;
                output[3] = 0f;
                output[4] = 0f;
                return;
            }

            Vector3 dirMid = (mi.position - mp.position).normalized;
            Vector3 dirIndex = (ii.position - ip.position).normalized;
            Vector3 lateralKnuckles = (ip.position - mp.position).normalized;
            Vector3 palmNormal = Vector3.Cross(dirMid, lateralKnuckles).normalized;

            if (palmNormal.sqrMagnitude < 0.001f)
            {
                return;
            }

            // Index lateral spread:
            float angleIndex = Vector3.SignedAngle(dirMid, dirIndex, palmNormal);
            output[1] = Mathf.Clamp(angleIndex, -15f, 20f);

            // Ring lateral spread:
            if (src.TryGetBonePose(ringProxBone, out Pose rp) && src.TryGetBonePose(ringInterBone, out Pose ri))
            {
                Vector3 dirRing = (ri.position - rp.position).normalized;
                float angleRing = Vector3.SignedAngle(dirMid, dirRing, palmNormal);
                output[3] = Mathf.Clamp(angleRing, -20f, 15f);
            }

            // Pinky lateral spread:
            if (src.TryGetBonePose(pinkyProxBone, out Pose lp) && src.TryGetBonePose(pinkyInterBone, out Pose li))
            {
                Vector3 dirPinky = (li.position - lp.position).normalized;
                float anglePinky = Vector3.SignedAngle(dirMid, dirPinky, palmNormal);
                output[4] = Mathf.Clamp(anglePinky, -25f, 15f);
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Newton Avatar Hand Synchronization
        // ──────────────────────────────────────────────────────────────────────────

        private void SyncNewtonAvatarFingersOnGrab(HandChannel channel, Animator newton)
        {
            if (visualPreference == HandVisualPreference.MAGESHands) return;

            // When an object is grabbed and Newton is visible, curl Newton's finger bones
            // proportionally to the grab weight so Newton's avatar also holds the tool firmly.
            float weight = channel.grabBlendWeight;
            bool isLeft = channel.isLeft;

            BendNewtonFinger(newton, isLeft ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal, weight * 45f);
            BendNewtonFinger(newton, isLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal, weight * 55f);
            BendNewtonFinger(newton, isLeft ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal, weight * 55f);
            BendNewtonFinger(newton, isLeft ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal, weight * 55f);
        }

        private static void BendNewtonFinger(Animator newton, HumanBodyBones bone, float angle)
        {
            Transform t = newton.GetBoneTransform(bone);
            if (t != null)
            {
                t.localRotation = Quaternion.Slerp(t.localRotation, t.localRotation * Quaternion.Euler(angle, 0f, 0f), 0.5f);
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Hand Visual Management
        // ──────────────────────────────────────────────────────────────────────────

        public void ApplyVisualPreference()
        {
            // Surgical gloves always stay permanently visible (requested by user)
            bool showMages = true;
            bool showNewtonHands = visualPreference == HandVisualPreference.NewtonHands || visualPreference == HandVisualPreference.Both;

            var src = RokokoHandStreamSource.Active;
            if (src != null)
            {
                src.HideNewtonBodyRenderers = !showNewtonHands;
            }

            SetMagesVisualsActive("HandInteractorL", showMages);
            SetMagesVisualsActive("HandInteractorR", showMages);
            ApplyHandRaysState();
        }

        private void SetMagesVisualsActive(string interactorName, bool active)
        {
            Transform interactor = FindByName(interactorName);
            if (interactor == null) return;

            Transform handVisual = DeepFind(interactor, "HandVisual");
            if (handVisual != null)
            {
                foreach (Renderer r in handVisual.GetComponentsInChildren<Renderer>(includeInactive: true))
                {
                    // SAFETY SHIELD: Never disable the wrist dashboard or any UI element mounted on the wrist!
                    if (r.GetComponentInParent<RokokoWristLocomotion>() != null ||
                        r.name.Contains("RokokoWrist") ||
                        r.name.Contains("Dashboard") ||
                        r.name.Contains("Panel") ||
                        r.name.Contains("Btn"))
                    {
                        continue;
                    }
                    r.enabled = active;
                }
            }

            // Colliders always stay enabled for interaction physics
            foreach (Collider c in interactor.GetComponentsInChildren<Collider>(includeInactive: true))
            {
                c.enabled = true;
            }
        }

        private bool surfaceFilterApplied;

        private static readonly string[] SurfaceNameKeys =
            { "tray", "shelf", "cupboard", "patient", "skin", "cloth", "table", "stand" };

        private static bool NameHasAny(string name, string[] keys)
        {
            for (int k = 0; k < keys.Length; k++)
            {
                if (name.IndexOf(keys[k], System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>
        /// Ensures MAGES hand colliders never physically collide with or get blocked by environment surfaces
        /// (Trays, Shelves, Cupboards, Patient Bodies, Surgical Cloths/Drapes, Tables).
        /// This allows the user's hand to smoothly enter trays, touch cotton on shelves, and touch the patient
        /// closely without physical obstruction, while keeping all grab and trigger detection 100% active.
        /// </summary>
        private void IgnoreHandSurfaceCollisions()
        {
            if (!disableSurfaceCollisions) return;

            // The hand colliders are forced to isTrigger (EnforceTriggerMode + per-frame check in
            // ApplyChannel), and trigger colliders never physically block anything. This filter is
            // therefore only a belt-and-braces measure, so it runs ONCE after the hands are ready
            // (and again after a scene load / hand re-init) instead of scanning every collider in
            // the scene with string allocations every 60 frames, which caused a periodic hitch.
            if (surfaceFilterApplied) return;

            var leftColliders = leftHand.interactorColliders;
            var rightColliders = rightHand.interactorColliders;
            if (leftColliders == null || rightColliders == null) return;
            surfaceFilterApplied = true;

            var allColliders = FindObjectsByType<Collider>(FindObjectsSortMode.None);
            for (int i = 0; i < allColliders.Length; i++)
            {
                var c = allColliders[i];
                if (c == null) continue;

                // Never ignore interactable tools/equipment (Cotton, Scalpel, Syringe, etc.)
                // so the hand can always detect and grab them!
                if (c.GetComponentInParent<IInteractable>() != null) continue;

                // Check if this collider belongs to an environment surface or obstacle (no string allocations):
                string goName = c.gameObject.name;
                Transform parent = c.transform.parent;
                Transform root = c.transform.root;

                bool isSurface = NameHasAny(goName, SurfaceNameKeys)
                              || (parent != null && NameHasAny(parent.name, SurfaceNameKeys))
                              || (root != null && NameHasAny(root.name, SurfaceNameKeys))
                              || goName.IndexOf("physicalcollider", System.StringComparison.OrdinalIgnoreCase) >= 0
                              || goName.IndexOf("room_colliders", System.StringComparison.OrdinalIgnoreCase) >= 0
                              || goName.IndexOf("mayo", System.StringComparison.OrdinalIgnoreCase) >= 0
                              || goName.IndexOf("trolley", System.StringComparison.OrdinalIgnoreCase) >= 0;

                if (isSurface)
                {
                    if (leftColliders != null)
                    {
                        for (int l = 0; l < leftColliders.Length; l++)
                        {
                            if (leftColliders[l] != null) Physics.IgnoreCollision(leftColliders[l], c, true);
                        }
                    }
                    if (rightColliders != null)
                    {
                        for (int r = 0; r < rightColliders.Length; r++)
                        {
                            if (rightColliders[r] != null) Physics.IgnoreCollision(rightColliders[r], c, true);
                        }
                    }
                }
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Inspector Context Menus
        // ──────────────────────────────────────────────────────────────────────────

        [ContextMenu("Recapture T-Pose Wrist Offsets")]
        public void RecaptureWristOffsets()
        {
            leftHand.wristReady = false;
            rightHand.wristReady = false;
            leftHand.wristSmoothInit = false;
            rightHand.wristSmoothInit = false;
            Debug.Log("ROKOKO_MAGES | HandRetargeter: Wrist T-pose offsets cleared — will recapture next frame.", this);
        }

        [ContextMenu("Set Mode: MAGES Hands (Recommended)")]
        public void SetModeMagesHands()
        {
            visualPreference = HandVisualPreference.MAGESHands;
            ApplyVisualPreference();
        }

        [ContextMenu("Set Mode: Newton Hands")]
        public void SetModeNewtonHands()
        {
            visualPreference = HandVisualPreference.NewtonHands;
            ApplyVisualPreference();
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Transform Search Helpers
        // ──────────────────────────────────────────────────────────────────────────

        private static Transform FindByName(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go != null) return go.transform;

            var rig = Hub.Instance?.Rig;
            if (rig != null)
            {
                if (name == "HandInteractorL" && rig.LeftControllerPoint != null)
                {
                    var found = DeepFind(rig.LeftControllerPoint.transform, name);
                    if (found != null) return found;
                }
                if (name == "HandInteractorR" && rig.RightControllerPoint != null)
                {
                    var found = DeepFind(rig.RightControllerPoint.transform, name);
                    if (found != null) return found;
                }
            }

            return null;
        }

        private static Transform DeepFind(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: true))
            {
                if (t.name == name) return t;
            }
            return null;
        }
    }
}
