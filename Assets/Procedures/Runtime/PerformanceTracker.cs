namespace OramaVR.Procedures
{
    using System.Collections;
    using System.Collections.Generic;
    using MAGES;
    using MAGES.Interaction.Interactables;
    using MAGES.SceneGraph;
    using UnityEngine;
    using UnityEngine.SceneManagement;

    /// <summary>
    /// Watches how the trainee performs a Level 1 / 2 procedure, so the report score is earned, not given.
    /// MAGES's own score only counts completed steps, and a step cannot be skipped, so almost every run read 100 %.
    /// Recorded per run (reset on every scene load), each with the points it costs (<see cref="Penalties"/>):
    /// - a question answered wrongly (the selected answers are not exactly the correct ones): 5 each;
    /// - an instrument inserted at the wrong angle (needle, cannula, syringe: tools with a "Tip"): 1 point per 5
    ///   degrees beyond 15 degrees off the target, at most 6 per insertion;
    /// - a tool put down or dropped in the middle of its step: 1 each (2 at most per step); one that falls to the
    ///   floor (no longer sterile / clean): 5 each;
    /// - time: beyond 1.5 times a reference time for the steps, up to 15 at 3 times.
    /// <see cref="ReportScoreFix"/> takes the penalties off the score and lists them beside the report.
    /// </summary>
    public sealed class PerformanceTracker : MonoBehaviour
    {
        public struct Penalty
        {
            public string Reason;
            public float Points;
        }

        private static PerformanceTracker instance;
        private readonly List<Penalty> events = new List<Penalty>();

        private MAGESSceneGraph sg;
        private BaseActionData current;
        private string currentName;
        private float stepStart;
        private float totalTime, referenceTime;
        private int stepsDone;

        private BaseInteractable tool;
        private bool toolHeld;
        private int releasesThisStep;
        private InsertBehavior insert;
        private bool angleCritical;
        private float lastAngle = -1f;
        private bool[] lastSelection;   // question: the answers selected (last non-empty selection seen)
        private bool[] correct;
        private int wrongPicks;         // question: times a full, wrong selection was kept (1 s or submitted)
        private float wrongSince = -1f;
        private bool wrongCounted;

        /// <summary>True once a procedure is running in this scene (a scenegraph with steps).</summary>
        public static bool Tracking => instance != null && instance.stepsDone > 0;

        /// <summary>Everything that cost points in this run, time included (computed when asked).</summary>
        public static List<Penalty> Penalties
        {
            get
            {
                var list = new List<Penalty>();
                if (instance == null) return list;
                list.AddRange(instance.events);
                float t = instance.TimePenalty(out string why);
                if (t > 0f) list.Add(new Penalty { Reason = why, Points = t });
                return list;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[PerformanceTracker]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PerformanceTracker>();
            SceneManager.sceneLoaded += (s, m) => instance.ResetRun();
        }

        private void ResetRun()
        {
            events.Clear();
            sg = null;
            current = null;
            totalTime = referenceTime = 0f;
            stepsDone = 0;
            tool = null;
            insert = null;
            StopAllCoroutines();
        }

        private void Update()
        {
            if (sg == null)
            {
                sg = Hub.Instance != null ? Hub.Instance.Get<SceneGraphModule>() as MAGESSceneGraph : null;
                if (sg == null) return;
            }

            var a = sg.ActiveActions != null && sg.ActiveActions.Count > 0 ? sg.ActiveActions[0] : null;
            if (a != current)
            {
                if (current != null) Close(current);
                current = a;
                if (a != null) Open(a);
            }

            if (current != null) Sample();
        }

        // ------------------------------------------------------------------ steps

        private void Open(BaseActionData a)
        {
            currentName = a.ActionName;
            stepStart = Time.time;
            releasesThisStep = 0;
            lastAngle = -1f;
            lastSelection = null;
            correct = null;
            wrongPicks = 0;
            wrongSince = -1f;
            wrongCounted = false;
            var go = ProcedureHookUtil.GetSpawnedInteractable(a);
            tool = go != null ? go.GetComponent<BaseInteractable>() : null;
            toolHeld = false;
            insert = a is InsertActionData && go != null ? go.GetComponent<InsertBehavior>() : null;
            angleCritical = insert != null && FindDeep(go.transform, "Tip") != null;
        }

        private void Close(BaseActionData a)
        {
            if (a is StartActionData || a is EndActionData) return;
            stepsDone++;
            totalTime += Time.time - stepStart;
            referenceTime += ReferenceSeconds(a);

            if (a is QuestionActionData && (wrongPicks > 0 || (lastSelection != null && !Same(lastSelection, correct))))
                events.Add(new Penalty { Reason = "Wrong answer: " + currentName, Points = 5f });

            // The needle axis's own angle (MAGES's InsertedAngleDiff also counts the spin about the needle, which does
            // not matter: a syringe turned on its axis read as 77 degrees off), so it is not used.
            float angle = lastAngle; // not measured (tip never near the target pose): no judgement
            if (angleCritical && angle > 15f)
            {
                float p = Mathf.Min(6f, Mathf.Ceil((angle - 15f) / 5f));
                events.Add(new Penalty { Reason = "Angle " + Mathf.RoundToInt(angle) + "° off: " + currentName, Points = p });
            }
        }

        private void Sample()
        {
            // Insertion angle: the needle axis against the target axis while the tip is at the target.
            if (insert != null)
            {
                if (tool != null && insert != null && insert.FinalPosition != null)
                {
                    var tip = FindDeep(tool.transform, "Tip");
                    var target = insert.FinalPosition.transform;
                    if (tip != null && Vector3.Distance(tip.position, target.TransformPoint(tool.transform.InverseTransformPoint(tip.position))) < 0.06f)
                    {
                        Vector3 local = tool.transform.InverseTransformDirection(tip.position - tool.transform.position);
                        lastAngle = Vector3.Angle(tool.transform.TransformDirection(local), target.TransformDirection(local));
                    }
                }
            }

            if (current is QuestionActionData q) SampleAnswers(q);

            // Put down / dropped in the middle of the step.
            if (tool == null) return;
            bool held = tool.IsSelected;
            if (toolHeld && !held) StartCoroutine(CheckRelease(tool, current));
            toolHeld = held;
        }

        private IEnumerator CheckRelease(BaseInteractable t, BaseActionData step)
        {
            yield return new WaitForSeconds(0.6f);
            // The step completing right after the release is the normal end of the step (placed, inserted, binned).
            if (t == null || !t.gameObject.activeInHierarchy || current != step || t.IsSelected) yield break;
            if (releasesThisStep < 2)
            {
                releasesThisStep++;
                events.Add(new Penalty { Reason = "Put " + Clean(t.name) + " down mid-step", Points = 1f });
            }

            for (float s = 0f; s < 2.5f && t != null; s += Time.deltaTime)
            {
                if (t.transform.position.y < 0.3f)
                {
                    events.Add(new Penalty { Reason = "Dropped " + Clean(t.name) + " on the floor", Points = 5f });
                    yield break;
                }

                yield return null;
            }
        }

        // The trainee's selection, every frame: a complete selection that is wrong counts once (changing a wrong pick
        // to the right one still shows the mistake), and the last selection is judged when the step closes.
        private void SampleAnswers(QuestionActionData q)
        {
            var f = typeof(QuestionActionData).GetField("answers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (!(f?.GetValue(q) is IList list) || list.Count == 0) return;
            var sel = new bool[list.Count];
            var cor = new bool[list.Count];
            int nSel = 0, nCor = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var ans = list[i];
                if (ans == null) continue;
                sel[i] = Flag(ans, "isSelected");
                cor[i] = Flag(ans, "correct");
                if (sel[i]) nSel++;
                if (cor[i]) nCor++;
            }

            correct = cor;
            if (nSel == 0) return;
            bool wrongNow = nSel >= nCor && !Same(sel, cor);
            if (lastSelection == null || !Same(sel, lastSelection)) { wrongSince = wrongNow ? Time.time : -1f; wrongCounted = false; }
            // A wrong answer the trainee settles on (kept a second, e.g. while reaching for Submit) is a mistake even
            // if they correct it afterwards; a slip of the hand that is fixed at once is not.
            if (wrongNow && !wrongCounted && wrongSince >= 0f && Time.time - wrongSince > 1f) { wrongPicks++; wrongCounted = true; }
            lastSelection = sel;
        }

        private static readonly Dictionary<string, System.Reflection.FieldInfo> Fields = new Dictionary<string, System.Reflection.FieldInfo>();

        private static bool Flag(object o, string field)
        {
            if (!Fields.TryGetValue(field, out var f))
            {
                f = o.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                Fields[field] = f;
            }

            return f != null && f.GetValue(o) is bool b && b;
        }

        private static bool Same(bool[] a, bool[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ------------------------------------------------------------------ time

        private static float ReferenceSeconds(BaseActionData a)
        {
            if (a is QuestionActionData) return 25f;
            if (a is InsertActionData) return 15f;
            if (a is RemoveActionData) return 10f;
            if (a is ActivateActionData) return 15f;   // hand rub, gloves, buttons
            return 18f;                                   // use: wipe, hold, bin
        }

        private float TimePenalty(out string why)
        {
            why = null;
            if (referenceTime <= 0f || totalTime <= referenceTime * 1.5f) return 0f;
            float ratio = totalTime / referenceTime;
            float p = Mathf.Round(Mathf.Clamp01((ratio - 1.5f) / 1.5f) * 15f);
            if (p <= 0f) return 0f;
            why = "Slow: " + Mathf.RoundToInt(totalTime / 60f) + " min for a " + Mathf.Max(1, Mathf.RoundToInt(referenceTime / 60f)) + " min procedure";
            return p;
        }

        // ------------------------------------------------------------------ helpers

        private static string Clean(string n) => n.Replace("(Clone)", string.Empty).Trim();

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }
    }
}
