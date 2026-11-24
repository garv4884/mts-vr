namespace OramaVR.SteveLink
{
    using System.Collections.Generic;
    using System.Reflection;
    using Rokoko.Core;
    using UnityEngine;

    /// <summary>
    /// Both apps listen to Rokoko Studio on UDP 14043. This app's StudioManager binds the port without
    /// ReuseAddress and keeps it while paused in the background, so STEVE could not receive the gloves.
    /// <see cref="Release"/> closes our receivers just before the hand-off, <see cref="Reclaim"/> reopens them
    /// when the trainee is back. Reflection keeps the Rokoko vendor scripts unmodified.
    /// </summary>
    public static class RokokoPortRelease
    {
        private static readonly List<UDPReceiver> Released = new List<UDPReceiver>();

        public static void Release()
        {
            foreach (var manager in Object.FindObjectsByType<Rokoko.StudioManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (var receiver in ReceiversOf(manager))
                {
                    try
                    {
                        receiver.StopListening();
                        Released.Add(receiver);
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogWarning("[SteveLink] could not release Rokoko UDP: " + e.Message);
                    }
                }
            }

            Debug.Log("[SteveLink] released " + Released.Count + " Rokoko receiver(s)");
        }

        public static void Reclaim()
        {
            foreach (var receiver in Released)
            {
                try
                {
                    receiver.Initialize();
                    receiver.StartListening();
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[SteveLink] could not reopen Rokoko UDP: " + e.Message);
                }
            }

            if (Released.Count > 0) Debug.Log("[SteveLink] reopened " + Released.Count + " Rokoko receiver(s)");
            Released.Clear();
        }

        private static IEnumerable<UDPReceiver> ReceiversOf(Object owner)
        {
            foreach (var f in owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (typeof(UDPReceiver).IsAssignableFrom(f.FieldType) && f.GetValue(owner) is UDPReceiver r) yield return r;
            }
        }
    }
}
