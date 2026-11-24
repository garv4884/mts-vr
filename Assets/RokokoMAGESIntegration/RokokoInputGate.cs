namespace OramaVR.RokokoMAGES
{
    using UnityEngine;

    /// <summary>
    /// Sits on the root of the Rokoko Integration prefab and runs before every other script.
    /// In <see cref="HandInputMode.Controllers"/> mode it deactivates the whole integration before any
    /// Rokoko component wakes up, leaving the stock MAGES controller rig untouched.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    [DisallowMultipleComponent]
    public sealed class RokokoInputGate : MonoBehaviour
    {
        private void Awake()
        {
            if (RokokoInputMode.GlovesEnabled) return;
            Debug.Log("ROKOKO_MAGES | Controllers mode: Rokoko Integration disabled for this scene.");
            gameObject.SetActive(false);
        }
    }
}
