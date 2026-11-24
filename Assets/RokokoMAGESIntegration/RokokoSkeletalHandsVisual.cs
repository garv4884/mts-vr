namespace OramaVR.RokokoMAGES
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// A dependency-free diagnostic glove visual. MAGES' default rig has controller
    /// anchors but no finger skeleton, so this renders the Rokoko Humanoid hand and
    /// all five streamed finger chains as lightweight capsules at runtime.
    /// It has no colliders and does not participate in MAGES physics/interactions.
    /// </summary>
    [DefaultExecutionOrder(10001)]
    public sealed class RokokoSkeletalHandsVisual : MonoBehaviour
    {
        [SerializeField, Min(0.002f)] private float fingerRadius = 0.009f;
        [SerializeField, Min(0.01f)] private float palmRadius = 0.035f;
        [SerializeField] private Color leftHandColor = new Color(0.12f, 0.72f, 1f, 1f);
        [SerializeField] private Color rightHandColor = new Color(1f, 0.42f, 0.18f, 1f);

        private readonly List<Segment> segments = new List<Segment>();
        private readonly List<Palm> palms = new List<Palm>();
        private Material leftMaterial;
        private Material rightMaterial;

        private struct Segment
        {
            public HumanBodyBones from;
            public HumanBodyBones to;
            public Transform transform;
        }

        private struct Palm
        {
            public HumanBodyBones bone;
            public Transform transform;
        }

        private void Awake()
        {
            leftMaterial = CreateMaterial(leftHandColor);
            rightMaterial = CreateMaterial(rightHandColor);
            CreateHand(true, leftMaterial);
            CreateHand(false, rightMaterial);
        }

        private void LateUpdate()
        {
            RokokoHandStreamSource source = RokokoHandStreamSource.Active;
            bool visible = source != null && source.IsReady;

            Transform rigRoot = MAGES.Hub.Instance?.Rig?.transform;
            Transform newtonRoot = source?.RokokoAnimator?.transform;
            bool applyRigTransform = rigRoot != null && newtonRoot != null;

            Vector3 ConvertPos(Vector3 pos)
            {
                return applyRigTransform ? rigRoot.TransformPoint(newtonRoot.InverseTransformPoint(pos)) : pos;
            }

            Quaternion ConvertRot(Quaternion rot)
            {
                return applyRigTransform ? rigRoot.rotation * (Quaternion.Inverse(newtonRoot.rotation) * rot) : rot;
            }

            foreach (Palm palm in palms)
            {
                if (visible && source.TryGetBonePose(palm.bone, out Pose pose))
                {
                    palm.transform.gameObject.SetActive(true);
                    palm.transform.SetPositionAndRotation(ConvertPos(pose.position), ConvertRot(pose.rotation));
                }
                else
                {
                    palm.transform.gameObject.SetActive(false);
                }
            }

            foreach (Segment segment in segments)
            {
                if (visible && source.TryGetBonePose(segment.from, out Pose from) && source.TryGetBonePose(segment.to, out Pose to))
                {
                    segment.transform.gameObject.SetActive(true);
                    SetSegment(segment.transform, ConvertPos(from.position), ConvertPos(to.position), fingerRadius);
                }
                else
                {
                    segment.transform.gameObject.SetActive(false);
                }
            }
        }

        private void CreateHand(bool isLeft, Material material)
        {
            HumanBodyBones hand = isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
            Transform palm = CreatePrimitive("Rokoko " + (isLeft ? "Left" : "Right") + " Palm", PrimitiveType.Sphere, material);
            palm.localScale = Vector3.one * (palmRadius * 2f);
            palms.Add(new Palm { bone = hand, transform = palm });

            HumanBodyBones[] fingers = isLeft
                ? new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal }
                : new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal };
            HumanBodyBones[] intermediate = isLeft
                ? new[] { HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftLittleIntermediate }
                : new[] { HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightLittleIntermediate };
            HumanBodyBones[] distal = isLeft
                ? new[] { HumanBodyBones.LeftThumbDistal, HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftLittleDistal }
                : new[] { HumanBodyBones.RightThumbDistal, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightRingDistal, HumanBodyBones.RightLittleDistal };

            for (int i = 0; i < fingers.Length; i++)
            {
                AddSegment(hand, fingers[i], material, isLeft, i, "metacarpal");
                AddSegment(fingers[i], intermediate[i], material, isLeft, i, "proximal");
                AddSegment(intermediate[i], distal[i], material, isLeft, i, "intermediate");
            }
        }

        private void AddSegment(HumanBodyBones from, HumanBodyBones to, Material material, bool isLeft, int finger, string part)
        {
            Transform transform = CreatePrimitive("Rokoko " + (isLeft ? "Left" : "Right") + " Finger " + finger + " " + part, PrimitiveType.Capsule, material);
            segments.Add(new Segment { from = from, to = to, transform = transform });
        }

        private Transform CreatePrimitive(string objectName, PrimitiveType primitive, Material material)
        {
            GameObject instance = GameObject.CreatePrimitive(primitive);
            instance.name = objectName;
            instance.transform.SetParent(transform, false);
            Collider collider = instance.GetComponent<Collider>();
            if (collider != null)
            {
                Destroy(collider);
            }

            Renderer renderer = instance.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            instance.SetActive(false);
            return instance.transform;
        }

        private void SetSegment(Transform segment, Vector3 start, Vector3 end, float radius)
        {
            Vector3 direction = end - start;
            float length = direction.magnitude;
            if (length < 0.0001f)
            {
                segment.gameObject.SetActive(false);
                return;
            }

            segment.position = (start + end) * 0.5f;
            segment.rotation = Quaternion.FromToRotation(Vector3.up, direction);
            // Unity's primitive capsule has a height of two units along local Y.
            segment.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
        }

        private Material CreateMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Standard")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Sprites/Default");

            if (shader == null)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                shader = temp.GetComponent<Renderer>()?.sharedMaterial?.shader;
                Destroy(temp);
            }

            if (shader == null)
            {
                Debug.LogError("RokokoSkeletalHandsVisual: Unable to locate any compatible shader for hand bones.");
                return null;
            }

            Material material = new Material(shader);
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
            else if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }
            return material;
        }

        private void OnDestroy()
        {
            if (Application.isPlaying)
            {
                Destroy(leftMaterial);
                Destroy(rightMaterial);
            }
            else
            {
                DestroyImmediate(leftMaterial);
                DestroyImmediate(rightMaterial);
            }
        }
    }
}
