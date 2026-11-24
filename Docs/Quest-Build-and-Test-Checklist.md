# Quest build and test checklist

All features are implemented and pass in the Editor (the auto-tester, the two-Editor hand-off and the
simulated gloves). What is left to check needs the headset.

## 1. Build OramaVR Medical (MAGES)

1. Log in to MAGES (ORamaVR Creator > Panel). The editor is in Controllers input mode; the main-menu toggle
   switches to Gloves on the headset.
2. Build Settings: Android. The build list already holds EmptyScene, every Level 1/2 scene and
   `L3_RoboticSurgery/RoboticSurgery`.
3. Build and install. The `oramavrmedical://` deep link is added to the manifest automatically
   (`SteveLinkManifest`). The package ID is `com.oramavr.medical` (min API 32), changed on 2026-11-20 from
   Unity's template ID. A headset that still has the old template-ID build shows two apps: uninstall the old
   one (`adb uninstall com.UnityTechnologies.com.unity.template.urpblank`, or from Library > Unknown Sources).

## 2. Build STEVE

1. Open STEVE-main. Run **STEVE > VR > Configure Quest (OpenXR)** (already done once; harmless to repeat),
   then **STEVE > VR > Switch build target to Android** (long reimport).
2. Build and install (package `com.oramavr.steve`, product "STEVE Robotic Console"). The `stevesim://` deep
   link is added automatically.

## 3. On the headset

| Check | Expected |
|---|---|
| Levels 1 and 2 with controllers | As in the Editor runs; report at the end |
| Main menu > Robotic > a task > Start | "The da Vinci console opens in 3...", then STEVE opens on that task |
| In STEVE | Stereo endoscope view; hands/controllers move the arms (blue sphere at each tip); panel: Input mode, Recenter, Calibrate open, Calibrate pinch, Home, Finish |
| In STEVE with controllers | Panel shows "Input: Controllers"; trigger closes the jaw, hold grip = clutch (status shows CLUTCH) |
| Finish the task (or press Finish) | STEVE closes, OramaVR returns to the report with the Robotic console card |
| OramaVR closed by Quest while STEVE ran (the normal case: one immersive app at a time) | STEVE's result relaunches OramaVR; it jumps from the menu to the Robotic scene, presses Start by itself and lands on the report (no second Start press) |
| STEVE not installed | Message on the console step; recorded as not attempted |

## 3b. Fixed after the 19 Nov Quest test (controllers)

| Check | Expected now |
|---|---|
| Hand hygiene (every procedure) | Pick up the bottle, spray once into the palm, put it down, rub hands together (both hands empty, close, moving) until the green counter reaches 100 % |
| Scalpel cuts (Cut 0/7) | The blade point takes each yellow spot (the tip point used to be on the handle end) |
| Stitches (Stitch 0/2) | The needle in the needle driver's jaws takes the entry then exit spot (the tip point used to be on the finger ring) |
| Trim the suture ends | Scissor tips on each yellow spot AND pull the trigger to close the scissors; touching alone no longer cuts |
| Artery / bipolar forceps holds | Work from the jaw / prong tips |
| Syringes, irrigator, marker, flush | Held the right way round (needle away from the palm) |
| Thermometer | A proper wand held like a pen, sensor end on the forehead |
| Theatre | No "Operation Progress 00/00" board in front of the patient |
| Step labels | Smaller, floating above the tool instead of cutting through the tray |

## 3c. Clinical-practice corrections (19 Nov)

| Procedure(s) | Now done the clinically correct way |
|---|---|
| Lesion, Cyst, Node | Specimen grasped with toothed tissue forceps (jaws on it + trigger), carried in the jaws and released over the specimen pot; never lifted or carried by hand |
| All sutures | Instrument tie: needle-driver tip on the stitch, hold the trigger; nobody grabs the thread by hand |
| Laceration | Wound irrigated under pressure with a saline syringe (trigger), not wiped with gauze |
| IM injection, IV cannulation, wound dressing, drip change | Clean examination gloves from the glove box after hand hygiene |
| Every procedure | Ends with gloves off (where worn) and an alcohol hand rub |
| Cyst, Node (theatre) | Swab / needle / instrument count confirmed before skin closure; "Surgical hand rub" at the start |

## 4. Gloves (Rokoko Studio streaming to the Quest IP, UDP 14043)

| Check | Expected / what to tune |
|---|---|
| Hands follow the gloves | If fingers look twisted: Rokoko rest pose, then recapture T-pose |
| Fist grabs, open releases | Grip starts at 45 deg curl, releases at 30 deg |
| Thumb + index pinch | Picks up small items; on UI with the hand ray it clicks (menu, panels) |
| Squeeze a held tool (pump, syringe, scissors) | Each index squeeze = one press; relax the index between presses. **Fixed, first test on Quest**: the squeeze used to flicker on/off every frame and never counted. It now holds while the index is squeezed and reaches MAGES as a Trigger press from `RokokoMAGESDriver` (the controller-trigger path). If a squeeze counts twice or not at all, see the held-tool block in `RokokoMAGESHandRetargeter.cs` ("A squeeze on a HELD tool...") |
| Left 'Yo' sign | Opens/closes the wrist dashboard, never grabs |
| MOVE / TURN pads (right index fingertip) | Walk; turn or height by the pad's dominant direction |
| Level 3 with gloves | OramaVR frees UDP 14043 before opening STEVE; STEVE's teleop then gets the gloves |

Thresholds: the `RokokoMAGESDriver` entry in the three `MAGESDeviceManagerV2.asset` files (Empty Creator,
Vaccine and Neuromonitoring sample folders). Keep all three identical.

## Known limits

- Thymectomy, Nephrectomy and Liver Resection in STEVE are too heavy for Quest without mesh reduction; they
  are not in the Level 3 menu, and (with Playground) not in STEVE's build list either.
- MAGES' own licence check sometimes logs the Editor out mid-session; log in again when steps stop spawning.
