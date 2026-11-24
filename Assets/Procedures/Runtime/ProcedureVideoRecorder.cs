#if UNITY_EDITOR
namespace OramaVR.Procedures.Testing
{
    using MAGES;
    using MAGES.Interaction.Interactors;
    using UnityEditor.Media;
    using UnityEngine;

    /// <summary>
    /// EDITOR-ONLY: films a procedure while <see cref="ProcedureAutoPlayer"/> performs it, for presentation
    /// videos. A camera just behind and above the trainee's head follows the right hand (smoothed), so the clip
    /// shows the hand reaching, grabbing, carrying and using each tool. Frames are written straight to an
    /// H.264 MP4 with Unity's MediaEncoder. Time.captureFramerate locks game time to the video's frame rate,
    /// so the clip plays at real speed however slowly the editor renders.
    /// Use in Play mode: ProcedureVideoRecorder.Begin(path, skipSeconds, maxSeconds); ProcedureAutoPlayer.Run();
    /// recording stops at maxSeconds or when the auto player finishes.
    /// </summary>
    public class ProcedureVideoRecorder : MonoBehaviour
    {
        private const int W = 1280, H = 720, Fps = 30;

        private static ProcedureVideoRecorder current;
        public static string Status { get; private set; } = "idle";

        private string path;
        private float skip, max;
        private MediaEncoder encoder;
        private Camera cam;
        private RenderTexture rt, rtFlat;
        private Texture2D tex;
        private int frames, waited;
        private Vector3 look, pos;
        private bool primed;
        private UnityEngine.UI.Text caption;
        private string shownStep;
        private float dist = 0.7f;

        public static string Begin(string path, float skipSeconds, float maxSeconds)
        {
            if (current != null) current.Stop("replaced");
            current = new GameObject("[ProcedureVideoRecorder]").AddComponent<ProcedureVideoRecorder>();
            current.path = path;
            current.skip = skipSeconds;
            current.max = maxSeconds;
            Time.captureFramerate = Fps;
            ProcedureAutoPlayer.Cinematic = true;
            Status = "waiting";
            return "recording to " + path;
        }

        public static string End() => current != null ? current.Stop("stopped by command") : Status;

        private void LateUpdate()
        {
            var rig = Hub.Instance != null ? Hub.Instance.Rig : null;
            if (rig == null || rig.HeadCamera == null) return;
            if (waited++ < skip * Fps) return; // skip the opening (start panel) without recording it

            if (encoder == null)
            {
                var va = new VideoTrackAttributes
                {
                    frameRate = new MediaRational(Fps), width = W, height = H, includeAlpha = false,
                    bitRateMode = UnityEditor.VideoBitrateMode.High,
                };
                encoder = new MediaEncoder(path, va);
                cam = new GameObject("[RecorderCamera]").AddComponent<Camera>();
                cam.fieldOfView = 50f;
                cam.nearClipPlane = 0.02f;
                cam.enabled = false; // rendered by hand below
                rt = new RenderTexture(W, H, 24) { antiAliasing = 8 };
                rtFlat = new RenderTexture(W, H, 0);
                tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                Status = "recording";
                MakeCaption();
            }

            // A camera operator beside the trainee: it frames the working hand AND where the step happens (the
            // tool being reached for, or the injection site / wound it is going to), from the trainee's side of the
            // bed and above, backing off when the two are far apart so both stay in shot. Smoothed like a hand-held
            // camera, so cuts between steps read as a pan, not a jump.
            Transform head = rig.HeadCamera.transform;
            Vector3 handPos = RightHand(out bool found);
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Vector3 h = found ? handPos : head.position + fwd * 0.6f + Vector3.down * 0.4f;
            Vector3 f = ProcedureAutoPlayer.Focus ?? h;
            Vector3 mid = Vector3.Lerp(h, f, 0.5f);
            float span = Vector3.Distance(h, f);
            Vector3 back = Vector3.ProjectOnPlane(head.position - mid, Vector3.up);
            back = back.sqrMagnitude > 0.01f ? back.normalized : -fwd;
            Vector3 side = Vector3.Cross(Vector3.up, back);
            // Both points inside the frame: the distance at which a sphere around them (plus a margin for the
            // hand and tool) fills ~75% of the narrower (vertical) field of view.
            float radius = span * 0.5f + 0.14f;
            float wantDist = Mathf.Clamp(radius / Mathf.Tan(cam.fieldOfView * 0.5f * 0.75f * Mathf.Deg2Rad), 0.45f, 1.4f);
            Vector3 dir = (back * 0.8f + Vector3.up * 0.58f + side * 0.15f).normalized;

            // Never film through a wall, cabinet or the bed: pull the camera in front of whatever is in the way.
            // (The trainee's own body, hands and held tools don't count.)
            float block = wantDist;
            Transform rigRoot = rig.transform.root;
            foreach (var hit in Physics.SphereCastAll(mid, 0.06f, dir, wantDist, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance < 0.2f || hit.collider.transform.IsChildOf(rigRoot) || hit.collider.attachedRigidbody != null) continue;
                block = Mathf.Min(block, hit.distance - 0.04f);
            }

            wantDist = block;
            dist = Mathf.Lerp(dist, wantDist, 0.05f);
            Vector3 wantLook = mid;
            Vector3 wantPos = mid + dir * dist;
            if (!primed) { look = wantLook; pos = wantPos; dist = wantDist; primed = true; }
            look = Vector3.Lerp(look, wantLook, 0.12f);
            pos = Vector3.Lerp(pos, wantPos, 0.06f);
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));

            string step = ProcedureAutoPlayer.StepName;
            if (caption != null && step != shownStep)
            {
                shownStep = step;
                caption.text = string.IsNullOrEmpty(step) ? string.Empty : step;
                caption.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(step));
            }

            cam.targetTexture = rt;
            cam.Render();
            Graphics.Blit(rt, rtFlat);
            var prev = RenderTexture.active;
            RenderTexture.active = rtFlat;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            encoder.AddFrame(tex);
            frames++;

            if (frames >= max * Fps || ProcedureAutoPlayer.Finished) Stop(ProcedureAutoPlayer.Finished ? "procedure finished" : "time limit");
        }

        // Step caption burned into the video: a dark band with the step name, drawn only by the recorder camera.
        private void MakeCaption()
        {
            var cv = new GameObject("[RecorderCaption]").AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceCamera;
            cv.worldCamera = cam;
            cv.planeDistance = cam.nearClipPlane + 0.01f;
            var scaler = cv.gameObject.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(W, H);
            cv.transform.SetParent(cam.transform, false);

            var band = new GameObject("Band").AddComponent<UnityEngine.UI.Image>();
            band.transform.SetParent(cv.transform, false);
            band.color = new Color(0.05f, 0.07f, 0.1f, 0.72f);
            var br = band.rectTransform;
            br.anchorMin = new Vector2(0f, 0f);
            br.anchorMax = new Vector2(1f, 0f);
            br.pivot = new Vector2(0.5f, 0f);
            br.sizeDelta = new Vector2(0f, 64f);
            br.anchoredPosition = Vector2.zero;

            caption = new GameObject("Text").AddComponent<UnityEngine.UI.Text>();
            caption.transform.SetParent(band.transform, false);
            caption.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            caption.fontSize = 30;
            caption.alignment = TextAnchor.MiddleCenter;
            caption.color = Color.white;
            var tr = caption.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(24f, 0f);
            tr.offsetMax = new Vector2(-24f, 0f);
            band.gameObject.SetActive(false);
        }

        private static Vector3 RightHand(out bool found)
        {
            foreach (var i in FindObjectsByType<BaseInteractor>(FindObjectsSortMode.None))
            {
                if (i.name.EndsWith("R") && i is HandInteractor && i.isActiveAndEnabled)
                {
                    found = true;
                    return i.transform.position;
                }
            }

            found = false;
            return Vector3.zero;
        }

        private string Stop(string why)
        {
            encoder?.Dispose();
            encoder = null;
            Time.captureFramerate = 0;
            ProcedureAutoPlayer.Cinematic = false;
            if (cam != null) Destroy(cam.gameObject); // the caption canvas is its child
            if (rt != null) rt.Release();
            if (rtFlat != null) rtFlat.Release();
            Status = "done: " + frames + " frames (" + (frames / (float)Fps).ToString("F1") + " s), " + why + " -> " + path;
            if (current == this) current = null;
            Destroy(gameObject);
            return Status;
        }

        private void OnDestroy()
        {
            if (encoder != null) Stop("play mode ended");
        }
    }
}
#endif
