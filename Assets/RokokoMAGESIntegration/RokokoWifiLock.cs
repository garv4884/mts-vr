namespace OramaVR.RokokoMAGES
{
    using UnityEngine;

    /// <summary>
    /// Quest only, Gloves mode: holds a low-latency Wi-Fi lock while the app is in the foreground. Android's Wi-Fi
    /// power saving otherwise buffers incoming packets between access-point beacons (~100 ms), so the Rokoko UDP
    /// frames arrive in bursts and the hands move in steps. Released when the app is paused (e.g. STEVE takes over)
    /// and taken again on resume. Needs WAKE_LOCK (added by RokokoWifiManifest). Created by RokokoHandStreamSource.
    /// </summary>
    public sealed class RokokoWifiLock : MonoBehaviour
    {
        private const int WifiModeFullLowLatency = 4;    // WifiManager.WIFI_MODE_FULL_LOW_LATENCY (API 29+)
        private const int WifiModeFullHighPerf = 3;      // fallback

        private static RokokoWifiLock instance;
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject wifiLock;
#endif

        public static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("[RokokoWifiLock]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<RokokoWifiLock>();
        }

        private void Start() => SetHeld(true);

        private void OnApplicationPause(bool paused) => SetHeld(!paused);

        private void OnDestroy() => SetHeld(false);

        private void SetHeld(bool hold)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (hold && !RokokoInputMode.GlovesEnabled) hold = false;
                if (wifiLock == null)
                {
                    if (!hold) return;
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    using (var context = activity.Call<AndroidJavaObject>("getApplicationContext"))
                    using (var wifi = context.Call<AndroidJavaObject>("getSystemService", "wifi"))
                    {
                        if (wifi == null) return;
                        int mode = WifiModeFullLowLatency;
                        try { wifiLock = wifi.Call<AndroidJavaObject>("createWifiLock", mode, "MTS-VR Rokoko stream"); }
                        catch { mode = WifiModeFullHighPerf; wifiLock = wifi.Call<AndroidJavaObject>("createWifiLock", mode, "MTS-VR Rokoko stream"); }
                        wifiLock.Call("setReferenceCounted", false);
                        Debug.Log("ROKOKO_MAGES | Wi-Fi lock created (mode " + mode + ")");
                    }
                }

                bool held = wifiLock.Call<bool>("isHeld");
                if (hold && !held) wifiLock.Call("acquire");
                else if (!hold && held) wifiLock.Call("release");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("ROKOKO_MAGES | Wi-Fi lock unavailable: " + e.Message);
            }
#endif
        }
    }
}
