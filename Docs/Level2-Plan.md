# Level 2 plan and realism audit

## 1. What Level 2 is for

Level 1 teaches nursing skills on a conscious patient. Level 2 is **minor surgery**: the trainee becomes
the operator for short procedures under local anaesthetic. Every procedure trains the same safe core —
time-out, hand hygiene, sterile gloves, local anaesthetic, sharps safety, specimen handling — plus **one
distinct surgical skill**. They run in order of difficulty, and the room changes with the setting a real
procedure would use.

| # | Procedure | Room | Core skill it adds |
|---|-----------|------|--------------------|
| 1 | Laceration repair (shin) | Clinic | Wound assessment, irrigation, simple interrupted sutures |
| 2 | Abscess incision and drainage (shin) | Clinic | Incision over a collection, drainage, breaking loculations, packing |
| 3 | Skin lesion excision (forearm) | Clinic | Planning and marking an ellipse, full-thickness excision, specimen, closure |
| 4 | Epidermoid cyst excision (neck) | Theatre | Blunt dissection, delivering a cyst intact |
| 5 | Cervical lymph node excision biopsy (neck) | Theatre | Retraction, bipolar haemostasis, protecting deep structures |
| 6 | Neuromonitoring (MAGES sample) | Theatre | Identifying and testing a nerve with intra-operative monitoring |

The theatre is the Neuromonitoring operating room. The patient there has already been prepped and
draped by the team, as in real theatre practice, so theatre procedures start at gloving and the local
anaesthetic. They do not paint the skin after draping, which would be the wrong order.

### Clinical order of each procedure

1. **Laceration:** assess (neurovascular status, foreign body, tetanus) → hand hygiene → sterile gloves → prep around the wound → drape → local anaesthetic (inject, then sharps) → dose check → irrigate and explore → 3 sutures (pass, tie, trim) → dressing → when the sutures come out.
2. **Abscess:** is it ready (fluctuance) → time-out → hand hygiene → gloves → prep → local anaesthetic around the abscess → why around → incise → express pus → break loculations with artery forceps → irrigate → pack → dressing → scalpel to sharps → antibiotics question.
3. **Lesion:** time-out → plan the ellipse → hand hygiene → mark the ellipse (before the anaesthetic distorts the skin) → gloves → prep → drape → local anaesthetic → incise → lift the specimen out → specimen into the formalin pot (the lid closes) → pressure for haemostasis → 2 sutures → dressing → scalpel to sharps → specimen question.
4. **Cyst:** recognise the lump → time-out → hand hygiene → gloves → local anaesthetic → incise → blunt dissection → deliver intact → specimen pot → why intact → 2 sutures → dressing → scalpel to sharps → when neck sutures come out.
5. **Node biopsy:** why excise → time-out → hand hygiene → gloves → local anaesthetic → anatomy (internal jugular vein) → incise in the crease → retractor → dissect → bipolar the hilar vessel → remove the node → pot (fresh, urgent) → retractor out → 2 sutures → dressing → scalpel to sharps → nerve question.

## 2. Realism audit (Level 1, Level 2, Vaccine sample)

### Equipment that vanishes

| Where | What the trainee saw |
|-------|----------------------|
| Every procedure | The sanitizer pump disappeared after hand hygiene |
| Vital signs | The BP cuff and pulse oximeter vanished from the hand after being pulled off. The stethoscope vanished from the arm with no step. The thermometer vanished from the forehead. The bulb vanished and a second bulb appeared for the valve step |
| IM injection | The syringe vanished from the hand after drawing up, and a different syringe appeared in the tray. The gauze vanished after pressure |
| IV cannulation | The tourniquet vanished from the hand. The needle disappeared from the cannula while the tourniquet was released. The flush syringe vanished after the snap and again after flushing |
| IV drip change | The roller clamp vanished from the hand and a static copy appeared |
| Level 2 | The scalpel, scissors, marker, dissector and chlorhexidine applicator vanished after each cut or wipe. The lidocaine syringe vanished at the skin and reappeared as a different object. The needle driver vanished at every stitch. The forceps, irrigation syringe and bipolar snapped onto the patient, vanished, then reappeared. The retractor vanished from the hand |
| All disposals | Items vanished above the bin opening instead of dropping in |

### Other things a critical trainee would notice

- **No sterile gloves** in any surgical procedure: the hands stay as the default MAGES hands.
- **Theatre procedures painted the skin after the patient was already draped**, which is the wrong order.
- **Laceration order:** it irrigated before the anaesthetic. Irrigation is painful, so the anaesthetic comes first.
- **Joke answers** that give the question away ("Given to the patient", "It doesn't matter", "Frozen at home by the patient", "Nothing - it is a minor procedure"). The correct answer was also usually the longest one.
- **The node biopsy is in the anterior neck**, but its last question asked about a posterior triangle injury as if it had happened.
- **No haemostasis step** after the lesion excision.
- **The specimen dropped into a pot whose lid never closed.**

## 3. Fixes

1. **Nothing vanishes from the hand.**
   - Tools stay in the hand after every step (pressing, wiping, cutting, tracing, pulling off).
   - A new runtime component, `ToolRest`, sits on every generated tool. When the trainee lets go, the tool glides back to its place on the tray, or onto the tray for items taken off the patient (cuff, oximeter, tourniquet, stethoscope, retractor). This is the same behaviour the pump and bulb already have.
2. **Disposal looks like disposal.** When an item reaches the bin, sharps container or specimen pot, it drops out of the hand into it. The specimen pot's lid then closes over the specimen.
3. **"Hold at the site" replaces snap-and-vanish.** These are now one continuous action, followed by sharps or bin disposal of the same object:
   - thermometer
   - gauze pressure
   - lidocaine injection
   - saline flush
   - artery forceps
   - irrigation syringe
   - bipolar
4. **Objects swapped between steps are always replaced in place.** Every hand-over (cannula needle, vial syringe, roller clamp) keeps a visible copy until the next step's object appears in exactly the same spot. The roller clamp is now one object whose wheel rolls.
5. **Sutures are traced.** The needle driver's tip passes entry → exit through the skin, so the driver stays in the hand. The knot is then tied (3 throws) and the ends trimmed.
6. **Sterile gloves step.** The trainee opens the glove packet and the hands turn into cream surgical gloves for the rest of the procedure.
7. **Clinical order and questions fixed.**
   - The theatre procedures no longer paint after draping, and the laceration gets its anaesthetic before irrigation.
   - Every question has plausible distractors of similar length.
   - The node biopsy nerve question is now consistent with the anterior neck site.
8. **The final test is one menu-driven run of all Level 1 and Level 2 procedures**, done once all the changes are in.
