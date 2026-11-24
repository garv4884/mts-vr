namespace OramaVR.RokokoMAGES.Editor
{
    using System.Collections.Generic;
    using System.Text;
    using UnityEditor;
    using UnityEngine;

    /// <summary>
    /// Editor-only validation tool.
    /// Menu: Tools > Rokoko MAGES > Validate Scene Setup
    ///
    /// Checks every requirement for the Rokoko + MAGES integration to work at
    /// runtime and prints a clear, actionable report to the Unity Console.
    /// Run this before entering Play Mode or building for Quest.
    /// </summary>
    public static class RokokoMAGESSceneValidator
    {
        private const string MenuPath = "Tools/Rokoko MAGES/Validate Scene Setup";

        // ──────────────────────────────────────────────────────────────────────────
        // Validation entry point
        // ──────────────────────────────────────────────────────────────────────────

        [MenuItem(MenuPath, priority = 1)]
        public static void ValidateScene()
        {
            var results = new List<ValidationResult>();

            // ── 1. StudioManager ────────────────────────────────────────────────
            var studioManager = Object.FindFirstObjectByType<Rokoko.StudioManager>();
            if (studioManager == null)
            {
                results.Add(Fail(
                    "StudioManager not found",
                    "Add the Rokoko StudioManager component to a GameObject in the scene. " +
                    "It is responsible for receiving the UDP stream from Rokoko Studio."));
            }
            else
            {
                results.Add(Pass("StudioManager present", studioManager.gameObject.name));

                // ── 1a. Actor prefab assigned ────────────────────────────────────
                if (studioManager.actorPrefab == null && !studioManager.autoGenerateInputsWhenNoOverridesFound)
                {
                    results.Add(Warn(
                        "StudioManager has no Actor prefab and auto-generate is disabled",
                        "Either assign the Newton prefab (Rokoko > Prefabs > Actors > Newton) to 'Actor Prefab', " +
                        "or enable 'Auto Generate Inputs When No Overrides Found'. " +
                        "Without this, no live actor is created and hand tracking will not work."));
                }
                else
                {
                    results.Add(Pass("Actor prefab / auto-generate configured"));
                }

                // ── 1b. Receive port ─────────────────────────────────────────────
                if (studioManager.receivePort != 14043)
                {
                    results.Add(Warn(
                        $"StudioManager receive port is {studioManager.receivePort} (default 14043)",
                        "Ensure Rokoko Studio > Live Stream port matches this value. " +
                        "For Quest standalone builds this is the port Rokoko Studio sends UDP packets to."));
                }
                else
                {
                    results.Add(Pass($"StudioManager receive port: {studioManager.receivePort}"));
                }

                // ── 2. RokokoHandStreamSource ────────────────────────────────────
                var source = studioManager.GetComponent<RokokoHandStreamSource>();
                if (source == null)
                {
                    results.Add(Fail(
                        "RokokoHandStreamSource not on StudioManager",
                        "Add the RokokoHandStreamSource component to the same GameObject as StudioManager. " +
                        "It reads the Newton actor's hand bones and drives the MAGES rig."));
                }
                else
                {
                    results.Add(Pass("RokokoHandStreamSource found on StudioManager"));

                    if (!source.enabled)
                    {
                        results.Add(Warn(
                            "RokokoHandStreamSource is disabled",
                            "Enable the component so it can process live Rokoko data."));
                    }

                    // RokokoWristLocomotion is auto-spawned by RokokoHandStreamSource at Start().
                    var loco = studioManager.GetComponent<RokokoWristLocomotion>();
                    results.Add(loco != null
                        ? Pass("RokokoWristLocomotion present (wrist joystick pads)")
                        : Warn("RokokoWristLocomotion not yet present",
                               "It is auto-spawned by RokokoHandStreamSource.Start() at runtime. " +
                               "This warning is expected in Edit Mode."));
                }
            }


            // ── 3. MAGES Hub ──────────────────────────────────────────────────────
            // Hub.Instance is only valid in Play Mode. In Edit Mode we look for the
            // MAGES Default Rig prefab (which contains the Hub GameObject) in the scene.
            bool hubFound;
            string hubDetail;

            if (Application.isPlaying)
            {
                hubFound  = MAGES.Hub.Instance != null;
                hubDetail = hubFound ? "Hub.Instance valid" : "Hub.Instance is null (check MAGES setup)";
            }
            else
            {
                // In Edit Mode look for the Hub component in the scene.
                var hubComponent = Object.FindFirstObjectByType<MAGES.Hub>();
                hubFound  = hubComponent != null;
                hubDetail = hubFound ? hubComponent.gameObject.name : "No MAGES Hub found — add the MAGES Default Rig.";
            }

            if (!hubFound)
            {
                results.Add(Fail(
                    "MAGES Hub not found in the scene",
                    hubDetail + " The Rokoko driver needs the Hub and its Rig to drive LeftControllerPoint / RightControllerPoint."));
            }
            else
            {
                results.Add(Pass("MAGES Hub present", hubDetail));
            }

            // ── 3b. MAGES DeviceManager & Rokoko Driver Registration ──────────────
            bool driverRegistered = CheckAndFixDriverRegistration(out string dmDetail);
            if (!driverRegistered)
            {
                results.Add(Warn("RokokoMAGESDriver was not in DeviceManager (Auto-Fixed now)", dmDetail));
            }
            else
            {
                results.Add(Pass("RokokoMAGESDriver registered in DeviceManager", dmDetail));
            }

            // ── 4. HandInteractorL / HandInteractorR ──────────────────────────────
            // MAGES instantiates these at runtime. We check whether a prefab version
            // is present in the scene (e.g. inside the MAGES Default Rig prefab).
            bool foundL = GameObject.Find("HandInteractorL") != null;
            bool foundR = GameObject.Find("HandInteractorR") != null;

            if (!foundL && !foundR)
            {
                results.Add(Warn(
                    "HandInteractorL and HandInteractorR not found in the scene hierarchy",
                    "These are typically instantiated at runtime by MAGES. " +
                    "This is expected when validating before Play Mode. " +
                    "The RokokoMAGESHandRetargeter will find them automatically at runtime."));
            }
            else
            {
                results.Add(Pass($"Hand interactors found: L={foundL}, R={foundR}"));
            }

            // ── 5. Android INTERNET permission ───────────────────────────────────
            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
            {
                bool hasInternet = PlayerSettings.Android.forceInternetPermission;
                if (!hasInternet)
                {
                    results.Add(Warn(
                        "Android INTERNET permission is not forced",
                        "RokokoQuestBuildPreprocessor sets this automatically before each Android build. " +
                        "You can also enable it manually in Player Settings > Android > Other Settings."));
                }
                else
                {
                    results.Add(Pass("Android INTERNET permission is enabled"));
                }
            }

            // ── 6. Build target ───────────────────────────────────────────────────
            bool isAndroid = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;
            if (!isAndroid)
            {
                results.Add(Warn(
                    $"Build target is {EditorUserBuildSettings.activeBuildTarget}, not Android",
                    "The target platform for Meta Quest is Android. " +
                    "Switch via File > Build Settings before building for the headset."));
            }
            else
            {
                results.Add(Pass("Build target is Android (Meta Quest)"));
            }

            // ── Print report ──────────────────────────────────────────────────────
            PrintReport(results);
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Menu availability
        // ──────────────────────────────────────────────────────────────────────────

        [MenuItem(MenuPath, validate = true)]
        private static bool ValidateSceneEnabled()
        {
            return Application.isEditor;
        }

        [MenuItem("Tools/Rokoko MAGES/Register Driver In All DeviceManagers", priority = 2)]
        public static void RegisterDriverInAllDeviceManagers()
        {
            CheckAndFixDriverRegistration(out string detail);
            Debug.Log($"ROKOKO_MAGES | {detail}");
        }

        private static bool CheckAndFixDriverRegistration(out string detail)
        {
            string[] guids = AssetDatabase.FindAssets("t:MAGESDeviceManagerV2");
            if (guids.Length == 0)
            {
                detail = "No MAGESDeviceManagerV2 assets found in project";
                return false;
            }

            bool allHaveDriver = true;
            int fixedCount = 0;
            int checkedAssets = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Packages/")) continue; // Avoid modifying immutable package files

                checkedAssets++;
                var dm = AssetDatabase.LoadAssetAtPath<MAGES.DeviceManager.MAGESDeviceManagerV2>(path);
                if (dm == null) continue;

                RokokoMAGESDriver existingDriver = null;
                foreach (var d in dm.Drivers)
                {
                    if (d is RokokoMAGESDriver rmd)
                    {
                        existingDriver = rmd;
                        break;
                    }
                }

                if (existingDriver == null)
                {
                    allHaveDriver = false;
                    var driver = new RokokoMAGESDriver
                    {
                        ActivatePinchDistance = 0.08f,
                        PinchReleaseHysteresis = 0.025f,
                        GraspCurlEnterAngle = 60f,
                        GraspCurlReleaseAngle = 40f,
                        GestureSmoothingFactor = 0.5f,
                        GestureConfirmFrames = 2
                    };
                    dm.Drivers.Add(driver);
                    fixedCount++;
                }
                else
                {
                    // Update thresholds to current standards if needed
                    existingDriver.ActivatePinchDistance = 0.08f;
                    existingDriver.PinchReleaseHysteresis = 0.025f;
                    existingDriver.GraspCurlEnterAngle = 60f;
                    existingDriver.GraspCurlReleaseAngle = 40f;
                }

                // 1. Remove MobileDriver from project assets so it can NEVER displace XRDriver
                // or kill the VR display on Meta Quest.
                int removedMobile = dm.Drivers.RemoveAll(d => d != null && d.GetType().Name.Contains("Mobile"));
                if (removedMobile > 0)
                {
                    fixedCount++;
                }

                // 2. Ensure Drivers are sorted ascending by DefaultSortOrder (100 XR < 250 Rokoko)
                // so XRDriver is ALWAYS at index 0 and remains possessed for Quest VR display.
                dm.Drivers.Sort((a, b) =>
                {
                    int orderA = a != null ? a.DefaultSortOrder : int.MaxValue;
                    int orderB = b != null ? b.DefaultSortOrder : int.MaxValue;
                    return orderA.CompareTo(orderB);
                });

                // 3. Pin native XRDriver as DriverOverride
                MAGES.IDriver xrDriver = null;
                foreach (var d in dm.Drivers)
                {
                    if (d != null && d.GetType().Name.Contains("XR")) { xrDriver = d; break; }
                }
                if (xrDriver != null && dm.DriverOverride != xrDriver)
                {
                    dm.DriverOverride = xrDriver;
                    fixedCount++;
                }

                EditorUtility.SetDirty(dm);
            }

            AssetDatabase.SaveAssets();

            if (fixedCount > 0)
            {
                detail = $"Registered RokokoMAGESDriver into {fixedCount} DeviceManager asset(s) and synchronized priority ordering.";
                return false;
            }

            detail = $"Verified in all {checkedAssets} project DeviceManager asset(s). Priority ordering and thresholds synchronized.";
            return true;
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Report printing
        // ──────────────────────────────────────────────────────────────────────────

        private static void PrintReport(List<ValidationResult> results)
        {
            int passCount = 0;
            int warnCount = 0;
            int failCount = 0;

            var sb = new StringBuilder();
            sb.AppendLine("═══════════════════════════════════════════════════════════════");
            sb.AppendLine("  Rokoko + MAGES Scene Validation Report");
            sb.AppendLine("═══════════════════════════════════════════════════════════════");

            foreach (var r in results)
            {
                string icon = r.Level switch
                {
                    Level.Pass => "✔",
                    Level.Warn => "⚠",
                    Level.Fail => "✘",
                    _          => "?",
                };

                sb.AppendLine($"  {icon}  {r.Title}");

                if (!string.IsNullOrEmpty(r.Detail))
                {
                    sb.AppendLine($"       {r.Detail}");
                }

                switch (r.Level)
                {
                    case Level.Pass: passCount++; break;
                    case Level.Warn: warnCount++; break;
                    case Level.Fail: failCount++; break;
                }
            }

            sb.AppendLine("───────────────────────────────────────────────────────────────");
            sb.AppendLine($"  Result: {passCount} passed, {warnCount} warnings, {failCount} failed");
            sb.AppendLine("═══════════════════════════════════════════════════════════════");

            string report = sb.ToString();

            if (failCount > 0)
            {
                Debug.LogError(report);
            }
            else if (warnCount > 0)
            {
                Debug.LogWarning(report);
            }
            else
            {
                Debug.Log(report);
            }
        }

        // ──────────────────────────────────────────────────────────────────────────
        // Result types
        // ──────────────────────────────────────────────────────────────────────────

        private enum Level { Pass, Warn, Fail }

        private readonly struct ValidationResult
        {
            public readonly Level  Level;
            public readonly string Title;
            public readonly string Detail;

            public ValidationResult(Level level, string title, string detail)
            {
                Level  = level;
                Title  = title;
                Detail = detail;
            }
        }

        private static ValidationResult Pass(string title, string detail = "")
            => new ValidationResult(Level.Pass, title, detail);

        private static ValidationResult Warn(string title, string fix)
            => new ValidationResult(Level.Warn, title, fix);

        private static ValidationResult Fail(string title, string fix)
            => new ValidationResult(Level.Fail, title, fix);
    }
}
