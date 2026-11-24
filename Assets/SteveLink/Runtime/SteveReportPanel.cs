namespace OramaVR.SteveLink
{
    using System.Globalization;
    using System.Text;
    using TMPro;
    using UnityEngine;
    using UnityEngine.SceneManagement;

    /// <summary>
    /// Level 3: shows the STEVE robotic console metrics in the MAGES report. When the Session Overview appears in
    /// the Robotic Surgery scene, a "Robotic console" results card is attached to its right edge (same plane,
    /// same facing, sized to the report), so it reads as part of the report. The report's score is STEVE's
    /// (<see cref="OramaVR.Procedures.ReportScoreFix.ScoreOverride"/>). Auto-created; idle elsewhere.
    /// </summary>
    public sealed class SteveReportPanel : MonoBehaviour
    {
        private static SteveReportPanel instance;
        private GameObject report;
        private GameObject card;
        private float nextCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("[SteveReportPanel]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SteveReportPanel>();
            SceneManager.sceneLoaded += (s, m) =>
            {
                // The STEVE score only belongs to the robotic scene's report.
                if (s.name != SteveLink.RoboticScene)
                {
                    OramaVR.Procedures.ReportScoreFix.ScoreOverride = null;
                    OramaVR.Procedures.ReportScoreFix.DurationOverride = null;
                }
            };
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.3f;
            if (SceneManager.GetActiveScene().name != SteveLink.RoboticScene || SteveLink.LastShown == null) return;

            if (report == null || !report.activeInHierarchy)
            {
                report = FindReport();
                if (card != null) Destroy(card);
                card = null;
                if (report == null) return;
            }

            if (card == null)
            {
                card = Build(report, SteveLink.LastShown);
                // The report now shows this result: clear the pending session and the stored result.
                if (card != null) SteveLink.Consume(SteveLink.LastShown);
            }
        }

        private static GameObject Build(GameObject report, SteveResult r)
        {
            // The report's board = its first canvas (clinic 2.0 x 2.1 m, theatre 0.87 x 0.93 m). Other rects under it
            // include oversized helpers (tens of metres) that must not be used for placement.
            var canvas = report.GetComponentInChildren<Canvas>();
            var board = canvas != null ? canvas.GetComponent<RectTransform>() : null;
            if (board == null) return null;
            var corners = new Vector3[4]; // bottom-left, top-left, top-right, bottom-right
            board.GetWorldCorners(corners);
            Vector3 right = (corners[3] - corners[0]).normalized;
            Vector3 up = (corners[1] - corners[0]).normalized;
            float height = (corners[1] - corners[0]).magnitude;
            float width = height * 0.62f;
            Vector3 position = (corners[2] + corners[3]) * 0.5f + right * (width * 0.5f + height * 0.16f) - up * (height * 0.08f);

            // The canvas is much taller than what the trainee sees (theatre: 0.93 m canvas, 0.35 m visible panel), so a
            // card sized to the canvas stuck out 40 cm above the report and off the top of the view. Size and align the
            // card to the visible panel ("Foreground"): same top edge, beside its right edge.
            foreach (var img in report.GetComponentsInChildren<UnityEngine.UI.Image>())
            {
                if (img.name != "Foreground" || !img.gameObject.activeInHierarchy) continue;
                var fg = new Vector3[4];
                img.rectTransform.GetWorldCorners(fg);
                float fgHeight = (fg[1] - fg[0]).magnitude;
                height = Mathf.Max(fgHeight * 1.75f, 0.45f);
                width = height * 0.85f; // wide enough for the metric lines at a readable size
                position = (fg[2] + fg[3]) * 0.5f + up * (fgHeight * 0.5f - height * 0.5f) + right * (width * 0.5f + 0.04f);
                break;
            }

            var root = new GameObject("[SteveResultsCard]");
            root.transform.SetParent(report.transform, true);
            root.transform.rotation = Quaternion.LookRotation(Vector3.Cross(right, up), up);
            root.transform.position = position;

            // Backdrop, matching the dark MAGES panels.
            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(back.GetComponent<Collider>());
            back.name = "Backdrop";
            back.transform.SetParent(root.transform, false);
            back.transform.localPosition = new Vector3(0f, 0f, 0.002f);
            back.transform.localScale = new Vector3(width, height, 1f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(shader);
            var col = new Color(0.07f, 0.1f, 0.14f, 1f);
            m.SetColor("_BaseColor", col);
            m.color = col;
            back.GetComponent<MeshRenderer>().sharedMaterial = m;

            var text = new GameObject("Text").AddComponent<TextMeshPro>();
            text.transform.SetParent(root.transform, false);
            text.rectTransform.sizeDelta = new Vector2(width * 0.88f, height * 0.9f);
            text.fontSize = height * 0.55f; // readable at arm's length in the headset
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = Color.white;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.text = Format(r);
            return root;
        }

        private static string Format(SteveResult r)
        {
            var inv = CultureInfo.InvariantCulture;
            string status = r.status == "completed" ? "<color=#3DDC84>Completed</color>"
                : r.status == "timeout" ? "<color=#F5A623>Time limit reached</color>"
                : r.status == "unavailable" ? "<color=#E5533D>Not attempted (STEVE not installed)</color>"
                : "<color=#E5533D>Stopped early</color>";
            string scoreColor = r.score >= 75f ? "#3DDC84" : r.score >= 50f ? "#F5A623" : "#E5533D";
            var sb = new StringBuilder();
            sb.Append("<b>Robotic console</b>\n");
            sb.Append("<size=70%><color=#9FB3C8>").Append(SteveConsoleHook.TaskTitle(r.task)).Append(" · STEVE da Vinci</color></size>\n\n");
            sb.Append("<size=75%>");
            sb.Append("Result   ").Append(status).Append('\n');
            sb.Append("Score   <b><color=").Append(scoreColor).Append('>').Append(Mathf.RoundToInt(r.score)).Append("%</color></b>\n");
            if (r.status != "unavailable")
            {
                int mins = Mathf.FloorToInt(r.timeSeconds / 60f), secs = Mathf.FloorToInt(r.timeSeconds % 60f);
                sb.Append("Time   ").Append(mins.ToString("00", inv)).Append(':').Append(secs.ToString("00", inv)).Append('\n');
                if (r.targetsTotal > 0) sb.Append("Targets   ").Append(r.targetsReached).Append(" / ").Append(r.targetsTotal).Append('\n');
                sb.Append("Instrument travel   L ").Append(r.pathLeft.ToString("0.00", inv)).Append(" m · R ").Append(r.pathRight.ToString("0.00", inv)).Append(" m\n");
                sb.Append("Clutch uses   ").Append(r.clutches).Append('\n');
                sb.Append("Grasps   ").Append(r.grasps).Append("   Drops   ").Append(r.drops).Append('\n');
                sb.Append("Obstacle contacts   ").Append(r.contacts).Append('\n');
                sb.Append("Out of view   ").Append(r.outOfViewSeconds.ToString("0.0", inv)).Append(" s   Pauses   ").Append(r.pauses).Append('\n');
                // Trainee errors (protocol fields added 2026-11-21; older STEVE builds send none, so the line is skipped).
                if (r.toolClashes + r.tissueDamage + r.missedGrasps + r.hardContacts > 0)
                    sb.Append("Errors   clashes ").Append(r.toolClashes).Append(" · tissue ").Append(r.tissueDamage)
                      .Append(" · missed grasps ").Append(r.missedGrasps).Append(" · hard ").Append(r.hardContacts).Append('\n');
                string setup = Join(" · ", Title(r.view), Title(r.input), string.IsNullOrEmpty(r.scale) ? "" : "scale " + r.scale);
                if (setup.Length > 0) sb.Append("Setup   ").Append(setup).Append('\n');
                if (System.DateTime.TryParse(r.finishedUtc, inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var fin))
                    sb.Append("Finished   ").Append(fin.ToLocalTime().ToString("HH:mm, d MMM yyyy", inv)).Append('\n');
            }

            sb.Append("</size>");
            if (r.simulated) sb.Append("\n<size=55%><color=#9FB3C8>(Editor: simulated result, STEVE was not running)</color></size>");
            return sb.ToString();
        }

        private static string Title(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1);

        private static string Join(string sep, params string[] parts)
        {
            var sb = new StringBuilder();
            foreach (var p in parts)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (sb.Length > 0) sb.Append(sep);
                sb.Append(p);
            }

            return sb.ToString();
        }

        private static GameObject FindReport()
        {
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (go.activeInHierarchy && go.name.StartsWith("SessionOverview") && go.name.EndsWith("(Clone)")) return go;
            }

            return null;
        }
    }
}
