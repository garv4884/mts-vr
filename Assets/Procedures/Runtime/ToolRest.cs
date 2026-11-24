namespace OramaVR.Procedures
{
    using System.Collections;
    using MAGES.Interaction.Interactables;
    using UnityEngine;

    /// <summary>
    /// On every generated tool. Tools are no longer destroyed when a step ends (that made them vanish from the
    /// trainee's hand); instead, when the trainee lets go of a tool it glides back to its rest pose - its slot
    /// on the tray - and stays there, ready to be picked up again. Items taken off the patient (BP cuff,
    /// oximeter, tourniquet, stethoscope, retractor) get a tray slot as their rest pose from the builder.
    /// Disposal steps suspend it (<see cref="DisposeHook"/>) so the item can drop into the bin instead.
    /// Props that are pressed in place (<see cref="PressableTool"/>) already return home on their own.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ToolRest : MonoBehaviour
    {
        private const float GlideSeconds = 0.45f;

        [SerializeField] private Vector3 restPosition;
        [SerializeField] private Quaternion restRotation = Quaternion.identity;
        [SerializeField] private bool hasRest;

        private BaseInteractable interactable;
        private Rigidbody body;
        private bool wasSelected;
        private Coroutine gliding;
        private Transform heldNearTarget; // insert target the tool was at (last frame it was held)
        private MAGES.SceneGraph.InsertBehavior insert;

        /// <summary>While true, releasing the tool lets it fall (it is being dropped into a bin).</summary>
        public bool Suspended { get; set; }

        /// <summary>
        /// Fixed in place on the patient or a pole (suture tie, roller clamp): the hand locks onto it while it is
        /// pressed, like the Vaccine syringe. ToolRest then leaves its kinematic settings and position alone.
        /// </summary>
        public bool Fixed { get; set; }

        /// <summary>Editor: sets the pose the tool returns to (defaults to where it spawns).</summary>
        public void SetRest(Vector3 position, Quaternion rotation)
        {
            restPosition = position;
            restRotation = rotation;
            hasRest = true;
        }

        private void Start()
        {
            interactable = GetComponent<BaseInteractable>();
            body = GetComponent<Rigidbody>();
            if (!hasRest) SetRest(transform.position, transform.rotation);
        }

        private void Update()
        {
            if (interactable == null || Fixed) return;
            bool selected = interactable.IsSelected;
            if (selected)
            {
                if (gliding != null)
                {
                    StopCoroutine(gliding);
                    gliding = null;
                }

                interactable.DisableKinematicOnSelectEnter = true; // follow the hand
                heldNearTarget = InsertTarget();
            }
            else if (wasSelected && !Suspended && !TryGetComponent<PressableTool>(out _))
            {
                gliding = StartCoroutine(Glide());
            }

            wasSelected = selected;
        }

        private IEnumerator Glide()
        {
            yield return null; // let MAGES finish the release (and any insert snap) first
            if (interactable == null || interactable.IsSelected) yield break;

            // Released ON its target (cuff on the arm, oximeter on the finger, dressing on the wound): that release is
            // MAGES placing it, which swaps the tool for the placed version a moment later. Gliding back to the tray
            // here made every placed item fly off to the tray, vanish, then reappear on the patient. Hold it on the
            // target instead; only if the placement is not accepted (wrong angle, step not active) does it go home.
            var target = heldNearTarget;
            heldNearTarget = null;
            if (target != null)
            {
                if (body != null) body.isKinematic = true;
                if (target != null) transform.SetPositionAndRotation(target.position, target.rotation);
                for (float w = 0f; w < 1.5f; w += Time.deltaTime)
                {
                    yield return null;
                    if (this == null || interactable == null || !isActiveAndEnabled) yield break; // swapped: placed
                    if (interactable.IsSelected) { gliding = null; yield break; }                // picked up again
                }
            }

            if (body != null)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                body.isKinematic = true;
            }

            Vector3 p0 = transform.position;
            Quaternion r0 = transform.rotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / GlideSeconds)
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                transform.SetPositionAndRotation(Vector3.Lerp(p0, restPosition, k), Quaternion.Slerp(r0, restRotation, k));
                yield return null;
            }

            transform.SetPositionAndRotation(restPosition, restRotation);
            gliding = null;
        }

        /// <summary>The insert target this tool was let go on (within 12 cm of it), or null.</summary>
        private Transform InsertTarget()
        {
            if (insert == null) insert = GetComponent<MAGES.SceneGraph.InsertBehavior>();
            if (insert == null || insert.FinalPosition == null) return null;
            var t = insert.FinalPosition.transform;
            if (!t.gameObject.activeInHierarchy) return null;
            return Vector3.Distance(t.position, transform.position) < 0.12f ? t : null;
        }
    }
}
