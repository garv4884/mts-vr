# Level 3: Robotic surgery with STEVE (deep-linked)

Two Quest apps, one experience:

* **OramaVR Medical** (this project, MAGES) shows the menu, the start panel and the final report.
* **STEVE** (`D:\Unity projects\STEVE-main`, no MAGES) runs the da Vinci robotic task in VR, driven by the
  Rokoko gloves (or Quest hand tracking or controllers).

Quest runs one immersive app at a time, so this is a **hand-off**, not an overlay. MAGES launches STEVE with a
deep link. When the task ends, STEVE sends a deep link back with the metrics, and MAGES shows them in its own
Session Overview.

```
OramaVR menu ── "Robotic · Level-3" ── task card ──► RoboticSurgery (MAGES scene)
                                                         │ Start (MAGES start panel)
                                                         ▼
                                     "Robotic console" step (SteveConsoleHook)
                                     releases UDP 14043, shows "Opening the console"
                                                         │ stevesim://start?session&task&input&limit
                                                         ▼
                                       STEVE (VR): task scene, glove teleop, metrics
                                                         │ task complete / time up / Finish
                                                         │ oramavrmedical://steve-result?session&...metrics
                                                         ▼
                                     MAGES resumes (or cold-starts and resumes)
                                     the step completes; End; Session Overview with the
                                     STEVE score + a "Robotic console" results panel
```

## Protocol (v1)

Both projects have an identical copy of `SteveLinkProtocol.cs` (keep them in sync).

| Direction | URI |
|---|---|
| MAGES → STEVE | `stevesim://start?v=1&session=<id>&task=<Training1>&input=gloves|hands|controllers&limit=<s>&return=oramavrmedical` |
| STEVE → MAGES | `oramavrmedical://steve-result?v=1&session=<id>&task=..&status=completed|timeout|aborted&time=..&targets=..&targetsTotal=..&pathL=..&pathR=..&clutch=..&grasps=..&drops=..&contacts=..&score=..` |

* `session` ties a result to the launch that asked for it. A stale or foreign result is ignored.
* The pending session is kept in PlayerPrefs, so a result still works if Android killed the MAGES app while
  STEVE was running (cold start). The menu then reopens the Robotic Surgery scene and completes the step.
* Android: each app's manifest gets a `VIEW` intent filter for its scheme, added at build time by a Gradle
  post-processor (`SteveLinkManifest.cs`), plus a `<queries>` entry, so MAGES can check that STEVE is installed.
* Editor and desktop: the hand-off goes through files in `%TEMP%/OramaVR-SteveLink/`, so both Editors can be
  tested on one PC. If STEVE never answers, the MAGES Editor can simulate a result (clearly marked
  "simulated").

## Metrics (computed in STEVE, `SteveSessionMetrics`)

| Metric | How |
|---|---|
| time | from the first engaged hand to completion |
| targets / targetsTotal | `CheckTaskCompletion` children with `IsTarget` / `IsPinchableTarget` reached |
| pathL / pathR (m) | tool-tip path length per hand-assigned arm (`PsmArm.Tip`), while not clutched |
| clutch | clutch engagements |
| grasps / drops | jaw closures that latched a grasp; pinched objects released away from a target |
| contacts | tool tip within 3 mm of an `IsObstacle` collider (entries) |
| score | 100 × completion, minus penalties for time, path economy, contacts and drops (clamped 0–100) |

## Rokoko UDP 14043

Both apps listen on UDP 14043. The MAGES app's `StudioManager` binds without `ReuseAddress` and keeps the
socket open while paused, which would starve STEVE. `RokokoPortRelease` stops the MAGES receiver just before
the hand-off and restarts it when the result arrives.

## STEVE in VR (no MAGES)

* XR: `com.unity.xr.management` + `com.unity.xr.openxr` (Meta Quest feature) + `com.unity.xr.hands`.
  Built-in render pipeline stays (OpenXR supports it).
* `SteveVRRig`: the XR camera, added at runtime to every STEVE scene while an XR device runs (desktop STEVE is
  unchanged). The endoscope cameras (CameraL / CameraR, normally display 2 / 1) render into textures, and the
  HUD canvases are moved into the endoscope image. Two views, switched with the panel's "View" button (saved):
  * Operating room (default): the trainee stands on the ROBOT's side of the table (so their left hand drives
    the arm on their left), at the nearest spot clear of the robot's links (0.4 m body clearance, searched ring
    by ring from the work site; in Suturing 1.3 m away, 45 degrees off), facing the work. The endoscope rig is
    turned about the work site to look the same way, as on a real da Vinci, and the arms are then reassigned by
    their tip's side in the image: screen left = left hand = physical left arm. A floating stereo screen 1.2 m
    ahead and above eye level shows the endoscope close-up in 3D.
  * Surgeon console: the dark da Vinci console room with only the stereo viewer (scene's original endoscope).
  "Recenter view" re-places the trainee, the screen and the panel from the current head direction.
* `SteveVRTheatre`: the room view's operating theatre in place of the skybox (primitives, VR layer only, so the
  endoscope never sees it; merged into one mesh per material, no shadows, two theatre-only lights): tiled
  floor, OR-green walls, ceiling light panels, two surgical lights, the patient under a sterile drape with a
  window cut to the surgical field (the task's own objects), anaesthesia station with vitals monitors at the
  head end (away from the trainee), IV pole, back table, door, wall clock.
* `SteveVRHands`: feeds the teleop's position source (`KeyboardMouseHands.SetPose`) from Quest hand tracking
  (wrist) or controllers, so GlovesOnly mode gets absolute positions without the Coil Pro. Gloves still give
  rotation and fingers. Without gloves, hand tracking or controllers give everything.
  A small light-blue sphere marks each poking tip (controller tip or index fingertip), since the console room
  draws no controllers or hands.
* `SteveVRPanel`: poke buttons (Input mode, Recenter, Calibrate open, Calibrate pinch, Home tools, Finish) in
  place of F3/F4/F5. "Input" cycles Controllers > Gloves > Hands (saved on the headset; a launch from OramaVR
  still sets it for that session). Each poke presses a button once; move the tip off and back to press again.
* Controllers mode: the controller pose moves the arm, trigger closes the jaw, hold grip = clutch. Glove data
  is ignored in this mode, even when Rokoko Studio is streaming.
* ROS is not needed on Quest: the glove teleop writes joints directly. The ROS connectors fail quietly
  (threaded, no rosbridge).

## Can STEVE handle it (Quest 3)?

* Level 3 menu (2026-11-20): 2 skills drills + 4 procedures, one row each. Training: Two-Arm Control
  (Training1_LR), Peg Transfer (Training3). Procedures: Robotic Suturing, Thymectomy, Nephrectomy, Liver
  Resection. One-arm path (Training1), wrist dexterity (Training2) and visual abstraction (Training4) overlap the
  two drills and were dropped. STEVE's build list holds exactly these six, Training1_LR first. Playground and
  the dropped drills stay in the project but are not built; the build list is shared by every platform, so a
  desktop STEVE build must add them back. Manager's number keys and the random "next scene" pedal skip scenes
  that are not in the build.
* Training scenes and Suturing are light (about 145 k triangles, mostly the robot).
* The surgical scenes carried 1.0–1.3 M triangles of anatomy (a 607 k-triangle scapula, a 341 k small
  intestine, a 218 k heart). STEVE > VR > Build Quest anatomy LODs (`SteveVRDecimator`, vertex clustering, no
  Blender needed) wrote Quest copies of 77 meshes (2.30 M -> 0.71 M triangles) to Assets/SteveVR/QuestLOD;
  `SteveVRMeshLOD` swaps them in on the headset only. Per scene about 0.55–0.65 M anatomy triangles remain
  (upper bound). The heart is kept at full detail: its thin double wall turns pitted when clustered.
  Scoring works as in the drills: Thymectomy 6, Liver Resection 4 and Nephrectomy 1 `IsPinchableTarget` grasps.
  Their `ImportCorrectMeshNormals` / `MeshExportCorrect` read and write CSVs at a desktop path and log one
  error on the headset; that data only drives the desktop dVRK force feedback.
* Cost: two endoscope cameras (about 1024² each) plus a cheap console room per eye. Manager's per-frame
  `GameObject.Find` calls and the ROS publishers are wasteful but not blocking.
* The `.blend` task files need Blender only for re-import. Builds use the imported meshes already in the
  Library.

## Open items (need hardware)

* Verify on Quest that the `VIEW` intent switches apps both ways and that `deepLinkActivated` fires on return.
* Rokoko Studio must stream to the Quest's IP (the same as the MAGES glove setup).
* Set real package IDs before release: both apps still use template or default IDs.
