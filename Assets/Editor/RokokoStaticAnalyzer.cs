// RokokoStaticAnalyzer.cs
// Drop in Assets/Editor — run via: unity run --project-path . --execute-method RokokoStaticAnalyzer.Run
// Or trigger from Unity menu: Tools > Rokoko > Run Static Analyzer
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class RokokoStaticAnalyzer
{
    private static StringBuilder _report = new StringBuilder();
    private static int _issueCount = 0;

    [MenuItem("Tools/Rokoko/Run Static Analyzer")]
    public static void RunFromMenu() => Run();

    public static void Run()
    {
        _report.Clear();
        _issueCount = 0;

        _report.AppendLine("=== ROKOKO-MAGES STATIC ANALYZER REPORT ===");
        _report.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        _report.AppendLine($"Unity Version: {Application.unityVersion}");
        _report.AppendLine($"Build Target: {EditorUserBuildSettings.activeBuildTarget}");
        _report.AppendLine($"Scripting Backend: {PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android)}");
        _report.AppendLine("");

        AnalyzeCompilerMessages();
        AnalyzeAssemblies();
        AnalyzeProjectSettings();
        AnalyzePhysicsSettings();
        AnalyzeQualitySettings();
        AnalyzeAssetDatabase();
        AnalyzePlayerSettings();
        AnalyzeReflectionUsage();

        _report.AppendLine("");
        _report.AppendLine($"=== TOTAL ISSUES FOUND: {_issueCount} ===");

        string outputPath = Path.Combine(Application.dataPath, "..", "Logs", "rokoko-static-analysis.log");
        File.WriteAllText(outputPath, _report.ToString());
        Debug.Log($"[RokokoAnalyzer] Report saved to: {outputPath}");
        Debug.Log(_report.ToString());

        if (Application.isBatchMode)
            EditorApplication.Exit(_issueCount > 0 ? 1 : 0);
    }

    static void Log(string category, string level, string message)
    {
        _issueCount++;
        _report.AppendLine($"[{level}] [{category}] {message}");
    }

    static void Section(string title)
    {
        _report.AppendLine("");
        _report.AppendLine($"--- {title} ---");
    }

    // -------------------------------------------------------------------------
    // 1. Compiler Messages (already compiled assemblies)
    // -------------------------------------------------------------------------
    static void AnalyzeCompilerMessages()
    {
        Section("COMPILER DIAGNOSTICS");

        // Check if there are any compile errors by looking at AssemblyDefinitions
        var logPath = Path.Combine(Application.dataPath, "..", "Logs");
        if (Directory.Exists(logPath))
        {
            foreach (var log in Directory.GetFiles(logPath, "*.log"))
            {
                try
                {
                    var lines = File.ReadAllLines(log);
                    foreach (var line in lines)
                    {
                        if (line.Contains("error CS") || line.Contains("warning CS"))
                        {
                            // Filter to only our files
                            if (line.Contains("RokokoMAGES") || line.Contains("Rokoko") || line.Contains("UDPReceiver"))
                            {
                                Log("COMPILER", line.Contains("error") ? "ERROR" : "WARN", line.Trim());
                            }
                        }
                    }
                }
                catch { }
            }
        }

        // Use CompilationPipeline to check current compile state
        try
        {
            var assemblies = UnityEditor.Compilation.CompilationPipeline.GetAssemblies();
            foreach (var asm in assemblies)
            {
                if (asm.name.Contains("Rokoko") || asm.name.Contains("RokokoMAGES"))
                {
                    _report.AppendLine($"  Assembly: {asm.name}");
                    _report.AppendLine($"    Output: {asm.outputPath}");
                    _report.AppendLine($"    Defines: {string.Join(", ", asm.defines ?? new string[0])}");
                    _report.AppendLine($"    References ({asm.assemblyReferences?.Length ?? 0}): {string.Join(", ", Array.ConvertAll(asm.assemblyReferences ?? new UnityEditor.Compilation.Assembly[0], a => a.name))}");
                    // Check for AllowUnsafeCode
                    if (asm.compilerOptions != null && asm.compilerOptions.AllowUnsafeCode)
                        Log("COMPILER", "INFO", $"Assembly {asm.name} has AllowUnsafeCode=true");
                }
            }
        }
        catch (Exception e)
        {
            _report.AppendLine($"  [CompilationPipeline error: {e.Message}]");
        }
    }

    // -------------------------------------------------------------------------
    // 2. Assembly-Level Analysis (reflection)
    // -------------------------------------------------------------------------
    static void AnalyzeAssemblies()
    {
        Section("ASSEMBLY & TYPE ANALYSIS");

        var targetTypes = new[]
        {
            "OramaVR.RokokoMAGES.RokokoHandStreamSource",
            "OramaVR.RokokoMAGES.RokokoMAGESHandRetargeter",
            "OramaVR.RokokoMAGES.RokokoWristLocomotion",
            "OramaVR.RokokoMAGES.RokokoSkeletalHandsVisual",
            "OramaVR.RokokoMAGES.RokokoMAGESDriver",
            "OramaVR.RokokoMAGES.RokokoConnectionMonitor",
            "Rokoko.Core.UDPReceiver",
        };

        foreach (var typeName in targetTypes)
        {
            Type t = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                t = asm.GetType(typeName);
                if (t != null) break;
            }

            if (t == null)
            {
                Log("ASSEMBLY", "WARN", $"Type not found in loaded assemblies: {typeName}");
                continue;
            }

            _report.AppendLine($"\n  Type: {typeName}");
            _report.AppendLine($"    Assembly: {t.Assembly.GetName().Name}");

            // Check for missing [RequireComponent]
            var requireComps = t.GetCustomAttributes(typeof(RequireComponent), true);
            _report.AppendLine($"    [RequireComponent] count: {requireComps.Length}");

            // Check for fields that are never assigned (via backing property patterns)
            var privateFields = t.GetFields(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            var unityEventFields = new List<string>();
            var actionFields = new List<string>();
            foreach (var f in privateFields)
            {
                if (f.FieldType.IsSubclassOf(typeof(UnityEngine.Events.UnityEventBase)) ||
                    f.FieldType == typeof(UnityEngine.Events.UnityEventBase))
                    unityEventFields.Add(f.Name);
                if (f.FieldType == typeof(System.Action) || f.FieldType == typeof(System.Func<bool>))
                    actionFields.Add(f.Name);
            }
            if (unityEventFields.Count > 0)
                _report.AppendLine($"    UnityEvent fields: {string.Join(", ", unityEventFields)}");
            if (actionFields.Count > 0)
                _report.AppendLine($"    Action fields: {string.Join(", ", actionFields)}");

            // Check methods for suspicious patterns
            var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            foreach (var m in methods)
            {
                // Check if Update/LateUpdate exist without [RequireComponent] on heavy deps
                if ((m.Name == "Update" || m.Name == "LateUpdate") && t.IsSubclassOf(typeof(MonoBehaviour)))
                {
                    _report.AppendLine($"    Has {m.Name}() — runs every frame");
                }
            }

            // Check for IDisposable implementation
            bool isDisposable = t.GetInterface("IDisposable") != null;
            if (!isDisposable && privateFields.Length > 5)
            {
                // Check if any field looks disposable
                foreach (var f in privateFields)
                {
                    if (f.FieldType.GetInterface("IDisposable") != null)
                    {
                        Log("MEMORY", "WARN", $"{typeName}.{f.Name} is IDisposable but {typeName} does not implement IDisposable");
                        break;
                    }
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // 3. Project Settings
    // -------------------------------------------------------------------------
    static void AnalyzeProjectSettings()
    {
        Section("PROJECT SETTINGS");

        // Check Run In Background (important for UDP)
        if (!PlayerSettings.runInBackground)
            Log("SETTINGS", "WARN", "PlayerSettings.runInBackground = false — UDP receiver may stop on focus loss in editor");

        // Android-specific checks
        _report.AppendLine($"  Scripting Backend (Android): {PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android)}");
        _report.AppendLine($"  IL2CPP Compiler Config: {PlayerSettings.GetIl2CppCompilerConfiguration(UnityEditor.Build.NamedBuildTarget.Android)}");
        _report.AppendLine($"  Managed Stripping Level: {PlayerSettings.GetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Android)}");

        var stripping = PlayerSettings.GetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Android);
        if (stripping >= ManagedStrippingLevel.High)
            Log("SETTINGS", "CRITICAL", $"ManagedStrippingLevel={stripping} — Reflection-heavy code in RokokoMAGESHandRetargeter and RokokoHandStreamSource WILL be stripped unless [Preserve] attributes are added");

        if (stripping >= ManagedStrippingLevel.Medium)
            Log("SETTINGS", "WARN", $"ManagedStrippingLevel={stripping} — Private methods accessed via Reflection (OnUISelectInput, OnSelectInput, etc.) may be stripped in IL2CPP builds");

        // Check API Compatibility Level
        _report.AppendLine($"  API Compatibility: {PlayerSettings.GetApiCompatibilityLevel(UnityEditor.Build.NamedBuildTarget.Android)}");

        // Check for AllowUnsafeCode
        _report.AppendLine($"  AllowUnsafeCode: {PlayerSettings.allowUnsafeCode}");

        // VR/XR Settings
        _report.AppendLine($"  VR Supported: {PlayerSettings.virtualRealitySupported}");

        // Target FPS
        _report.AppendLine($"  Target Frame Rate: {Application.targetFrameRate}");
        if (Application.targetFrameRate == -1)
            Log("SETTINGS", "WARN", "targetFrameRate = -1 (uncapped). For Quest VR, should be locked to 72 or 90 Hz via OVRManager or XR settings");

        // Check if Development Build is enabled
        _report.AppendLine($"  Development Build: {EditorUserBuildSettings.development}");
    }

    // -------------------------------------------------------------------------
    // 4. Physics Settings
    // -------------------------------------------------------------------------
    static void AnalyzePhysicsSettings()
    {
        Section("PHYSICS SETTINGS");

        _report.AppendLine($"  Fixed Timestep: {Time.fixedDeltaTime}s ({1f/Time.fixedDeltaTime:F1} Hz)");
        _report.AppendLine($"  Max Allowed Timestep: {Time.maximumDeltaTime}s");
        _report.AppendLine($"  Physics Gravity: {Physics.gravity}");
        _report.AppendLine($"  Default Contact Offset: {Physics.defaultContactOffset}m");
        _report.AppendLine($"  Default Solver Iterations: {Physics.defaultSolverIterations}");
        _report.AppendLine($"  Default Solver Velocity Iterations: {Physics.defaultSolverVelocityIterations}");
        _report.AppendLine($"  Queries Hit Triggers: {Physics.queriesHitTriggers}");
        _report.AppendLine($"  Queries Hit Backfaces: {Physics.queriesHitBackfaces}");
        _report.AppendLine($"  Auto Sync Transforms: {Physics.autoSyncTransforms}");
        _report.AppendLine($"  Auto Simulation: {Physics.simulationMode}");

        if (Time.fixedDeltaTime > 0.02f) // > 50Hz
            Log("PHYSICS", "WARN", $"FixedTimestep={Time.fixedDeltaTime:F4}s is slower than 50Hz — hand collision detection may miss fast grab gestures");

        if (Physics.defaultContactOffset > 0.01f)
            Log("PHYSICS", "WARN", $"defaultContactOffset={Physics.defaultContactOffset:F4}m is large — may cause premature collision detection on fingertip contacts");

        if (!Physics.autoSyncTransforms)
            Log("PHYSICS", "WARN", "autoSyncTransforms=false — kinematic rigidbody hand positions set via transform.SetPositionAndRotation() may lag one frame behind physics queries");
    }

    // -------------------------------------------------------------------------
    // 5. Quality Settings
    // -------------------------------------------------------------------------
    static void AnalyzeQualitySettings()
    {
        Section("QUALITY SETTINGS");

        _report.AppendLine($"  Current Quality Level: {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
        _report.AppendLine($"  vSync Count: {QualitySettings.vSyncCount}");
        _report.AppendLine($"  Max QueuedFrames: {QualitySettings.maxQueuedFrames}");
        _report.AppendLine($"  LOD Bias: {QualitySettings.lodBias}");
        _report.AppendLine($"  Aniso Level: {QualitySettings.anisotropicFiltering}");
        _report.AppendLine($"  Shadow Distance: {QualitySettings.shadowDistance}");
        _report.AppendLine($"  Shadow Projection: {QualitySettings.shadowProjection}");
        _report.AppendLine($"  Skin Weights: {QualitySettings.skinWeights}");

        if (QualitySettings.maxQueuedFrames > 1)
            Log("QUALITY", "WARN", $"maxQueuedFrames={QualitySettings.maxQueuedFrames} — increases input/hand latency by {QualitySettings.maxQueuedFrames - 1} extra frame(s)");

        if (QualitySettings.skinWeights < SkinWeights.FourBones)
            Log("QUALITY", "WARN", $"skinWeights={QualitySettings.skinWeights} — Newton avatar fingers may deform incorrectly with fewer than 4 bone influences");
    }

    // -------------------------------------------------------------------------
    // 6. Asset Database
    // -------------------------------------------------------------------------
    static void AnalyzeAssetDatabase()
    {
        Section("ASSET DATABASE & PREFABS");

        // Check for the Rokoko Integration prefab
        var guids = AssetDatabase.FindAssets("t:Prefab Rokoko Integration", new[] { "Assets/RokokoMAGESIntegration" });
        _report.AppendLine($"  Rokoko Integration prefabs found: {guids.Length}");

        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            _report.AppendLine($"\n  Prefab: {path}");

            // Check for missing components
            var comps = prefab.GetComponentsInChildren<Component>(true);
            foreach (var c in comps)
            {
                if (c == null)
                    Log("PREFAB", "ERROR", $"Missing (null) component on prefab '{path}' — indicates a missing script reference");
            }

            // Check for RokokoHandStreamSource
            var src = prefab.GetComponentInChildren<OramaVR.RokokoMAGES.RokokoHandStreamSource>(true);
            if (src != null)
            {
                _report.AppendLine($"    RokokoHandStreamSource found: Yes");
                _report.AppendLine($"    Position Mode: {src.PositionMode}");
            }
            else
            {
                Log("PREFAB", "WARN", $"RokokoHandStreamSource NOT found in prefab '{path}'");
            }

            // Check for RokokoConnectionMonitor (should be disabled in release builds)
            var monitor = prefab.GetComponentInChildren<OramaVR.RokokoMAGES.RokokoConnectionMonitor>(true);
            if (monitor != null && monitor.enabled)
                Log("PREFAB", "WARN", $"RokokoConnectionMonitor is active in prefab '{path}' — disable before shipping");
        }

        // Check for asmdef files
        var asmdefGuids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset", new[] { "Assets/RokokoMAGESIntegration" });
        _report.AppendLine($"\n  AssemblyDefinition files: {asmdefGuids.Length}");
        foreach (var guid in asmdefGuids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var text = File.ReadAllText(path);
            _report.AppendLine($"    {path}: {(text.Contains("\"autoReferenced\": true") ? "autoReferenced=TRUE (may cause duplicate symbols)" : "OK")}");

            // Check if 'unsafe' is allowed
            if (text.Contains("\"allowUnsafeCode\": true"))
                Log("ASMDEF", "INFO", $"{path} has allowUnsafeCode=true");

            // Check if GUID references exist
            if (text.Contains("GUID:"))
                _report.AppendLine($"    Uses GUID-based references: Yes");
        }
    }

    // -------------------------------------------------------------------------
    // 7. Player Settings deep check
    // -------------------------------------------------------------------------
    static void AnalyzePlayerSettings()
    {
        Section("PLAYER & GRAPHICS SETTINGS");

        // Check Strip Unused Mesh Components
        _report.AppendLine($"  Strip Unused Mesh Components: {PlayerSettings.stripUnusedMeshComponents}");
        if (!PlayerSettings.stripUnusedMeshComponents)
            Log("GRAPHICS", "WARN", "stripUnusedMeshComponents=false — meshes may carry unused vertex streams (UV2, UV3, normals for UI) increasing VRAM on Quest");

        // Check Strip Engine Code  
        _report.AppendLine($"  Strip Engine Code: {PlayerSettings.stripEngineCode}");

        // Log stripping
        _report.AppendLine($"  Use Incremental GC: {PlayerSettings.gcIncremental}");
        if (!PlayerSettings.gcIncremental)
            Log("GC", "CRITICAL", "Incremental GC is DISABLED — full GC.Collect() spikes will cause frame drops and visible hand jitter in VR. Enable via Project Settings > Player > Use Incremental GC");

        // Check Android min SDK
        _report.AppendLine($"  Android Min SDK: {PlayerSettings.Android.minSdkVersion}");
        _report.AppendLine($"  Android Target SDK: {PlayerSettings.Android.targetSdkVersion}");

        // Check orientation
        _report.AppendLine($"  Default Orientation: {PlayerSettings.defaultInterfaceOrientation}");

        // Texture compression
        _report.AppendLine($"  Android Texture Compression: {EditorUserBuildSettings.androidBuildSubtarget}");
    }

    // -------------------------------------------------------------------------
    // 8. Reflection-Invoked Methods (IL2CPP Strip Risk)
    // -------------------------------------------------------------------------
    static void AnalyzeReflectionUsage()
    {
        Section("REFLECTION USAGE (IL2CPP STRIP RISK)");

        // These are the methods accessed via reflection in the codebase
        var reflectedMethods = new[]
        {
            ("MAGES.Interaction.Interactors.BaseControllerInteractor", "OnUISelectInput",   "RokokoMAGESHandRetargeter"),
            ("MAGES.Interaction.Interactors.BaseControllerInteractor", "OnUIDeselectInput", "RokokoMAGESHandRetargeter"),
            ("MAGES.Interaction.Interactors.BaseControllerInteractor", "OnActivateInput",   "RokokoMAGESHandRetargeter"),
            ("MAGES.Interaction.Interactors.BaseControllerInteractor", "OnDeactivateInput", "RokokoMAGESHandRetargeter"),
            ("MAGES.Interaction.Interactors.BaseControllerInteractor", "OnSelectInput",     "RokokoMAGESHandRetargeter"),
            ("MAGES.Interaction.Interactors.BaseControllerInteractor", "OnDeselectInput",   "RokokoMAGESHandRetargeter"),
            ("MAGES.DeviceManager.MAGESDeviceManagerV2",               "OnDriverEventReceived", "RokokoHandStreamSource"),
        };

        foreach (var (typeName, methodName, callerFile) in reflectedMethods)
        {
            Type t = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                t = asm.GetType(typeName);
                if (t != null) break;
            }

            if (t == null)
            {
                Log("REFLECTION", "WARN", $"Type '{typeName}' not found — '{methodName}' (used by {callerFile}) cannot be verified at editor time");
                continue;
            }

            var method = t.GetMethod(methodName,
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

            if (method == null)
            {
                Log("REFLECTION", "ERROR", $"Method '{typeName}.{methodName}' NOT FOUND — IL2CPP will strip it; the reflection call in {callerFile} will silently do nothing at runtime");
            }
            else
            {
                var preserve = method.GetCustomAttribute<UnityEngine.Scripting.PreserveAttribute>();
                if (preserve == null)
                    Log("REFLECTION", "WARN", $"'{typeName}.{methodName}' found but has NO [Preserve] attribute — MAY be stripped by IL2CPP linker in release builds");
                else
                    _report.AppendLine($"  OK: {typeName}.{methodName} has [Preserve]");
            }
        }

        // Check XRDriver private fields accessed via reflection
        var xrFieldChecks = new[]
        {
            ("leftController",  "RokokoHandStreamSource"),
            ("rightController", "RokokoHandStreamSource"),
            ("scenePuppet",     "RokokoHandStreamSource"),
        };

        _report.AppendLine("\n  XRDriver Private Fields accessed via Reflection:");
        foreach (var (fieldName, caller) in xrFieldChecks)
        {
            _report.AppendLine($"    '{fieldName}' (accessed by {caller}) — cannot verify type at editor time without XRDriver instance");
            Log("REFLECTION", "WARN", $"Private field '{fieldName}' accessed via reflection — rename in future Unity/XR SDK updates will silently break hand position suppression");
        }
    }
}
