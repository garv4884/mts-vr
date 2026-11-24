namespace OramaVR.RokokoMAGES
{
    using System;
    using MAGES;
    using MAGES.ComponentLibrary.Framework;
    using UnityEngine;
    using UnityEngine.Events;
    using UnityEngine.XR;
    using UnityEngine.XR.Management;

    /// <summary>
    /// MAGES Companion driver that forwards Rokoko Smartglove gestures (curl = Grip, pinch = Trigger)
    /// and wrist locomotion pad inputs directly to MAGES DeviceManager while keeping native XRDriver
    /// active as the primary Spatial driver. This ensures the Meta Quest display and OpenXR session
    /// are NEVER stopped or interrupted.
    /// </summary>
    [Serializable]
    [UnityEngine.Scripting.Preserve]
    public sealed class RokokoMAGESDriver : IDriver
    {
        private readonly UnityEvent<DriverEvent> onDriverEvent = new UnityEvent<DriverEvent>();

        // ─────────────────────────────────────────────────────────────────────
        // IDriver identity
        // ─────────────────────────────────────────────────────────────────────

        /// <inheritdoc/>
        public string Name => "Rokoko Smartgloves Companion";

        /// <summary>Priority 250 → Subordinate to XRDriver (100) so XRDriver remains active VR display driver.</summary>
        public int DefaultSortOrder => 250;

        /// <summary>
        /// Always false for primary driver selection so MAGES DeviceManager never switches away
        /// from XRDriver. Rokoko acts as a seamless companion input provider.
        /// </summary>
        public bool IsAvailable => false;

        /// <summary>NonSpatial companion driver — does not displace XRDriver.</summary>
        public DriverType DriverType => DriverType.NonSpatial;

        /// <inheritdoc/>
        public UnityEvent<DriverEvent> OnDriverEvent => onDriverEvent;

        // ─────────────────────────────────────────────────────────────────────
        // Inspector / configurable thresholds
        // ─────────────────────────────────────────────────────────────────────

        [field: SerializeField,
                Tooltip("Curl angle (°) at which Grip BEGINS. Calibrated to 40° for effortless syringe and instrument grabbing.")]
        public float GraspCurlEnterAngle { get; set; } = 40f;

        [field: SerializeField,
                Tooltip("Curl angle (°) at which Grip RELEASES (hysteresis). Must be < GraspCurlEnterAngle.")]
        public float GraspCurlReleaseAngle { get; set; } = 26f;

        [field: SerializeField,
                Tooltip("Thumb-to-index distance (m) that triggers Trigger/UI-click.")]
        public float ActivatePinchDistance { get; set; } = 0.030f;

        [field: SerializeField,
                Tooltip("Release hysteresis for pinch (m). Larger = more stable.")]
        public float PinchReleaseHysteresis { get; set; } = 0.012f;

        [field: SerializeField,
                Tooltip("Allow pinch (thumb-index) to also trigger Grab/Select when fingers are not curled.")]
        public bool PinchCanGrab { get; set; } = true;

        [field: SerializeField,
                Tooltip("Exponential smoothing for gesture values. 0=raw, 0.95=very smooth.")]
        public float GestureSmoothingFactor { get; set; } = 0.5f;

        [field: SerializeField,
                Tooltip("Consecutive frames a gesture must hold before registering. " +
                        "Lower = more responsive, higher = less noise.")]
        public int GestureConfirmFrames { get; set; } = 1;

        // ─────────────────────────────────────────────────────────────────────
        // Private state
        // ─────────────────────────────────────────────────────────────────────

        private Rig             rig;
        private MAGES.DeviceManager.MAGESDeviceManagerV2 cachedDm;
        private bool            wasAvailable;
        private HandGestureState leftGesture;
        private HandGestureState rightGesture;

        // Joystick tracking to send zero-release
        private Vector2 lastLeftJoy  = Vector2.zero;
        private Vector2 lastRightJoy = Vector2.zero;

        private struct HandGestureState
        {
            public bool  gripActive;
            public bool  gripFromPinch;   // grip was started by a thumb-index pinch (not a whole-hand curl)
            public bool  triggerActive;
            public bool  toolTriggerSent;  // a Trigger press for a held tool is down and must be released
            public float smoothedCurlAngle;
            public float smoothedPinchDist;
            public int   gripOnFrames,    gripOffFrames;
            public int   triggerOnFrames, triggerOffFrames;
            public float gripAnalog,      triggerAnalog;
            public float lastSentGripAnalog, lastSentTriggerAnalog;
            public bool  initialised;
        }

        // ─────────────────────────────────────────────────────────────────────
        // IDriver lifecycle
        // ─────────────────────────────────────────────────────────────────────

        /// <inheritdoc/>
        public void Initialize()
        {
            if (ActivatePinchDistance > 0.06f)
            {
                ActivatePinchDistance = 0.040f;
                PinchReleaseHysteresis = 0.015f;
            }
            if (GraspCurlEnterAngle > 80f)
            {
                GraspCurlEnterAngle = 60f;
                GraspCurlReleaseAngle = 40f;
            }

            wasAvailable = false;
            leftGesture  = default;
            rightGesture = default;
        }

        /// <inheritdoc/>
        public void Deinitialize()
        {
            rig = null;
        }

        /// <inheritdoc/>
        public void Possess(Rig newRig)
        {
            rig = newRig;
        }

        /// <inheritdoc/>
        public void UnPossess()
        {
            ReleaseAll();
            rig = null;
        }

        // ─────────────────────────────────────────────────────────────────────
        // IDriver update
        // ─────────────────────────────────────────────────────────────────────

        /// <inheritdoc/>
        public void Update(UpdatePhase phase)
        {
            if (phase != UpdatePhase.Update)
                return;

            var source = RokokoHandStreamSource.Active;
            bool streamReady = source != null && source.IsReady;

            if (!streamReady)
            {
                if (wasAvailable)
                {
                    wasAvailable = false;
                    ReleaseAll();
                }
                return;
            }

            wasAvailable = true;

            // Gesture events and joysticks are processed only during Update phase
            UpdateHandGestures(isLeft: true,  DriverEvent.SourceDevice.LeftController,  ref leftGesture);
            UpdateHandGestures(isLeft: false, DriverEvent.SourceDevice.RightController, ref rightGesture);

            // Thumbstick locomotion from Quest physical controllers or wrist pads
            UpdateJoystick(XRNode.LeftHand,  DriverEvent.SourceDevice.LeftController,  ref lastLeftJoy);
            UpdateJoystick(XRNode.RightHand, DriverEvent.SourceDevice.RightController, ref lastRightJoy);
        }

        // ─────────────────────────────────────────────────────────────────────
        // IDriver queries
        // ─────────────────────────────────────────────────────────────────────

        /// <inheritdoc/>
        public bool TrySendHapticImpulse(DeviceManagerModule.Device device, float intensity, float duration)
        {
            XRNode node = device == DeviceManagerModule.Device.LeftController ? XRNode.LeftHand : XRNode.RightHand;
            var controller = InputDevices.GetDeviceAtXRNode(node);
            return controller.isValid
                && controller.TryGetHapticCapabilities(out HapticCapabilities caps)
                && caps.supportsImpulse
                && controller.SendHapticImpulse(0, intensity, duration);
        }

        /// <inheritdoc/>
        public bool IsDeviceAvailable(DeviceManagerModule.Device device)
        {
            if (device == DeviceManagerModule.Device.HeadMountedDisplay)
                return InputDevices.GetDeviceAtXRNode(XRNode.Head).isValid;
            var source = RokokoHandStreamSource.Active;
            return source != null && source.IsReady;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Joystick forwarding (Quest physical thumbsticks)
        // ─────────────────────────────────────────────────────────────────────

        private void UpdateJoystick(XRNode node, DriverEvent.SourceDevice device, ref Vector2 lastSent)
        {
            Vector2 axis = Vector2.zero;
            var controller = InputDevices.GetDeviceAtXRNode(node);
            if (controller.isValid)
                controller.TryGetFeatureValue(CommonUsages.primary2DAxis, out axis);

            // Blend in the wrist MOVE pad (left stick only). The wrist TURN pad is applied directly
            // by RokokoWristLocomotion.ApplyLocomotionDirect (turn + height); forwarding it here as
            // the right stick as well made MAGES' snap/smooth-turn providers turn the rig a second time.
            var wristLoco = RokokoWristLocomotion.Instance;
            if (wristLoco != null && node == XRNode.LeftHand)
            {
                Vector2 padAxis = wristLoco.MoveAxis;
                if (padAxis.sqrMagnitude > 0.001f)
                    axis = padAxis;
            }

            if (axis.sqrMagnitude > 0.001f || lastSent.sqrMagnitude > 0.001f)
            {
                Send(DriverEvent.Kind.Input, device,
                     DriverEvent.Feature.Primary2DAxis,
                     DriverEvent.ValueType.Absolute2D, axis);
                lastSent = axis;
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Gesture detection
        // ─────────────────────────────────────────────────────────────────────

        private void UpdateHandGestures(bool isLeft, DriverEvent.SourceDevice device, ref HandGestureState state)
        {
            var source = RokokoHandStreamSource.Active;
            if (source == null) return;

            float dt           = Time.deltaTime;
            float alpha        = GestureSmoothingFactor;
            int   confirmFrames = Mathf.Max(1, GestureConfirmFrames);

            // 1. Raw measurements.
            float rawCurl  = MeasureGraspCurl(isLeft, source);
            float rawPinch = MeasurePinchDistance(isLeft, source);

            // 2. Exponential smoothing.
            if (!state.initialised)
            {
                state.smoothedCurlAngle = rawCurl;
                state.smoothedPinchDist = rawPinch;
                state.initialised       = true;
            }
            else
            {
                state.smoothedCurlAngle = Mathf.Lerp(rawCurl,  state.smoothedCurlAngle, alpha);
                state.smoothedPinchDist = Mathf.Lerp(rawPinch, state.smoothedPinchDist, alpha);
            }

            // 3. Gesture intent with hysteresis.
            // When the hand retargeter is running it owns Activate / UI-select: it invokes the
            // interactor's OnActivateInput / OnUISelectInput directly with grab-aware rules.
            // MAGESDeviceManagerV2 maps a Trigger DigitalStateChange to BOTH onActivate and
            // onUISelect, so also sending Trigger from here would fire every activation twice.
            var retargeter = RokokoMAGESHandRetargeter.Active;
            bool retargeterOwnsTrigger = retargeter != null;
            bool wantsTrigger = false;
            if (retargeterOwnsTrigger)
            {
                wantsTrigger = retargeter.IsHandTriggerActive(isLeft);
            }
            else
            {
                int c1 = 0, c2 = 0;
                float indexCurl = MeasureFingerCurl(source,
                    isLeft ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal,
                    isLeft ? HumanBodyBones.LeftIndexIntermediate : HumanBodyBones.RightIndexIntermediate,
                    isLeft ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal,
                    ref c1);
                float middleCurl = MeasureFingerCurl(source,
                    isLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal,
                    isLeft ? HumanBodyBones.LeftMiddleIntermediate : HumanBodyBones.RightMiddleIntermediate,
                    isLeft ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal,
                    ref c2);
                // While holding a tool (gripActive), allow index finger curl to fire trigger even with curled middle finger
                wantsTrigger = state.gripActive ? (indexCurl > 45f) : (indexCurl > 30f && middleCurl < 45f);
            }

            // Grip (whole-hand curl) detection: active when fingers (middle, ring, pinky) curl.
            bool curlGrip = state.gripActive && !state.gripFromPinch
                ? state.smoothedCurlAngle > GraspCurlReleaseAngle
                : state.smoothedCurlAngle > GraspCurlEnterAngle;

            // The 'Yo' / horns sign (index AND little finger straight, middle + ring curled) opens the wrist
            // dashboard; its middle + ring curl must not also start a grab of whatever is next to the hand.
            // A real power grip never has both outer fingers straight. An existing grip is not dropped by this.
            if (curlGrip && !state.gripActive)
            {
                int ci = 0, cl = 0;
                float indexStraight = MeasureFingerCurl(source,
                    isLeft ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal,
                    isLeft ? HumanBodyBones.LeftIndexIntermediate : HumanBodyBones.RightIndexIntermediate,
                    isLeft ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal, ref ci);
                float littleStraight = MeasureFingerCurl(source,
                    isLeft ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal,
                    isLeft ? HumanBodyBones.LeftLittleIntermediate : HumanBodyBones.RightLittleIntermediate,
                    isLeft ? HumanBodyBones.LeftLittleDistal : HumanBodyBones.RightLittleDistal, ref cl);
                if (ci > 0 && cl > 0 && indexStraight < 20f && littleStraight < 20f) curlGrip = false;
            }

            // Precision pinch (thumb-index) grab for delicate objects (cotton, vials, needles).
            // A pinch-started grip must be HELD by the pinch: previously the release test only
            // looked at whole-hand curl, which is low during a pinch, so the grip dropped on the
            // very next frame and re-grabbed the frame after (grab/release oscillation).
            bool pinchGrip = false;
            if (PinchCanGrab)
            {
                pinchGrip = state.gripActive && state.gripFromPinch
                    ? state.smoothedPinchDist < ActivatePinchDistance + PinchReleaseHysteresis
                    : state.smoothedPinchDist < ActivatePinchDistance && state.smoothedCurlAngle < GraspCurlReleaseAngle;
            }

            bool wantsGrip = curlGrip || pinchGrip;

            // Physical Quest buttons are NOT merged here: the native XRDriver already sends their
            // Grip/Trigger events, and duplicating them double-fired onSelect / onActivate.
            var xrDev = InputDevices.GetDeviceAtXRNode(isLeft ? XRNode.LeftHand : XRNode.RightHand);
            float physGripAnalog = 0f, physTriggerAnalog = 0f;
            if (xrDev.isValid)
            {
                xrDev.TryGetFeatureValue(CommonUsages.grip, out physGripAnalog);
                xrDev.TryGetFeatureValue(CommonUsages.trigger, out physTriggerAnalog);
            }

            // 4. Temporal filter.
            bool confirmedGrip    = ApplyTemporalFilter(wantsGrip,    state.gripActive,    ref state.gripOnFrames,    ref state.gripOffFrames,    confirmFrames);
            bool confirmedTrigger = ApplyTemporalFilter(wantsTrigger, state.triggerActive, ref state.triggerOnFrames, ref state.triggerOffFrames, confirmFrames);

            // Track how the current grip was started: a pinch grip upgrades to a normal grip
            // once the hand closes fully, so it can then be held with a relaxed pinch.
            if (confirmedGrip && !state.gripActive)
                state.gripFromPinch = !curlGrip && pinchGrip;
            else if (confirmedGrip && state.gripFromPinch && state.smoothedCurlAngle > GraspCurlEnterAngle)
                state.gripFromPinch = false;
            else if (!confirmedGrip)
                state.gripFromPinch = false;

            // 5. Analog ramp.
            float gripTarget    = confirmedGrip    ? 1f : 0f;
            float triggerTarget = confirmedTrigger ? 1f : 0f;

            if (state.smoothedCurlAngle > 0f)
            {
                float norm = Mathf.InverseLerp(GraspCurlReleaseAngle * 0.5f, GraspCurlEnterAngle, state.smoothedCurlAngle);
                gripTarget = Mathf.Max(gripTarget, norm);
            }
            if (state.smoothedPinchDist > 0f && state.smoothedPinchDist < ActivatePinchDistance * 2f)
            {
                float norm = 1f - Mathf.InverseLerp(0f, ActivatePinchDistance * 2f, state.smoothedPinchDist);
                triggerTarget = Mathf.Max(triggerTarget, norm);
            }

            float smoothRate        = 1f - Mathf.Pow(0.05f, dt * 10f);
            state.gripAnalog        = Mathf.Lerp(state.gripAnalog,    gripTarget,    smoothRate);
            state.triggerAnalog     = Mathf.Lerp(state.triggerAnalog, triggerTarget, smoothRate);

            // 6. Send state-change events.
            if (confirmedGrip != state.gripActive)
            {
                state.gripActive = confirmedGrip;
                SendButtonChange(confirmedGrip, device, DriverEvent.Feature.Grip);
            }
            if (confirmedTrigger != state.triggerActive)
            {
                state.triggerActive = confirmedTrigger;
                if (!retargeterOwnsTrigger)
                {
                    SendButtonChange(confirmedTrigger, device, DriverEvent.Feature.Trigger);
                }
                else if (confirmedTrigger ? state.gripActive : state.toolTriggerSent)
                {
                    // Squeezing a HELD tool (pump, syringe plunger, scissors) must reach MAGES as a real
                    // Trigger press, like a controller trigger: the retargeter's direct activate call alone
                    // registered no presses. Free-hand pinches stay UI clicks owned by the retargeter, so
                    // nothing fires twice.
                    SendButtonChange(confirmedTrigger, device, DriverEvent.Feature.Trigger);
                    state.toolTriggerSent = confirmedTrigger;
                }
            }

            // 7. Analog intensities. The XRDriver sends the physical controller's analog grip/trigger
            // (usually 0 for an idle controller) EVERY frame, and this companion driver updates after
            // it, so the glove value must also be sent every frame or it is overwritten next frame.
            float gripOut    = Mathf.Max(state.gripAnalog,    physGripAnalog);
            float triggerOut = Mathf.Max(state.triggerAnalog, physTriggerAnalog);
            if (gripOut > 0.001f || state.lastSentGripAnalog > 0.001f)
            {
                state.lastSentGripAnalog = gripOut;
                Send(DriverEvent.Kind.Input, device, DriverEvent.Feature.Grip, DriverEvent.ValueType.Absolute1D, gripOut);
            }
            if (triggerOut > 0.001f || state.lastSentTriggerAnalog > 0.001f)
            {
                state.lastSentTriggerAnalog = triggerOut;
                Send(DriverEvent.Kind.Input, device, DriverEvent.Feature.Trigger, DriverEvent.ValueType.Absolute1D, triggerOut);
            }
        }

        private void ReleaseAll()
        {
            if (leftGesture.gripActive)
                SendButtonChange(false, DriverEvent.SourceDevice.LeftController, DriverEvent.Feature.Grip);
            if (rightGesture.gripActive)
                SendButtonChange(false, DriverEvent.SourceDevice.RightController, DriverEvent.Feature.Grip);
            // Trigger events are only sent by this driver when the retargeter is absent (see UpdateHandGestures).
            bool sentTriggers = RokokoMAGESHandRetargeter.Active == null;
            if ((sentTriggers && leftGesture.triggerActive) || leftGesture.toolTriggerSent)
                SendButtonChange(false, DriverEvent.SourceDevice.LeftController, DriverEvent.Feature.Trigger);
            if ((sentTriggers && rightGesture.triggerActive) || rightGesture.toolTriggerSent)
                SendButtonChange(false, DriverEvent.SourceDevice.RightController, DriverEvent.Feature.Trigger);

            leftGesture  = default;
            rightGesture = default;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Temporal filter
        // ─────────────────────────────────────────────────────────────────────

        private static bool ApplyTemporalFilter(bool wants, bool current,
            ref int onFrames, ref int offFrames, int required)
        {
            if (wants) { onFrames++;  offFrames = 0; }
            else       { offFrames++; onFrames  = 0; }

            if (!current && onFrames  >= required) return true;
            if ( current && offFrames >= required) return false;
            return current;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Grip (curl) measurement
        // ─────────────────────────────────────────────────────────────────────

        private static float MeasureGraspCurl(bool isLeft, RokokoHandStreamSource src)
        {
            float total = 0f;
            int   count = 0;

            total += MeasureFingerCurl(src,
                isLeft ? HumanBodyBones.LeftMiddleProximal    : HumanBodyBones.RightMiddleProximal,
                isLeft ? HumanBodyBones.LeftMiddleIntermediate: HumanBodyBones.RightMiddleIntermediate,
                isLeft ? HumanBodyBones.LeftMiddleDistal      : HumanBodyBones.RightMiddleDistal,
                ref count);

            total += MeasureFingerCurl(src,
                isLeft ? HumanBodyBones.LeftRingProximal    : HumanBodyBones.RightRingProximal,
                isLeft ? HumanBodyBones.LeftRingIntermediate: HumanBodyBones.RightRingIntermediate,
                isLeft ? HumanBodyBones.LeftRingDistal      : HumanBodyBones.RightRingDistal,
                ref count);

            total += MeasureFingerCurl(src,
                isLeft ? HumanBodyBones.LeftLittleProximal    : HumanBodyBones.RightLittleProximal,
                isLeft ? HumanBodyBones.LeftLittleIntermediate: HumanBodyBones.RightLittleIntermediate,
                isLeft ? HumanBodyBones.LeftLittleDistal      : HumanBodyBones.RightLittleDistal,
                ref count);

            return count > 0 ? total / count : 0f;
        }

        private static float MeasureFingerCurl(RokokoHandStreamSource src,
            HumanBodyBones prox, HumanBodyBones inter, HumanBodyBones dist, ref int count)
        {
            if (!src.TryGetBonePose(prox,  out Pose proxPose)  ||
                !src.TryGetBonePose(inter, out Pose interPose) ||
                !src.TryGetBonePose(dist,  out Pose distPose))
                return 0f;

            Vector3 dirA = (interPose.position - proxPose.position).normalized;
            Vector3 dirB = (distPose.position  - interPose.position).normalized;

            if (dirA.sqrMagnitude < 0.001f || dirB.sqrMagnitude < 0.001f)
                return 0f;

            count++;
            return Vector3.Angle(dirA, dirB);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Pinch measurement
        // ─────────────────────────────────────────────────────────────────────

        private static float MeasurePinchDistance(bool isLeft, RokokoHandStreamSource src)
        {
            HumanBodyBones thumb = isLeft ? HumanBodyBones.LeftThumbDistal  : HumanBodyBones.RightThumbDistal;
            HumanBodyBones index = isLeft ? HumanBodyBones.LeftIndexDistal  : HumanBodyBones.RightIndexDistal;

            if (!src.TryGetFingertipOrDistal(thumb, out Vector3 thumbPos) ||
                !src.TryGetFingertipOrDistal(index, out Vector3 indexPos))
            {
                return float.MaxValue;
            }

            return Vector3.Distance(thumbPos, indexPos);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Event helpers
        // ─────────────────────────────────────────────────────────────────────

        private void SendButtonChange(bool newState, DriverEvent.SourceDevice device, DriverEvent.Feature feature)
        {
            Send(DriverEvent.Kind.Input, device, feature,
                 DriverEvent.ValueType.DigitalStateChange, newState);
        }

        private void Send(DriverEvent.Kind kind, DriverEvent.SourceDevice device,
                          DriverEvent.Feature feature, DriverEvent.ValueType valueType, object value)
        {
            if (cachedDm == null)
                cachedDm = Hub.Instance?.Get<DeviceManagerModule>() as MAGES.DeviceManager.MAGESDeviceManagerV2;
            var dm = cachedDm;

            DriverEvent evt        = DriverEvent.GetFromPool();
            // Tag with ActiveDriver (XRDriver) or DriverOverride so MAGESDeviceManager accepts the event without dropping it
            evt.Driver             = (dm != null && dm.ActiveDriver != null) ? dm.ActiveDriver : (dm?.DriverOverride ?? this);
            evt.EventKind          = kind;
            evt.EventSource        = device;
            evt.EventSourceFeature = feature;
            evt.EventValueType     = valueType;
            evt.EventValue         = value;

            onDriverEvent.Invoke(evt);

            evt.ReturnToPool();
        }
    }
}
