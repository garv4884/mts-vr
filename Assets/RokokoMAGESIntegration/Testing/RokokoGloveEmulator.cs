// Editor / development tool: a stand-in for Rokoko Studio + Smartgloves, so the whole glove pipeline
// (StudioManager -> Newton actor -> RokokoHandStreamSource -> retargeter / MAGES driver / wrist dashboard)
// can be exercised without hardware. It sends Studio Live frames (JSON v3, LZ4 like Studio) to UDP 14043 on
// this machine: the whole body in Rokoko's own Smartsuit T-pose, the hands placed in front of the trainee and
// the fingers bent into a chosen gesture. Two closed loops use the actual Newton skeleton in the scene:
// the thumb is steered onto the index tip for a pinch, and the right index fingertip can be steered onto any
// world point (e.g. a wrist-dashboard pad). Nothing creates it in a build; tests add it at runtime.

namespace OramaVR.RokokoMAGES.Testing
{
    using System;
    using System.Collections.Generic;
    using System.Net.Sockets;
    using System.Reflection;
    using Rokoko.Core;
    using Rokoko.Helper;
    using UnityEngine;

    [DisallowMultipleComponent]
    public sealed class RokokoGloveEmulator : MonoBehaviour
    {
        public enum Gesture { Open, Fist, Pinch, Yo, Point }

        public static RokokoGloveEmulator Instance { get; private set; }

        [Header("Stream")]
        public string host = "127.0.0.1";
        public int port = 14043;
        public bool useLZ4 = true;
        public float sendRate = 60f;
        public string actorName = "EmulatedGloves";

        [Header("Hands (actor space: x right, y up, z forward; metres from the actor's feet)")]
        public Vector3 leftWrist = new Vector3(-0.17f, 1.12f, 0.33f);
        public Vector3 rightWrist = new Vector3(0.17f, 1.12f, 0.33f);
        public Gesture leftGesture = Gesture.Open, rightGesture = Gesture.Open;
        [Tooltip("Left palm turned up (wrist dashboard pose).")]
        public bool leftPalmUp;
        [Tooltip("Index curl per joint (deg) in the Pinch gesture; the thumb is steered onto the index tip.")]
        public float pinchIndexCurl = 40f;

        [Header("Closed loops")]
        [Tooltip("When set, the right hand is moved until its index fingertip (as the retargeter sees it) is here.")]
        public bool steerRightIndexTip;
        public Vector3 rightIndexTipTarget;
        [Tooltip("Seconds of pure T-pose at start so the retargeter captures its offsets correctly.")]
        public float tposeSeconds = 1.5f;

        public int PacketsSent { get; private set; }
        public float RightTipError { get; private set; } = float.PositiveInfinity;

        static Dictionary<HumanBodyBones, Quaternion> tpose;
        static Dictionary<HumanBodyBones, FieldInfo> fields;

        UdpClient udp;
        float clock, accumulator;
        readonly Quaternion[] thumbFix = { Quaternion.identity, Quaternion.identity };

        public static RokokoGloveEmulator Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[RokokoGloveEmulator]");
            DontDestroyOnLoad(go);
            return go.AddComponent<RokokoGloveEmulator>();
        }

        void Awake()
        {
            Instance = this;
            BuildTables();
        }

        void OnEnable() => udp = new UdpClient();

        void OnDisable()
        {
            try { udp?.Close(); } catch { }
            udp = null;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            if (udp == null) return;
            clock += Time.unscaledDeltaTime;
            accumulator += Time.unscaledDeltaTime;
            if (accumulator < 1f / sendRate) return;
            accumulator = 0f;

            bool tposePhase = clock < tposeSeconds;
            if (!tposePhase)
            {
                SteerThumbs();
                SteerRightTip();
            }

            var body = new BodyFrame();
            foreach (var kv in fields) Set(body, kv.Key, Vector3.zero, tpose[kv.Key]);
            Set(body, HumanBodyBones.Hips, new Vector3(0f, 1f, 0f), tpose[HumanBodyBones.Hips]); // standing, hips at 1 m
            if (!tposePhase)
            {
                PoseHand(body, true, leftWrist, leftGesture, leftPalmUp);
                PoseHand(body, false, rightWrist, rightGesture, false);
            }

            var frame = new LiveFrame_v4
            {
                version = 3,
                fps = sendRate,
                scene = new SceneFrame
                {
                    timestamp = clock,
                    actors = new[]
                    {
                        new ActorFrame
                        {
                            name = actorName,
                            color = new[] { 255, 128, 0 },
                            meta = new ActorFrame.Meta { hasGloves = true, hasLeftGlove = true, hasRightGlove = true, hasBody = false },
                            dimensions = new ActorFrame.Dimensions { totalHeight = 1.8f, hipHeight = 1f },
                            body = body,
                            face = new FaceFrame(),
                        },
                    },
                    characters = new CharacterFrame[0],
                    props = new PropFrame[0],
                },
            };

            byte[] json = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(frame));
            byte[] payload = useLZ4 ? LZ4Wrapper.Compress(json) : json;
            try
            {
                udp.Send(payload, payload.Length, host, port);
                PacketsSent++;
            }
            catch (Exception e)
            {
                Debug.LogWarning("RokokoGloveEmulator: send failed: " + e.Message);
            }
        }

        // Hand orientation in the actor frame: fingers forward (+z), palm down (or up for the left dashboard pose).
        static Quaternion HandRotation(bool left, bool palmUp)
        {
            Quaternion r = Quaternion.AngleAxis(left ? 90f : -90f, Vector3.up); // T-pose fingers (+-x) -> forward
            if (palmUp) r = Quaternion.AngleAxis(left ? -180f : 180f, Vector3.forward) * r;
            return r;
        }

        void PoseHand(BodyFrame body, bool left, Vector3 wrist, Gesture g, bool palmUp)
        {
            Quaternion hand = HandRotation(left, palmUp);
            Set(body, left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, wrist, hand * tpose[left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand]);

            // Per finger curl (degrees per joint): thumb, index, middle, ring, little.
            float[] curl;
            switch (g)
            {
                case Gesture.Fist: curl = new[] { 25f, 75f, 80f, 80f, 80f }; break;
                case Gesture.Pinch: curl = new[] { 0f, pinchIndexCurl, 8f, 8f, 8f }; break;
                case Gesture.Yo: curl = new[] { 0f, 3f, 80f, 80f, 3f }; break;
                case Gesture.Point: curl = new[] { 20f, 3f, 80f, 80f, 80f }; break;
                default: curl = new[] { 0f, 4f, 4f, 4f, 4f }; break;
            }

            // Curl = rotation about the T-pose forward axis (palm down, fingers along +-x), accumulated per joint.
            float sign = left ? 1f : -1f;
            string side = left ? "Left" : "Right";
            string[] names = { "Thumb", "Index", "Middle", "Ring", "Little" };
            string[] joints = { "Proximal", "Intermediate", "Distal" };
            for (int f = 0; f < 5; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    var bone = (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), side + names[f] + joints[j]);
                    if (!fields.ContainsKey(bone)) continue;
                    Quaternion bend = Quaternion.AngleAxis(sign * curl[f] * (j + 1), Vector3.forward);
                    Quaternion extra = f == 0 && g == Gesture.Pinch ? thumbFix[left ? 0 : 1] : Quaternion.identity;
                    Set(body, bone, Vector3.zero, hand * extra * bend * tpose[bone]);
                }
            }
        }

        // ------------------------------------------------------------------ closed loops on the Newton skeleton

        void SteerThumbs()
        {
            var src = RokokoHandStreamSource.Active;
            var animator = src != null ? src.RokokoAnimator : null;
            for (int i = 0; i < 2; i++)
            {
                bool left = i == 0;
                if ((left ? leftGesture : rightGesture) != Gesture.Pinch || animator == null)
                {
                    thumbFix[i] = Quaternion.identity;
                    continue;
                }

                var pivot = animator.GetBoneTransform(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
                if (pivot == null || !src.TryGetFingertipOrDistal(left ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal, out var thumbTip)
                    || !src.TryGetFingertipOrDistal(left ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal, out var indexTip)) continue;

                Vector3 v1 = thumbTip - pivot.position, v2 = indexTip - pivot.position;
                if (v1.sqrMagnitude < 1e-6f || v2.sqrMagnitude < 1e-6f) continue;
                // The thumb's stream rotation is hand * fix * bend * tpose, shown as P * (that) * offset.
                // A world turn delta becomes fix' = (P*hand)^-1 * delta * (P*hand) * fix.
                Quaternion ph = animator.transform.rotation * HandRotation(left, left && leftPalmUp);
                Quaternion delta = Quaternion.FromToRotation(v1, v2);
                Quaternion local = Quaternion.Inverse(ph) * delta * ph;
                thumbFix[i] = Quaternion.Slerp(thumbFix[i], local * thumbFix[i], 0.5f);
            }
        }

        void SteerRightTip()
        {
            if (!steerRightIndexTip) { RightTipError = float.PositiveInfinity; return; }
            var retargeter = RokokoMAGESHandRetargeter.Active;
            var src = RokokoHandStreamSource.Active;
            var animator = src != null ? src.RokokoAnimator : null;
            if (retargeter == null || animator == null || !retargeter.TryGetExactIndexFingertip(false, out var tip)) return;
            Vector3 err = rightIndexTipTarget - tip;
            RightTipError = err.magnitude;
            Vector3 step = Quaternion.Inverse(animator.transform.rotation) * err;
            if (step.magnitude > 0.05f) step = step.normalized * 0.05f;
            rightWrist += step * 0.6f;
        }

        // ------------------------------------------------------------------ Rokoko tables (by reflection, no plugin edits)

        static void BuildTables()
        {
            if (tpose != null) return;
            var tf = typeof(Rokoko.Inputs.Actor).GetField("SmartsuitTPose", BindingFlags.NonPublic | BindingFlags.Static);
            tpose = new Dictionary<HumanBodyBones, Quaternion>((Dictionary<HumanBodyBones, Quaternion>)tf.GetValue(null));

            // Map each HumanBodyBones to its BodyFrame field: stamp every field with a unique x, ask GetBoneFrame.
            fields = new Dictionary<HumanBodyBones, FieldInfo>();
            var all = typeof(BodyFrame).GetFields(BindingFlags.Public | BindingFlags.Instance);
            object probe = new BodyFrame();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].FieldType != typeof(ActorJointFrame)) continue;
                all[i].SetValue(probe, new ActorJointFrame { position = new Vector3Frame { x = i + 1 } });
            }

            foreach (var kv in tpose)
            {
                var jf = ((BodyFrame)probe).GetBoneFrame(kv.Key);
                if (jf == null) continue;
                int idx = Mathf.RoundToInt(jf.Value.position.x) - 1;
                if (idx >= 0 && idx < all.Length) fields[kv.Key] = all[idx];
            }
        }

        static void Set(BodyFrame body, HumanBodyBones bone, Vector3 pos, Quaternion rot)
        {
            if (!fields.TryGetValue(bone, out var f)) return;
            f.SetValue(body, new ActorJointFrame
            {
                position = new Vector3Frame { x = pos.x, y = pos.y, z = pos.z },
                rotation = new Vector4Frame { x = rot.x, y = rot.y, z = rot.z, w = rot.w },
            });
        }
    }
}
