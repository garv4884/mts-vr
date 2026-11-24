# Prompt for a new chat: make STEVE feel like real robotic surgery in VR

Open the new chat with **D:\Unity projects\STEVE-main** as the working folder, then paste everything below the line.

---

You are taking over the VR side of **STEVE-main** (`D:\Unity projects\STEVE-main`), a Unity 6000.4 robotic-surgery simulator (da Vinci / dVRK style: PSM arms, endoscope camera, training tasks and surgical scenes). It runs as a standalone **Meta Quest 3** app (OpenXR, built-in render pipeline, no MAGES). It is Level 3 of my capstone, **OramaVRMedical** (`D:\Unity projects\OramaVRMedical`, MAGES SDK), which launches STEVE by deep link and shows STEVE's score in its report. I test on the Quest myself, with Quest controllers now and Rokoko Smartgloves (+ Coil Pro) later.

**The current VR experience feels lame and nothing like robotic surgery.** Your job is to make it feel like you are really operating with a surgical robot: seamless, responsive and believable. Study first, then design, then build.

## Phase 1: study (read before you change anything)

1. Read the whole VR layer and what it drives:
   - `Assets/SteveVR/Runtime/SteveVRRig.cs`: the XR camera rig, created at runtime in every scene while XR runs. It has two views: Room (default) and Console.
     - In Room view it stands the trainee on the robot's side, using a clearance search.
     - It turns the endoscope rig about the work site so it looks the same way as the trainee, then reassigns the arms by screen side.
     - It shows a floating stereo screen of the endoscope.
   - `SteveVRHands.cs`:
     - Feeds controller and hand-tracking poses into the teleop's "simulator" source.
     - Grip button = clutch, trigger = jaw.
     - Draws primitive controller models.
   - `SteveVRPanel.cs`: a world-space uGUI panel pressed by **poking**. There is no ray, and that is a problem.
   - `SteveVRTheatre.cs`: a procedural operating theatre made of primitives.
   - `SteveVRMeshLOD.cs`: swaps in Quest copies of the heavy anatomy meshes.
   - `SteveInputMode.cs`: Controllers / Gloves / Hands.
   - `Assets/SteveVR/Editor/SteveVRSetup.cs` and `SteveVRDecimator.cs`.
2. Read the teleop it drives: `Assets/SteveRokoko/Runtime/SteveRokokoTeleop.cs`, `PsmArm.cs` (IK), `KeyboardMouseHands.cs` and `RokokoLiveReceiver.cs`.
   - The mapping is **relative and clutch-based, in the endoscope camera's frame**: tool target = tip at engage + camera rotation × (hand delta × motionScale), then `arm.SolveIK`.
   - Arms are assigned to hands by their tip's screen x.
3. Read the hand-off with OramaVR: `Assets/SteveLink/Runtime/*` (`SteveSession`, `SteveSessionMetrics`, `SteveLinkProtocol`). Also read `D:\Unity projects\OramaVRMedical\Docs\Level3-STEVE-Integration.md` and `Quest-Build-and-Test-Checklist.md`.
4. Look at the scenes in the build list:
   - The six scenes: Training1_LR, Training3, Suturing, Thymectomy, Nephrectomy, LiverResection.
   - The shared prefabs:
     - `world.prefab` with ROBOT: the patient cart under "world" (setup joints suj_psm1/2, suj_ecm), plus "Table".
     - `Tasks/Camera.prefab` (CameraL/CameraR endoscope).
     - `Tasks/Manager.prefab`, `SteveRokokoTeleop.prefab`.
     - The task objects: `CheckTaskCompletion` with `IsTarget` / `IsPinchableTarget` children.
5. Render what the trainee sees before judging it:
   - Use the Unity CLI to render cameras to PNG in **edit mode**: temporary objects and a camera, `Render()` into a RenderTexture.
   - Look at the images, then reload the scene so nothing is saved.
   - Do not enter Play mode unless I agree.

## Phase 2: problems I saw on the Quest (fix all of them)

1. **UI is hard to use.**
   - Panel buttons need a physical poke, and the panel ends up out of reach.
   - Add a proper XR interaction:
     - A **ray from each controller (trigger to click)**.
     - **Pinch to click with hand tracking and gloves**: a pinch ray, or a pinch-poke near the panel.
     - Hover highlight and haptic tick.
   - The panel must always be reachable: anchored near the trainee, or summonable (wrist/menu button), and never behind robot links.
   - UI clicks must not also move the robot: suspend teleop while pointing at UI.
2. **The robot arms glitch and fight the IK.**
   - Diagnose why: IK solver convergence, joint limits, motion scaling, filtering, the relative clutch mapping, frame mismatches after I re-aimed the endoscope, or homing jumps.
   - Then make each **instrument tip follow my controller or glove 1:1 and stably**, so the arms behave like an extension of my own arms. Consider these options, and pick and justify one:
     - Direct tip-follow, with IK as best-effort and graceful limit handling (no jitter at limits).
     - A smoothed target with velocity limits.
     - Attaching the instrument's end effector visually to the hand, with the arm following.
   - The clutch must still work: grip on controllers, a gesture or the panel with gloves.
3. **Where the trainee stands, and the spatial mapping.**
   - Spawn the XR rig so it feels like performing the surgery: the patient and the operative field in front of me at working height, with the robot arms reaching in like my own arms.
   - Left hand = left arm, both physically and on screen.
   - Keep a stereo endoscope view available (a floating 3D screen, or a "look into the console" mode), without the screen blocking the field.
4. **It doesn't feel like robotic surgery.**
   - The environment (the procedural theatre, skybox replaced), lighting, audio, instrument feel and task flow are all weak.
   - Make it serious and clinical: a believable OR, proper lighting, the patient, sound (robot motors, OR ambience, beeps), haptics (controller vibration on contact or grasp), clear task guidance and feedback.
   - Keep it **Quest-fast**: 72 fps target. The room view draws the scene for both eyes plus two endoscope cameras, and the surgical scenes still have about 0.6 M anatomy triangles.

## Phase 3: think, then propose (before big changes)

Spend real effort on what makes robotic surgery *feel* real and what the best tasks and features are for this project. For example:
- engaging the console
- clutch and camera control (moving the endoscope with a pedal or button)
- instrument exchange
- energy / cautery pedal
- wrist articulation
- tremor filtering and motion scaling
- collision / force feedback
- time-outs and safety checks
- scoring that a surgeon would trust

Give me a short, prioritised plan (what, why, effort), and say clearly what you recommend. Then implement it in order, verifying each step.

## Constraints and how to work in this environment

- **Unity CLI**: drive the open editors with `unity command script eval` (and `unity recompile`). Always pass `--project-path "D:/Unity projects/STEVE-main"`, because OramaVRMedical is open too.
  - STEVE's `com.unity.pipeline` is old: eval code must have **no `using` lines** (fully qualify every type).
  - Each eval must finish within about **5 s**. Split long work into small calls.
  - `EditorApplication.delayCall` work only runs while STEVE's window is in the foreground.
  - In bash loops, call `unity ... < /dev/null`, or it swallows the loop's input.
  - Write scratch files to your scratchpad with forward-slash paths, never at a drive root.
- **Do not break the OramaVR contract**:
  - The deep-link scheme `stevesim://start?session&task&input&limit&return` and the result `oramavrmedical://steve-result?...`.
  - Task names = scene names. `Assets/SteveLink` must stay in sync with OramaVRMedical's copy.
  - The Android package ID `com.oramavr.steve`.
- **Desktop STEVE must keep working**: VR code only runs when an XR device is active; LOD swaps are headset-only.
- **Already-fixed build settings — keep them**:
  - Android: Vulkan only (STEVE uses Gamma colour space), INTERNET permission forced (Rokoko UDP 14043).
  - "Always Included Shaders" restored, because UI rendered pink without `UI/Default`.
  - Rokoko `liblz4.so`: only arm64 enabled for Android.
  - Active Input Handling = Both: STEVE uses legacy `Input`, while OpenXR needs the Input System.
  - `SceneSelectionToolbar.cs` lives in an `Editor` folder.
  - `SteveVRSetup` (menu STEVE > VR > Configure Quest) re-applies these.
- The build list is shared by every platform. Keep the six scenes; Training1_LR is first.
- After each change: recompile with 0 errors, check OpenXR validation for Android, render previews, and before handing over, run a full Android build.
- Ask me before Play-mode testing, deleting assets, or changing the OramaVR side.
- Keep notes of what you learn and decide, in a doc under STEVE-main.

Start with Phase 1 and report what you found (with rendered views) before Phase 3's plan.
