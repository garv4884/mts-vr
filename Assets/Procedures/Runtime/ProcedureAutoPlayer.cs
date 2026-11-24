#if UNITY_EDITOR
namespace OramaVR.Procedures.Testing
{
    using System.Collections;
    using System.Collections.Generic;
    using System.Reflection;
    using System.Text;
    using MAGES;
    using MAGES.DeviceManager;
    using MAGES.Interaction.Interactables;
    using MAGES.Interaction.Interactors;
    using MAGES.SceneGraph;
    using TMPro;
    using UnityEngine;
    using UnityEngine.UI;

    /// <summary>
    /// EDITOR-ONLY play-test driver. Plays the active procedure like a trainee with a Quest controller:
    /// moves the tracked right-controller point (what the real controller does), presses GRIP to grab and
    /// TRIGGER to activate through the MAGES DeviceManager, carries tools into targets / use zones, pulls
    /// removable objects off and answers questions through their UI buttons.
    /// Every step is logged OK / FAIL with diagnostics; a failed step is force-performed so the run continues.
    /// Start it in Play mode: <c>ProcedureAutoPlayer.Run()</c>; read <see cref="Report"/>.
    /// </summary>
    [DefaultExecutionOrder(-10000)] // input must arrive before MAGES processes interactors this frame
    public class ProcedureAutoPlayer : MonoBehaviour
    {
        private const float StepTimeout = 6f;

        private static readonly StringBuilder Log = new StringBuilder();
        private static ProcedureAutoPlayer current;

        private MAGESSceneGraph sg;
        private MAGESDeviceManagerV2 dm;
        private MethodInfo receive;
        private BaseInteractor hand;
        private Transform ctrl;
        private Transform head;
        private int ok, failed, manualGrabs, gripGrabs, hoverHits;

        public static bool Finished { get; private set; }

        /// <summary>Video mode: eased, unhurried hand moves (instead of the tester's snaps) and a published work point.</summary>
        public static bool Cinematic;

        /// <summary>Where the current step happens (the tool being reached for, or where it is going), for the video camera.</summary>
        public static Vector3? Focus { get; private set; }

        /// <summary>The current step's name, for the video caption.</summary>
        public static string StepName { get; private set; }

        /// <summary>When set, a Game-view screenshot is saved here after every step (visual review).</summary>
        public static string CaptureDir;

        private int captureIndex;

        public static string Report => Log.ToString();

        public static string Run()
        {
            if (current != null) Destroy(current.gameObject);
            Log.Clear();
            Finished = false;
            Focus = null;
            StepName = null;
            current = new GameObject("[ProcedureAutoPlayer]").AddComponent<ProcedureAutoPlayer>();
            return "started";
        }

        /// <summary>Diagnostics: sweeps the right hand through a grid around an object and logs where it hovers.</summary>
        public static string ProbeHover(string objectName)
        {
            if (current != null) Destroy(current.gameObject);
            Log.Clear();
            Finished = false;
            var p = new GameObject("[HoverProbe]").AddComponent<ProcedureAutoPlayer>();
            p.probeTarget = objectName;
            current = p;
            return "probing";
        }

        private string probeTarget;

        private IEnumerator Probe()
        {
            yield return new WaitForSeconds(0.5f);
            var rig = Hub.Instance.Rig;
            ctrl = rig.RightControllerPoint.transform;
            foreach (var i in FindObjectsByType<BaseInteractor>(FindObjectsSortMode.None))
            {
                if (i.name.EndsWith("R") && i is HandInteractor && i.isActiveAndEnabled) hand = i;
            }

            var obj = GameObject.Find(probeTarget);
            var col = SolidOrAny(obj);
            Vector3 c = col.bounds.center;
            int hits = 0, tries = 0;
            for (int x = -3; x <= 3; x++)
            {
                for (int y = -1; y <= 4; y++)
                {
                    for (int z = -3; z <= 3; z++)
                    {
                        Vector3 off = new Vector3(x, y, z) * 0.03f;
                        ctrl.position = c + Vector3.up * 0.4f;
                        yield return new WaitForSeconds(0.12f);
                        ctrl.position = c + off;
                        yield return new WaitForSeconds(0.25f);
                        tries++;
                        if (hand.HasHover)
                        {
                            hits++;
                            string what = hand.HoveredInteractable is Component hc ? hc.name : "?";
                            if (hits <= 12) Line("hover " + what + " at offset " + off.ToString("F2"));
                        }
                    }
                }
            }

            Line("probe " + probeTarget + ": " + hits + "/" + tries + " positions hovered");
            Finished = true;
        }

        private IEnumerator Start()
        {
            if (probeTarget != null)
            {
                yield return Probe();
                yield break;
            }

            yield return new WaitForSeconds(1.5f);
            sg = Hub.Instance.Get<SceneGraphModule>() as MAGESSceneGraph;
            dm = Hub.Instance.Get<DeviceManagerModule>() as MAGESDeviceManagerV2;
            receive = typeof(MAGESDeviceManagerV2).GetMethod("OnDriverEventReceived", BindingFlags.NonPublic | BindingFlags.Instance);
            var rig = Hub.Instance.Rig;
            head = rig.HeadCamera.transform;
            ctrl = rig.RightControllerPoint.transform;
            foreach (var i in FindObjectsByType<BaseInteractor>(FindObjectsSortMode.None))
            {
                if (i.name.EndsWith("R") && i is HandInteractor && i.isActiveAndEnabled) hand = i;
            }

            Line("scene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " hand=" + (hand ? hand.name : "NONE") +
                 " driver=" + (dm.ActiveDriver != null ? dm.ActiveDriver.GetType().Name : "none") +
                 " input=" + OramaVR.RokokoMAGES.RokokoInputMode.Current);

            int guard = 0;
            while (sg.ActiveActions.Count > 0 && guard++ < 60)
            {
                var a = sg.ActiveActions[0];
                bool end = a is EndActionData;
                yield return RunAction(a);
                if (end) break;
            }

            Line("RESULT ok=" + ok + " failed=" + failed + " (grabs: grip=" + gripGrabs + " manual=" + manualGrabs + ", hovered before grip=" + hoverHits + ")");
            Finished = true;
        }

        // ------------------------------------------------------------------ per action

        private IEnumerator RunAction(BaseActionData a)
        {
            string name = new UnityEditor.SerializedObject(a).FindProperty("actionName").stringValue;
            string kind = a.GetType().Name.Replace("ActionData", string.Empty);
            StepName = name;
            yield return new WaitForSeconds(Cinematic ? 0.5f : 0.8f);
            CheckHands(name);
            yield return CheckSettling(a, name);
            float t0 = Time.time;
            string note = string.Empty;

            // Realism check: a tool kept from an earlier step must be reused, not spawned a second time.
            var spawnedNow = ProcedureHookUtil.GetSpawnedInteractable(a);
            if (spawnedNow != null)
            {
                int copies = 0;
                foreach (var it in FindObjectsByType<BaseInteractable>(FindObjectsSortMode.None))
                {
                    if (it != null && it.isActiveAndEnabled && it.name == spawnedNow.name) copies++;
                }

                if (copies > 1) Line("WARN \"" + name + "\": " + copies + " copies of " + spawnedNow.name + " in the scene");
            }

            switch (a)
            {
                case StartActionData _:
                    yield return new WaitForSeconds(2f);
                    LogUi("start");
                    Capture("start_menu");
                    sg.PerformAction(a);
                    break;

                case EndActionData _:
                    yield return new WaitForSeconds(2.5f);
                    CheckReport();
                    LogUi("end");
                    Capture("report");
                    yield return new WaitForSeconds(0.5f);
                    yield break;

                case QuestionActionData _:
                    yield return AnswerQuestion(a, s => note = s);
                    break;

                default:
                    var behaviour = BehaviourFor(a);
                    if (behaviour == null)
                    {
                        note = "no behaviour found in scene";
                        break;
                    }

                    if (behaviour is InsertBehavior ib) yield return DoInsert(ib, s => note = s);
                    else if (behaviour is UseBehavior ub) yield return DoUse(ub, a, s => note = s);
                    else if (behaviour is RemoveBehavior rb) yield return DoRemove(rb, s => note = s);
                    else if (behaviour is ActivateBehavior ab) yield return DoActivate(ab, s => note = s);
                    else note = "unhandled behaviour " + behaviour.GetType().Name;
                    break;
            }

            GameObject heldGo = hand.HasSelection && hand.SelectedInteractable is Component hc && hc != null ? hc.gameObject : null;
            string heldName = heldGo != null ? heldGo.name : null;
            float deadline = Time.time + StepTimeout + (a is QuestionActionData ? 6f : 0f);
            while (sg.ActiveActions.Contains(a) && Time.time < deadline) yield return null;

            bool done = !sg.ActiveActions.Contains(a);

            // Realism check: a tool must never disappear from the trainee's hand, except when it is inserted
            // into its final place (MAGES swaps it for the placed object), dropped into a bin, or a suture tie.
            yield return null;
            if (done && heldName != null && heldGo == null && !(a is InsertActionData) && !heldName.StartsWith("SutureTie"))
            {
                bool dispose = false;
                var scripts = new UnityEditor.SerializedObject(a).FindProperty("attachedScripts");
                for (int i = 0; scripts != null && i < scripts.arraySize; i++)
                {
                    if (scripts.GetArrayElementAtIndex(i).stringValue.Contains("DisposeHook")) dispose = true;
                }

                if (!dispose) Line("WARN \"" + name + "\": " + heldName + " vanished from the hand");
            }
            if (done) ok++;
            else failed++;
            Line((done ? "OK   " : "FAIL ") + kind + " \"" + name + "\" " + (Time.time - t0).ToString("F1") + "s " + note);
            if (!string.IsNullOrEmpty(CaptureDir))
            {
                System.IO.Directory.CreateDirectory(CaptureDir);
                string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                string file = System.IO.Path.Combine(CaptureDir, scene + "_" + (++captureIndex).ToString("00") + "_" + System.Text.RegularExpressions.Regex.Replace(name, "[^A-Za-z0-9]+", "_") + ".png");
                ScreenCapture.CaptureScreenshot(file);
            }

            // A real trainee keeps holding a tool the next step needs (swab: disinfect -> discard).
            yield return null;
            var next = sg.ActiveActions.Count > 0 ? ProcedureHookUtil.GetSpawnedInteractable(sg.ActiveActions[0]) : null;
            bool keep = done && next != null && hand.HasSelection && hand.SelectedInteractable is Component held && held != null && held.gameObject == next;
            if (keep) Trigger(false);
            else yield return ReleaseAll();
            if (!done)
            {
                sg.PerformAction(a);
                yield return new WaitForSeconds(1f);
            }
        }

        private IEnumerator DoInsert(InsertBehavior ib, System.Action<string> note)
        {
            var tool = ib.gameObject;
            var target = ib.FinalPosition;
            float spawnAngle = Quaternion.Angle(tool.transform.rotation, target.transform.rotation);
            string info = "tol=" + ib.AngleTolerance.ToString("F0") + " spawnAngle=" + spawnAngle.ToString("F0") + " dist=" + Vector3.Distance(tool.transform.position, target.transform.position).ToString("F2");
            string grab = null;
            yield return Grab(tool, s => grab = s);
            note(info + grab);
            if (grab != string.Empty) yield break;
            yield return CarryTo(tool.transform, target.transform.position, target.transform.rotation, 3f, ib, a => sg.ActiveActions.Contains(a));
        }

        private IEnumerator DoUse(UseBehavior ub, BaseActionData a, System.Action<string> note)
        {
            var tool = ub.gameObject;
            var spawnedZones = a.GetType().GetProperty("UseCollidersSpawned")?.GetValue(a) as IList;
            Collider zone = FirstCollider(spawnedZones) ?? FirstCollider(ub.UseColliders);
            string info = "time=" + ub.TimetoUse + " trigger=" + ub.IsActivationRequired + (zone == null ? " NO ZONE" : string.Empty);
            string grab = null;
            yield return Grab(tool, s => grab = s);
            note(info + grab);
            if (grab != string.Empty || zone == null) yield break;

            // Bring the tool's collider centre into the zone centre.
            var toolCol = SolidOrAny(tool);
            Vector3 offset = toolCol != null ? toolCol.bounds.center - tool.transform.position : Vector3.zero;

            // Rub steps: wipe every spot (RubHook completes the step when the last one is gone).
            yield return new WaitForSeconds(0.3f);
            if (RubHook.ActiveSpots.Count > 0)
            {
                var tip = RubHook.ActiveTip;
                note(info + " rub spots=" + RubHook.ActiveSpots.Count + (tip != null ? " (tip)" : string.Empty));
                var spots = new List<Transform>(RubHook.ActiveSpots);
                foreach (var s in spots)
                {
                    if (s == null) continue;
                    // Traces are touched with the tool's tip; wipes with the tool's body.
                    Vector3 off = tip != null ? tip.position - tool.transform.position : offset;
                    yield return CarryTo(tool.transform, s.position + Vector3.up * (tip != null ? 0.002f : 0.004f) - off, tool.transform.rotation, 0.25f, ub, null);
                    if (RubHook.ActiveRequiresSqueeze)
                    {
                        Trigger(true);   // close the scissors on the spot
                        yield return new WaitForSeconds(0.2f);
                        Trigger(false);
                        yield return new WaitForSeconds(0.15f);
                    }
                }

                // The simulated hand lags the controller a little; go once more over any spot it missed.
                yield return new WaitForSeconds(0.2f);
                foreach (var s in new List<Transform>(RubHook.ActiveSpots))
                {
                    if (s == null) continue;
                    Vector3 off = tip != null ? tip.position - tool.transform.position : offset;
                    yield return CarryTo(tool.transform, s.position + Vector3.up * (tip != null ? 0.002f : 0.004f) - off, tool.transform.rotation, 0.4f, ub, null);
                }

                yield break;
            }

            // Instruments with a "Tip" (forceps, syringe needle) go in tip first, as a trainee would:
            // aiming the handle at a small skin zone drives the rest of the instrument into the patient.
            // Only for hold-with-trigger steps (spread, inject); dropping into a bin goes by the tool's body.
            var tipT = ub.IsActivationRequired ? FindChild(tool.transform, "Tip") : null;
            Quaternion holdRot = tool.transform.rotation;
            if (tipT != null)
            {
                // Angled 45 degrees down into the wound, as a trainee holds it (held flat, the shaft lies on the skin).
                Vector3 dir = (tipT.position - tool.transform.position).normalized;
                Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
                if (flat.sqrMagnitude > 1e-4f) holdRot = Quaternion.FromToRotation(dir, (flat.normalized - Vector3.up).normalized) * holdRot;
                offset = holdRot * Quaternion.Inverse(tool.transform.rotation) * (tipT.position - tool.transform.position);
            }

            if (ub.IsActivationRequired) Trigger(true);
            float hold = ub.TimetoUse + 2f;
            yield return CarryTo(tool.transform, zone.bounds.center - offset, holdRot, hold, ub, null);
        }

        private static Transform FindChild(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        private IEnumerator DoRemove(RemoveBehavior rb, System.Action<string> note)
        {
            var obj = rb.gameObject;
            string info = "release=" + rb.ReleaseDistance.ToString("F2") + " axis=" + rb.AxisToLock;
            string grab = null;
            yield return Grab(obj, s => grab = s);
            note(info + grab);
            if (grab != string.Empty) yield break;

            // Pull straight up/out, twice the release distance.
            Vector3 start = ctrl.position;
            Focus = start;
            Vector3 end = start + (Vector3.up * 0.7f + (head.position - start).normalized * 0.3f).normalized * rb.ReleaseDistance * 2.5f;
            for (float t = 0; t < 1f; t += Time.deltaTime / 1.2f)
            {
                ctrl.position = Vector3.Lerp(start, end, t);
                yield return null;
            }

            ctrl.position = end;
            yield return new WaitForSeconds(1f);
        }

        private IEnumerator DoActivate(ActivateBehavior ab, System.Action<string> note)
        {
            // Level 3 hand-off step (the robotic console): it completes when STEVE's result comes back, not by
            // pressing. Just wait for it (the Editor simulates STEVE if it is not running).
            if (ab.NumberOfActivations >= 100 && FindAnyObjectByType<HandRubHook>() != null)
            {
                // Hand rub: pick up the bottle, spray once, put it down (one tester hand cannot rub the other).
                HandRubHook.TestAssist = true;
                string g2 = null;
                yield return Grab(ab.gameObject, s => g2 = s);
                note("hand rub: spray once" + g2);
                Trigger(true);
                yield return new WaitForSeconds(0.3f);
                Trigger(false);
                yield break;
            }

            if (ab.NumberOfActivations >= 100)
            {
                note("hand-off: waiting for the STEVE result");
                for (float t = 0f; t < 40f && ab != null && ab.isActiveAndEnabled; t += Time.deltaTime) yield return null;
                yield break;
            }

            string grab = null;
            yield return Grab(ab.gameObject, s => grab = s);
            note("presses=" + ab.NumberOfActivations + grab);
            if (grab != string.Empty) yield break;
            for (int i = 0; i < ab.NumberOfActivations; i++)
            {
                Trigger(true);
                yield return new WaitForSeconds(0.3f);
                Trigger(false);
                yield return new WaitForSeconds(0.3f);
            }
        }

        private void Capture(string label)
        {
            if (string.IsNullOrEmpty(CaptureDir)) return;
            System.IO.Directory.CreateDirectory(CaptureDir);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(CaptureDir, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + "_" + (++captureIndex).ToString("00") + "_" + label + ".png"));
        }

        /// <summary>Logs where MAGES put its panels (start menu, questions, report, exit) relative to the trainee's head.</summary>
        private void LogUi(string when)
        {
            var sb = new StringBuilder("ui " + when + ": head " + head.position.ToString("F2") + " fwd " + head.forward.ToString("F2"));
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (!go.activeInHierarchy || !go.name.EndsWith("(Clone)")) continue;
                var cv = go.GetComponentInChildren<Canvas>();
                if (cv == null) continue;
                var big = cv.GetComponent<RectTransform>();
                var c = new Vector3[4];
                big.GetWorldCorners(c);
                sb.Append(" | " + go.name + " root " + go.transform.position.ToString("F2") + " yaw " + go.transform.eulerAngles.y.ToString("F0") +
                          " scale " + go.transform.lossyScale.x.ToString("F3") + " canvas centre " + ((c[0] + c[2]) * 0.5f).ToString("F2") +
                          " size " + Vector3.Distance(c[0], c[3]).ToString("F2") + "x" + Vector3.Distance(c[0], c[1]).ToString("F2") +
                          " dist " + Vector3.Distance(head.position, (c[0] + c[2]) * 0.5f).ToString("F2"));
            }

            Line(sb.ToString());
        }

        private IEnumerator AnswerQuestion(BaseActionData a, System.Action<string> note)
        {
            var qb = BehaviourFor(a) as QuestionBehavior;
            if (qb == null)
            {
                note("no QuestionBehavior");
                yield break;
            }

            yield return new WaitForSeconds(2.5f); // question panel intro animation
            // Readable = the panel's canvas faces away from the head (text not mirrored), within reach of view.
            var qCanvas = qb.GetComponentInChildren<Canvas>(true);
            if (qCanvas != null) Focus = qCanvas.transform.position; // the video camera turns to the question panel
            string facing = string.Empty;
            if (qCanvas != null)
            {
                Vector3 toPanel = qCanvas.transform.position - head.position;
                float f = Vector3.Dot(Vector3.ProjectOnPlane(qCanvas.transform.forward, Vector3.up).normalized, Vector3.ProjectOnPlane(toPanel, Vector3.up).normalized);
                // MAGES question canvases read correctly with their forward towards the viewer (Vaccine room: -0.98).
                facing = " panel=" + (f < -0.3f ? "readable" : "MIRRORED") + "(" + f.ToString("F2") + ", " + toPanel.magnitude.ToString("F1") + "m)";
                if (f >= -0.3f) Line("WARN question panel is mirrored or edge-on: " + facing);
            }

            if (!string.IsNullOrEmpty(CaptureDir))
            {
                System.IO.Directory.CreateDirectory(CaptureDir);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(CaptureDir, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + "_" + (++captureIndex).ToString("00") + "_question.png"));
            }

            var so = new UnityEditor.SerializedObject(a);
            var answers = so.FindProperty("answers");
            var selectedField = typeof(QuestionBehavior).GetField("answersSelected", BindingFlags.NonPublic | BindingFlags.Instance);
            int pressed = 0, viaToggle = 0;
            var texts = qb.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < answers.arraySize; i++)
            {
                var el = answers.GetArrayElementAtIndex(i);
                if (!el.FindPropertyRelative("correct").boolValue) continue;
                string want = el.FindPropertyRelative("answerText").stringValue.Trim();
                foreach (var t in texts)
                {
                    if (!t.gameObject.activeInHierarchy || t.text.Trim() != want) continue;
                    var option = t.transform.parent.gameObject;
                    int before = (int)selectedField.GetValue(qb);
                    var toggle = option.GetComponent<Toggle>();
                    if (toggle != null) toggle.isOn = !toggle.isOn; // what the hand ray click does
                    yield return null;
                    if ((int)selectedField.GetValue(qb) > before) viaToggle++;
                    else qb.AnswerPressed(option);
                    pressed++;
                    break;
                }
            }

            if (pressed == 0)
            {
                note("correct answer option not found");
                yield break;
            }

            yield return new WaitForSeconds(0.4f);
            var submit = qb.SubmitElement != null ? qb.SubmitElement.GetComponent<Button>() : null;
            if (submit != null) submit.onClick.Invoke();
            else qb.SubmitPressed();
            note("answered " + pressed + " (toggle=" + viaToggle + ")" + facing);
        }

        // ------------------------------------------------------------------ hand driving

        // Hover the hand over the object, then press grip (the real select input).
        private IEnumerator Grab(GameObject obj, System.Action<string> result)
        {
            var interactable = obj.GetComponent<BaseInteractable>();
            if (hand.HasSelection && ReferenceEquals(hand.SelectedInteractable, interactable))
            {
                result(string.Empty); // still holding it from the previous step
                yield break;
            }

            var col = SolidOrAny(obj);
            Vector3 p = col != null ? col.bounds.center : obj.transform.position;
            Focus = p;
            if (Cinematic)
            {
                // Reach over to the tool like a person: up and across, then down onto it.
                yield return Ease(p + Vector3.up * 0.2f, 1.1f);
                yield return Ease(p + ctrl.TransformDirection(new Vector3(0.06f, 0f, 0.03f)), 0.5f);
                yield return new WaitForSeconds(0.15f);
            }

            // MAGES hand hover needs the object in front of the palm / fingers (measured with ProbeHover:
            // 3-9 cm from the hand origin). Try those grasp offsets in the hand's own frame until it hovers.
            Vector3[] graspLocal =
            {
                new Vector3(0.06f, 0f, 0.03f), new Vector3(0.03f, 0f, 0.03f), new Vector3(0.06f, 0f, 0.06f),
                new Vector3(0.03f, 0f, 0.06f), new Vector3(0.09f, 0f, 0.03f), new Vector3(0.06f, 0.03f, 0.03f),
                new Vector3(0.03f, -0.06f, 0.03f), new Vector3(0.06f, -0.03f, 0.03f), new Vector3(0.06f, 0f, 0.09f),
                new Vector3(0f, 0.03f, 0.03f), new Vector3(0f, 0.06f, 0.03f), new Vector3(0f, 0.03f, 0.06f), new Vector3(0.03f, 0.03f, 0.03f),
            };
            for (int k = 0; k < graspLocal.Length; k++)
            {
                if (Cinematic && k == 0 && hand.HasHover && ReferenceEquals(hand.HoveredInteractable, interactable)) break;
                ctrl.position = p + Vector3.up * 0.25f;
                yield return new WaitForSeconds(0.1f);
                ctrl.position = p + ctrl.TransformDirection(graspLocal[k]);
                yield return new WaitForSeconds(0.3f);
                if (hand.HasHover && ReferenceEquals(hand.HoveredInteractable, interactable)) break;
            }

            bool hovered = hand.HasHover && ReferenceEquals(hand.HoveredInteractable, interactable);
            if (hovered) hoverHits++;
            Grip(true);
            yield return new WaitForSeconds(0.5f);
            bool selected = hand.HasSelection && ReferenceEquals(hand.SelectedInteractable, interactable);
            var bci = hand as BaseControllerInteractor;
            Line("  grab " + obj.name + ": hovered=" + hovered + " selInput=" + (bci != null && bci.IsSelectInputEnabled) + " intensity=" + (bci != null ? bci.SelectionIntensity : -1f) + " hasSel=" + hand.HasSelection + " sel=" + (hand.SelectedInteractable is Component sc ? sc.name : "none"));
            if (selected)
            {
                gripGrabs++;
                result(string.Empty);
                yield break;
            }

            // No XR device in the Editor: controller hover/grip may not register. Fall back to MAGES' own
            // manual selection (same Grabbable attach / hand-follow path as a real grab) and note it.
            hand.StartManualSelection(interactable);
            yield return new WaitForSeconds(0.4f);
            selected = hand.HasSelection && ReferenceEquals(hand.SelectedInteractable, interactable);
            manualGrabs++;
            if (selected)
            {
                result(string.Empty);
                yield break;
            }

            result(" GRAB-FAIL(hover=" + hovered + ", handDist=" + Vector3.Distance(hand.transform.position, p).ToString("F2") + ")");
        }

        // Moves the controller so the held object reaches the given pose, then holds it there.
        private IEnumerator CarryTo(Transform obj, Vector3 pos, Quaternion rot, float hold, Object owner, System.Func<BaseActionData, bool> unused)
        {
            Matrix4x4 objInCtrl = ctrl.worldToLocalMatrix * obj.localToWorldMatrix;
            Matrix4x4 targetM = Matrix4x4.TRS(pos, rot, Vector3.one);
            Matrix4x4 ctrlTarget = targetM * NoScale(objInCtrl).inverse;
            Vector3 startP = ctrl.position;
            Quaternion startR = ctrl.rotation;
            Vector3 endP = ctrlTarget.GetColumn(3);
            Quaternion endR = ctrlTarget.rotation;
            Focus = pos;
            if (!(Mathf.Abs(endP.x) < 100f && Mathf.Abs(endP.y) < 100f && Mathf.Abs(endP.z) < 100f))
            {
                Line("  carry skipped: " + obj.name + " is at " + obj.position);
                yield break;
            }
            float carry = Cinematic ? Mathf.Clamp(Vector3.Distance(startP, endP) * 2.2f, 0.7f, 1.8f) : 1.0f;
            for (float t = 0; t < 1f; t += Time.deltaTime / carry)
            {
                float e = Cinematic ? Mathf.SmoothStep(0f, 1f, t) : t;
                ctrl.SetPositionAndRotation(Vector3.Lerp(startP, endP, e), Quaternion.Slerp(startR, endR, e));
                yield return null;
            }

            for (float t = 0; t < hold && owner != null; t += Time.deltaTime)
            {
                // Correct for the object lagging the hand (velocity-tracked grab).
                // Only small corrections: if the object lags far behind (still catching up after the grab),
                // correcting from its pose would push the controller further away every frame.
                Matrix4x4 rel = ctrl.worldToLocalMatrix * obj.localToWorldMatrix;
                Matrix4x4 c = targetM * NoScale(rel).inverse;
                Vector3 cp = c.GetColumn(3);
                if ((cp - endP).sqrMagnitude < 0.15f * 0.15f) ctrl.SetPositionAndRotation(cp, c.rotation);
                else ctrl.SetPositionAndRotation(endP, endR);
                yield return null;
            }
        }

        private IEnumerator ReleaseAll()
        {
            Trigger(false);
            Grip(false);
            if (hand != null && hand.HasSelection) hand.StopManualSelection();
            yield return new WaitForSeconds(0.3f);
            Vector3 rest = head.position + Vector3.down * 0.4f + Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized * 0.3f;
            if (Cinematic) yield return Ease(rest, 0.8f);
            else ctrl.position = rest;
            yield return new WaitForSeconds(0.3f);
        }

        // Moves the controller (position only) to a point with an ease-in/ease-out, as a hand moves.
        private IEnumerator Ease(Vector3 to, float secs)
        {
            Vector3 from = ctrl.position;
            for (float t = 0; t < 1f; t += Time.deltaTime / secs)
            {
                ctrl.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }

            ctrl.position = to;
        }

        private bool gripHeld, triggerHeld;

        private readonly Queue<KeyValuePair<DriverEvent.Feature, bool>> pending = new Queue<KeyValuePair<DriverEvent.Feature, bool>>();

        // Queued and sent at the start of the next frame, like real controller input (coroutines run after Update).
        private void Grip(bool down)
        {
            gripHeld = down;
            pending.Enqueue(new KeyValuePair<DriverEvent.Feature, bool>(DriverEvent.Feature.Grip, down));
        }

        private void Trigger(bool down)
        {
            triggerHeld = down;
            pending.Enqueue(new KeyValuePair<DriverEvent.Feature, bool>(DriverEvent.Feature.Trigger, down));
        }

        // A real controller reports its analog values every frame; the XR driver otherwise reports 0.
        private void Update()
        {
            if (dm == null || receive == null) return;
            if (pending.Count > 0)
            {
                var e = pending.Dequeue(); // one edge per frame, as a device would
                Send(e.Key, e.Value);
            }

            HoldAnalog();
        }

        private void LateUpdate() => HoldAnalog();

        private void HoldAnalog()
        {
            if (dm == null || receive == null) return;
            if (gripHeld) Inject(DriverEvent.Feature.Grip, DriverEvent.ValueType.Absolute1D, 1f);
            if (triggerHeld) Inject(DriverEvent.Feature.Trigger, DriverEvent.ValueType.Absolute1D, 1f);
        }

        private void Send(DriverEvent.Feature feature, bool down)
        {
            Inject(feature, DriverEvent.ValueType.Absolute1D, down ? 1f : 0f);
            Inject(feature, DriverEvent.ValueType.DigitalStateChange, down);
        }

        private void Inject(DriverEvent.Feature feature, DriverEvent.ValueType type, object value)
        {
            var evt = DriverEvent.GetFromPool();
            evt.Driver = dm.ActiveDriver;
            evt.EventKind = DriverEvent.Kind.Input;
            evt.EventSource = DriverEvent.SourceDevice.RightController;
            evt.EventSourceFeature = feature;
            evt.EventValueType = type;
            evt.EventValue = value;
            receive.Invoke(dm, new object[] { evt });
            evt.ReturnToPool();
        }

        // ------------------------------------------------------------------ checks

        private void CheckHands(string step)
        {
            foreach (var i in FindObjectsByType<BaseInteractor>(FindObjectsSortMode.None))
            {
                foreach (var c in i.GetComponentsInChildren<Collider>())
                {
                    if (c.enabled && !c.isTrigger)
                    {
                        Line("WARN solid hand collider " + c.name + " during \"" + step + "\"");
                        return;
                    }
                }
            }
        }

        // Every dynamic object this step spawned must rest where it appeared (no falling / sliding off).
        private IEnumerator CheckSettling(BaseActionData a, string step)
        {
            var bodies = new List<Rigidbody>();
            var start = new List<Vector3>();
            var spawned = ProcedureHookUtil.GetSpawnedInteractable(a);
            var rbs = spawned != null ? spawned.GetComponent<Rigidbody>() : null;
            if (rbs != null)
            {
                bodies.Add(rbs);
                start.Add(rbs.position);
            }

            if (bodies.Count == 0) yield break;
            yield return new WaitForSeconds(1.2f);
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i] == null) continue;
                float drop = Vector3.Distance(start[i], bodies[i].position);
                if (drop > 0.03f) Line("WARN \"" + step + "\": " + bodies[i].name + " moved " + drop.ToString("F2") + "m after spawning (to " + bodies[i].position.ToString("F2") + ")");
            }
        }

        private void CheckReport()
        {
            GameObject overview = null;   // SessionOverviewMedical / SessionOverviewNeuromonitoring
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (go.activeInHierarchy && go.name.StartsWith("SessionOverview") && go.name.EndsWith("(Clone)")) overview = go;
            }
            if (overview == null)
            {
                Line("FAIL report: Session Overview not spawned");
                failed++;
                return;
            }

            Vector3 toReport = overview.transform.position - head.position;
            float dist = toReport.magnitude;
            float facing = Vector3.Dot(Vector3.ProjectOnPlane(toReport, Vector3.up).normalized, Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized);
            string score = string.Empty;
            foreach (var t in overview.GetComponentsInChildren<TMP_Text>())
            {
                if (t.name == "Score" || t.name == "DurationText" || t.text.StartsWith("Errors")) score += " " + t.text;
            }

            var errorsBody = overview.transform.Find("ErrorsBody") ?? FindDeep(overview.transform, "ErrorsBody");
            if (errorsBody != null)
            {
                foreach (var t in errorsBody.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (!string.IsNullOrWhiteSpace(t.text)) Line("  report error entry: " + t.text.Replace('\n', ' '));
                }
            }

            // Line of sight: sample 9 points over the report and check no scene object stands between them and the head.
            int blocked = 0;
            var ovRect = overview.GetComponentInChildren<RectTransform>();
            var corners = new Vector3[4];
            if (ovRect != null)
            {
                var biggest = ovRect;
                foreach (var rt in overview.GetComponentsInChildren<RectTransform>())
                    if (rt.rect.width * rt.lossyScale.x * rt.rect.height * rt.lossyScale.y > biggest.rect.width * biggest.lossyScale.x * biggest.rect.height * biggest.lossyScale.y) biggest = rt;
                biggest.GetWorldCorners(corners);
                var others = new List<Bounds>();
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (!r.enabled || r.transform.IsChildOf(overview.transform) || r.transform.IsChildOf(Hub.Instance.Rig.transform) || r.bounds.size.magnitude < 0.05f) continue;
                    if (r is ParticleSystemRenderer || r is LineRenderer) continue;
                    // Room shell (walls, floor, glazing, ceiling grids) has room-sized bounds; its box would "hit" everything.
                    if (r.bounds.size.x > 2.5f || r.bounds.size.y > 2.5f || r.bounds.size.z > 2.5f) continue;
                    others.Add(r.bounds);
                }

                for (int i = 0; i < 9; i++)
                {
                    Vector3 p = Vector3.Lerp(Vector3.Lerp(corners[0], corners[3], (i % 3) * 0.5f), Vector3.Lerp(corners[1], corners[2], (i % 3) * 0.5f), (i / 3) * 0.5f);
                    Vector3 d = p - head.position;
                    var ray = new Ray(head.position, d.normalized);
                    foreach (var b in others)
                    {
                        if (b.IntersectRay(ray, out float hit) && hit < d.magnitude - 0.1f && hit > 0.2f) { blocked++; break; }
                    }
                }
            }

            // Report must face the trainee (readable once they turn); the guide sign must be in front of them.
            bool readable = Vector3.Dot(overview.transform.forward, toReport.normalized) > 0.3f && dist < 6f;
            // MAGES guidance arrow (added by ReportGuide) must be shown in front of the trainee.
            GameObject arrow = null;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (c.name.StartsWith("ArrowGuide")) arrow = c.gameObject;
            }

            float arrowFacing = -1f;
            if (arrow != null) arrowFacing = Vector3.Dot((arrow.transform.position - head.position).normalized, head.forward);
            // The guide arrow is only shown when the report is out of view; a report already in front needs none.
            bool inFront = Vector3.Dot(Vector3.ProjectOnPlane(toReport, Vector3.up).normalized, Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized) > 0.8f;
            bool visible = readable && (arrowFacing > 0.7f || (arrow == null && inFront));
            if (visible) ok++;
            else failed++;
            if (blocked > 0) Line("WARN report: " + blocked + "/9 points hidden behind scene objects (size " + Vector3.Distance(corners[0], corners[3]).ToString("F1") + " x " + Vector3.Distance(corners[0], corners[1]).ToString("F1") + " m)");
            Line((visible ? "OK   " : "FAIL ") + "report: dist=" + dist.ToString("F2") + " readable=" + readable + " hidden=" + blocked + "/9" + " guide arrow facing=" + arrowFacing.ToString("F2") + (arrow != null ? " scale=" + arrow.transform.localScale.x.ToString("F4") : " (no arrow)") + score);
        }

        // ------------------------------------------------------------------ helpers

        // BaseBehavior.ActionData is not populated at runtime; the action exposes the object it spawned.
        private static BaseBehavior BehaviourFor(BaseActionData a)
        {
            if (a is QuestionActionData) return FindAnyObjectByType<QuestionBehavior>();
            var go = ProcedureHookUtil.GetSpawnedInteractable(a);
            return go != null ? go.GetComponent<BaseBehavior>() : null;
        }

        private static Collider FirstCollider(IList list)
        {
            if (list == null) return null;
            foreach (var o in list)
            {
                if (o is Collider c && c != null) return c;
                if (o is GameObject g && g != null && g.GetComponentInChildren<Collider>() is Collider gc) return gc;
                if (o is Component cp && cp != null && cp.GetComponentInChildren<Collider>() is Collider cc) return cc;
            }

            return null;
        }

        private static Collider SolidOrAny(GameObject g)
        {
            Collider any = null;
            foreach (var c in g.GetComponentsInChildren<Collider>())
            {
                if (!c.isTrigger) return c;
                if (any == null) any = c;
            }

            return any;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }

            return null;
        }

        private static Matrix4x4 NoScale(Matrix4x4 m) => Matrix4x4.TRS(m.GetColumn(3), m.rotation, Vector3.one);

        private static void Line(string s)
        {
            Log.AppendLine(s);
            Debug.Log("[AutoPlayer] " + s);
        }
    }
}
#endif
