namespace OramaVR.SteveLink
{
    using UnityEngine;

    /// <summary>
    /// Both apps listen to Rokoko Studio on UDP 14043, and only one socket can own the port. This app keeps its
    /// socket while paused in the background, so STEVE could not receive the gloves.
    /// <see cref="Release"/> closes our receivers just before the hand-off and keeps them closed (also across a
    /// scene load) until <see cref="Reclaim"/>; after that every StudioManager re-binds by itself, retrying every
    /// 2 s while STEVE is still closing and holding the port.
    /// </summary>
    public static class RokokoPortRelease
    {
        public static bool Released => Rokoko.StudioManager.PortReleased;

        public static void Release()
        {
            Rokoko.StudioManager.PortReleased = true;
            int n = 0;
            foreach (var manager in Object.FindObjectsByType<Rokoko.StudioManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                try
                {
                    manager.Unbind();
                    n++;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[SteveLink] could not release Rokoko UDP: " + e.Message);
                }
            }

            Debug.Log("[SteveLink] released the Rokoko port (" + n + " receiver(s))");
        }

        public static void Reclaim()
        {
            if (!Rokoko.StudioManager.PortReleased) return;
            Rokoko.StudioManager.PortReleased = false;
            foreach (var manager in Object.FindObjectsByType<Rokoko.StudioManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                try
                {
                    manager.TryBind();
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[SteveLink] could not reopen Rokoko UDP: " + e.Message);
                }
            }

            Debug.Log("[SteveLink] reclaiming the Rokoko port");
        }
    }
}
