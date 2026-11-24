# PPT, Poster and Video Brief (from `guidelines/Guidelines_PPT_Poster_Video.pdf`)

## A. Presentation (PPT) — 10–12 minutes, fewer than 20 slides (plan 17)
Style: dark-navy/white clinical look, one idea per slide, big visuals, ≤ 6 short bullets, every slide readable
without the speaker ("self-explanatory"). Put a one-line abbreviations footer on slides that use abbreviations.
Use the name **MTS-VR**; credit NEARLab whenever STEVE appears. Speaker notes on every slide (~40–60 s each).

| # | Slide (official order) | Content | Visual |
|---|---|---|---|
| 1 | Title | MTS-VR: Medical Training Simulation in Virtual Reality; team names + roll numbers [TEAM]; mentor Dr. Sachin Kansal [designation]; CPG No.; CSED, TIET; Dec 2026 | F01 collage strip or F25 hand shot |
| 2 | Table of contents | 14 items | — |
| 3 | Background | Limited supervised practice; safety errors are behavioural; VR rehearsal evidence (1–2 cited stats) | icon row |
| 4 | Scope & utility | Who: nursing/medical/surgical trainees, institutes without sim labs; what: 18 scenes, 3 levels, standalone headset; utility: unlimited safe repetition + scored feedback | 3 cards |
| 5 | Objectives | the 5 objectives (KB / brief §1.7) | numbered list |
| 6–7 | Literature survey | 2 slides: table of ~8 key papers (author, year, finding) + gaps (6 bullets) | table |
| 8 | Architecture | block diagram (Input → MTS-VR ⇄ STEVE on Quest 3) | Mermaid diagram 1 |
| 9 | Techniques & tools | Unity 6, C#, URP, MAGES 5.5.4, OpenXR, Quest 3, Rokoko gloves/Coil Pro/Studio, Android deep links, STEVE (NEARLab) | logo grid |
| 10 | Snapshots | 6–8 best images: F03, F05, F08, F11, F21, F23 | image grid |
| 11 | Curriculum | 3 rows × 6 thumbnails (F01) with level names | collage |
| 12 | Hands, not buttons | Gloves + Coil Pro: gesture → action table (grab, pinch, press, menu, robot jaws); input-aware labels; Coil Pro calibration | F25 + gesture table + [TEAM glove photo] |
| 13 | Level 3 hand-off & robotics | sequence diagram; teleop mapping formula; metrics list | Mermaid diagram 2 + F20/F21 |
| 14 | Assessment & results | scoring rules; breakdown card (F24); test results (10/10 procedures pass, 100 vs 95 % check, 2.3 M→0.7 M triangles, placement fixes) as a small bar chart | F24 + chart |
| 15 | Key highlights / deliverables | 2 APKs, 18 scenes, protocol, test & video tools, deck, videos | checklist |
| 16 | Professional & technical learning | MAGES/OpenXR/Android, mocap, clinical protocols, debugging on device (logcat), teamwork, presenting to a clinician | — |
| 17 | Individual roles & learning outcomes | 5 rows: member → role → key contribution → learning [TEAM TO FILL] | table |
(Optional 18: Demo video / Q&A — embed `IMInjection_highlight.mp4` or `Thymectomy_robot.mp4`.)

Embeddable videos (in `../Videos/`): `procedure-runs/IMInjection_highlight.mp4` (46 s),
`procedure-runs/LacerationRepair_highlight.mp4` (47 s), `procedure-runs/IVCannulation_highlight.mp4` (48 s),
`robotic/Thymectomy_robot.mp4` (16 s), `robotic/LiverResection_robot.mp4` (12.5 s), `scene-tours/*.mp4` (7 camera
tours). Full hand-view runs (`*_full_hands.mp4`, 138–174 s) are for the Drive links / video presentation.
Note: these are automated demo runs recorded in the editor (say so on the slide); real Quest footage by the team is
better where available.

## B. Poster — A3 landscape, soft copy
* Banner top-centre: title "MTS-VR: Medical Training Simulation in Virtual Reality", team names, CSED TIET, mentor,
  TIET logo.
* Reading order left→right, top→bottom, numbered panels with arrows; lots of open space; min font 18 pt; text
  readable from 6 ft; ≤ 3 short paragraphs total; numbers as graphs not tables; every figure numbered and
  referenced; cite sources.
* Panels: (1) Problem & why (2–3 lines + 1 statistic with citation); (2) What we built — architecture diagram;
  (3) Curriculum — 3×6 thumbnail strip (centre, largest); (4) Hands not buttons — glove photo + gesture icons;
  (5) Robotic Level 3 — endoscope screen + hand-off arrows; (6) Assessment & results — bar chart (steps per
  procedure or before/after placement errors) + breakdown card; (7) Conclusion & future work bullets;
  (8) References (small) + QR code to demo video/Drive [TEAM].

## C. Individual video (each student makes their own)
Required by guideline: first **10 s** on screen: student name, project title, university name (TIET), project
title. Then cover: components/modules; read-me / connections (hardware: Quest, gloves, Coil Pro, Studio PC, Wi-Fi);
inputs required; how to start, stop, troubleshoot; execution steps; final results.

Suggested 5–7 min script:
1. 0:00–0:10 title card (name, roll no., MTS-VR, TIET, CSED).
2. Problem and idea (30 s).
3. Modules (60 s): MTS-VR app (menu, L1, L2, report), STEVE-VR (L3), Rokoko input, hand-off.
4. Hardware connections (45 s): Rokoko Studio on PC → same Wi-Fi as Quest → UDP 14043; Coil Pro placement;
   gloves paired in Studio; Quest developer mode, both APKs installed (adb install).
5. Inputs (20 s): gloves or controllers (menu toggle / hold primary button 1 s); Coil Pro calibration pose.
6. Start / stop (40 s): launch MTS-VR from Quest library → main menu → level → procedure → Start; Exit button on
   end panel returns to menu; Level 3 opens STEVE automatically and returns to the report.
7. Troubleshooting (40 s): hands misaligned → re-run calibration (restart app or recenter Quest); no glove data →
   check Studio streaming, same network, firewall; STEVE didn't open → wait 5 s (auto-retry) or press the console;
   view facing wrong way → hold Meta button to recenter.
8. Execution demo (2–3 min): one Level 1 or 2 procedure + one robotic task (screen-record the Quest via casting or
   use the provided highlight clips).
9. Results (30 s): report + breakdown card, robotic results card; test summary.
Member-specific: each student should focus the demo on their own module **[TEAM]**.
