# Report Brief — chapter by chapter (follows the official TIET "Capstone File End Sem" template)

Use with `01_PROJECT_KNOWLEDGE_BASE.md` (facts), `04_REFERENCES.md` (citations) and `figures/FIGURES.md` (images).
Target length: **~75–95 pages** of body (Chapters 1–7) + front matter + appendices.

---

## 0. Formatting rules (from `guidelines/Report_Format_Guidelines.pdf` — these override the template where they differ)
* Single-sided, coloured, **A4 portrait**. (The supplied LaTeX template uses `letterpaper` — change it to **a4paper**.)
* Margins: **1″ top, bottom, right; 1.5″ left**.
* Font: **Times New Roman** throughout. Sizes: **16 bold** chapter names, **14 bold** headings, **12** body text.
* **Line spacing 1.5** throughout (references single-spaced).
* Page numbers **bottom centre**; front matter in lower-case Roman (i, ii, …), chapters in Arabic from 1.
* Table content font **10**; table and figure caption font **10**.
* Captions: "TABLE x.y: …" above tables, "FIGURE x.y: …" below figures (template style). Number by chapter
  (e.g. Figure 4.2). **Every figure/table must be referred to in the running text before it appears** and every
  diagram/algorithm must have a detailed explanation (template note).
* References: heading "REFERENCES", list starts 2 lines below, **single spacing, justified, numbered [1], [2] …
  in order of first citation**, IEEE style (see `guidelines/IEEE_Reference_Style_Guide.pdf`).
* Front-matter page style of the template: right-aligned bold heading with a thick black rule under it.
* Output: preferably LaTeX built on `guidelines/Capstone_File_template.tex` (with `tiet_logo.png`) — or a Word
  .docx with identical styling if the team prefers Word.

## 1. Front matter
1. **Cover page** (exact template layout): TITLE "MTS-VR: MEDICAL TRAINING SIMULATION IN VIRTUAL REALITY";
   "Capstone Project Report"; "End-Semester Evaluation"; "Submitted by:" 5 lines "(<Roll No>) NAME";
   programme line; "CPG No: __"; "Under the Mentorship of Dr. Sachin Kansal, <Designation>"; TIET logo;
   "Computer Science and Engineering Department, Thapar Institute of Engineering and Technology, December 2026".
2. **Abstract** (i) — 250–350 words: problem → two-app system → 18 scenes/3 levels → gloves/controllers → clinical
   safety steps enforced → scored report → testing results (10/10 procedures pass automated run, scoring check,
   2.3 M→0.7 M triangles) → limitations/next steps. Add 5–6 keywords.
3. **Declaration** (ii) — template text; title; mentor; "during 7th semester (2026)" **[team confirm semester]**;
   roll/name/signature table; mentor counter-sign block.
4. **Acknowledgement** (iii) — mentor; Head of CSED **[TEAM TO FILL name]**; NEARLab (Politecnico di Milano) for the
   open-source STEVE simulator; OramaVR for the MAGES SDK; Rokoko; the visiting University of Leeds professor for
   feedback; families. Roll/name table.
5. **Table of Contents**, **List of Figures**, **List of Tables**, **List of Abbreviations** (use the list in §9 below).

## 2. Chapter 1 — INTRODUCTION
* **1.1 Project Overview (3–4 pages)**: context of clinical skills training and patient safety; VR as rehearsal;
  what MTS-VR is; the three levels; the two-app architecture; the hand-input story (gloves vs controllers). Put
  FIGURE 1.1 = procedure collage (F01) here.
  * **1.1.1 Technical terminology** — define: VR, HMD, standalone headset, 6DoF, OpenXR, MAGES scenegraph/action,
    motion capture, data glove, EMF tracking (Coil Pro), teleoperation, clutch, endoscope, da Vinci/dVRK, deep link,
    ANTT, SpO₂, IM/IV, I&D, haptics, LOD/decimation.
  * **1.1.2 Problem statement** — one crisp paragraph (see KB §2).
  * **1.1.3 Goal** — one paragraph.
  * **1.1.4 Solution** — one paragraph + bullet list of the system's parts.
* **1.2 Need Analysis** (one page, with references): limited supervised practice, patient-safety/error statistics
  ([Kohn], [Makary], [Haynes], WHO hand hygiene), evidence that VR training transfers to performance ([Seymour],
  [Grantcharov], [Gallagher], [Alaker], [Kyaw]), cost/access of robotic simulators ([Bric], [Kenney]).
* **1.3 Research Gaps** (≥ 5, each 1 paragraph with references):
  1. Most VR medical simulators train single isolated skills, not the full procedure including preparation, safety
     and disposal steps.
  2. High-fidelity simulators need tethered PCs, haptic devices or proprietary consoles — costly, not portable;
     standalone headsets are under-used for full procedures.
  3. Controller-button interaction does not practise the real hand movement; integration of finger-level mocap
     gloves + absolute hand tracking with procedure frameworks is rare.
  4. Robotic-surgery simulators (dV-Trainer, dVSS, RobotiX) are proprietary/console-bound; open-source ones (e.g.
     STEVE, dVRK-based) are desktop-only, not VR.
  5. Assessment is often binary completion; process quality (asepsis, sharps, angle, time, wrong answers) is
     rarely scored transparently.
  6. No single progressive curriculum spanning nursing → minor surgery → robotic surgery on one device.
* **1.4 Problem Definition and Scope** — in scope: 18 scenes, Quest 3, two inputs, scoring, hand-off; out of scope:
  haptic force feedback, soft-tissue physics simulation (SOFA cannot run on Quest), multi-user, clinical validation.
* **1.5 Assumptions and Constraints** — two tables in template style (S. No. | text). Assumptions: trainee has basic
  VR familiarity; Rokoko Studio PC and headset on same Wi-Fi; patient model static pose; clinical content per
  standard teaching; Quest floor-space tracking stable within a session. Constraints: Quest mobile GPU (triangle and
  draw-call budget, 72 Hz); one immersive app at a time on Quest (hence hand-off); MAGES licence/login needed for
  editor authoring; no haptics; Wi-Fi latency for glove stream; Rokoko hardware cost; STEVE licence/credit
  obligations.
* **1.6 Standards** — OpenXR 1.0 (Khronos); IEEE 830-style SRS structure; IEEE citation style; Android app links /
  intents; WHO "5 moments" hand-hygiene guideline & WHO Surgical Safety Checklist (clinical standards followed);
  ANTT; C# coding conventions; Git version control. (Only list standards actually applied.)
* **1.7 Objectives** (mentor-approved — **[TEAM: paste the exact approved objectives if they differ]**). Suggested:
  1. Design and build a three-level VR curriculum of 18 procedure scenes on a standalone Meta Quest 3.
  2. Enable natural hand interaction through Rokoko Smartgloves + Coil Pro, with controller fallback.
  3. Embed clinical safety steps as mandatory actions and assess each session with a transparent score.
  4. Adapt an open-source da Vinci simulator (STEVE) to standalone VR and integrate it via a two-way hand-off.
  5. Verify the system with automated play-through, rendering checks and on-headset testing.
* **1.8 Methodology Used** — iterative (agile-like) build → automated test → render check → Quest play-test →
  fix loop; procedure generation from code (builders) rather than manual scene editing.
* **1.9 Project Outcomes and Deliverables** — KB §11.
* **1.10 Novelty of Work** — (a) full-procedure + safety-step curriculum across three levels on one standalone
  headset; (b) finger-level glove + EMF position input mapped onto a medical procedure framework, with
  input-mode-aware instructions; (c) first VR conversion of the open-source STEVE da Vinci simulator, linked to the
  procedure app by a session-safe deep-link protocol on a single-app headset; (d) process-aware transparent scoring
  with per-penalty breakdown; (e) programmatic, skin-fitted procedure generation and automated VR play-testing.

## 3. Chapter 2 — REQUIREMENT ANALYSIS
* **2.1 Literature Survey**
  * **2.1.1 Related Work** — narrative, grouped: VR surgical training evidence; VR in health-professions education;
    MAGES/medical VR platforms; robotic surgery simulators; hand tracking/data gloves; presence & deliberate
    practice.
  * **2.1.3 Literature table** (template "Sample Table for Literature Survey": S. No. | Roll Number | Name | Paper
    Title | Tools/Technology | Findings | Citation) — **~6 papers per team member, 30 rows**; split references
    from `04_REFERENCES.md` across the 5 members **[TEAM: assign rows to members]**. Citation column format:
    1 author "Surname [n]", 2 authors "Surname and Surname [n]", ≥3 "Surname et al. [n]".
  * **2.1.2 Research Gaps of Existing Literature** — tie each gap from 1.3 to specific papers.
  * **2.1.3 Detailed Problem Analysis** — why full procedures, why hands, why standalone, why scoring.
  * **2.1.4 Survey of Tools and Technologies** — comparison tables: engines (Unity vs Unreal), medical VR SDKs
    (MAGES vs building from scratch), headsets (Quest 3 vs Quest Pro/Pico/PC-VR), hand input (controllers, Quest
    hand tracking, Rokoko gloves, Manus, haptic gloves), robotic sim base (STEVE vs AMBF vs commercial).
  * **2.1.5 Summary** — how MTS-VR builds on and differs from prior work.
* **2.3 Software Requirements Specification** (IEEE-830 style headings exactly as template):
  purpose; intended audience (examiners, medical educators, developers); scope; product perspective (block
  diagram); product features (list); user interfaces (main menu with level pages + input toggle, start panel,
  floating labels, question panels, report + breakdown card, STEVE VR panel, calibration panel); hardware interfaces
  (Quest 3, Rokoko gloves/Coil Pro, PC, Wi-Fi); software interfaces (MAGES SDK, OpenXR runtime, Rokoko Studio UDP
  14043, Android intents); performance (72 Hz target, low latency hand mapping, APK size, load time);
  safety (seated/standing guardian, comfort: no artificial snap at start, blackout until tracked, motion sickness
  care); security (no personal data stored, session results local in PlayerPrefs, deep-link session-id validation
  rejects stale/foreign results).
* **2.4 Cost Analysis** — table: Meta Quest 3, Rokoko Smartgloves (pair), Rokoko Coil Pro, Rokoko Studio plan,
  PC/laptop, Unity (Personal, free), MAGES SDK licence (academic), STEVE (open source, free), development hours.
  **[TEAM TO FILL actual prices paid/quoted; do not guess]** + comparison with commercial robotic simulator class.
* **2.5 Risk Analysis** — risk table (risk | likelihood | impact | mitigation): hardware unavailability (glove
  emulator), MAGES licence logouts (pinned 5.5.4), Quest performance (decimation, LOD), single-app limitation
  (hand-off + cold-start resume), tracking misalignment (spawn align, Coil Pro calibration), clinical inaccuracy
  (rules + planned expert review), motion sickness, scope creep.

## 4. Chapter 3 — METHODOLOGY ADOPTED
* **3.1 Investigative Techniques** — **Descriptive** (designing a completely new system model). *Paragraph 1 =
  justification; following paragraphs = methodology*. **No table in this section** (template rule). Mention that a
  future pilot study (novice vs experienced) would be *experimental*.
* **3.2 Proposed Solution** — architecture narrative + flow of a session.
* **3.3 Work Breakdown Structure** — WBS diagram (1 Research & planning, 2 Platform & integration audit, 3 Level 1,
  4 Level 2, 5 Level 3/STEVE VR, 6 Hand-off, 7 Gloves/Coil Pro, 8 Scoring & report, 9 Testing tools, 10 Quest
  builds & fixes, 11 Documentation/deck/videos).
* **3.4 Tools and Technologies Used** — KB §10 as a table (tool | version | purpose).

## 5. Chapter 4 — DESIGN SPECIFICATIONS
Draw these diagrams (clean vector style, consistent colours; Mermaid sources in §10 below):
* **4.1 System Architecture** — block diagram (input layer → MTS-VR app → STEVE app → Quest), FIGURE 4.1;
  component diagram, FIGURE 4.2.
* **4.2 Design Level Diagrams** — use-case diagram (actors: Trainee, Instructor/Examiner, Rokoko Studio, STEVE app);
  DFD level 0 & 1; class diagram of key runtime classes (ProcedureBuilder, RubHook, PerformanceTracker,
  ReportScoreFix, SteveLink, SteveSession, SteveRokokoTeleop, RokokoHandStreamSource, CoilProCalibration);
  sequence diagram of the Level 3 hand-off; activity diagram of one Level 1 procedure (IM injection);
  state diagram of an action (pending → active → performed / error).
* **4.3 User Interface Diagrams** — screenshots with callouts: main menu & level page **[TEAM: capture on Quest]**,
  floating labels (from renders/videos), question panel, report + breakdown card (F23, F24), STEVE panel and
  endoscope screen (F21), Coil Pro calibration panel **[TEAM: capture]**.

## 6. Chapter 5 — IMPLEMENTATION AND EXPERIMENTAL RESULTS
* **5.1 Experimental Setup** — hardware table; room setup photo **[TEAM: photo of a member wearing Quest + gloves,
  Coil Pro placement, Studio PC]**; software versions; network.
* **5.2 Experimental Analysis**
  * **5.2.1 Data** — this is not an ML project: data = 3D assets (MAGES sample patient & rooms, STEVE anatomy
    meshes 2.3 M → 0.7 M triangles via decimation), clinical content sources, glove stream frames (LZ4), session
    metrics. Describe the asset pipeline (decimation, skin baking, prefab generation).
  * **5.2.2 Performance Parameters** — procedure completion rate (automated), step pass counts, scoring
    correctness tests, placement error (mm), label offset (m), triangle count, APK sizes, frame-rate target 72 Hz
    (**[TEAM: measured FPS if available]**), hand-off success cases, robot target tip error < 4 mm.
* **5.3 Working of the Project**
  * **5.3.1 Procedural Workflow** (≥1 page + diagram): menu → level → procedure → start panel → steps (labels/arrow
    guide, hand actions) → questions → report; Level 3 branch through STEVE and back.
  * **5.3.2 Algorithmic Approaches** — pseudocode + explanation for KB §8 items 2, 4, 5, 6, 7, 8, 9, 10 (at least 6).
  * **5.3.3 Project Deployment** — deployment diagram: Developer PC (Unity 6 + MAGES; Unity + STEVE) → APK build →
    Quest 3 (two apps) ← Wi-Fi UDP 14043 ← Rokoko Studio PC ← gloves + Coil Pro.
  * **5.3.4 System Screenshots** — 12–16 figures from `figures/` (one per procedure family + report + STEVE).
* **5.4 Testing Process** — 5.4.1 test plan; 5.4.2 features to be tested; 5.4.3 strategy (unit-level hook checks,
  automated integration play-through, visual render inspection, on-device play-tests, protocol tests);
  5.4.4 techniques (black-box, automated GUI-less play-through, regression after each fix, log/adb analysis);
  5.4.5 **test-case table** (ID | feature | steps | expected | actual | pass/fail) — ≥ 20 rows built from KB §9;
  5.4.6 results.
* **5.5 Results and Discussions** — **graphs** (not just tables): bar chart of steps per procedure (KB §4); bar chart
  of placement error before/after fixes (cannula 17 mm→~0, rings up to 27 mm→~1 mm, label 1.09 m→0.11 m); triangle
  count before/after; score breakdown example (100 vs 95). Comparison table with related systems (commercial VR
  nursing sims, dV-Trainer, original desktop STEVE): device, input, levels, safety steps, scoring, cost class.
* **5.6 Inferences Drawn** · **5.7 Validation of Objectives** (table: objective | how met | evidence/figure).

## 7. Chapter 6 — CONCLUSIONS AND FUTURE DIRECTIONS
6.1 conclusions; 6.2 environmental, economic, societal benefits (KB §12); 6.3 reflections (what we learned, what
we'd do differently: test on hardware earlier, clinical expert involvement earlier); 6.4 future work: real-glove
validation, pilot study novice vs experienced (construct validity), glove vs controller comparison, expert review,
more procedures (catheterisation, CPR, central line), haptic feedback, multi-user instructor mode, ML-based skill
assessment from hand-motion data, cloud dashboard for instructors.

## 8. Chapter 7 — PROJECT METRICS
7.1 challenges faced (MAGES licence logouts & version pin; Quest single-app → hand-off; Android process reuse bug;
pink shaders; arm assignment; skin fitting on curved limbs; finger identification on the patient mesh; floating
labels from particle bounds; glove/coil frame alignment; scoring that looked "too easy"); 7.2 relevant subjects
**[TEAM: map course codes, e.g. Computer Graphics, OOP, Software Engineering, Computer Networks, HCI, AI]**;
7.3 interdisciplinary knowledge (medicine/nursing protocols, robotics kinematics, motion capture, ergonomics);
7.4 **peer assessment matrix** 5×5 (1–5) **[TEAM TO FILL]**; 7.5 role playing & work schedule (Gantt chart
Aug–Nov 2026 **[TEAM confirm dates]**); 7.6 **SO mapping table** (all SOs from template with a project-specific
outcome each — see §11 below); 7.7 brief analytical assessment.

Appendix A: References (IEEE). Appendix B: Plagiarism report **[TEAM attaches]**. Also add the **SDG Mapping
Report** page in the template's format (SDG 3, 4, 9).

---

## 9. List of abbreviations (alphabetical)
ANTT aseptic non-touch technique · API application programming interface · APK Android package · BP blood pressure ·
CPG capstone project group · CSED Computer Science & Engineering Department · DFD data-flow diagram · dVRK da Vinci
Research Kit · EMF electromagnetic field · FPS frames per second · HMD head-mounted display · I&D incision and drainage ·
ID identification · IM intramuscular · IV intravenous · LOD level of detail · LZ4 a lossless compression format ·
MAGES OramaVR's medical VR training SDK · mL millilitre · MTS-VR Medical Training Simulation in Virtual Reality ·
OR operating room/theatre · OpenXR open standard API for XR devices · PC personal computer · ROS Robot Operating System ·
SDG Sustainable Development Goal · SDK software development kit · SpO₂ peripheral oxygen saturation · SRS software
requirements specification · STEVE Surgical Training Enhanced Virtual Environment · UDP User Datagram Protocol ·
UI user interface · URDF Unified Robot Description Format · URP Universal Render Pipeline · VR virtual reality ·
WBS work breakdown structure · WHO World Health Organization · 6DoF six degrees of freedom.

## 10. Diagram sources (Mermaid — render and restyle)
```mermaid
flowchart LR
  subgraph Input
    G[Rokoko Smartgloves] --> RS[Rokoko Studio on PC]
    C[Rokoko Coil Pro] --> RS
    Q[Quest controllers]
  end
  RS -- Wi-Fi UDP 14043 --> A1
  Q --> A1
  subgraph Quest3[Meta Quest 3 - standalone Android]
    A1[MTS-VR app\nUnity 6 + MAGES 5.5.4\nMenu, Level 1, Level 2, Report]
    A2[STEVE-VR app\nUnity + OpenXR\nLevel 3 robotic tasks]
    A1 -- deep link: task, session, input, limit, coil yaw --> A2
    A2 -- deep link: score + metrics --> A1
  end
```
```mermaid
sequenceDiagram
  participant T as Trainee
  participant M as MTS-VR
  participant S as STEVE-VR
  T->>M: choose Level 3 task
  M->>M: Robotic console step, 3 s countdown, release UDP port
  M->>S: stevesim://start?session&task&input&limit&coilyaw (CLEAR_TASK)
  Note over M: auto-retry once after 5 s if STEVE did not take over
  S->>T: virtual OR, 3D endoscope screen, teleoperation
  T->>S: complete / time up / Finish
  S->>T: debrief (7 s)
  S->>M: oramavrmedical://steve-result?session&score&metrics
  S->>S: end process
  M->>M: validate session id, complete step, End
  M->>T: Session Overview + robotic results card
```
```mermaid
flowchart TD
  A[Main menu] --> B{Input mode}
  B -->|Gloves| C[Coil Pro calibration if needed]
  B -->|Controllers| D
  C --> D[Choose level and procedure]
  D --> E[Start panel]
  E --> F[Step: label + arrow guide]
  F --> G{Action type}
  G -->|Insert/Use/Remove/Activate| H[Hand action on tool]
  G -->|Question| I[Answer clinical question]
  H --> J{More steps?}
  I --> J
  J -->|yes| F
  J -->|no| K[Gloves off + hand rub]
  K --> L[Session report + score breakdown]
```

## 11. SO mapping (fill "Outcome" like this)
1.1 Identified the gap between lecture/video teaching and hands-on rehearsal of full procedures; formulated it as a
VR curriculum problem on standalone hardware. · 1.2 Applied 3-D geometry (ray–triangle intersection, vector
projection, quaternions, swing–twist), kinematics (relative teleoperation mapping), signal filtering (One-Euro) and
arithmetic clinical checks (dose, drip rate). · 2.1 Designed and built two linked VR applications and 18 scenes
meeting the specification. · 2.2 Chose a standalone headset + open-source simulator over costly consoles; cost table.
· 3.1 Report, deck, videos, protocol docs. · 3.3 Presented to a visiting medical professor; team coordination. ·
4.1 Credited NEARLab/OramaVR; no patient data; clinical accuracy; honest limitations. · 4.3 SDG 3/4/9, reduced
consumables. · 5.1 Selected Plan A (STEVE as separate app) over Plan B. · 5.2 Role split **[TEAM]**. · 6.1 Automated
and on-device tests. · 6.2 Interpreted logs (logcat) and test results to fix defects. · 7.1 Self-learned MAGES,
OpenXR, Rokoko, Android intents.
