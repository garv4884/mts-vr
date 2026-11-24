namespace OramaVR.Procedures
{
    using MAGES;
    using MAGES.Interaction.Interactables;
    using MAGES.Interaction.Interactors;
    using MAGES.SceneGraph;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Attached script on "Perform hand hygiene": an alcohol hand rub done properly instead of "press the spray
    /// twice". 1) Pick up the bottle and spray once into the palm. 2) Put it down. 3) Rub the hands together:
    /// both hands empty, close together and moving against each other; a counter shows the progress and the step
    /// completes at 100 % (about 6-8 s of real rubbing). Works with controllers and with the gloves.
    /// The step's own press count is set unreachable by the builder, so only this hook completes it.
    /// </summary>
    public sealed class HandRubHook : MonoBehaviour
    {
        /// <summary>Editor auto-player: it drives one hand only, so the rubbing is accepted once dispensed.</summary>
        public static bool TestAssist;

        private const float CloseDistance = 0.16f;   // palms within this (m) count as together
        private const float RubNeeded = 0.9f;        // metres of relative hand motion for a full rub

        private BaseActionData action;
        private BaseInteractable bottle;
        private Transform left, right;
        private TextMeshPro counter;
        private bool dispensed, wasActivated, done;
        private float rubbed;
        private Vector3 lastDelta;
        private bool haveLast;

        public void ActionInitialized(BaseActionData data)
        {
            action = data;
            var go = ProcedureHookUtil.GetSpawnedInteractable(data);
            bottle = go != null ? go.GetComponent<BaseInteractable>() : null;
            BuildCounter(go != null ? go.transform.position : Vector3.zero);
            Show("Spray once into your palm");
        }

        public void ActionPerformed(BaseActionData data) => Cleanup();

        private void OnDestroy() => Cleanup();

        private void Update()
        {
            if (done || action == null) return;

            if (!dispensed)
            {
                bool activated = bottle != null && bottle.IsActivated;
                if (activated && !wasActivated)
                {
                    dispensed = true;
                    Show("Put the bottle down and rub your hands together - 0%");
                }

                wasActivated = activated;
                return;
            }

            if (TestAssist)
            {
                Finish();
                return;
            }

            FindHands();
            if (left == null || right == null) return;

            bool empty = !Holding(left) && !Holding(right);
            Vector3 delta = right.position - left.position;
            bool close = delta.magnitude < CloseDistance;
            if (empty && close && haveLast)
            {
                // Rubbing = the hands sliding against each other (relative motion), not moving together.
                rubbed += Mathf.Min((delta - lastDelta).magnitude, 0.05f);
            }

            lastDelta = delta;
            haveLast = true;
            int pct = Mathf.Clamp(Mathf.RoundToInt(100f * rubbed / RubNeeded), 0, 100);
            string hint = !empty ? "Put the bottle down, then rub your hands together"
                : !close ? "Bring your hands together and rub - " + pct + "%"
                : "Rubbing - " + pct + "%";
            Show(hint);
            if (rubbed >= RubNeeded) Finish();

            if (counter != null && Camera.main != null)
            {
                counter.transform.rotation = Quaternion.LookRotation(counter.transform.position - Camera.main.transform.position);
            }
        }

        private void Finish()
        {
            done = true;
            Show("Hands clean");
            var sg = Hub.Instance != null ? Hub.Instance.Get<SceneGraphModule>() as MAGESSceneGraph : null;
            if (sg != null && sg.ActiveActions.Contains(action)) sg.PerformAction(action);
        }

        private void FindHands()
        {
            if (left != null && right != null) return;
            foreach (var hi in FindObjectsByType<HandInteractor>(FindObjectsSortMode.None))
            {
                if (hi.name.EndsWith("L") || hi.name.EndsWith("L(Clone)")) left = hi.transform;
                else right = hi.transform;
            }

            if (left == null || right == null)
            {
                var rig = Hub.Instance != null ? Hub.Instance.Rig : null;
                if (rig != null)
                {
                    left = rig.LeftControllerPoint != null ? rig.LeftControllerPoint.transform : left;
                    right = rig.RightControllerPoint != null ? rig.RightControllerPoint.transform : right;
                }
            }
        }

        private static bool Holding(Transform hand)
        {
            var hi = hand.GetComponentInChildren<HandInteractor>();
            return hi != null && hi.HasSelection;
        }

        private void BuildCounter(Vector3 near)
        {
            var go = new GameObject("[HandRubCounter]");
            go.transform.position = near + Vector3.up * 0.32f;
            counter = go.AddComponent<TextMeshPro>();
            counter.fontSize = 0.16f;
            counter.alignment = TextAlignmentOptions.Center;
            counter.color = new Color(0.55f, 1f, 0.65f);
            counter.outlineWidth = 0.25f;
            counter.outlineColor = new Color32(0, 0, 0, 200);
            counter.rectTransform.sizeDelta = new Vector2(0.7f, 0.12f);
            counter.textWrappingMode = TextWrappingModes.Normal;
        }

        private void Show(string text)
        {
            if (counter != null) counter.text = text;
        }

        private void Cleanup()
        {
            if (counter != null) Destroy(counter.gameObject);
            counter = null;
        }
    }
}
