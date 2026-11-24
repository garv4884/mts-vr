namespace OramaVR.Procedures
{
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Corrects the end-of-procedure report (MAGES Session Overview) in every scene:
    /// - MAGES marks "Finish the operation with a score higher than X%" as Not Completed whatever the score
    ///   (also in the original Vaccine sample: 89 % failed "higher than 50 %"). Those are re-checked here.
    /// - The total score only counted the steps, so a trainee could get 100 % while missing objectives.
    ///   Now each missed objective costs points: the most generous time limit 10 %, a stricter one 5 %,
    ///   any other missed objective (e.g. dropping the cotton ball) 10 %. Score objectives are judged on
    ///   that final score.
    /// MAGES may rebuild the objectives list when its tab is opened, so the corrections are re-applied
    /// while the report is open. Auto-created; does nothing until a Session Overview appears.
    /// </summary>
    public sealed class ReportScoreFix : MonoBehaviour
    {
        private const string Completed = "Completed";
        private const string NotCompleted = "Not Completed";

        private static ReportScoreFix instance;

        /// <summary>
        /// When set, the report's step score is replaced by this value before the objective penalties
        /// (Level 3: the STEVE robotic console score). Cleared when a new hand-off starts.
        /// </summary>
        public static float? ScoreOverride;

        /// <summary>
        /// When set, the report's duration (seconds) is replaced by this value (Level 3: the time spent in STEVE; the
        /// MAGES procedure itself is fast-forwarded to its report, so its own clock reads 00:00:00).
        /// </summary>
        public static float? DurationOverride;

        private GameObject report;
        private float nextCheck;
        private float actionScore = -1f;
        private float finalScore;
        private bool populated;
        private readonly Dictionary<string, bool> magesResult = new Dictionary<string, bool>();
        private readonly Dictionary<string, bool> fixedResult = new Dictionary<string, bool>();
        private readonly List<string> breakdown = new List<string>();
        private GameObject card;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[ReportScoreFix]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ReportScoreFix>();
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.3f;

            if (report == null || !report.activeInHierarchy)
            {
                var found = FindReport();
                if (found != report)
                {
                    report = found;
                    actionScore = -1f;
                    populated = false;
                    magesResult.Clear();
                    fixedResult.Clear();
                    breakdown.Clear();
                    card = null;
                }

                if (report == null) return;
            }

            Apply();
        }

        private void Apply()
        {
            TMP_Text scoreText = null;
            var rows = new List<KeyValuePair<string, TMP_Text>>();
            foreach (var t in report.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.name == "Score" && t.text.Contains("%")) scoreText = t;
                if (DurationOverride.HasValue && t.name == "DurationText")
                {
                    var d = System.TimeSpan.FromSeconds(Mathf.Max(0f, DurationOverride.Value));
                    string want = ((int)d.TotalHours).ToString("00") + ":" + d.Minutes.ToString("00") + ":" + d.Seconds.ToString("00");
                    if (t.text != want) t.text = want;
                }
                string s = t.text.Trim();
                if (s != Completed && s != NotCompleted) continue;
                var label = LabelFor(t);
                if (label != null) rows.Add(new KeyValuePair<string, TMP_Text>(label, t));
            }

            if (rows.Count == 0 && !populated)
            {
                // The objective rows are filled when their tab opens; fill them now so the score is right at once.
                populated = true;
                foreach (var c in report.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    var m = c != null ? c.GetType().GetMethod("PopulateObjectivesTab", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, System.Type.EmptyTypes, null) : null;
                    if (m == null) continue;
                    try { m.Invoke(c, null); } catch (System.Exception e) { Debug.LogWarning("ReportScoreFix: " + e.Message); }
                    nextCheck = 0f;
                    return;
                }
            }

            if (scoreText == null || rows.Count == 0) return;

            // First sight: remember what MAGES computed (later reads would see our own corrections).
            if (actionScore < 0f)
            {
                var m = Regex.Match(scoreText.text, @"[\d.]+");
                if (!m.Success || !float.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out actionScore)) return;
                if (ScoreOverride.HasValue) actionScore = Mathf.Clamp(ScoreOverride.Value, 0f, 100f);
            }

            bool changed = false;
            foreach (var r in rows)
            {
                if (!magesResult.ContainsKey(r.Key))
                {
                    magesResult[r.Key] = r.Value.text.Trim() == Completed;
                    changed = true;
                }
            }

            if (changed || fixedResult.Count == 0) Recalculate();

            if (card == null && breakdown.Count > 0) card = BuildCard(report, breakdown, finalScore);
            scoreText.text = Mathf.RoundToInt(finalScore) + "%";
            scoreText.color = finalScore >= 75f ? new Color(0.13f, 0.72f, 0.33f) : (finalScore >= 50f ? new Color(0.95f, 0.6f, 0.1f) : new Color(0.9f, 0.2f, 0.2f));
            foreach (var r in rows)
            {
                if (!fixedResult.TryGetValue(r.Key, out bool ok)) continue;
                string want = ok ? Completed : NotCompleted;
                if (r.Value.text.Trim() != want) r.Value.text = want;
                r.Value.color = ok ? new Color(0.13f, 0.72f, 0.33f) : new Color(0.9f, 0.2f, 0.2f);
            }
        }

        private void Recalculate()
        {
            fixedResult.Clear();

            // Time limits: the most generous one missed costs 10 %, stricter ones 5 % each.
            float maxLimit = 0f;
            foreach (var kv in magesResult)
            {
                float lim = TimeLimitSeconds(kv.Key);
                if (lim > maxLimit) maxLimit = lim;
            }

            breakdown.Clear();
            breakdown.Add((ScoreOverride.HasValue ? "Robotic console score" : "Steps completed") + "|" + Mathf.RoundToInt(actionScore) + "%");
            float penalty = 0f;
            foreach (var kv in magesResult)
            {
                if (ScoreThreshold(kv.Key) >= 0f) continue;
                fixedResult[kv.Key] = kv.Value;
                if (kv.Value) continue;
                float lim = TimeLimitSeconds(kv.Key);
                float p = lim > 0f ? (lim >= maxLimit ? 10f : 5f) : 10f;
                penalty += p;
                breakdown.Add("Objective missed: " + kv.Key + "|-" + p);
            }

            // How the trainee did it (Level 1 / 2; the robotic score already measures this in STEVE).
            if (!ScoreOverride.HasValue)
            {
                foreach (var pen in PerformanceTracker.Penalties)
                {
                    penalty += pen.Points;
                    breakdown.Add(pen.Reason + "|-" + pen.Points.ToString("0", CultureInfo.InvariantCulture));
                }

                if (breakdown.Count == 1) breakdown.Add("No mistakes recorded|0");
            }

            finalScore = Mathf.Clamp(actionScore - penalty, 0f, 100f);
            foreach (var kv in magesResult)
            {
                float threshold = ScoreThreshold(kv.Key);
                if (threshold >= 0f) fixedResult[kv.Key] = finalScore >= threshold;
            }
        }

        // A card under the report that shows where the score came from (so 100 % is earned, and a lower score says why).
        private static GameObject BuildCard(GameObject report, List<string> lines, float final)
        {
            var canvas = report.GetComponentInChildren<Canvas>();
            var board = canvas != null ? canvas.GetComponent<RectTransform>() : null;
            if (board == null) return null;
            var corners = new Vector3[4];
            board.GetWorldCorners(corners);
            Vector3 right = (corners[3] - corners[0]).normalized;
            Vector3 up = (corners[1] - corners[0]).normalized;
            float height = (corners[1] - corners[0]).magnitude * 0.5f;
            Vector3 position = (corners[0] + corners[3]) * 0.5f - up * height * 0.55f;
            float width = height;
            foreach (var img in report.GetComponentsInChildren<UnityEngine.UI.Image>())
            {
                if (img.name != "Foreground" || !img.gameObject.activeInHierarchy) continue;
                var fg = new Vector3[4];
                img.rectTransform.GetWorldCorners(fg);
                float fgHeight = (fg[1] - fg[0]).magnitude, fgWidth = (fg[3] - fg[0]).magnitude;
                if (fgHeight < 0.01f) continue;
                // Under the report, centred (beside it the card ran into the room's walls).
                width = fgWidth * 0.9f;
                height = fgHeight * Mathf.Clamp(0.3f + 0.1f * lines.Count, 0.5f, 1.1f); // as tall as its lines need
                position = (fg[0] + fg[3]) * 0.5f - up * (height * 0.5f + fgHeight * 0.08f);
                break;
            }

            var root = new GameObject("[ScoreBreakdownCard]");
            root.transform.SetParent(report.transform, true);
            root.transform.rotation = Quaternion.LookRotation(Vector3.Cross(right, up), up);
            root.transform.position = position;

            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(back.GetComponent<Collider>());
            back.transform.SetParent(root.transform, false);
            back.transform.localPosition = new Vector3(0f, 0f, 0.002f);
            back.transform.localScale = new Vector3(width, height, 1f);
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
            var col = new Color(0.07f, 0.1f, 0.14f, 1f);
            m.SetColor("_BaseColor", col);
            m.color = col;
            back.GetComponent<MeshRenderer>().sharedMaterial = m;

            var sb = new System.Text.StringBuilder("<b>How your score was worked out</b>\n<size=85%>");
            foreach (var l in lines)
            {
                int bar = l.LastIndexOf('|');
                string what = bar > 0 ? l.Substring(0, bar) : l, pts = bar > 0 ? l.Substring(bar + 1) : string.Empty;
                string c = pts.StartsWith("-") ? "#F5A623" : "#9FB3C8";
                sb.Append("\n").Append(what).Append("  <color=").Append(c).Append("><b>").Append(pts).Append("</b></color>");
            }

            string fc = final >= 75f ? "#3DDC84" : final >= 50f ? "#F5A623" : "#E5533D";
            sb.Append("\n\n</size><b>Total  <color=").Append(fc).Append('>').Append(Mathf.RoundToInt(final)).Append("%</color></b>");

            var text = new GameObject("Text").AddComponent<TextMeshPro>();
            text.transform.SetParent(root.transform, false);
            text.rectTransform.sizeDelta = new Vector2(width * 0.9f, height * 0.86f);
            text.enableAutoSizing = true;
            text.fontSizeMin = height * 0.25f;
            text.fontSizeMax = height * 0.7f;
            text.fontSize = text.fontSizeMax;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = Color.white;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.text = sb.ToString();
            return root;
        }

        private static float ScoreThreshold(string label)
        {
            var m = Regex.Match(label, @"score (?:higher|greater|more) than (\d+(?:\.\d+)?)\s*%", RegexOptions.IgnoreCase);
            return m.Success ? float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1f;
        }

        private static float TimeLimitSeconds(string label)
        {
            var m = Regex.Match(label, @"less than (\d+(?:\.\d+)?)\s*(minute|second)", RegexOptions.IgnoreCase);
            if (!m.Success) return -1f;
            float v = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return m.Groups[2].Value.ToLowerInvariant().StartsWith("minute") ? v * 60f : v;
        }

        private static string LabelFor(TMP_Text status)
        {
            for (var p = status.transform.parent; p != null; p = p.parent)
            {
                foreach (var t in p.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t != status && t.name == "Label" && t.text.Length > 0) return t.text.Trim();
                }

                if (p.GetComponentsInChildren<TMP_Text>(true).Length > 6) break; // reached the list itself
            }

            return null;
        }

        private static GameObject FindReport()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var go in scene.GetRootGameObjects())
                {
                    if (go.activeInHierarchy && go.name.StartsWith("SessionOverview") && go.name.EndsWith("(Clone)")) return go;
                }
            }

            return null;
        }
    }
}
