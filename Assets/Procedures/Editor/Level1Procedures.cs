// Level 1 (nursing) procedures, generated with ProcedureBuilder.
// Menu: Tools > OramaVR Procedures > Build Level 1.
//
// All procedures reuse the Vaccine sample treatment room. World coordinates below were measured from
// that scene (patient lying supine, right arm on the near side of the bed, counter along the wall).
namespace OramaVR.Procedures.EditorTools
{
    using System;
    using System.Collections.Generic;
    using TMPro;
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;

    public static class Level1Procedures
    {
        // ------------------------------------------------------------------ room / patient landmarks

        // Patient's right arm (palm up). Measured by ray-casting the baked body mesh.
        // Upper arm fitted from cross-sections of the body mesh: it rises towards the shoulder and towards the
        // body, so cuff and tourniquet follow that axis (they used to lie along world X and sat crooked).
        static readonly Vector3 UpperArmCenter = new Vector3(-3.475f, 0.950f, 0.805f);  // mid upper arm (cuff)
        static readonly Vector3 UpperArmAxis = new Vector3(-0.896f, 0.352f, 0.272f).normalized; // elbow -> shoulder
        const float UpperArmRadius = 0.060f;
        static readonly Vector3 TourniquetCenter = new Vector3(-3.425f, 0.926f, 0.794f); // just above the elbow
        const float TourniquetRadius = 0.057f;
        static readonly Vector3 ForearmSite = new Vector3(-3.27f, 0.934f, 0.756f);     // ventral forearm skin (cannula / wound)
        // Right index finger. The hand stands on its edge with the palm facing away from the bed (+Z) and the thumb on
        // top; below the thumb, top to bottom: index, middle, ring, little (render from the far side, 2026-11-24; the
        // finger lengths agree: the second from the top is the longest, the middle). Earlier values put the clip on
        // the ring finger (11-20) and then the little finger (11-24 am, Quest feedback). Centerline from the mesh
        // slices in the index finger's height band (y 0.871-0.897).
        static readonly Vector3 FingerTip = new Vector3(-2.9825f, 0.8815f, 0.7075f);
        // Clip pivot: 1.4 cm back from the tip so the fingertip rests against the hinge inside the clip.
        static Vector3 OximeterPos => FingerTip - FingerDir * 0.014f;
        static readonly Vector3 FingerDir = new Vector3(0.988f, -0.066f, 0.154f).normalized;
        // The clip closes on the nail and the pad (the nail faces the bed side, -Z), not from above and below,
        // where it would cut into the middle finger 2 cm under the index.
        static readonly Vector3 FingerNail = new Vector3(0f, 0f, -1f);
        static readonly Vector3 Forehead = new Vector3(-3.975f, 1.175f, 1.04f);
        static readonly Vector3 ArmAxis = new Vector3(-1f, 0f, 0f);                     // forearm -> shoulder

        // Counter (top surface y = 1.0) and other room points.
        const float CounterY = 1.0f;
        static readonly Vector3 ElbowCrease = new Vector3(-3.40f, 0.962f, 0.785f);           // antecubital fossa skin (ray-cast)
        static readonly Vector3 DeltoidSkin = new Vector3(-3.60f, 1.044f, 0.80f);            // deltoid skin (ray-cast)
        static Vector3 SharpsPos => EquipmentTrays.SharpsPos;
        static readonly Vector3 TvScreen = new Vector3(-2.428f, 1.24f, 1.832f);
        static readonly Vector3 IvPoleBase = new Vector3(-3.66f, 0f, 0.50f);
        static readonly Vector3 IvHook = new Vector3(-3.66f, 1.93f, 0.58f);
        static readonly Vector3 QuestionPos = new Vector3(-3.747f, 1.731f, -0.209f);

        internal const string VP = PB.VPrefabs;
        internal const string TplSmall = VP + "Cotton_Ball/Cotton_Ball.prefab";               // pinch-held items
        internal const string TplPen = VP + "Syringe/SyringeInteractable.prefab";            // pen-held items
        internal const string TplBottle = VP + "Medicine_Bottle/Medicine_Bottle.prefab";     // palm-held items

        // ------------------------------------------------------------------ shared props

        internal static GameObject sanitizer, bin, sharpsZone, gloveBox;
        static string SharedPrefabs => PB.Shared + "/Prefabs";

        [MenuItem("Tools/OramaVR Procedures/Build Level 1")]
        public static void BuildAllMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        /// <summary>Builds every Level 1 procedure. Unsaved changes in the open scene are discarded.</summary>
        public static void BuildAll()
        {
            string previous = EditorSceneManager.GetActiveScene().path;
            EquipmentTrays.Use(EquipmentTrays.Counter);
            VaccineLabels.Apply();
            VaccineLayout.Apply();
            SkinSurface.Load(); // the patient's skin, for the skin-fitted cuff, tourniquet, dressings and plaster
            BuildShared();

            BuildVitalSigns();
            BuildIMInjection();
            BuildWoundDressing();
            BuildIVCannulation();
            BuildIVDripChange();
            AssetDatabase.SaveAssets();

            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            Debug.Log("OramaVR Procedures: Level 1 built (5 procedures).");
        }

        /// <summary>
        /// Re-fits the on-body props (cuff, tourniquet, dressings, plaster, oximeter) to the patient's skin inside the
        /// existing prefabs: only each prefab's Visual child, its collider size and (oximeter) its pose change, so the
        /// MAGES steps that reference the prefabs stay valid. No scenegraph is rebuilt, so no MAGES login is needed.
        /// Keep the visuals in step with the Build* methods below.
        /// </summary>
        [MenuItem("Tools/OramaVR Procedures/Refresh Level 1 on-body props")]
        public static void RefreshOnBodyProps()
        {
            string previous = EditorSceneManager.GetActiveScene().path;
            SkinSurface.Load();
            int n = 0;
            void Refit(string folder, string name, Action<Transform> visual, Vector3? pos = null, Quaternion? rot = null)
            {
                string path = PB.Gen + "/" + folder + "/Prefabs/" + name + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { Debug.LogWarning("Refit: missing " + path); return; }
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (pos.HasValue) root.transform.position = pos.Value;
                    if (rot.HasValue) root.transform.rotation = rot.Value;
                    var vis = root.transform.Find("Visual");
                    if (vis == null) { Debug.LogWarning("Refit: no Visual in " + path); return; }
                    for (int i = vis.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(vis.GetChild(i).gameObject);
                    visual(vis);
                    var b = PB.LocalBounds(root.transform, vis);
                    var targetCol = root.transform.Find("Collider");
                    if (targetCol != null && targetCol.TryGetComponent<BoxCollider>(out var tb)) { tb.center = b.center; tb.size = b.size + Vector3.one * 0.015f; }
                    var grabCol = root.transform.Find("Colliders");
                    if (grabCol != null && grabCol.TryGetComponent<BoxCollider>(out var gb)) { gb.center = b.center; gb.size = Props.GrabSize(b.size); }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    n++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }

            // Vital signs: cuff and oximeter.
            string vs = PB.Gen + "/L1_VitalSigns/Prefabs";
            Action<Transform> cuff = t => SkinBandVisual(t, vs + "/Meshes/BPCuff.asset", 0.11f, 0.0015f, 0.009f, Navy, UpperArmRadius + 0.006f);
            foreach (var p in new[] { "BPCuffTarget", "BPCuffOn", "BPCuffRemovable" }) Refit("L1_VitalSigns", p, cuff);
            var fingerRot = Quaternion.LookRotation(FingerDir, FingerNail);
            foreach (var p in new[] { "PulseOximeterTarget", "PulseOximeterOn", "PulseOximeterRemovable" })
                Refit("L1_VitalSigns", p, OximeterVisual, OximeterPos, fingerRot);

            // IM injection: plaster on the deltoid.
            string im = PB.Gen + "/L1_IMInjection/Prefabs";
            Action<Transform> plaster = t =>
            {
                SkinPatchVisual(t, im + "/Meshes/PlasterStrip.asset", 0.016f, 0.012f, 0.0010f, PB.Mat("PlasterTan", new Color(0.86f, 0.7f, 0.56f), 0.3f), 14, 6, null, 0.035f);
                SkinPatchVisual(t, im + "/Meshes/PlasterPad.asset", 0.008f, 0.0075f, 0.0024f, Gauze, 6, 6, null, 0.035f);
            };
            foreach (var p in new[] { "PlasterTarget", "PlasterOn" }) Refit("L1_IMInjection", p, plaster);

            // Wound dressing: old and new dressings on the forearm.
            string wd = PB.Gen + "/L1_WoundDressing/Prefabs";
            Action<Transform> soiled = t => SkinDressingVisual(t, wd, "OldDressing", 0.065f, 0.08f, null, soiled: true);
            Action<Transform> fresh = t => SkinDressingVisual(t, wd, "NewDressing", 0.065f, 0.08f);
            foreach (var p in new[] { "OldDressingOn", "OldDressingRemovable" }) Refit("L1_WoundDressing", p, soiled);
            foreach (var p in new[] { "NewDressingTarget", "NewDressingOn" }) Refit("L1_WoundDressing", p, fresh);

            // IV cannulation: tourniquet and the dressing over the cannula hub.
            string iv = PB.Gen + "/L1_IVCannulation/Prefabs";
            Action<Transform> band = t => SkinBandVisual(t, iv + "/Meshes/Tourniquet.asset", 0.025f, 0.0008f, 0.003f, Skin, TourniquetRadius);
            foreach (var p in new[] { "TourniquetTarget", "TourniquetOn", "TourniquetRemovable" }) Refit("L1_IVCannulation", p, band);
            Action<Transform> ivDressing = t => SkinDressingVisual(t, iv, "IVDressing", 0.055f, 0.06f, HubBump, pad: false);
            foreach (var p in new[] { "IVDressingTarget", "IVDressingOn" }) Refit("L1_IVCannulation", p, ivDressing);

            // The wound in the Wound Dressing scene itself (a scene object, not a prefab).
            var woundScene = EditorSceneManager.OpenScene(PB.Gen + "/L1_WoundDressing/WoundDressing.unity", OpenSceneMode.Single);
            var wound = GameObject.Find("ForearmWound");
            if (wound != null)
            {
                for (int i = wound.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(wound.transform.GetChild(i).gameObject);
                WoundVisual(wound.transform, wd);
                EditorSceneManager.MarkSceneDirty(woundScene);
                EditorSceneManager.SaveScene(woundScene);
                n++;
            }

            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            Debug.Log("OramaVR Procedures: " + n + " Level 1 on-body props re-fitted to the skin.");
        }

        /// <summary>The healing wound on the forearm: a thin line lying in the skin, under any dressing.</summary>
        static void WoundVisual(Transform t, string dir) =>
            SkinPatchVisual(t, dir + "/Meshes/ForearmWound.asset", 0.0025f, 0.0175f, 0.0004f, Wound, 2, 10, null, 0.024f);

        /// <summary>The IV dressing tents over the cannula hub (local Z runs along the cannula).</summary>
        static float HubBump(float x, float z)
        {
            float k = 1f - (x * x) / (0.014f * 0.014f) - (z * z) / (0.024f * 0.024f);
            return k > 0f ? 0.013f * Mathf.SmoothStep(0f, 1f, k) : 0f;
        }

        /// <summary>Pulse oximeter: two jaws round the finger (local Z along the finger), hinge at the tip end, display on top.</summary>
        static void OximeterVisual(Transform t)
        {
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.0155f, 0), Vector3.zero, new Vector3(0.026f, 0.011f, 0.032f), Grey);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, -0.0145f, 0), Vector3.zero, new Vector3(0.024f, 0.009f, 0.03f), Grey);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0, 0.017f), Vector3.zero, new Vector3(0.02f, 0.036f, 0.005f), Grey);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.0215f, 0.002f), Vector3.zero, new Vector3(0.014f, 0.0015f, 0.016f), Led);
        }

        internal static void BuildShared()
        {
            PB.EnsureFolder(SharedPrefabs);
            sanitizer = Props.CopyAt(SharedPrefabs, "HandSanitizer", VP + "Alcohol_Spray/Alcohol_Spray.prefab",
                EquipmentTrays.SanitizerPos, Quaternion.identity);
            bin = PB.Load<GameObject>(VP + "BinArea/BinArea.prefab");
            // Box of clean examination gloves on the counter (IM injection, IV cannulation, dressing, drip change).
            gloveBox = Props.Grabbable(SharedPrefabs, "ExamGloveBox", TplSmall, EquipmentTrays.Counter.Gloves + new Vector3(0, 0.035f, 0), Quaternion.identity, t =>
            {
                PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.12f, 0.065f, 0.22f), White, "Box");
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.0326f, 0), Vector3.zero, new Vector3(0.07f, 0.001f, 0.12f), PB.Mat("GloveBlue", new Color(0.35f, 0.55f, 0.9f), 0.4f), "Opening");
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.036f, 0.01f), new Vector3(0, 20f, 0), new Vector3(0.04f, 0.008f, 0.06f), PB.Mat("GloveBlue", new Color(0.35f, 0.55f, 0.9f), 0.4f), "GloveCuff");
            }, 0.1f);
            // Material for RubHook's wipe spots, in Resources so it is included in player builds.
            PB.EnsureFolder(PB.Root + "/Runtime/Resources");
            const string spotPath = PB.Root + "/Runtime/Resources/OramaVRRubSpot.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(spotPath) == null)
            {
                var spot = PB.Mat("OramaVRRubSpot", new Color(1f, 0.82f, 0.2f), 0.3f, 0f, new Color(1f, 0.7f, 0.1f) * 1.2f);
                AssetDatabase.MoveAsset(AssetDatabase.GetAssetPath(spot), spotPath);
            }
            sharpsZone = Props.Zone(SharedPrefabs, "SharpsZone", SharpsPos + new Vector3(0, 0.22f, 0), Quaternion.identity, new Vector3(0.16f, 0.12f, 0.15f), ring: false);
        }

        internal static void HandHygiene(ProcedureBuilder b)
        {
            // Alcohol hand rub (WHO): pick up the bottle, spray once into the palm, put it down, rub the hands
            // together until the counter reaches 100 % (HandRubHook completes the step; presses never do).
            var a = b.Activate("Perform hand hygiene", sanitizer, 1000, "Hand rub - pick up, spray once into your palm, then rub hands together");
            b.Script<HandRubHook>(a);
            b.Describe(a, "Dispense alcohol hand rub into a cupped palm and rub all surfaces of both hands until dry (20-30 s).");
        }



        // ------------------------------------------------------------------ materials

        static Material Skin => PB.Mat("Tourniquet", new Color(0.16f, 0.42f, 0.86f), 0.55f);
        internal static Material Steel => PB.Mat("Steel", new Color(0.82f, 0.84f, 0.86f), 0.9f, 1f);
        internal static Material White => PB.Mat("PlasticWhite", new Color(0.95f, 0.95f, 0.95f), 0.4f);
        internal static Material Gauze => PB.Mat("Gauze", new Color(0.97f, 0.97f, 0.93f), 0.05f);
        internal static Material Film => PB.Mat("DressingFilm", new Color(0.88f, 0.93f, 0.97f), 0.75f);
        static Material Pink => PB.Mat("CannulaPink", new Color(0.93f, 0.38f, 0.62f), 0.5f);
        internal static Material Clear => PB.Mat("ClearPlastic", new Color(0.8f, 0.88f, 0.92f), 0.85f);
        static Material Navy => PB.Mat("CuffNavy", new Color(0.12f, 0.16f, 0.32f), 0.3f);
        internal static Material Black => PB.Mat("RubberBlack", new Color(0.06f, 0.06f, 0.07f), 0.45f);
        internal static Material Grey => PB.Mat("DeviceGrey", new Color(0.55f, 0.58f, 0.62f), 0.5f);
        internal static Material Red => PB.Mat("SharpsRed", new Color(0.78f, 0.1f, 0.1f), 0.45f);
        internal static Material Yellow => PB.Mat("SharpsLid", new Color(0.95f, 0.8f, 0.15f), 0.45f);
        static Material Led => PB.Mat("LedRed", new Color(1f, 0.15f, 0.1f), 0.5f, 0f, new Color(2f, 0.2f, 0.1f));
        internal static Material Fluid => PB.Mat("SalineBag", new Color(0.86f, 0.92f, 0.96f), 0.8f);
        internal static Material Wound => PB.Mat("WoundRed", new Color(0.62f, 0.12f, 0.12f), 0.65f);
        static Material Screen => PB.Mat("ScreenBlack", new Color(0.02f, 0.03f, 0.04f), 0.8f);

        // ------------------------------------------------------------------ geometry helpers

        /// <summary>A ring of boxes around the local X axis (cuff, tourniquet band).</summary>
        static void Band(Transform parent, float radius, float width, float thickness, Material m, int segments = 16)
        {
            float seg = 2f * Mathf.PI * radius / segments * 1.08f;
            for (int i = 0; i < segments; i++)
            {
                float ang = 360f * i / segments;
                var rot = Quaternion.Euler(ang, 0, 0);
                var p = PB.Prim(PrimitiveType.Cube, parent, rot * new Vector3(0, radius, 0), Vector3.zero, new Vector3(width, thickness, seg), m);
                p.transform.localRotation = rot;
            }
        }

        // ------------------------------------------------------------------ skin-fitted visuals
        // The flat cubes and fixed-radius rings used before did not touch the round limb: dressings floated on one
        // side and sank on the other, the cuff stood off the arm with a gap all round. These build mesh assets that
        // follow the baked skin (SkinSurface.Load() must have run). They read the prefab root's pose from the
        // Visual transform, so they drop into Props.Placed / Target / Grabbable unchanged. Tray copies stay flat.

        /// <summary>
        /// A band around the limb: for each angle round the local X axis a ray is cast from the root (inside the
        /// limb) outwards; the band's inner face sits <paramref name="lift"/> off that skin point, the outer face
        /// <paramref name="thick"/> further out. Rims close both edges.
        /// </summary>
        static void SkinBandVisual(Transform t, string meshPath, float width, float lift, float thick, Material m,
            float fallbackRadius, int segments = 40, int rows = 5)
        {
            Vector3 c = t.position, axis = t.right;
            Vector3 u = t.up, w = t.forward;
            var inner = new Vector3[rows, segments];
            var outer = new Vector3[rows, segments];
            for (int r = 0; r < rows; r++)
            {
                float x = -width * 0.5f + width * r / (rows - 1);
                Vector3 origin = c + axis * x;
                for (int s = 0; s < segments; s++)
                {
                    float ang = 2f * Mathf.PI * s / segments;
                    Vector3 radial = (u * Mathf.Cos(ang) + w * Mathf.Sin(ang)).normalized;
                    Vector3 skin = SkinSurface.Loaded && SkinSurface.Raycast(origin, radial, 0.14f, out var hit, out _)
                        ? hit : origin + radial * fallbackRadius;
                    inner[r, s] = t.InverseTransformPoint(skin + radial * lift);
                    outer[r, s] = t.InverseTransformPoint(skin + radial * (lift + thick));
                }
            }

            // Smooth the radius along the band so a crease or a single bad hit does not dent it.
            for (int r = 0; r < rows; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = (s + segments - 1) % segments, b = (s + 1) % segments;
                Vector3 avgIn = (inner[r, a] + inner[r, s] * 2f + inner[r, b]) * 0.25f;
                Vector3 avgOut = (outer[r, a] + outer[r, s] * 2f + outer[r, b]) * 0.25f;
                inner[r, s] = avgIn;
                outer[r, s] = avgOut;
            }

            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
            {
                int i = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            for (int r = 0; r < rows - 1; r++)
            for (int s = 0; s < segments; s++)
            {
                int n = (s + 1) % segments;
                Quad(outer[r, s], outer[r, n], outer[r + 1, n], outer[r + 1, s]); // outside, facing out
                Quad(inner[r, s], inner[r + 1, s], inner[r + 1, n], inner[r, n]); // inside, facing the skin
            }

            for (int s = 0; s < segments; s++)
            {
                int n = (s + 1) % segments, last = rows - 1;
                Quad(inner[0, s], inner[0, n], outer[0, n], outer[0, s]);             // rim at -X
                Quad(inner[last, s], outer[last, s], outer[last, n], inner[last, n]); // rim at +X
            }

            SaveSkinMesh(t, meshPath, verts, tris, m);
        }

        /// <summary>
        /// A patch lying on the skin (dressing film, gauze pad, plaster): a grid in the root's XZ plane cast down
        /// (-Y of the root) onto the skin, <paramref name="lift"/> off it; two-sided. <paramref name="bump"/> raises
        /// points (metres) to cover something on the skin, such as the cannula hub.
        /// </summary>
        static void SkinPatchVisual(Transform t, string meshPath, float halfX, float halfZ, float lift, Material m,
            int nx = 12, int nz = 12, Func<float, float, float> bump = null, float wrapRadius = 0f)
        {
            Vector3 down = -t.up;
            int w = nx + 1, h = nz + 1;
            var pts = new Vector3[w * h];

            // Wrap mode (patches on a limb; local Z runs along the limb): rays go out from a point inside the limb at
            // an angle round the limb axis, so local X is arc length round the limb. Casting straight down slid off
            // the sides of the arm and left flaps hanging in the air.
            Vector3 axisPoint = Vector3.zero;
            bool wrap = false;
            if (wrapRadius > 0f && SkinSurface.Loaded && SkinSurface.Raycast(t.position - down * 0.05f, down, 0.12f, out var top, out _))
            {
                wrap = true;
                axisPoint = top + down * wrapRadius;
            }

            for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
            {
                float x = -halfX + 2f * halfX * i / nx, z = -halfZ + 2f * halfZ * j / nz;
                float l = lift + (bump != null ? bump(x, z) : 0f);
                Vector3 world;
                if (wrap)
                {
                    Vector3 dir = Quaternion.AngleAxis(-x / wrapRadius * Mathf.Rad2Deg, t.forward) * t.up;
                    Vector3 origin = axisPoint + t.forward * z;
                    // Lift along the ray (outwards): Raycast turns its normal back towards the ray origin, i.e. inwards here.
                    world = SkinSurface.Raycast(origin, dir, 0.1f, out var hit, out _) ? hit + dir * l : origin + dir * (wrapRadius + l);
                }
                else
                {
                    Vector3 guess = t.TransformPoint(new Vector3(x, 0f, z));
                    world = SkinSurface.Loaded && SkinSurface.Raycast(guess - down * 0.05f, down, 0.12f, out var hit, out var nrm)
                        ? hit + nrm * l : guess;
                }

                pts[i * h + j] = t.InverseTransformPoint(world);
            }

            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int side = 0; side < 2; side++)
                foreach (var p in pts) verts.Add(p + (side == 0 ? Vector3.zero : t.InverseTransformDirection(down) * 0.0006f));
            int off = pts.Length;
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                int v00 = i * h + j, v10 = (i + 1) * h + j, v01 = i * h + j + 1, v11 = (i + 1) * h + j + 1;
                tris.AddRange(new[] { v00, v01, v11, v00, v11, v10 });
                tris.AddRange(new[] { off + v00, off + v11, off + v01, off + v00, off + v10, off + v11 });
            }

            SaveSkinMesh(t, meshPath, verts, tris, m);
        }

        static void SaveSkinMesh(Transform t, string path, List<Vector3> verts, List<int> tris, Material m)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.Clear();
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (create)
            {
                PB.EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
                AssetDatabase.CreateAsset(mesh, path);
            }
            else EditorUtility.SetDirty(mesh);

            var go = new GameObject(mesh.name);
            go.transform.SetParent(t, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>Dressing on the skin: transparent film with a gauze pad, both following the limb.</summary>
        static void SkinDressingVisual(Transform t, string dir, string name, float w, float l, Func<float, float, float> bump = null, bool soiled = false, float wrapRadius = 0.024f, bool pad = true)
        {
            SkinPatchVisual(t, dir + "/Meshes/" + name + "Film.asset", w * 0.5f, l * 0.5f, 0.0012f, Film, 12, 14, bump, wrapRadius);
            if (pad) SkinPatchVisual(t, dir + "/Meshes/" + name + "Pad.asset", w * 0.225f, l * 0.225f, 0.0028f, Gauze, 6, 6, bump, wrapRadius);
            if (soiled)
                SkinPatchVisual(t, dir + "/Meshes/" + name + "Exudate.asset", 0.009f, 0.013f, 0.0034f, PB.Mat("Exudate", new Color(0.75f, 0.62f, 0.4f), 0.2f), 4, 4, bump, wrapRadius);
        }

        static Quaternion ArmRotation => Quaternion.LookRotation(Vector3.up, ArmAxis) * Quaternion.Euler(0, 0, 0);

        /// <summary>Rotation whose local X runs along the arm (for Band visuals).</summary>
        static Quaternion AlongArm => Quaternion.FromToRotation(Vector3.right, UpperArmAxis);

        /// <summary>Tray slot (see <see cref="EquipmentTrays.Slot"/>).</summary>
        internal static Vector3 Tray(int tray, float col, float row, float height) => EquipmentTrays.Slot(tray, col, row, height);

        /// <summary>Cannula with its tip at local +Z.</summary>
        static void CannulaVisual(Transform t, bool needle, bool catheter)
        {
            if (needle)
            {
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.032f), new Vector3(90, 0, 0), new Vector3(0.0013f, 0.022f, 0.0013f), Steel);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.032f), new Vector3(90, 0, 0), new Vector3(0.008f, 0.02f, 0.008f), White);          // stylet grip
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.008f), new Vector3(90, 0, 0), new Vector3(0.006f, 0.006f, 0.006f), Clear);         // flashback chamber
            }
            if (catheter)
            {
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.026f), new Vector3(90, 0, 0), new Vector3(0.0022f, 0.018f, 0.0022f), Clear);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.003f), new Vector3(90, 0, 0), new Vector3(0.0085f, 0.006f, 0.0085f), Pink);       // hub
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0, 0.004f), Vector3.zero, new Vector3(0.022f, 0.0015f, 0.008f), Pink);                      // wings
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.006f, 0.001f), Vector3.zero, new Vector3(0.006f, 0.004f, 0.006f), White);                 // injection port
            }
        }

        internal static void SwabVisual(Transform t)
        {
            PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.045f, 0.002f, 0.045f), PB.Mat("SwabPacket", new Color(0.2f, 0.45f, 0.85f), 0.6f));
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.002f, 0), Vector3.zero, new Vector3(0.03f, 0.003f, 0.03f), Gauze);
        }

        internal static void DressingVisual(Transform t, float w = 0.06f, float l = 0.07f)
        {
            PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(w, 0.0012f, l), Film);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.0008f, 0), Vector3.zero, new Vector3(w * 0.45f, 0.0016f, l * 0.45f), Gauze);
        }

        /// <summary>Pose for a flat item lying on the counter.</summary>
        static Vector3 OnCounter(float x, float z, float height) => new Vector3(x, CounterY + height * 0.5f + 0.002f, z);

        // ================================================================== 1. VITAL SIGNS

        static void BuildVitalSigns()
        {
            var b = new ProcedureBuilder("L1_VitalSigns", "VitalSigns", "VitalSignsScenegraph");
            string d = b.PrefabDir;

            // Pulse oximeter: clip on the right index finger.
            Action<Transform> oxi = OximeterVisual;
            var fingerRot = Quaternion.LookRotation(FingerDir, FingerNail);
            var oximeter = Props.Grabbable(d, "PulseOximeter", TplSmall, Tray(0, 0, 0, 0.04f), Quaternion.identity, oxi);
            var oximeterTarget = Props.Target(d, "PulseOximeterTarget", OximeterPos, fingerRot, oxi);
            var oximeterOn = Props.Placed(d, "PulseOximeterOn", OximeterPos, fingerRot, oxi);
            var oximeterRemove = Props.Grabbable(d, "PulseOximeterRemovable", TplSmall, OximeterPos, fingerRot, oxi);
            Props.Rest(oximeterRemove, Tray(0, 0, 0, 0.04f), Quaternion.identity);   // back onto the tray when let go

            // Blood-pressure cuff around the upper arm + inflation bulb.
            // Wrapped snugly round the real upper arm (cast onto the skin), 11 cm wide, about 2.5 cm above the elbow crease.
            Action<Transform> cuff = t => SkinBandVisual(t, d + "/Meshes/BPCuff.asset", 0.11f, 0.0015f, 0.009f, Navy, UpperArmRadius + 0.006f);
            Action<Transform> cuffFolded = t =>
            {
                PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.14f, 0.025f, 0.12f), Navy);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0.09f, 0, 0), new Vector3(0, 0, 90), new Vector3(0.006f, 0.04f, 0.006f), Black);
            };
            var cuffTool = Props.Grabbable(d, "BPCuff", TplBottle, Tray(1, 0.5f, 0.5f, 0.025f), Quaternion.identity, cuffFolded, 0.3f);
            var cuffTarget = Props.Target(d, "BPCuffTarget", UpperArmCenter, AlongArm, cuff);
            var cuffOn = Props.Placed(d, "BPCuffOn", UpperArmCenter, AlongArm, cuff);
            var cuffRemove = Props.Grabbable(d, "BPCuffRemovable", TplBottle, UpperArmCenter, AlongArm, cuff, 0.3f);
            Props.Rest(cuffRemove, Tray(1, 0.5f, 0.5f, 0.06f), Quaternion.identity);
            Action<Transform> bulbV = t =>
            {
                PB.Prim(PrimitiveType.Sphere, t, Vector3.zero, Vector3.zero, new Vector3(0.05f, 0.05f, 0.075f), Black);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.05f), new Vector3(90, 0, 0), new Vector3(0.012f, 0.012f, 0.012f), Steel);
            };
            // Resting on the mattress beside the arm (mattress top is about 0.86 m here).
            var bulb = Props.Grabbable(d, "InflationBulb", TplBottle, new Vector3(-3.47f, 0.89f, 0.68f), Quaternion.Euler(0, 90, 0), bulbV, 0.1f);
            // The release valve is its own small knob at the end of the bulb (MAGES cannot run two press steps in a
            // row on an object that is still held). The bulb stays where it is; the knob sits on its valve stem.
            var bulbValve = Props.Grabbable(d, "BulbReleaseValve", TplSmall, new Vector3(-3.47f, 0.89f, 0.68f) + Quaternion.Euler(0, 90, 0) * new Vector3(0, 0, 0.062f),
                Quaternion.Euler(0, 90, 0), t =>
                {
                    PB.Prim(PrimitiveType.Cylinder, t, Vector3.zero, new Vector3(90, 0, 0), new Vector3(0.016f, 0.005f, 0.016f), Steel);
                    PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.006f), new Vector3(90, 0, 0), new Vector3(0.012f, 0.002f, 0.012f), Led);
                }, 0.02f);

            // Temporal-artery thermometer: a rounded wand held like a pen, sensor head on the pointing end (+Z,
            // like the syringes' needle; the pen-grip pose turns it to the front), screen and button on top.
            // (Was an upright box, which the pen grip held sideways.)
            Action<Transform> thermo = t =>
            {
                PB.Prim(PrimitiveType.Capsule, t, new Vector3(0, 0, 0), new Vector3(90, 0, 0), new Vector3(0.024f, 0.06f, 0.02f), White, "Body");
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.066f), new Vector3(90, 0, 0), new Vector3(0.018f, 0.006f, 0.018f), Grey, "SensorHead");
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.073f), new Vector3(90, 0, 0), new Vector3(0.011f, 0.0015f, 0.011f), Black, "SensorLens");
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.0105f, -0.018f), Vector3.zero, new Vector3(0.013f, 0.002f, 0.03f), Screen, "Screen");
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.011f, 0.02f), Vector3.zero, new Vector3(0.008f, 0.0015f, 0.008f), Grey, "Button");
            };
            var thermometer = Props.Grabbable(d, "Thermometer", TplPen, Tray(0, 1, 0.5f, 0.013f), Quaternion.Euler(0, 90, 0), thermo);
            var foreheadZone = Props.Zone(d, "ForeheadZone", Forehead + new Vector3(0, 0.03f, 0), Quaternion.identity, new Vector3(0.06f, 0.06f, 0.06f));

            // Stethoscope: chest piece flat on the inner elbow (brachial artery), tubing trailing.
            Action<Transform> steth = t =>
            {
                PB.Prim(PrimitiveType.Cylinder, t, Vector3.zero, Vector3.zero, new Vector3(0.036f, 0.005f, 0.036f), Steel);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.007f, 0), Vector3.zero, new Vector3(0.012f, 0.004f, 0.012f), Steel);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0.03f, 0.009f, 0), new Vector3(0, 0, 80), new Vector3(0.006f, 0.025f, 0.006f), Black);
            };
            var stethoscope = Props.Grabbable(d, "Stethoscope", TplSmall, Tray(0, 0, 1.6f, 0.012f), Quaternion.identity, steth);
            var stethTarget = Props.Target(d, "StethoscopeTarget", ElbowCrease + new Vector3(0, 0.004f, 0), Quaternion.identity, steth);
            var stethOn = Props.Placed(d, "StethoscopeOn", ElbowCrease + new Vector3(0, 0.004f, 0), Quaternion.identity, steth);
            var stethRemove = Props.Grabbable(d, "StethoscopeRemovable", TplSmall, ElbowCrease + new Vector3(0, 0.004f, 0), Quaternion.identity, steth);
            Props.Rest(stethRemove, Tray(0, 0, 1.6f, 0.012f), Quaternion.identity);

            b.Start();
            b.Question("Identify the patient", "Before measuring vital signs, what must you do first?",
                new[] { "Confirm the patient's identity and explain the procedure", "Copy the previous readings onto the new chart first", "Ask the patient to stand so the pressure is accurate", "Take the temperature first, as it takes the longest" }, 0);
            HandHygiene(b);
            var s1 = b.Insert("Attach the pulse oximeter", oximeter, oximeterTarget, oximeterOn, "PulseOximeterOn");
            b.Describe(s1, "Clip the pulse oximeter onto the patient's right index finger.");
            b.SetLabel(s1, "Pulse oximeter - clip onto the right index finger");
            b.Script<VitalsSpO2Hook>(s1);
            var s2 = b.Insert("Wrap the blood pressure cuff", cuffTool, cuffTarget, cuffOn, "BPCuffOn");
            b.Describe(s2, "Wrap the cuff around the upper arm, about 2-3 cm above the elbow crease.");
            b.SetLabel(s2, "BP cuff - wrap around the upper arm");
            var s2b = b.Insert("Place the stethoscope", stethoscope, stethTarget, stethOn, "StethoscopeOn");
            b.Describe(s2b, "Place the chest piece over the brachial artery on the inner elbow, below the cuff.");
            b.SetLabel(s2b, "Stethoscope - place on the inner elbow, below the cuff");
            var inflate = b.Activate("Inflate the cuff", bulb, 5, "Inflation bulb - squeeze 5 times");
            // Once squeezed and let go, the bulb is scenery: it no longer blocks the hand from the valve knob.
            b.Script<RetireHook>(inflate);
            var s3 = b.Activate("Release the valve", bulbValve, 1, "Bulb valve - press once to release slowly and listen", fixedInPlace: true);
            b.Describe(s3, "Open the valve slowly; the first and last sounds you hear are the systolic and diastolic pressures.");
            b.Script<VitalsBPHook>(s3);
            var s3b = b.Remove("Remove the stethoscope", stethRemove, "Stethoscope - lift off the inner elbow", 0.06f, "StethoscopeOn");
            b.Describe(s3b, "Lift the chest piece off the arm; it goes back on the tray.");
            b.Question("Count the respirations", "You count 9 breaths in 30 seconds while the patient is unaware. What is the respiratory rate?",
                new[] { "18 breaths/min", "9 breaths/min", "27 breaths/min", "36 breaths/min" }, 0);
            var s4 = b.Hold("Measure the temperature", thermometer, foreheadZone, 2f, false, "Thermometer - hold on the centre of the forehead",
                "Hold the thermometer against the centre of the forehead until it reads.");
            b.Script<VitalsTempHook>(s4);
            b.Remove("Remove the blood pressure cuff", cuffRemove, "BP cuff - pull off the arm", 0.10f, "BPCuffOn");
            b.Remove("Remove the pulse oximeter", oximeterRemove, "Pulse oximeter - slide off the finger", 0.06f, "PulseOximeterOn");
            b.Question("Interpret the vital signs",
                "Readings: SpO2 97 %, HR 88 bpm, RR 18/min, BP 152/96 mmHg, Temp 37.1 °C. Which finding is abnormal?",
                new[] { "Blood pressure (hypertension)", "Oxygen saturation (hypoxia)", "Heart rate (tachycardia)", "Temperature (fever)" }, 0);
            b.HandHygieneAfter(sanitizer, gloved: false);
            b.End();
            b.Finish(_ =>
            {
                AddSharps();
                AddVitalsMonitor();
                EquipmentTrays.Build(new[] { sanitizer, oximeter, cuffTool, thermometer, stethoscope });
            });
        }

        // ================================================================== 2. IM INJECTION WITH VIAL PREPARATION

        static void BuildIMInjection()
        {
            var b = new ProcedureBuilder("L1_IMInjection", "IMInjection", "IMInjectionScenegraph");
            string d = b.PrefabDir;

            // Vial stands on the counter (static scene prop). Its pivot is 2.5 cm above its base, top 4.3 cm above pivot.
            var vialSlot = Tray(0, 1, 0, 0f);
            var vialPivot = new Vector3(vialSlot.x, EquipmentTrays.FloorY + 0.025f, vialSlot.z);
            var vialTop = vialPivot + new Vector3(0, 0.043f, 0);

            Action<Transform> swabV = SwabVisual;
            var swab = Props.Grabbable(d, "AlcoholSwab", TplSmall, Tray(0, 0, 0, 0.004f), Quaternion.identity, swabV);
            var vialZone = Props.Zone(d, "VialTopZone", vialTop + new Vector3(0, 0.02f, 0), Quaternion.identity, new Vector3(0.05f, 0.04f, 0.05f), ring: false);
            var deltoidZone = Props.Zone(d, "DeltoidZone", new Vector3(-3.60f, 1.065f, 0.80f), Quaternion.identity, new Vector3(0.07f, 0.05f, 0.07f));

            // Syringe into the vial: needle (local -Z) pointing straight down, tip 1 cm inside the stopper.
            var syringeSrc = PB.Load<GameObject>(VP + "Syringe/SyringeInteractable.prefab");
            var downRot = Quaternion.LookRotation(Vector3.up, Vector3.forward);   // local -Z = down
            var inVialPos = vialTop + Vector3.up * (0.108f - 0.01f);
            var syringeForVial = Props.CopyAt(d, "SyringeForVial", VP + "Syringe/SyringeInteractable.prefab", Tray(0, 1, 1.25f, 0f) - new Vector3(0, 0.006f, 0), Quaternion.identity);
            Action<Transform> syringeModel = t =>
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(syringeSrc);
                PrefabUtility.UnpackPrefabInstance(g, PrefabUnpackMode.Completely, UnityEditor.InteractionMode.AutomatedAction);
                StripInteraction(g);
                foreach (var c in g.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                g.transform.SetParent(t, false);
                g.transform.localPosition = Vector3.zero;
                g.transform.localRotation = Quaternion.identity;
            };
            var syringeInVialTarget = Props.Target(d, "SyringeInVialTarget", inVialPos, downRot, syringeModel);
            // Stays in the vial until the trainee draws up and pulls it out (no gap between the two steps).
            var syringeInVialPlaced = Props.Placed(d, "SyringeInVialPlaced", inVialPos, downRot, syringeModel);
            // The same syringe is then used for the injection: it rests in the tray between the two.
            var syringeInVial = Props.CopyAt(d, "SyringeInVialRemovable", VP + "Syringe/SyringeInteractable.prefab", inVialPos, downRot);
            Props.Rest(syringeInVial, Tray(0, 1, 1.25f, 0f) - new Vector3(0, 0.006f, 0), Quaternion.identity);

            var vaccineFinal = PB.Load<GameObject>(VP + "Syringe/SyringeFinal.prefab");
            var administer = PB.Load<GameObject>(VP + "Syringe/SyringeAdminister.prefab");

            // After the injection: gauze pressure, then a plaster over the site.
            Action<Transform> gauzeV = t => PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.04f, 0.006f, 0.04f), Gauze);
            var gauze = Props.Grabbable(d, "DryGauze", TplSmall, Tray(0, 0, 1, 0.006f), Quaternion.identity, gauzeV);
            Action<Transform> plasterV = t =>
            {
                PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.07f, 0.0012f, 0.025f), PB.Mat("PlasterTan", new Color(0.86f, 0.7f, 0.56f), 0.3f));
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.0008f, 0), Vector3.zero, new Vector3(0.022f, 0.0014f, 0.02f), Gauze);
            };
            // On the arm the plaster follows the curve of the deltoid (the tray copy stays flat).
            Action<Transform> plasterOnSkin = t =>
            {
                SkinPatchVisual(t, d + "/Meshes/PlasterStrip.asset", 0.016f, 0.012f, 0.0010f, PB.Mat("PlasterTan", new Color(0.86f, 0.7f, 0.56f), 0.3f), 14, 6, null, 0.035f);
                SkinPatchVisual(t, d + "/Meshes/PlasterPad.asset", 0.008f, 0.0075f, 0.0024f, Gauze, 6, 6, null, 0.035f);
            };
            var plaster = Props.Grabbable(d, "Plaster", TplSmall, Tray(0, 0, 2, 0.002f), Quaternion.identity, plasterV);
            var plasterTarget = Props.Target(d, "PlasterTarget", DeltoidSkin + new Vector3(0, 0.002f, 0), Quaternion.Euler(0, 90, 0), plasterOnSkin);
            var plasterOn = Props.Placed(d, "PlasterOn", DeltoidSkin + new Vector3(0, 0.002f, 0), Quaternion.Euler(0, 90, 0), plasterOnSkin);

            b.Start();
            b.Question("Check the medication order", "Before drawing up any medication you check the 'rights'. Which set is correct?",
                new[] { "Right patient, drug, dose, route and time", "Right ward, bed, nurse and prescriber", "Right drug, expiry date and storage", "Right patient, vial size and colour" }, 0);
            b.Question("Calculate the dose", "The order is 5 mg IM. The vial contains 10 mg/mL. How much do you draw up?",
                new[] { "0.5 mL", "5 mL", "1 mL", "0.05 mL" }, 0);
            HandHygiene(b);
            b.Gloves(gloveBox, sterile: false);
            b.Rub("Clean the vial stopper", swab, vialZone, "Alcohol swab - rub over the yellow spots on the stopper",
                "Wipe the rubber stopper of the vial with the alcohol swab.");
            b.Dispose("Discard the swab", swab, bin, "Used swab - drop in the bin");
            var s2 = b.Insert("Insert the needle into the vial", syringeForVial, syringeInVialTarget, syringeInVialPlaced, "SyringeInVialPlaced");
            b.Describe(s2, "Push the needle straight down through the centre of the rubber stopper.");
            b.SetLabel(s2, "Syringe - push the needle into the vial");
            var s2b = b.Remove("Draw up the dose and withdraw", syringeInVial, "Syringe - pull up out of the vial", 0.07f, "SyringeInVialPlaced");
            b.Describe(s2b, "Draw up 0.5 mL, expel any air, and lay the syringe back in the tray while you prepare the site.");
            b.Rub("Disinfect the injection site", swab, deltoidZone, "Alcohol swab - rub over every yellow spot on the shoulder",
                "Clean the deltoid site with a new swab in a circular motion, then let it dry.");
            b.Dispose("Discard the second swab", swab, bin, "Used swab - drop in the bin");
            var s4 = b.Insert("Inject into the deltoid", syringeInVial, vaccineFinal);
            b.Describe(s4, "Insert the needle into the deltoid muscle at 90 degrees.");
            b.SetLabel(s4, "Syringe - insert into the shoulder at 90 degrees");
            var s5 = b.Activate("Administer the medication", administer, 1, "Syringe - press to push the plunger", keepObject: true);
            b.Script<MAGES.ExampleScene.PreparationForSyringeActivate>(s5);
            b.Remove("Withdraw the needle", administer, "Syringe - pull straight out", 0.03f, keepObject: true, lockAxis: 5);
            var s6 = b.Dispose("Dispose of the syringe in the sharps bin", administer, sharpsZone, "Syringe - drop in the red sharps bin");
            b.Script<MAGES.ExampleScene.SetupSyringeDisposal>(s6);
            b.Hold("Apply pressure to the site", gauze, deltoidZone, 2f, false, "Gauze - hold on the injection site",
                "Press dry gauze on the site for a few seconds. Do not rub.");
            b.Dispose("Discard the gauze", gauze, bin, "Used gauze - drop in the bin");
            var s8 = b.Insert("Apply a plaster", plaster, plasterTarget, plasterOn, "PlasterOn");
            b.Describe(s8, "Cover the injection site with a plaster.");
            b.SetLabel(s8, "Plaster - stick over the injection site");
            b.Question("Injection technique", "At what angle should an intramuscular injection be given?",
                new[] { "90 degrees", "45 degrees", "15 degrees", "30 degrees" }, 0);
            b.HandHygieneAfter(sanitizer, gloved: true);
            b.End();
            b.Finish(_ =>
            {
                AddSharps();
                var vial = (GameObject)PrefabUtility.InstantiatePrefab(PB.Load<GameObject>(VP + "Medicine_Bottle/Medicine_Bottle.prefab"));
                PrefabUtility.UnpackPrefabInstance(vial, PrefabUnpackMode.Completely, UnityEditor.InteractionMode.AutomatedAction);
                StripInteraction(vial);
                vial.name = "MedicationVial";
                vial.transform.position = vialPivot;
                EquipmentTrays.Build(new[] { sanitizer, gloveBox, swab, syringeForVial, gauze, plaster });
            });
        }

        // ================================================================== 3. WOUND DRESSING

        static void BuildWoundDressing()
        {
            var b = new ProcedureBuilder("L1_WoundDressing", "WoundDressing", "WoundDressingScenegraph");
            string d = b.PrefabDir;
            var site = ForearmSite + new Vector3(0, 0.002f, 0);
            var siteRot = Quaternion.LookRotation(ArmAxis, Vector3.up);

            // Both dressings lie on the curved forearm (cast onto the skin); the tray copy of the new one stays flat.
            Action<Transform> soiled = t => SkinDressingVisual(t, d, "OldDressing", 0.065f, 0.08f, null, soiled: true);
            var oldOn = Props.Placed(d, "OldDressingOn", site, siteRot, soiled);
            var oldRemove = Props.Grabbable(d, "OldDressingRemovable", TplSmall, site, siteRot, soiled);
            Action<Transform> gauzeV = t => PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.04f, 0.006f, 0.04f), Gauze);
            var gauze = Props.Grabbable(d, "SalineGauze", TplSmall, Tray(0, 0, 0, 0.006f), Quaternion.identity, gauzeV);
            var dryGauze = Props.Grabbable(d, "DryGauze", TplSmall, Tray(0, 1, 0, 0.006f), Quaternion.identity, gauzeV);
            var woundZone = Props.Zone(d, "WoundZone", site + new Vector3(0, 0.015f, 0), Quaternion.identity, new Vector3(0.07f, 0.04f, 0.06f));
            Action<Transform> fresh = t => DressingVisual(t, 0.065f, 0.08f);
            Action<Transform> freshOnSkin = t => SkinDressingVisual(t, d, "NewDressing", 0.065f, 0.08f);
            var newDressing = Props.Grabbable(d, "NewDressing", TplSmall, Tray(0, 0, 1.4f, 0.002f), Quaternion.identity, fresh);
            var newTarget = Props.Target(d, "NewDressingTarget", site + new Vector3(0, 0.002f, 0), siteRot, freshOnSkin);
            var newOn = Props.Placed(d, "NewDressingOn", site + new Vector3(0, 0.002f, 0), siteRot, freshOnSkin);

            var start = b.Start();
            b.Spawn(start, "afterPerformSteps", oldOn, "OldDressingOn");
            b.Question("Assess before you start", "The patient has a clean surgical wound on the forearm. Which technique keeps it free of infection?",
                new[] { "Aseptic non-touch technique (ANTT)", "Full surgical scrub, gown and sterile gloves", "Clean technique, touching it with gloved fingers", "No special technique, as the wound is closed" }, 0);
            HandHygiene(b);
            b.Gloves(gloveBox, sterile: false);
            b.Remove("Remove the old dressing", oldRemove, "Old dressing - peel off towards the wound", 0.06f, "OldDressingOn", keepObject: true);
            b.Dispose("Dispose of the old dressing", oldRemove, bin, "Old dressing - drop in the bin");
            b.Question("Inspect the wound", "The wound edges are closed and pink, with no discharge and no swelling. How do you document it?",
                new[] { "Healing well, no signs of infection", "Superficial wound infection", "Wound dehiscence", "Hypergranulation tissue" }, 0);
            b.Rub("Clean the wound with saline", gauze, woundZone, "Saline gauze - wipe each yellow spot, centre outwards",
                "Clean from the wound centre outwards with saline-soaked gauze, one stroke per gauze.");
            b.Dispose("Dispose of the gauze", gauze, bin, "Used gauze - drop in the bin");
            b.Rub("Dry the wound", dryGauze, woundZone, "Dry gauze - pat each yellow spot dry",
                "Pat the skin around the wound dry with sterile gauze so the new dressing sticks.");
            b.Dispose("Dispose of the dry gauze", dryGauze, bin, "Used gauze - drop in the bin");
            var s2 = b.Insert("Apply the new dressing", newDressing, newTarget, newOn, "NewDressingOn");
            b.Describe(s2, "Place the sterile dressing centred over the wound without touching its pad.");
            b.SetLabel(s2, "Sterile dressing - place over the wound");
            b.Question("Signs of infection", "Which finding at a wound suggests infection and must be reported?",
                new[] { "Increasing redness, warmth, swelling and pus", "Dry edges with a thin scab forming on day 5", "Mild itching around the wound on day 7", "A little clear fluid on the dressing on day 1" }, 0);
            b.HandHygieneAfter(sanitizer, gloved: true);
            b.End();
            b.Finish(_ =>
            {
                var wound = new GameObject("ForearmWound");
                wound.transform.SetPositionAndRotation(ForearmSite + new Vector3(0, 0.0005f, 0), siteRot);
                WoundVisual(wound.transform, d);
                EquipmentTrays.Build(new[] { sanitizer, gloveBox, gauze, dryGauze, newDressing });
            });
        }

        // ================================================================== 4. PERIPHERAL IV CANNULATION

        static void BuildIVCannulation()
        {
            var b = new ProcedureBuilder("L1_IVCannulation", "IVCannulation", "IVCannulationScenegraph");
            string d = b.PrefabDir;

            // Tourniquet
            Action<Transform> strap = t => PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.30f, 0.003f, 0.025f), Skin);
            // Pulled snug round the real arm above the elbow (cast onto the skin).
            Action<Transform> band = t => SkinBandVisual(t, d + "/Meshes/Tourniquet.asset", 0.025f, 0.0008f, 0.003f, Skin, TourniquetRadius);
            var tourniquet = Props.Grabbable(d, "Tourniquet", TplSmall, Tray(1, 0.5f, 1, 0.003f), Quaternion.identity, strap);
            var tourniquetTarget = Props.Target(d, "TourniquetTarget", TourniquetCenter, AlongArm, band);
            var tourniquetOn = Props.Placed(d, "TourniquetOn", TourniquetCenter, AlongArm, band);
            var tourniquetRemove = Props.Grabbable(d, "TourniquetRemovable", TplSmall, TourniquetCenter, AlongArm, band);
            Props.Rest(tourniquetRemove, Tray(1, 0.5f, 1, 0.03f), Quaternion.identity);

            // Site prep
            Action<Transform> swabV = SwabVisual;
            var swab = Props.Grabbable(d, "AlcoholSwab", TplSmall, Tray(0, 0, 0, 0.004f), Quaternion.identity, swabV);
            var siteZone = Props.Zone(d, "CannulaSiteZone", ForearmSite + new Vector3(0, 0.015f, 0), Quaternion.identity, new Vector3(0.07f, 0.04f, 0.06f));

            // Cannula: enters the skin at 15 degrees, pointing towards the shoulder (along the vein).
            var dir = (ArmAxis + Vector3.down * Mathf.Tan(15f * Mathf.Deg2Rad)).normalized;
            var insertRot = Quaternion.LookRotation(dir, Vector3.up);
            var insertPos = ForearmSite + dir * 0.034f - dir * 0.043f;   // catheter enters the skin just ahead of the hub (BodyMarkerFit.ShiftIVCannula: +22 mm)
            var cannula = Props.Grabbable(d, "IVCannula", TplPen, Tray(0, 1, 0.3f, 0.01f), Quaternion.identity, t => CannulaVisual(t, true, true));
            var cannulaTarget = Props.Target(d, "IVCannulaTarget", insertPos, insertRot, t => CannulaVisual(t, true, true));
            var cannulaInSitu = Props.Placed(d, "CannulaInSitu", insertPos, insertRot, t => CannulaVisual(t, false, true));
            var needle = Props.Grabbable(d, "CannulaNeedle", TplPen, insertPos, insertRot, t => CannulaVisual(t, true, false));
            // The needle stays inside the catheter until the trainee withdraws it.
            var needleInSitu = Props.Placed(d, "NeedleInSitu", insertPos, insertRot, t => CannulaVisual(t, true, false));

            // Dressing over the hub
            var dressPos = insertPos + insertRot * new Vector3(0, 0.008f, 0.005f);
            var dressRot = Quaternion.LookRotation(ArmAxis, Vector3.up);
            Action<Transform> dressV = t => DressingVisual(t, 0.055f, 0.06f);
            // On the arm the film lies on the skin and tents over the cannula hub (local Z runs along the cannula).
            Action<Transform> dressOnSkin = t => SkinDressingVisual(t, d, "IVDressing", 0.055f, 0.06f, HubBump, pad: false);
            var dressing = Props.Grabbable(d, "IVDressing", TplSmall, Tray(0, 0, 1.4f, 0.002f), Quaternion.identity, dressV);
            var dressingTarget = Props.Target(d, "IVDressingTarget", dressPos, dressRot, dressOnSkin);
            var dressingOn = Props.Placed(d, "IVDressingOn", dressPos, dressRot, dressOnSkin);

            // Saline flush syringe: connects upright onto the cannula's injection port. Tip at local origin, body up (+Y).
            Action<Transform> flushV = t =>
            {
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.008f, 0), Vector3.zero, new Vector3(0.004f, 0.008f, 0.004f), Clear);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.05f, 0), Vector3.zero, new Vector3(0.014f, 0.035f, 0.014f), Clear);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.045f, 0), Vector3.zero, new Vector3(0.012f, 0.025f, 0.012f), Fluid);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.095f, 0), Vector3.zero, new Vector3(0.004f, 0.012f, 0.004f), White);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.108f, 0), Vector3.zero, new Vector3(0.016f, 0.0015f, 0.016f), White);
            };
            var portPos = insertPos + insertRot * new Vector3(0, 0.008f, 0.001f);
            var flush = Props.Grabbable(d, "SalineFlush", TplPen, Tray(0, 1, 1.5f, 0.016f), Quaternion.Euler(0, 0, 90), flushV);
            var portZone = Props.Zone(d, "CannulaPortZone", portPos + new Vector3(0, 0.03f, 0), Quaternion.identity, new Vector3(0.05f, 0.06f, 0.05f));

            b.Start();
            b.Question("Choose the site", "Which site is preferred for a routine peripheral IV cannula in an adult?",
                new[] { "A straight vein on the forearm", "A vein in the lower leg", "A vein over the wrist joint", "A vein in the antecubital fossa" }, 0);
            HandHygiene(b);
            b.Gloves(gloveBox, sterile: false);
            var s1 = b.Insert("Apply the tourniquet", tourniquet, tourniquetTarget, tourniquetOn, "TourniquetOn");
            b.Describe(s1, "Apply the tourniquet 7-10 cm above the insertion site.");
            b.SetLabel(s1, "Tourniquet - wrap around the upper arm");
            b.Rub("Disinfect the insertion site", swab, siteZone, "Alcohol swab - rub over every yellow spot on the forearm",
                "Clean the skin with the swab and let it dry. Do not touch the site again.");
            b.Dispose("Discard the swab", swab, bin, "Used swab - drop in the bin");
            var s3 = b.Insert("Insert the cannula", cannula, cannulaTarget, cannulaInSitu, "CannulaInSitu");
            b.Spawn(s3, "afterPerformSteps", needleInSitu, "NeedleInSitu");
            b.Describe(s3, "Bevel up, insert at 15-30 degrees along the vein until you see flashback, then advance the catheter.");
            b.SetLabel(s3, "IV cannula - insert into the vein at a shallow angle");
            b.Remove("Release the tourniquet", tourniquetRemove, "Tourniquet - pull off to release", 0.10f, "TourniquetOn");
            b.Remove("Withdraw the needle", needle, "Needle - pull back out of the catheter", 0.05f, "NeedleInSitu");
            b.Dispose("Dispose of the needle in the sharps bin", needle, sharpsZone, "Needle - drop in the red sharps bin");
            b.Hold("Flush the cannula", flush, portZone, 2f, true, "Saline flush - on the cannula port, hold the trigger to push slowly",
                "Connect the 10 mL saline flush to the port and push it in slowly while watching the site for swelling or pain.");
            b.Question("Check the flush", "While flushing, the skin around the site swells and the patient says it hurts. What does this mean?",
                new[] { "Infiltration - stop, remove the cannula and re-site it", "Phlebitis - slow the flush down and continue", "Vasovagal reaction - lay the patient flat", "Normal discomfort - keep flushing" }, 0);
            b.Dispose("Discard the flush syringe", flush, bin, "Flush syringe - drop in the bin");
            var s4 = b.Insert("Secure with a dressing", dressing, dressingTarget, dressingOn, "IVDressingOn");
            b.Describe(s4, "Cover the insertion site with the transparent dressing so it stays visible.");
            b.SetLabel(s4, "IV dressing - stick over the cannula");
            b.Question("Insertion angle", "At what angle is a peripheral IV cannula normally inserted?",
                new[] { "15-30 degrees", "45-60 degrees", "90 degrees", "Under 5 degrees" }, 0);
            b.HandHygieneAfter(sanitizer, gloved: true);
            b.End();
            b.Finish(_ =>
            {
                AddSharps();
                EquipmentTrays.Build(new[] { sanitizer, gloveBox, tourniquet, swab, cannula, flush, dressing });
            });
        }

        // ================================================================== 5. IV DRIP (FLUID BAG) CHANGE

        static void BuildIVDripChange()
        {
            var b = new ProcedureBuilder("L1_IVDripChange", "IVDripChange", "IVDripChangeScenegraph");
            string d = b.PrefabDir;

            // Bag hangs from the hook: bag body, port, drip chamber (with IVDrip droplet).
            Action<Transform> bagV(bool full) => t =>
            {
                float h = full ? 0.2f : 0.17f;
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, -0.02f - h * 0.5f, 0), Vector3.zero, new Vector3(0.12f, h, full ? 0.035f : 0.012f), Fluid);
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, -0.012f, 0), Vector3.zero, new Vector3(0.03f, 0.015f, 0.004f), White);   // hanger tab
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, -0.035f - h, 0), Vector3.zero, new Vector3(0.008f, 0.02f, 0.008f), White); // port
            };
            var hangRot = Quaternion.Euler(0, 90, 0);
            var oldBagOn = BagWithChamber(d, "OldBagOn", IvHook, hangRot, bagV(false), flowing: true);
            var oldBagRemove = Props.Grabbable(d, "OldBagRemovable", TplBottle, IvHook, hangRot, bagV(false), 0.1f);
            var newBag = Props.Grabbable(d, "NewSalineBag", TplBottle, Tray(1, 0.5f, 1, 0.035f), Quaternion.Euler(90, 0, 0), bagV(true), 0.5f);
            var newBagTarget = Props.Target(d, "NewBagTarget", IvHook, hangRot, bagV(true));
            var newBagOn = BagWithChamber(d, "NewBagOn", IvHook, hangRot, bagV(true), flowing: false);

            // Roller clamp sits on the tubing below the drip chamber.
            var clampPos = IvHook + new Vector3(0.0f, -0.62f, 0.03f);
            // One clamp on the tubing for both steps: RollerClampHook rolls its wheel down (closed) and up (open).
            Action<Transform> clampV(bool open) => t =>
            {
                PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.022f, 0.06f, 0.016f), White);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, open ? 0.018f : -0.018f, 0.009f), new Vector3(0, 0, 90), new Vector3(0.018f, 0.004f, 0.018f), Skin, "Wheel");
            };
            var clamp = Props.Grabbable(d, "RollerClamp", TplSmall, clampPos, Quaternion.identity, clampV(true));
            var clampOpened = Props.Placed(d, "RollerClampOpen", clampPos, Quaternion.identity, clampV(true));

            // Drip chamber (squeezed to prime) and the infusion label for the new bag.
            Action<Transform> chamberV = t => PB.Prim(PrimitiveType.Cylinder, t, Vector3.zero, Vector3.zero, new Vector3(0.02f, 0.031f, 0.02f), Clear);
            var chamber = Props.Grabbable(d, "DripChamberSqueeze", TplSmall, IvHook + new Vector3(0, -0.29f, 0), hangRot, chamberV);
            Action<Transform> stickerV = t =>
            {
                PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.06f, 0.04f, 0.0015f), White);
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.015f, 0.0005f), Vector3.zero, new Vector3(0.06f, 0.01f, 0.0015f), PB.Mat("LabelBlue", new Color(0.15f, 0.35f, 0.75f), 0.4f));
            };
            var stickerPose = IvHook + hangRot * new Vector3(0, -0.12f, 0.0185f);
            var sticker = Props.Grabbable(d, "BagLabel", TplSmall, Tray(0, 0, 0, 0.0015f), Quaternion.Euler(90, 0, 0), stickerV);
            var stickerTarget = Props.Target(d, "BagLabelTarget", stickerPose, hangRot, stickerV);
            var stickerOn = Props.Placed(d, "BagLabelOn", stickerPose, hangRot, stickerV);

            var start = b.Start();
            b.Spawn(start, "afterPerformSteps", oldBagOn, "OldBagOn");
            b.Spawn(start, "afterPerformSteps", clampOpened, "RollerClampOpen");
            b.Question("Check the prescription", "The current bag is almost empty. What do you check before hanging the new bag?",
                new[] { "Prescription, fluid, volume, expiry and patient ID", "Fluid type and volume only", "Expiry date and bag integrity only", "Patient ID and the old bag's label only" }, 0);
            HandHygiene(b);
            b.Gloves(gloveBox, sterile: false);
            var c1 = b.Activate("Close the roller clamp", clamp, 1, "Roller clamp - roll down to stop the flow", fixedInPlace: true);
            b.Destroy(c1, "beforeInitializeSteps", "RollerClampOpen");
            b.Script<RollerClampHook>(c1);
            b.Script<DripStopHook>(c1);
            b.Remove("Take down the empty bag", oldBagRemove, "Empty bag - lift off the hook", 0.10f, "OldBagOn", keepObject: true);
            b.Dispose("Dispose of the empty bag", oldBagRemove, bin, "Empty bag - drop in the bin");
            var h = b.Insert("Hang the new saline bag", newBag, newBagTarget, newBagOn, "NewBagOn");
            b.Describe(h, "Spike the new bag and hang it on the IV pole hook.");
            b.SetLabel(h, "Saline bag - hang on the IV pole hook");
            var ch = b.Activate("Fill the drip chamber", chamber, 2, "Drip chamber - squeeze twice", fixedInPlace: true);
            b.Describe(ch, "Squeeze the drip chamber until it is one-third to half full, so the drops can be counted.");
            var lb = b.Insert("Label the new bag", sticker, stickerTarget, stickerOn, "BagLabelOn");
            b.Describe(lb, "Stick the infusion label (date, time, your initials) on the front of the bag.");
            b.SetLabel(lb, "Infusion label - stick on the new bag");
            b.Question("Check the cannula site", "Before restarting the drip, the cannula site is swollen, cool and pale. What do you do?",
                new[] { "Keep it stopped, remove the cannula and report", "Open the clamp fully to clear the line", "Restart at a slower rate and recheck in an hour", "Apply a warm compress and restart the drip" }, 0);
            var c2 = b.Activate("Open the roller clamp", clamp, 1, "Roller clamp - roll up to start the drip", fixedInPlace: true);
            b.Script<RollerClampHook>(c2);
            b.Script<DripStartHook>(c2);
            b.Question("Calculate the drip rate",
                "Prescription: 1000 mL 0.9% saline over 8 hours. Giving set: 20 drops/mL. What is the drip rate?",
                new[] { "42 drops/min", "21 drops/min", "63 drops/min", "125 drops/min" }, 0);
            b.HandHygieneAfter(sanitizer, gloved: true);
            b.End();
            b.Finish(_ =>
            {
                AddIVPole();
                AddTubingAndCannula(clampPos);
                EquipmentTrays.Build(new[] { sanitizer, gloveBox, newBag, sticker });
            });
        }

        static GameObject BagWithChamber(string dir, string name, Vector3 pos, Quaternion rot, Action<Transform> bag, bool flowing)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, rot);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(go.transform, false);
            bag(vis);
            var chamber = PB.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, -0.29f, 0), Vector3.zero, new Vector3(0.018f, 0.03f, 0.018f), Clear, "DripChamber");
            var drop = PB.Prim(PrimitiveType.Sphere, go.transform, new Vector3(0, -0.265f, 0), Vector3.zero, Vector3.one * 0.004f, Fluid, "Droplet");
            var drip = go.AddComponent<IVDrip>();
            var so = new SerializedObject(drip);
            so.FindProperty("droplet").objectReferenceValue = drop.transform;
            so.FindProperty("flowing").boolValue = flowing;
            so.ApplyModifiedPropertiesWithoutUndo();
            return PB.SavePrefab(go, dir + "/" + name + ".prefab");
        }

        // ------------------------------------------------------------------ static scene dressing

        /// <summary>Turns an interactable into a static prop (removes everything but transforms, meshes and colliders).</summary>
        internal static void StripInteraction(GameObject go)
        {
            // Several passes: a component can't be removed while another one [RequireComponent]s it.
            for (int pass = 0; pass < 4; pass++)
            {
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is MeshFilter || c is Renderer || c is Collider) continue;
                    if (EquipmentTrays.IsRequiredByAnother(c)) continue; // removed in a later pass, once its dependants are gone
                    UnityEngine.Object.DestroyImmediate(c);
                }
            }
        }

        internal static void AddSharps()
        {
            var root = new GameObject("SharpsContainer");
            root.transform.position = SharpsPos;
            PB.Prim(PrimitiveType.Cube, root.transform, new Vector3(0, 0.085f, 0), Vector3.zero, new Vector3(0.15f, 0.17f, 0.13f), Red);
            PB.Prim(PrimitiveType.Cube, root.transform, new Vector3(0, 0.175f, 0), Vector3.zero, new Vector3(0.155f, 0.012f, 0.135f), Yellow);
            PB.Prim(PrimitiveType.Cube, root.transform, new Vector3(0, 0.182f, 0), Vector3.zero, new Vector3(0.06f, 0.004f, 0.03f), Black);
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.09f, 0);
            col.size = new Vector3(0.15f, 0.18f, 0.13f);
        }

        static void AddVitalsMonitor()
        {
            var go = new GameObject("VitalsMonitor");
            go.transform.position = TvScreen;
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var tmp = textGo.AddComponent<TextMeshPro>();
            // Kept inside the TV screen: fixed box with auto-sizing text (the old 1.3 size overflowed the frame).
            tmp.rectTransform.sizeDelta = new Vector2(1.05f, 0.55f);
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.2f;
            tmp.fontSizeMax = 0.75f;
            tmp.fontSize = 0.75f;
            tmp.overflowMode = TextOverflowModes.Truncate;
            tmp.color = new Color(0.35f, 1f, 0.55f);
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.text = "VITALS";
            var mon = go.AddComponent<VitalsMonitor>();
            var so = new SerializedObject(mon);
            so.FindProperty("text").objectReferenceValue = tmp;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void AddIVPole()
        {
            var root = new GameObject("IVPole");
            root.transform.position = IvPoleBase;
            PB.Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0, 1.0f, 0), Vector3.zero, new Vector3(0.022f, 1.0f, 0.022f), Steel);
            for (int i = 0; i < 5; i++)
            {
                var leg = PB.Prim(PrimitiveType.Cube, root.transform, Vector3.zero, new Vector3(0, i * 72f, 0), new Vector3(0.025f, 0.02f, 0.28f), Grey);
                leg.transform.localPosition = Quaternion.Euler(0, i * 72f, 0) * new Vector3(0, 0.05f, 0.14f);
                PB.Prim(PrimitiveType.Sphere, root.transform, Quaternion.Euler(0, i * 72f, 0) * new Vector3(0, 0.025f, 0.27f), Vector3.zero, Vector3.one * 0.05f, Black);
            }
            // Hook arm from the pole out to the hook point.
            var hookLocal = IvHook - IvPoleBase;
            PB.Prim(PrimitiveType.Cube, root.transform, new Vector3(0, hookLocal.y + 0.01f, hookLocal.z * 0.5f), Vector3.zero, new Vector3(0.012f, 0.012f, Mathf.Abs(hookLocal.z) + 0.012f), Steel);
            PB.Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0, hookLocal.y - 0.005f, hookLocal.z), Vector3.zero, new Vector3(0.008f, 0.02f, 0.008f), Steel);
            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 1f, 0);
            col.height = 2f;
            col.radius = 0.02f;
        }

        static void AddTubingAndCannula(Vector3 clampPos)
        {
            // Pre-existing cannula + dressing on the forearm.
            var dir = (ArmAxis + Vector3.down * Mathf.Tan(15f * Mathf.Deg2Rad)).normalized;
            var insertRot = Quaternion.LookRotation(dir, Vector3.up);
            var insertPos = ForearmSite + dir * 0.034f - dir * 0.043f;   // catheter enters the skin just ahead of the hub (BodyMarkerFit.ShiftIVCannula: +22 mm)
            var cannula = new GameObject("CannulaInSitu");
            cannula.transform.SetPositionAndRotation(insertPos, insertRot);
            CannulaVisual(cannula.transform, false, true);
            var dressing = new GameObject("IVDressingOn");
            dressing.transform.SetPositionAndRotation(insertPos + insertRot * new Vector3(0, 0.008f, 0.005f), Quaternion.LookRotation(ArmAxis, Vector3.up));
            DressingVisual(dressing.transform, 0.055f, 0.06f);

            // Giving-set tubing: drip chamber -> roller clamp -> loop -> cannula hub.
            var tube = new GameObject("GivingSetTubing");
            var lr = tube.AddComponent<LineRenderer>();
            lr.sharedMaterial = Clear;
            lr.widthMultiplier = 0.004f;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var hub = insertPos + insertRot * new Vector3(0, 0, -0.01f);
            var pts = new[]
            {
                IvHook + new Vector3(0, -0.31f, 0),
                clampPos + new Vector3(0, 0.03f, 0),
                clampPos + new Vector3(0, -0.03f, 0),
                new Vector3(IvHook.x + 0.05f, 1.15f, IvHook.z + 0.05f),
                new Vector3(-3.42f, 0.965f, 0.70f),
                hub + new Vector3(0.03f, 0.01f, -0.02f),
                hub,
            };
            lr.positionCount = pts.Length;
            lr.SetPositions(pts);
        }
    }
}
