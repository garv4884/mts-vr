namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES.Interaction.Interactables;
    using UnityEngine;

    /// <summary>
    /// For "press N times" props (BP bulb and valve, roller clamp, drip chamber, sanitizer pump, flush syringe).
    /// - Grabbed: the object follows the hand. Before, it was locked in place, so MAGES pulled the hand to it.
    /// - Pressed (trigger / pinch): the visual squeezes, so each press can be seen.
    /// - Released: it glides back to where it rests (bed, pole, counter) instead of falling or floating.
    /// Added at runtime by <see cref="PressableHook"/> on the action that uses the object.
    /// </summary>
    public sealed class PressableTool : MonoBehaviour
    {
        private const float ReturnSeconds = 0.35f;
        private const float SqueezeSpeed = 18f;
        private static readonly Vector3 Squeezed = new Vector3(0.78f, 0.78f, 1.08f);

        private BaseInteractable interactable;
        private Rigidbody body;
        private Transform visual;
        private Vector3 visualScale;
        private Pose home;
        private bool wasSelected;
        private float squeeze;
        private Coroutine returning;

        public static void Attach(GameObject go)
        {
            if (go != null && go.GetComponent<PressableTool>() == null) go.AddComponent<PressableTool>();
        }

        private void Start()
        {
            interactable = GetComponent<BaseInteractable>();
            body = GetComponent<Rigidbody>();
            visual = transform.Find("Visual");
            if (visual != null) visualScale = visual.localScale;
            home = new Pose(transform.position, transform.rotation);

            if (interactable != null)
            {
                interactable.DisableKinematicOnSelectEnter = true;   // follows the hand
                interactable.EnableKinematicOnSelectExit = true;     // never drops
            }

            if (body != null)
            {
                body.constraints = RigidbodyConstraints.None;
                body.isKinematic = true;
            }
        }

        private void Update()
        {
            if (interactable == null) return;

            bool selected = interactable.IsSelected;
            if (selected && returning != null)
            {
                StopCoroutine(returning);
                returning = null;
            }

            if (wasSelected && !selected) returning = StartCoroutine(ReturnHome());
            wasSelected = selected;

            if (visual != null)
            {
                float target = interactable.IsActivated ? 1f : 0f;
                squeeze = Mathf.MoveTowards(squeeze, target, SqueezeSpeed * Time.deltaTime);
                visual.localScale = Vector3.Scale(visualScale, Vector3.Lerp(Vector3.one, Squeezed, squeeze));
            }
        }

        private IEnumerator ReturnHome()
        {
            yield return null; // let MAGES finish the release
            if (body != null)
            {
                body.isKinematic = true;
                body.linearVelocity = Vector3.zero;
            }

            Vector3 p0 = transform.position;
            Quaternion r0 = transform.rotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / ReturnSeconds)
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                transform.SetPositionAndRotation(Vector3.Lerp(p0, home.position, k), Quaternion.Slerp(r0, home.rotation, k));
                yield return null;
            }

            transform.SetPositionAndRotation(home.position, home.rotation);
            returning = null;
        }
    }
}
