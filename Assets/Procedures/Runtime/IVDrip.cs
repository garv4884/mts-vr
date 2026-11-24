namespace OramaVR.Procedures
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Cheap drip-chamber animation for a hanging IV bag: a single droplet falls through the drip chamber
    /// while flow is on. No particles / physics, so it costs nothing on Quest.
    /// </summary>
    public class IVDrip : MonoBehaviour
    {
        [SerializeField] private Transform droplet;
        [SerializeField] private float fallDistance = 0.035f;
        [SerializeField] private float dropsPerSecond = 0.7f;
        [SerializeField] private bool flowing;

        private static readonly List<IVDrip> all = new List<IVDrip>();
        private static bool globalFlow;
        private float phase;
        private Vector3 startLocal;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            globalFlow = false;
            all.Clear();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // Each procedure scene starts with the drip state its bags were authored with.
        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => globalFlow = false;

        public static void SetFlowAll(bool on)
        {
            globalFlow = on;
            for (int i = 0; i < all.Count; i++) all[i].flowing = on;
        }

        private void OnEnable()
        {
            all.Add(this);
            flowing = flowing || globalFlow;
            if (droplet != null) startLocal = droplet.localPosition;
        }

        private void OnDisable() => all.Remove(this);

        private void Update()
        {
            if (droplet == null) return;
            if (!flowing)
            {
                if (droplet.gameObject.activeSelf) droplet.gameObject.SetActive(false);
                return;
            }

            if (!droplet.gameObject.activeSelf) droplet.gameObject.SetActive(true);
            phase += Time.deltaTime * dropsPerSecond;
            if (phase > 1f) phase -= 1f;
            // Ease-in fall, like a real drop leaving the spike.
            droplet.localPosition = startLocal + Vector3.down * (fallDistance * phase * phase);
        }
    }
}
