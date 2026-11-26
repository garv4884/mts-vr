# Rokoko + MAGES hand integration

This integration leaves MAGES in charge of the Quest headset, interaction system, grabbables, scoring, and procedure logic. Rokoko Studio supplies the surgical hand poses (Smartgloves + Coil Pro) and gesture input.

## Architecture overview

```
Rokoko Studio (PC)
    │  UDP stream (port 14043)
    ▼
StudioManager  ──  spawns Newton actor (proxy)
    │
    ├── RokokoHandStreamSource    (LateUpdate order 10000)
    │       │  Reads Newton's LeftHand / RightHand bones
    │       │  Converts world-space wrist pose → rig-LOCAL space
    │       │  Sets MAGES LeftControllerPoint.localPosition/Rotation
    │       │  Sets MAGES RightControllerPoint.localPosition/Rotation
    │       │  Registers RokokoMAGESDriver as DeviceManager DriverOverride
    │
    ├── RokokoMAGESHandRetargeter (LateUpdate order 10002)
    │       │  Captures T-pose offsets from Newton + MAGES HandInteractorL/R
    │       │  Applies all 30 Smartglove finger rotations per frame
    │       │  Optional: hides MAGES hand mesh, keeps colliders active
    │
    └── RokokoWristLocomotion     (LateUpdate order 10003)
            │  Palm-up gesture → shows two virtual joystick pads on left wrist
            │  Right-hand pinch + drag → move axis (left pad) / turn axis (right pad)
            │  Outputs MoveAxis / TurnAxis for RokokoMAGESDriver

RokokoMAGESDriver  (companion IDriver added to MAGESDeviceManagerV2's driver list)
    │  Never the active driver: XRDriver keeps the headset; this one only adds input events
    │  Forwards: wrist poses, gestures, joystick input (physical + wrist pad)
    │  Gesture → Select/Grab:    middle + ring curl to wrist
    │  Gesture → Activate/UI:    thumb + index pinch
    │  Falls back to XR driver automatically when Rokoko stream drops
```

## One-time scene setup

1. In Rokoko Studio, enable **Live Stream → UDP** on the same port as the scene's `StudioManager` (default `14043`). Enable the actor's Smartgloves (and Coil Pro when available).
2. On the scene `StudioManager`, assign the Rokoko `Newton` prefab to **Actor Prefab** and enable **Auto Generate Inputs When No Overrides Found**. StudioManager creates a Newton proxy at runtime — do not delete it.
3. Add `RokokoHandStreamSource` to the same `StudioManager` GameObject. Leave `Rokoko Actor` empty to auto-locate the runtime proxy.
4. `RokokoMAGESHandRetargeter` and `RokokoWristLocomotion` are **auto-spawned** by `RokokoHandStreamSource.Start()` — do not add them manually.
5. The `Rokoko Integration.prefab` already contains these components pre-configured. Drag it into the scene.

Use **Tools → Rokoko MAGES → Validate Scene Setup** to verify all requirements before entering Play Mode.

## Smartgloves-only vs Coil Pro mode

| Setting | `useCoilProForPositioning = false` | `useCoilProForPositioning = true` |
|---|---|---|
| Wrist position | Newton rig estimate (from glove calibration) | Coil Pro tracker (real-world position) |
| Wrist rotation | From Smartgloves | From Smartgloves |
| Finger curl | From Smartgloves | From Smartgloves |
| Best for | Testing without Coil Pro | Final production use |

Toggle via the `RokokoHandStreamSource` inspector checkbox, or right-click the component → **Toggle: Coil Pro / Smartgloves-only Mode**.

## Gesture input

| Gesture | MAGES action |
|---|---|
| Middle + ring + little fingers curl (average above 45 deg; releases below 30 deg) | **Select / Grab**: hold to keep the object |
| Thumb + index fingertips together (under 3 cm), other fingers open | **Precision grab** (cotton ball, vial, needle) when something is in reach; otherwise a **UI click** on what the hand ray points at (fingertips under 2.7 cm) |
| Index squeeze while holding a tool | **Activate** (syringe plunger, spray, scissors) |
| Left hand 'Yo' / horns sign (index + little straight, middle + ring curled), held 0.3 s | **Wrist dashboard** on/off; never starts a grab |
| Right index fingertip on a dashboard pad | **Move** (MOVE pad) / **Turn + height** (TURN pad) |
| Physical Quest joysticks | Move / turn, as with controllers |

The grab and pinch thresholds live on the `RokokoMAGESDriver` entry of each MAGES bundle's
`MAGESDeviceManagerV2` module (Empty Creator, Vaccine and Neuromonitoring sample folders). Keep the three in
sync; tune in 5 degree / 2-3 mm steps with the real gloves.

## Wrist locomotion pad

Make the 'Yo' sign with the left hand to open the wrist dashboard (again to close it; the left controller's
menu button or the M key also toggle it). Touch a pad with the right index fingertip and slide from its
centre to steer:
- **MOVE pad** (cyan): walk / strafe (sent to MAGES as the left joystick).
- **TURN pad** (amber): left/right turns (smooth, or 45 degree snap via the TURN button), up/down changes height.

Lift the finger off the pad to stop. The physical Quest joysticks work at the same time.

## T-pose recalibration

If finger poses look twisted at session start (Rokoko Studio was already streaming when Unity entered Play Mode, so Newton wasn't in T-pose at capture time):

1. In Rokoko Studio, use the **Rest Pose** button to force Newton back to T-pose for 2–3 seconds.
2. Right-click `RokokoMAGESHandRetargeter` in the Inspector → **Force Recapture T-Pose Offsets**.
3. The offset is recaptured on the next frame. Fingers should now track correctly.

Use `leftWristCorrectionEuler` / `rightWristCorrectionEuler` in the inspector if the wrist rotation is still slightly off after recapture (try `(0,0,180)` for the left hand first).

## Quest standalone UDP streaming

The application can run entirely on a standalone Quest. Rokoko Studio runs on a Windows/Mac PC (connected to Smartgloves and Coil Pro) and sends UDP packets to the Quest's IP address.

1. Build the Unity project for **Android / ARM64**, then install the APK on the Quest.
2. Connect both devices to the **same LAN** (prefer a 5/6 GHz access point, computer on Ethernet).
3. Give the Quest a static/reserved IP address (e.g. `192.168.1.80`).
4. In Rokoko Studio → Live Stream → Custom (or Unity), enter the Quest IP and port `14043`, data format JSON v3.
   LZ4 on or off both work (the receiver detects plain JSON).
5. Allow outbound UDP port `14043` in the PC firewall. The Wi-Fi must allow device-to-device traffic (no "client
   isolation", which many guest/campus networks use): a phone hotspot or your own router is safest.

On the headset:
* If no glove frame arrives for 1 s (Studio not streaming, wrong IP, Wi-Fi lost), the **Quest controllers take over
  the hands** until frames return, and a hint below the view shows the Quest's IP and port to type into Studio.
  Shorter drop-outs hold the last glove pose.
* Before STEVE-VR opens, this app frees UDP 14043 (one app can own the port) and takes it back on return, retrying
  every 2 s until STEVE has closed. A scene change cannot re-bind the port while STEVE has it.
* A low-latency Wi-Fi lock is held in Gloves mode, so Android's Wi-Fi power saving does not deliver the frames in
  bursts (stutter).

`RokokoQuestBuildPreprocessor` forces Android's `INTERNET` permission and `RokokoWifiManifest` adds `WAKE_LOCK`
(for the Wi-Fi lock) on each Android build.

## Debugging

`RokokoConnectionMonitor` (disabled by default in the prefab) shows a HUD overlay with:
- Rokoko actor found / humanoid / hand bones / finger bone count
- Positioning mode (Coil Pro vs Smartgloves-only)
- MAGES rig found / driving hands / pose write count

Enable the `Rokoko Connection Monitor` child object in the prefab during development.

`RokokoSkeletalHandsVisual` renders the Newton finger skeleton as coloured capsules — useful for verifying Smartglove finger data independently of MAGES.

## Testing without gloves: RokokoGloveEmulator

`Testing/RokokoGloveEmulator.cs` stands in for Rokoko Studio + Smartgloves in the Editor. It sends Studio
Live frames (JSON v3, LZ4) to UDP 14043 on this machine: the body in Rokoko's Smartsuit T-pose (the first
1.5 s, so the retargeter captures its offsets), then hands in front of the trainee with a chosen gesture per
hand (Open, Fist, Pinch, Yo, Point) and an optional palm-up left hand. Closed loops on the live Newton
skeleton steer the thumb onto the index tip (Pinch) and can steer the right index fingertip onto any world
point (e.g. a dashboard pad). Start it in Play mode with `RokokoGloveEmulator.Ensure()` (Gloves input
mode). Verified with it on 2026-11-18: hands follow the stream; fist and pinch grab; pinch + hand ray clicks
the main menu; 'Yo' opens the dashboard without grabbing; the MOVE pad walks the rig and stops when the
finger lifts. Nothing in a build creates it.
