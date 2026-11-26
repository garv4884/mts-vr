using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace Rokoko.Core
{
    public class StudioReceiver : UDPReceiver
    {
        public event EventHandler<LiveFrame_v4> onStudioDataReceived;
        public bool useLZ4Compression = true;
        public bool verbose = false;

        protected override void OnDataReceived(byte[] data, IPEndPoint endPoint)
        {
            LiveFrame_v4 liveFrame_V4 = null;
            try
            {
                base.OnDataReceived(data, endPoint);
                byte[] uncompressed;

                // Studio may be set to forward plain JSON or LZ4: a JSON packet starts with '{', so accept both
                // whatever the checkbox says (a mismatch used to drop every frame with an error per packet). [MTS-VR]
                bool plainJson = data.Length > 0 && data[0] == (byte)'{';
                if (useLZ4Compression && !plainJson)
                {
                    // Decompress LZ4
                    uncompressed = LZ4Wrapper.Decompress(data);
                    if (uncompressed == null || uncompressed.Length == 0)
                    {
                        LogBadFormat();
                        return;
                    }    
                }
                else
                {
                    uncompressed = data;
                }

                // Convert from Json
                string text = System.Text.Encoding.UTF8.GetString(uncompressed);
                if (verbose)
                {
                    Debug.Log(text);
                }
                liveFrame_V4 = JsonUtility.FromJson<LiveFrame_v4>(text);

                if (liveFrame_V4 == null)
                {
                    LogBadFormat();
                    return;
                }

                if (verbose)
                {
                    int numberOfActors = (liveFrame_V4.scene.actors != null) ? liveFrame_V4.scene.actors.Length : 0;
                    int numberOfChars = (liveFrame_V4.scene.characters != null) ? liveFrame_V4.scene.characters.Length : 0;

                    if (numberOfActors == 0 && numberOfChars == 0)
                    {
                        Debug.LogError("Incoming data has no actors and no characters in the stream");
                    }
                }
            }
            catch (Exception exception)
            {
                LogBadFormat(exception.Message);
                return;
            }

            onStudioDataReceived?.Invoke(this, liveFrame_V4);
        }

        private float nextBadFormatLog;

        // At most one message every 5 s (this runs per packet, 60-100 times a second). [MTS-VR]
        private void LogBadFormat(string detail = null)
        {
            float now = (float)(DateTime.UtcNow - DateTime.Today).TotalSeconds;
            if (now < nextBadFormatLog && now > nextBadFormatLog - 10f) return;
            nextBadFormatLog = now + 5f;
            Debug.LogWarning("Rokoko: incoming data are in bad format. In Rokoko Studio use Live Stream -> Custom (or Unity) with data format JSON v3." +
                             (detail != null ? " (" + detail + ")" : ""));
        }
    }
}
