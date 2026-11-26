#if UNITY_ANDROID
namespace OramaVR.RokokoMAGES.Editor
{
    using System.IO;
    using System.Xml;
    using UnityEditor.Android;
    using UnityEngine;

    /// <summary>
    /// Adds android.permission.WAKE_LOCK to the Quest manifest: <see cref="RokokoWifiLock"/> needs it to hold the
    /// Wi-Fi in low-latency mode while the gloves stream (otherwise Wi-Fi power saving delivers the UDP frames in
    /// bursts and the hands stutter).
    /// </summary>
    public sealed class RokokoWifiManifest : IPostGenerateGradleAndroidProject
    {
        private const string AndroidNs = "http://schemas.android.com/apk/res/android";
        private const string Permission = "android.permission.WAKE_LOCK";

        public int callbackOrder => 10001;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string file = Path.Combine(path, "src/main/AndroidManifest.xml");
            if (!File.Exists(file)) return;
            var doc = new XmlDocument();
            doc.Load(file);
            var root = doc.DocumentElement;
            if (root == null) return;
            foreach (XmlElement p in doc.GetElementsByTagName("uses-permission"))
                if (p.GetAttribute("name", AndroidNs) == Permission) return;

            var e = doc.CreateElement("uses-permission");
            var a = doc.CreateAttribute("android", "name", AndroidNs);
            a.Value = Permission;
            e.Attributes.Append(a);
            root.InsertBefore(e, root.FirstChild);
            doc.Save(file);
            Debug.Log("[Rokoko] " + Permission + " added to " + file);
        }
    }
}
#endif
