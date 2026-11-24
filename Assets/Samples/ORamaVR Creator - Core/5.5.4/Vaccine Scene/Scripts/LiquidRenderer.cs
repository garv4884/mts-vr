namespace MAGES.ExampleScene
{
    using UnityEngine;

    /// <summary>
    /// Simulates a liquid effect on a mesh.
    /// Optimized for high performance and zero per-frame string hashing.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    [RequireComponent(typeof(MeshFilter))]
    [ExecuteInEditMode]
    public class LiquidRenderer : MonoBehaviour
    {
        private static readonly int VarianceXProp = Shader.PropertyToID("_VarianceX");
        private static readonly int VarianceYProp = Shader.PropertyToID("_VarianceY");
        private static readonly int InvertLiquidProp = Shader.PropertyToID("_InvertLiquid");
        private static readonly int FillAmountProp = Shader.PropertyToID("_FillAmount");

        [Range(0, 1)]
        [SerializeField]
        private float fill = 0.5f;

        [Tooltip("How thick the liquid is. Affects the movement of the simulation")]
        [Range(0, 1)]
        [SerializeField]
        private float liquidThickness = 0.5f;

        [Tooltip("Is the liquid inverted. (Invert gravity).")]
        [SerializeField]
        private bool isInverted = false;

        private float maxDisturbance;
        private float disturbanceSpeed;
        private float twoPiDisturbanceSpeed;
        private float recovery;
        private float density;

        private Mesh mesh;
        private Renderer rend;
        private Material targetMaterial;
        private Rigidbody rb;
        private Vector2 addVariance;
        private float currPhase;
        private float currTime;
        private Vector3 velocity;
        private Vector3 angularVelocity;
        private float deltaTime;
        private Vector2 variance;
        private Vector3 finalPos;

        private void Awake()
        {
            var mf = GetComponent<MeshFilter>();
            mesh = mf != null ? mf.sharedMesh : null;
            rend = GetComponent<Renderer>();
            targetMaterial = rend != null ? rend.sharedMaterial : null;
            rb = transform.root.GetComponent<Rigidbody>();

            RecalculateThicknessConstants();

            if (mesh == null || rend == null || rb == null)
            {
                Debug.LogError("LiquidRenderer: Missing required components.", transform);
                if (Application.isPlaying)
                {
                    Destroy(this);
                }
            }
        }

        private void OnValidate()
        {
            RecalculateThicknessConstants();
        }

        private void RecalculateThicknessConstants()
        {
            float thicknessScaled = liquidThickness * 0.3f;
            density = thicknessScaled * 10f;
            disturbanceSpeed = 1f - thicknessScaled;
            twoPiDisturbanceSpeed = 2f * Mathf.PI * disturbanceSpeed;
            maxDisturbance = (1f - thicknessScaled) * 0.03f;
            recovery = 1f - thicknessScaled;
        }

        private void Update()
        {
            if (targetMaterial == null)
            {
                if (rend != null)
                {
                    targetMaterial = rend.sharedMaterial;
                }
                if (targetMaterial == null) return;
            }

            if (rb == null)
            {
                return;
            }

            if (!rb.isKinematic)
            {
                velocity = rb.linearVelocity;
                angularVelocity = rb.angularVelocity;
            }
            else
            {
                velocity = Vector3.zero;
                angularVelocity = Vector3.zero;
            }

            deltaTime = Time.deltaTime;
            variance = Vector2.zero;

            currTime += deltaTime;

            if (deltaTime != 0f)
            {
                // Calculate variation for the current frame
                addVariance.x = Mathf.Lerp(addVariance.x, 0f, deltaTime * recovery);
                addVariance.y = Mathf.Lerp(addVariance.y, 0f, deltaTime * recovery);

                float velMagSum = velocity.magnitude + angularVelocity.magnitude;
                currPhase = Mathf.Lerp(
                    currPhase,
                    Mathf.Sin(twoPiDisturbanceSpeed * currTime),
                    deltaTime * Mathf.Clamp(velMagSum, density, 10f));

                variance.x = addVariance.x * currPhase;
                variance.y = addVariance.y * currPhase;

                // Prepare variation for next frame based on current
                addVariance.x += Mathf.Clamp(
                    (velocity.x + (velocity.y * 0.2f) + angularVelocity.z + angularVelocity.y) * maxDisturbance,
                    -maxDisturbance,
                    maxDisturbance);
                addVariance.y += Mathf.Clamp(
                    (velocity.z + (velocity.y * 0.2f) + angularVelocity.x + angularVelocity.y) * maxDisturbance,
                    -maxDisturbance,
                    maxDisturbance);
            }

            targetMaterial.SetFloat(VarianceXProp, variance.x);
            targetMaterial.SetFloat(VarianceYProp, variance.y);
            targetMaterial.SetFloat(InvertLiquidProp, isInverted ? 1f : 0f);

            if (mesh != null)
            {
                finalPos = transform.TransformPoint(mesh.bounds.center) - transform.position;

                if (isInverted)
                {
                    finalPos.y -= fill;
                }
                else
                {
                    finalPos.y -= (1f - fill);
                }

                targetMaterial.SetVector(FillAmountProp, finalPos);
            }
        }
    }
}
