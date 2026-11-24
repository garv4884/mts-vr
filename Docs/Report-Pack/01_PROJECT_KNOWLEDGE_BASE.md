# MTS-VR — Project Knowledge Base (facts for the report, PPT, poster and video)

Everything in this file is factual for the project as of 25 November 2026. Where something is NOT known it is
marked **[TEAM TO FILL]**. Where something is NOT yet done or verified it is marked **[STATUS]**. Do not invent
numbers, names, results, user studies or prices beyond what is written here.

---

## 1. Identity

| Item | Value |
|---|---|
| Project title | **MTS-VR: Medical Training Simulation in Virtual Reality** |
| Subtitle / one-liner | A three-level VR curriculum of clinical procedures — bedside nursing, minor surgery and robotic surgery — on a standalone Meta Quest 3, performed with the trainee's own hands through Rokoko motion-capture gloves, or with Quest controllers. |
| Course | UCS794 – Capstone Project, End-Semester Evaluation |
| Department / institute | Computer Science and Engineering Department, Thapar Institute of Engineering and Technology (TIET), Patiala |
| Mentor | Dr. Sachin Kansal — designation **[TEAM TO FILL]** |
| Co-mentor | **[TEAM TO FILL or remove]** |
| Team | 5 students. Known: Garv Chopra. Others' names + roll numbers **[TEAM TO FILL]** |
| CPG No. | **[TEAM TO FILL]** |
| Year / programme line on cover | **[TEAM TO FILL]** (template says "BE Third Year – BE CoE/CSE"; confirm) |
| Month on cover | December 2026 |
| Internal code names | Unity project "OramaVRMedical" (Android id `com.oramavr.medical`); robotic app "STEVE" (`com.oramavr.steve`). In all documents use **MTS-VR** for the main app. "OramaVR / MAGES" is only the platform/SDK it is built on. |

## 2. The problem (motivation)

* Trainee nurses, doctors and surgeons get limited supervised repetitions of procedures before they meet real
  patients; paper, lectures and videos do not let them rehearse the *order of steps* with their *hands*.
* Patient-safety failures (missed hand hygiene, wrong patient/dose, sharps injuries, retained swabs, wrong site)
  are behavioural — they are learned by doing the safety step every time, not by reading about it.
* Existing VR/medical simulators are mostly (a) single isolated skills, (b) expensive PC-tethered or console-bound
  hardware (robotic simulators especially), (c) controller-button based, so the hand movement itself is not
  practised, (d) scored only on completion.
* Robotic surgery (da Vinci) training needs the real console or a costly proprietary simulator.

## 3. The solution (what was built)

Two Unity applications on one standalone Meta Quest 3 headset, linked by a deep-link hand-off:

1. **MTS-VR training app** (Unity 6 + OramaVR MAGES SDK 5.5.4): main menu with three level pages; Level 1 and
   Level 2 procedures; session report with score and errors.
2. **STEVE robotic simulator** (Unity + OpenXR, no MAGES): STEVE = *Surgical Training Enhanced Virtual Environment*,
   an **open-source da Vinci simulator developed by NEARLab, Politecnico di Milano** (maintainer Alberto Rota,
   supervisor Prof. Elena De Momi). **The team did not create STEVE; the team adapted it to standalone VR** and
   integrated it as Level 3. Always credit NEARLab.
3. **Input**: the trainee's own hands — Rokoko Smartgloves (finger bend + hand rotation) + Rokoko Coil Pro
   (absolute hand position by electromagnetic field), streamed by Rokoko Studio on a PC over Wi-Fi (UDP port 14043)
   to the headset — or the Quest controllers, chosen in the main menu.

### Headline numbers
* **18 procedure scenes, 3 levels of difficulty** (6 + 6 + 6).
* **10 procedures built from scratch** by the team (5 in Level 1, 5 in Level 2); 2 MAGES SDK samples
  (Vaccination, Neuromonitoring) re-laid and connected to the menu/report; 6 STEVE tasks converted to VR.
* **2 linked headset apps**, **2 input modes** (gloves / controllers).
* Team-written C# (approx., own folders only): MTS-VR ≈ **17,300 lines in 76 files**
  (Procedures 53 files/8,723 lines; Rokoko–MAGES integration 13/6,472; SteveLink 6/1,198; Scripts 4/926);
  STEVE VR adaptation ≈ **8,500 lines in 26 files** (SteveVR 15/4,495; SteveLink 4/1,304; SteveRokoko 7/2,691).
  [Note: part of the Rokoko–MAGES integration pre-dated this semester's work; say "approximately".]
* Quest optimisation: STEVE surgical anatomy reduced from **2.3 M to 0.7 M triangles** (heart kept at full detail).
* Build sizes: MTS-VR APK ≈ **231 MB**; STEVE APK ≈ **134 MB** (an earlier verified STEVE build: 94.6 MB, 10 scenes,
  0 errors, ~16 min build).
* Android: min API 32, OpenXR; STEVE uses Vulkan (Gamma colour space).

## 4. Curriculum (procedure catalogue)

Step counts = scenegraph nodes incl. Start and End (from the project). Question counts approximate.

### Level 1 — Nursing procedures (clinic room, patient on a bed, tools in two steel trays on the counter)
| Procedure | What the trainee does | What is assessed | Steps | Qs |
|---|---|---|---|---|
| Vaccination (MAGES sample, adapted) | Draw up vaccine, clean site, inject deltoid | MAGES sample objectives | 28 nodes (sample) | – |
| Vital signs | SpO₂ probe on index finger, BP cuff on upper arm, stethoscope, inflate/release, count respirations (9 in 30 s = 18/min), forehead temperature | Patient ID, respiratory rate, recognising raised BP 152/96 | 16 | 3 |
| IM injection | Check order (five rights: patient, drug, dose, route, time), 5 mg ordered from 10 mg/mL = **0.5 mL**, swab vial, draw up, disinfect deltoid, inject at 90°, withdraw, sharps bin, gauze pressure, plaster | Five rights, dose, angle | 21 | 3 |
| Wound dressing | ANTT: remove/discard old dressing, inspect, clean with saline, dry, new sterile dressing | ANTT, wound check, infection signs (redness, warmth, swelling, pus) | 15 | 3 |
| IV cannulation | Tourniquet, disinfect, insert cannula at 15–30° along vein, release tourniquet, needle to sharps, flush, secure with dressing | Site choice (straight forearm vein), infiltration recognition (swelling + pain on flush → stop, remove, re-site), angle | 18 | 3 |
| IV drip change | Check prescription/fluid/volume/expiry/ID, close roller clamp, swap bag, prime chamber, label, check site, reopen clamp | 1000 mL over 8 h with 20 drops/mL set = **42 drops/min** | 15 | 3 |

### Level 2 — Minor surgical procedures (clinic: shin & forearm; operating theatre: neck)
| Procedure | Room | What the trainee does | Assessed | Steps | Qs |
|---|---|---|---|---|---|
| Laceration repair | Clinic (shin) | 4 cm clean 2-h-old shin laceration: neurovascular/foreign body/tetanus check, chlorhexidine prep, fenestrated drape, 1% lidocaine (max 3 mg/kg → 21 mL for 70 kg), irrigate with saline syringe, 3 interrupted sutures each with an instrument tie, trim ends ~5 mm, dressing | Wound check, lidocaine limit, removal day (leg: 10–14 days) | 21 | 3 |
| Abscess incision & drainage | Clinic (shin) | Prep, field block *around* (not into) abscess, incise, express pus, break loculations with artery forceps, irrigate, pack loosely with ribbon gauze leaving a tail | Fluctuance, field block, antibiotics only with cellulitis/fever/immunosuppression | 20 | 4 |
| Lesion excision | Clinic (forearm) | 6 mm benign-looking mole: mark 3:1 ellipse along skin tension lines with 2 mm margin, prep, drape, anaesthetise, excise, lift specimen with tissue forceps, haemostasis, 2 sutures, formalin | Skin tension lines, formalin + labelling | 26 | 4 |
| Cyst excision | Theatre (neck) | Consent/time-out, anaesthetise, incise, dissect epidermoid cyst out intact, swab/needle/instrument count, suture | Diagnosis (punctum), whole wall (or recurs), neck sutures out 5–7 days | 24 | 6 |
| Lymph node biopsy | Theatre (neck) | Incise in skin crease, retract, dissect, bipolar to hilar vessel, excise 2.5 cm node whole, count, close | Internal jugular vein protection, send fresh/urgent if lymphoma suspected, spinal accessory nerve in posterior triangle | 27 | 6 |
| Neuromonitoring (MAGES sample, adapted) | Theatre | Place nerve-monitoring electrodes | MAGES sample objectives | sample | – |

### Level 3 — Robotic surgery (STEVE app, virtual operating theatre, 3D endoscope screen)
| Task | Type | What the trainee does | Assessed |
|---|---|---|---|
| Two-arm control (Training1_LR) | Skills drill | Guide both robot arms along a path | Path, time, collisions |
| Peg transfer (Training3) | Skills drill | Grasp objects and move them past obstacles | Grasps, drops, contacts |
| Robotic suturing | Procedure task | Pass needle through entry and exit targets | 2 targets, tissue contact |
| Thymectomy | Procedure task | Grasp tissue at targets around the thymus | 6 targets, tool clashes |
| Nephrectomy | Procedure task | Approach kidney, grasp at the hilum | 1 target, hard contacts |
| Liver resection | Procedure task | Grasp tissue at targets along the cut line | 4 targets, tissue damage |

Level 3 flow: trainee picks a task in MTS-VR → "Robotic console" step shows a 3-s countdown → MTS-VR frees the Rokoko
UDP port and opens STEVE by deep link (task, session id, input mode, time limit, Coil Pro yaw) → trainee stands in a
virtual OR on the robot's side, watches a floating stereo (3D) endoscope screen, drives the arms (controllers: hand
moves arm, trigger closes jaws, grip = clutch; gloves: pinch closes jaws) → task complete / time up / Finish → STEVE
shows a debrief for ~7 s → sends result by deep link and exits → MTS-VR shows its Session Overview with the robotic
score and a "Robotic console" results card. A surgeon-console view also exists.

## 5. Clinical-fidelity rules built into every procedure
* Hand hygiene is a real hand rub at a dispenser **before**; gloves off + hand rub **after** (every procedure).
* Patient identity first; consent, site, allergies, anticoagulants before surgery; theatre time-out.
* Asepsis: ANTT for dressings; chlorhexidine prep + fenestrated drape for incisions; sterile gloves in Level 2.
* Sharps: every needle/blade goes straight into the sharps bin by the operator.
* Drug safety: five rights; dose and drip-rate calculations; lidocaine kept under 3 mg/kg.
* Theatre: swab, needle and instrument count before closure.
* Technique: interrupted sutures with instrument ties; ends trimmed ~5 mm; scissors must actually close on the suture.
* Specimens lifted with tissue forceps; formalin for lesions, fresh for suspected lymphoma.
* 2–6 clinical questions per procedure, 4 options, answers shuffled.
* The procedure cannot continue until the trainee physically performs the step.
* Clinical content written by the team from standard nursing/surgical teaching; **[STATUS] no external expert review yet**
  (an 11-slide deck was prepared in Nov 2026 for a visiting University of Leeds medical professor to gather feedback — **[TEAM: add the feedback if received]**).

## 6. Interaction design
* Floating label over each tool in the form "Item – instruction" (third person; first-person labels were rejected as
  creepy in feedback). Labels automatically change wording with the input mode: controllers "pull the trigger…",
  gloves "bend your index finger…".
* MAGES guide arrow points to the next object and to the report.
* Green target ring + yellow wipe spots on the patient show where to apply a tool; they are laid on the actual
  curved skin/gown/drape surface when they appear.
* Tools rest in tray slots; a tool let go mid-step glides back to its slot; a tool placed on its target on the patient
  stays there while MAGES swaps it for the placed version (fixes a "fly back to tray" glitch reported on Quest).
* Glove gestures: close fingers = grab; thumb–index pinch = hold fine instruments; index bend while holding = press
  (plunger, scissors, pump); pinch while pointing = menu buttons; "Yo/horns" gesture opens wrist dashboard;
  MOVE/TURN pads for locomotion. Thresholds: curl grab 45°, release 30°, pinch 3 cm.
* Start-up alignment: the trainee always starts facing the menu (view is black until the headset is tracked, then the
  rig is rotated about the head to face the scene's spawn direction).
* Coil Pro start-up calibration: "hold both arms straight out, palms down" 4-s countdown → computes the coil's yaw
  and origin relative to the room; saved, re-run after a Quest recenter; the same yaw is passed to STEVE.

## 7. Architecture (components)
* **Hardware**: Meta Quest 3 (standalone Android, OpenXR); Rokoko Smartgloves (pair); Rokoko Coil Pro (EMF base);
  PC running Rokoko Studio; Wi-Fi network.
* **MTS-VR modules** (Assets/…):
  * `Procedures/Editor` — procedure builders (`Level1Procedures`, `Level2Procedures`, `Level3Procedures`,
    `ProcedureBuilder`, `EquipmentTrays`, `SkinSurface`, `BodyMarkerFit`) that generate the MAGES scenegraphs,
    prefabs, skin-fitted meshes and scenes programmatically.
  * `Procedures/Runtime` — ~40 runtime hooks: RubHook/TraceHook (wipe/trace spots), StitchHook, SutureTieHook,
    TrimHook, IncisionHook, DissectHook, GraspSpecimenHook, DisposeHook, HandRubHook, GloveHook, Vitals hooks,
    IVDrip, LabelTidy, InputWording, ReportGuide, ReportScoreFix, PerformanceTracker, SpawnAlign, SkinConform,
    ToolRest, PropGuard, ProcedureAutoPlayer & ProcedureVideoRecorder (editor-only test/recording tools).
  * `RokokoMAGESIntegration` — RokokoHandStreamSource (stream → MAGES rig), RokokoMAGESDriver (gestures → MAGES
    input events), RokokoMAGESHandRetargeter, HandCollisionPolicy, RokokoInputMode, CoilProCalibration,
    RokokoGloveEmulator (software emulator of Rokoko Studio stream for testing without hardware).
  * `SteveLink` — SteveLink (deep links, session ids, cold-start resume), SteveLinkProtocol (shared URI format),
    SteveConsoleHook, SteveReportPanel, RokokoPortRelease.
  * `Scripts` — MainMenuScript (level pages built at runtime), quitter, etc.
* **STEVE modules (team's VR adaptation)**: SteveVR (SteveVRRig — VR rig, room/console views, operator yaw;
  SteveVRHands — controllers/hand tracking/gloves → teleop; SteveVRPanel — VR menu; SteveVRTheatre — builds OR;
  SteveVRDecimator/SteveVRMeshLOD — Quest LODs; SteveVRTasks — task rules; SteveInputMode; SteveDemoRecorder),
  SteveLink (SteveSession, SteveSessionMetrics), SteveRokoko (SteveRokokoTeleop, PsmArm, RokokoLiveReceiver,
  KeyboardMouseHands). NEARLab's original: robot URDF model, task scenes, desktop teleop, Manager.
* **Hand-off protocol v1**:
  * MTS-VR → STEVE: `stevesim://start?v=1&session=<id>&task=<scene>&input=gloves|controllers&limit=<s>&return=oramavrmedical&coilyaw=<deg>`
  * STEVE → MTS-VR: `oramavrmedical://steve-result?v=1&session=<id>&task=…&status=completed|timeout|aborted&time=…&targets=…&targetsTotal=…&pathL=…&pathR=…&clutch=…&grasps=…&drops=…&contacts=…&score=…` (+ error fields: clashes, tissue, missed, contactTime, push, hard, out-of-view, pauses)
  * Android VIEW intents (manifest added at build by a Gradle post-processor), session id in PlayerPrefs, stale results
    ignored, cold start resumes to the report; STEVE launched with FLAG_ACTIVITY_CLEAR_TASK + auto-retry after 5 s;
    STEVE ends its process after each hand-back (Unity cannot restart in a reused Android process).
  * Editor/desktop transport: files in %TEMP%/OramaVR-SteveLink/.

## 8. Key algorithms (for Chapter 5.3.2 pseudocode)
1. **Procedure execution**: MAGES scenegraph of actions (Start → Insert / Use / Remove / Activate / Question → End);
   each action spawns its interactable + target/zone; custom hooks (attached scripts) add behaviour; analytics
   records objectives/errors.
2. **Skin-fitting of on-body equipment**: bake patient skinned mesh to world triangles; Möller–Trumbore ray–triangle
   intersection; BP cuff/tourniquet as bands (rays outward from limb axis); dressings/plasters by arc-length wrap
   around limb; drapes with window: lift along skin normal, "tent" pass to cone envelope of nearby skin, hanging cloth
   via 2-D cone envelope, 88×72 grid (2.5 mm).
3. **Marker surface conformance (runtime)**: temporary mesh colliders around zone → ray-drop each ring segment and
   wipe spot along the averaged surface normal; hide segments with no surface.
4. **Glove gesture recognition**: finger curl angles and thumb–index distance → grab/pinch/press/menu with
   hysteresis (45°/30°, 3 cm), Yo-gesture block, dominant-axis turn pad.
5. **Robotic teleoperation (STEVE)**: relative mapping `tip = tipPos0 + frame0 · (hand − handPos0) · motionScale`,
   frame frozen while engaged, clutch re-anchors; One-Euro filter on position/rotation; joint speed caps
   (8 rad/s arm, 0.6 m/s insertion, 15 rad/s wrist); swing–twist decomposition for wrist roll; arm assignment by
   screen-x.
6. **Scoring**: Level 1–2: MAGES step score (objectives) − missed-objective penalties (10 / 5 points) − performance
   penalties from PerformanceTracker: wrong answer −5 (only if held ≥1 s or submitted), needle/cannula axis >15° off
   −1 per 5° (max −6), tool put down mid-step −1 (max 2/step), dropped on floor −5, time >1.5× reference up to −15
   (reference per step: question 25 s, insert 15 s, remove 10 s, activate 15 s, use 18 s); breakdown card under the
   report. Level 3 (STEVE): score = 100 × completion − penalties (time, path economy, contacts, drops, …), clamped
   0–100.
7. **Deep-link hand-off state machine** (launch → pending session → result → resume/cold-start → complete step →
   report; stale-session rejection).
8. **Spawn alignment**: yaw = signed angle(head forward, spawn forward); rotate rig root about head; translate head
   over spawn; repeat until stable 0.35 s; blackout meanwhile.
9. **Coil Pro calibration**: fingers direction (wrist→middle knuckle) in coil frame ↔ head forward in tracking
   space gives yaw; wrists placed 0.48 m ahead of eyes gives origin; checks (hands parallel <40°, 0.12–0.9 m apart),
   3 attempts.
10. **Automated play-tester**: injects simulated controller grip/trigger events into the MAGES device manager, searches
    13 grasp offsets until hover, carries tools to targets (eased), answers questions via UI toggles, logs pass/fail
    per step; also drives video recording.
11. **Mesh decimation / LOD** for Quest (2.3 M → 0.7 M triangles) by **vertex clustering**: vertices in the same grid cell merge to their average, collapsed triangles are dropped, the cell size is solved per mesh for a target triangle count (meshes < 8,000 triangles untouched; thin-walled models such as the heart kept at full detail); swapped in at runtime by SteveVRMeshLOD.

## 9. Testing & results (real, measured)
| Test | Result |
|---|---|
| Automated play-through (simulated controller input) | All 10 team-built Level 1–2 procedures complete end-to-end. Latest runs (24 Nov 2026): IM injection 21/21 steps, IV cannulation 18/18, Laceration repair 21/21, Vital signs 16/16 — 0 failures; grip grabs 9–11 per run with hover before grip. |
| Scoring check | Clean auto-run → 100 % "No mistakes recorded"; same run with one deliberately wrong answer → 95 % (−5 shown on card). First version wrongly deducted 6 for "77° off" on a correct insertion (MAGES angle includes needle roll) — fixed by measuring the needle axis only. |
| Rokoko glove emulator | Hand tracking, fist + pinch grab, menu pinch-point, Yo gesture, MOVE/TURN pads verified. |
| Rendered placement checks | Caught tool tips on wrong end, cuff gaps, floating dressings/plaster, oximeter on wrong finger (fixed to index), IV cannula 17 mm above skin (moved 22 mm, residual 0.1 mm), target rings floating up to 27 mm (now laid on surface). |
| Floating instruction labels | Hand-rub label was 1.09 m from its bottle (particle-system bounds at world origin) → 0.11 m after fix. |
| Placement "fly-back" | Verified: oximeter, cuff, stethoscope, tourniquet, cannula, dressing stay on target; removed/used items return to tray. |
| Quest play-tests by the team | Found & fixed: pink UI (stripped shaders), swapped robot arms, spawn facing angle / late snap, STEVE second launch showing passthrough, STEVE not auto-opening on later tasks, unearned 100 % scores. |
| Hand-off | Warm start, cold start, stale result ignored — pass in editor; on Quest confirmed via logcat that the failing 2nd launch was a dead task (fixed with CLEAR_TASK + retry) **[STATUS: re-test on Quest pending]**. |
| Robot demo runs (scripted) | Thymectomy and liver resection: every target reached with tip error < 4 mm. |
| Performance | Anatomy 2.3 M → 0.7 M triangles; physics/frame pacing set to 72 Hz. **[TEAM TO FILL: measured FPS on Quest with OVR Metrics Tool, if available]** |

Honest limitations: no trainee user study yet; glove/Coil Pro calibration just added and not yet validated on
hardware; no external clinical expert review; scoring weights are design choices, not validated.
Planned: pilot study novice vs experienced (construct validity), glove vs controller score comparison, expert review.

## 10. Tools & technologies
Unity 6 (6000.4.0f1), C#, Universal Render Pipeline 17.4, OramaVR MAGES SDK 5.5.4 (procedure scenegraph, interaction,
analytics), OpenXR, Meta Quest 3 (Android, ARM64, min API 32, Vulkan for STEVE), Unity Input System, TextMeshPro,
Rokoko Smartgloves + Coil Pro + Rokoko Studio (UDP stream, LZ4 frames) + Rokoko Unity plugin, Android deep links / Gradle
manifest post-processing, ROS#/URDF robot model (from STEVE), Unity MediaEncoder (video capture), Unity Pipeline CLI
for editor automation, adb/logcat, Git, Claude Code (AI coding assistant used during development — declare if your
institute requires AI-use disclosure **[TEAM TO DECIDE]**).

## 11. Deliverables
1. MTS-VR Quest APK + Unity source; 2. STEVE-VR Quest APK + source (NEARLab base credited); 3. 18 procedure scenes;
4. Hand-off protocol + docs (Docs/Level3-STEVE-Integration.md, Quest build & test checklist); 5. Automated test
player + video recorder tools; 6. Videos (hand-view procedure runs, highlights, robotic demos, scene tours);
7. Presentation deck (11 slides) for a visiting professor; 8. This report, PPT, poster, video.

## 12. Societal / SDG
SDG 3 Good Health & Well-Being (safer care via better-trained staff, fewer errors), SDG 4 Quality Education
(repeatable, scalable clinical training, esp. where supervised practice is scarce), SDG 9 Industry, Innovation &
Infrastructure (low-cost standalone VR + open-source robotics simulation). Environmental: reduces consumables,
cadavers/animal models, travel to simulation centres. Economic: one ~₹50k-class headset vs. dedicated robotic
simulators / sim-lab time **[verify prices before stating]**.
