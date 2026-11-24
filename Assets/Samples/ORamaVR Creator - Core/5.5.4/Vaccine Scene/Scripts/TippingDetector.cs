namespace MAGES.ExampleScene
{
    using UnityEngine;
    using UnityEngine.Events;

    /// <summary>
    /// Detects if an object has tipped past a certain threshold angle.
    /// Optimized with precomputed cosine threshold to avoid per-physics-frame Vector3.Angle and Acos calculations.
    /// </summary>
    public class TippingDetector : MonoBehaviour
    {
        /// <summary>
        /// The tipping threshold angle in degrees.
        /// </summary>
        [Range(10f, 170f)]
        [SerializeField]
        [Tooltip("The tipping threshold angle in degrees")]
        private float tippingThreshold = 30.0f;

        /// <summary>
        /// Event triggered when tipping starts.
        /// </summary>
        [SerializeField]
        [Tooltip("Event triggered when tipping starts")]
        private UnityEvent onTipStart;

        /// <summary>
        /// Event triggered when tipping stops.
        /// </summary>
        [SerializeField]
        [Tooltip("Event triggered when tipping stops")]
        private UnityEvent onTipStopped;

        private bool isTipping; // Indicates if the object is currently tipping
        private float cosThreshold;

        /// <summary>
        /// Gets a value indicating whether the object is currently tipping.
        /// </summary>
        public bool IsTipping { get => isTipping; private set => isTipping = value; }

        private void Awake()
        {
            UpdateCosThreshold();
        }

        private void OnValidate()
        {
            UpdateCosThreshold();
        }

        private void UpdateCosThreshold()
        {
            cosThreshold = Mathf.Cos(tippingThreshold * Mathf.Deg2Rad);
        }

        private void FixedUpdate()
        {
            // Vector3.Angle(transform.up, Vector3.up) > tippingThreshold is equivalent to transform.up.y < cosThreshold,
            // replacing expensive Vector3.Angle and Mathf.Acos operations with a single float comparison.
            bool currentlyTipping = transform.up.y < cosThreshold;

            if (currentlyTipping)
            {
                if (!isTipping)
                {
                    isTipping = true;
                    onTipStart?.Invoke();
                }
            }
            else
            {
                if (isTipping)
                {
                    isTipping = false;
                    onTipStopped?.Invoke();
                }
            }
        }
    }
}