using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

/// <summary>
/// Turns on fixed foveated rendering on Meta Quest (renders the lens edges at lower resolution,
/// which the user cannot see, for a large GPU saving).
/// Requires the OpenXR "Foveated Rendering" feature (Android) with the SRP Foveation API, which is
/// enabled in Assets/XR/Settings/OpenXRPackageSettings.asset. Does nothing in the Editor / on PC.
/// </summary>
public static class QuestFoveationSetup
{
    // 0 = off, 1 = maximum. 0.5-0.75 is usually invisible on Quest 3; raise it if the GPU is the bottleneck.
    public const float FoveationLevel = 0.6f;

    private static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        if (!Application.isMobilePlatform)
        {
            return;
        }

        Apply();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

    private static void Apply()
    {
        SubsystemManager.GetSubsystems(displays);
        for (int i = 0; i < displays.Count; i++)
        {
            if (displays[i] != null && displays[i].running)
            {
                displays[i].foveatedRenderingLevel = FoveationLevel;
            }
        }
    }
}
