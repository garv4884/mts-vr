namespace OramaVR.RokokoMAGES
{
    using System.Net;
    using System.Net.Sockets;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Gloves mode only. When no Rokoko frame arrives (Studio not streaming to this headset, wrong IP/port, Wi-Fi
    /// lost) a small panel below the view says so for a few seconds, with the address Studio must stream to
    /// (this headset's Wi-Fi IP and the UDP port), and that the Quest controllers drive the hands meanwhile.
    /// Shown again each time the stream is lost; hidden as soon as frames arrive. Added by
    /// <see cref="RokokoHandStreamSource"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RokokoStreamHint : MonoBehaviour
    {
        private const float FirstCheckAfter = 4f;   // let Studio's first frames arrive after a scene load
        private const float ShowFor = 10f;

        private static string cachedIp;

        private TextMeshPro text;
        private float sceneStart;
        private float hideAt = -1f;
        private bool wasLive;
        private bool shownForThisLoss;

        private void Start() => sceneStart = Time.realtimeSinceStartup;

        private void LateUpdate()
        {
            var source = RokokoHandStreamSource.Active;
            bool live = source != null && source.HasLiveData;
            float now = Time.realtimeSinceStartup;

            if (live)
            {
                wasLive = true;
                shownForThisLoss = false;
                Hide();
                return;
            }

            // Not while the port is handed to STEVE, nor in the first seconds of a scene.
            if (Rokoko.StudioManager.PortReleased || now - sceneStart < FirstCheckAfter) { Hide(); return; }

            if (!shownForThisLoss)
            {
                shownForThisLoss = true;
                hideAt = now + ShowFor;
                int port = Object.FindAnyObjectByType<Rokoko.StudioManager>()?.receivePort ?? 14043;
                Show((wasLive ? "<b>Glove stream lost</b>" : "<b>No glove data</b>") +
                     "\n<size=75%>Rokoko Studio → Live Stream → Custom: <b>" + LocalIp() + "</b> port <b>" + port +
                     "</b> (JSON v3)\nThe Quest controllers move the hands until the gloves stream.</size>");
            }

            if (hideAt > 0f && now > hideAt) Hide();
            if (text != null && text.gameObject.activeSelf) Follow();
        }

        private void Show(string msg)
        {
            if (text == null) Build();
            if (text == null) return;
            text.text = msg;
            text.gameObject.SetActive(true);
            Follow(snap: true);
            Debug.Log("ROKOKO_MAGES | " + msg.Replace("\n", " "));
        }

        private void Hide()
        {
            hideAt = -1f;
            if (text != null && text.gameObject.activeSelf) text.gameObject.SetActive(false);
        }

        private void Build()
        {
            var go = new GameObject("[RokokoStreamHint]");
            go.transform.SetParent(transform, false);
            text = go.AddComponent<TextMeshPro>();
            text.fontSize = 0.32f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(1f, 0.85f, 0.35f);
            text.outlineWidth = 0.25f;
            text.outlineColor = new Color32(0, 0, 0, 230);
            text.rectTransform.sizeDelta = new Vector2(0.9f, 0.25f);
            text.textWrappingMode = TextWrappingModes.Normal;
            go.SetActive(false);
        }

        // Lazy head-follow: 0.9 m ahead, below eye level, re-centred smoothly.
        private void Follow(bool snap = false)
        {
            var cam = MAGES.Hub.Instance?.Rig?.HeadCamera;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = cam.transform.up;
            fwd.Normalize();
            Vector3 target = cam.transform.position + fwd * 0.9f + Vector3.down * 0.28f;
            var t = text.transform;
            t.position = snap ? target : Vector3.Lerp(t.position, target, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
            t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
        }

        /// <summary>This device's Wi-Fi IPv4 address (no packet is sent: connecting a UDP socket only picks the route).</summary>
        public static string LocalIp()
        {
            if (!string.IsNullOrEmpty(cachedIp)) return cachedIp;
            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect("10.255.255.255", 1);
                    if (s.LocalEndPoint is IPEndPoint ep && !IPAddress.IsLoopback(ep.Address) && !ep.Address.Equals(IPAddress.Any))
                        cachedIp = ep.Address.ToString();
                }
            }
            catch { }

            return string.IsNullOrEmpty(cachedIp) ? "this headset's IP (Settings → Wi-Fi)" : cachedIp;
        }
    }
}
