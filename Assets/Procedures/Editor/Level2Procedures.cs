// Level 2 (minor surgical) procedures, generated with ProcedureBuilder.
// Menu: Tools > OramaVR Procedures > Build Level 2.
//
// Two rooms: the Vaccine treatment room (clinic procedures on the limbs: laceration, lesion, abscess) and the
// Neuromonitoring operating theatre (procedures in the neck window of the draped patient: cyst excision,
// lymph node biopsy). Instruments use the theatre sample's scalpel, scissors, dissector, retractor and
// bipolar models. Every site is sampled on the patient's skin mesh (SkinSurface), so cut lines, spots,
// drapes, stitches and dressings follow the curve of the body.
// New interaction: ordered traces (TraceHook subclasses) - mark, cut, dissect, pass sutures and trim by moving
// the instrument's tip through glowing spots in order, with a line growing behind it.
// Every surgical procedure: time-out, hand hygiene, sterile gloves, local anaesthetic, own sharps disposal.
// Tools never vanish from the hand: they stay held and return to their tray slot when let go (ToolRest), or
// drop into the bin / sharps container / specimen pot (DisposeHook). In theatre the team has already prepped
// and draped the patient, so theatre procedures start at gloving. See Docs/Level2-Plan.md.
namespace OramaVR.Procedures.EditorTools
{
    using System;
    using System.Collections.Generic;
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;
    using L1 = Level1Procedures;

    public static class Level2Procedures
    {
        // ------------------------------------------------------------------ materials

        static Material Nylon => PB.Mat("SutureNylon", new Color(0.08f, 0.1f, 0.35f), 0.6f);
        static Material Blade => PB.Mat("BladeSteel", new Color(0.88f, 0.9f, 0.93f), 0.95f, 1f);
        static Material HandleMat => PB.Mat("InstrumentSatin", new Color(0.62f, 0.64f, 0.67f), 0.6f, 0.9f);
        static Material MarkerInk => PB.Mat("MarkerPurple", new Color(0.42f, 0.12f, 0.62f), 0.4f);
        static Material Chlorhex => PB.Mat("ChlorhexidinePink", new Color(0.93f, 0.42f, 0.58f), 0.3f);
        static Material Drape => PB.Mat("DrapeBlue", new Color(0.22f, 0.47f, 0.72f), 0.12f);
        static Material SkinBump => PB.Mat("SkinBump", new Color(0.8f, 0.56f, 0.45f), 0.25f);
        static Material Inflamed => PB.Mat("InflamedRed", new Color(0.76f, 0.32f, 0.28f), 0.4f);
        static Material MoleMat => PB.Mat("MoleBrown", new Color(0.24f, 0.13f, 0.08f), 0.3f);
        static Material PusMat => PB.Mat("PusYellow", new Color(0.9f, 0.82f, 0.45f), 0.6f);
        static Material CutMat => PB.Mat("IncisionRed", new Color(0.5f, 0.03f, 0.04f), 0.7f);
        static Material CystMat => PB.Mat("CystWall", new Color(0.93f, 0.86f, 0.7f), 0.55f);
        static Material Lidocaine => PB.Mat("LidocaineClear", new Color(0.9f, 0.95f, 1f), 0.9f);

        // ------------------------------------------------------------------ shared

        /// <summary>Per-procedure hand-hygiene pump, sharps / specimen / waste drop zones for the current layout.</summary>
        sealed class Station
        {
            public GameObject Sanitizer, Sharps, Specimen, Bin, Gloves;
        }

        static Station NewStation(string d)
        {
            var l = EquipmentTrays.Current;
            var st = new Station();
            st.Sanitizer = l == EquipmentTrays.Counter
                ? L1.sanitizer
                : Props.CopyAt(d, "HandSanitizer", L1.VP + "Alcohol_Spray/Alcohol_Spray.prefab", l.Sanitizer, Quaternion.identity);
            st.Sharps = l == EquipmentTrays.Counter
                ? L1.sharpsZone
                : Props.Zone(d, "SharpsZone", l.Sharps + new Vector3(0, 0.22f, 0), Quaternion.identity, new Vector3(0.16f, 0.12f, 0.15f), ring: false);
            st.Specimen = Props.Zone(d, "SpecimenZone", l.SpecimenPot + new Vector3(0, 0.14f, 0), Quaternion.identity, new Vector3(0.12f, 0.12f, 0.12f), ring: false);
            st.Bin = l.Bin.HasValue
                ? Props.Zone(d, "WasteBinZone", l.Bin.Value + new Vector3(0, 0.58f, 0), Quaternion.identity, new Vector3(0.32f, 0.26f, 0.32f), ring: false)
                : L1.bin;
            st.Gloves = Props.Grabbable(d, "SterileGlovePack", L1.TplSmall, l.Gloves + new Vector3(0, 0.005f, 0), Quaternion.identity, GlovePackV, 0.05f);
            return st;
        }

        static Material Paper => PB.Mat("GlovePaper", new Color(0.96f, 0.96f, 0.94f), 0.2f);

        static Material Latex => PB.Mat("GloveLatex", new Color(0.92f, 0.86f, 0.72f), 0.5f);

        /// <summary>Sterile glove pack: opened paper wrapper with the two cuffed gloves inside.</summary>
        static void GlovePackV(Transform t)
        {
            PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.12f, 0.004f, 0.1f), Paper);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.0025f, 0.042f), Vector3.zero, new Vector3(0.12f, 0.001f, 0.012f), PB.Mat("GlovePrint", new Color(0.2f, 0.55f, 0.35f), 0.3f));
            PB.Prim(PrimitiveType.Cube, t, new Vector3(-0.026f, 0.004f, -0.008f), Vector3.zero, new Vector3(0.036f, 0.004f, 0.07f), Latex);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0.026f, 0.004f, -0.008f), Vector3.zero, new Vector3(0.036f, 0.004f, 0.07f), Latex);
        }

        static void HandHygiene(ProcedureBuilder b, Station st)
        {
            // Alcohol hand rub (WHO): pick up the bottle, spray once into the palm, put it down, rub the hands
            // together until the counter reaches 100 % (HandRubHook completes the step; presses never do).
            bool theatre = EquipmentTrays.Current == EquipmentTrays.Mayo;
            var a = b.Activate(theatre ? "Surgical hand rub" : "Perform hand hygiene", st.Sanitizer, 1000,
                theatre ? "Surgical hand rub - spray once into your palm, rub hands and forearms"
                        : "Hand rub - pick up, spray once into your palm, then rub hands together");
            b.Script<HandRubHook>(a);
            b.Describe(a, "Dispense alcohol hand rub into a cupped palm and rub all surfaces of both hands until dry (20-30 s).");
        }

        /// <summary>
        /// Excised tissue is never lifted out or carried by hand: grasp it with toothed tissue forceps (hold the
        /// forceps' jaws on it and squeeze), carry it in the jaws and release it into the specimen pot.
        /// Returns the grasp step (for spawning the wound left behind).
        /// </summary>
        static MAGES.BaseActionData SpecimenWithForceps(ProcedureBuilder b, string d, Site s, Station st, GameObject forceps, Vector3 at,
            Action<Transform> carryV, string carryName, string[] removeAtGrasp, string what, string grabDesc)
        {
            var zone = SkinZone(d, "GraspZone__" + carryName, s, at, s.Normal, 0.04f);
            var carry = Props.Placed(d, carryName, s.Centre, s.Rotation, carryV);
            var grasp = b.Hold("Grasp the " + what + " with forceps", forceps, zone, 0.6f, true,
                "Tissue forceps - jaws on the " + what + ", squeeze (trigger) to grasp and lift", grabDesc);
            b.Script<GraspSpecimenHook>(grasp);
            foreach (var n in removeAtGrasp) b.Destroy(grasp, "afterPerformSteps", n);
            b.Spawn(grasp, "afterPerformSteps", carry, carryName);
            var pot = b.Use("Place the " + what + " in the specimen pot", forceps, new[] { st.Specimen }, 0f, false, true);
            b.SetLabel(pot, "Tissue forceps - hold the " + what + " over the specimen pot to release it");
            b.Describe(pot, "Release the specimen straight into the pot without touching it; the pot is closed and labelled at once.");
            b.Script<ReleaseSpecimenHook>(pot);
            return grasp;
        }

        /// <summary>WHO surgical safety checklist: counts are confirmed before the skin is closed.</summary>
        static void CountBeforeClosure(ProcedureBuilder b) =>
            b.Question("Count before closure", "Before the skin is closed, what must the surgeon and scrub nurse confirm?",
                new[] { "Swab, needle and instrument counts are complete and correct", "The patient's blood pressure is back to normal", "The specimen has already reached the laboratory", "The local anaesthetic has fully worn off" }, 0);

        [MenuItem("Tools/OramaVR Procedures/Build Level 2")]
        public static void BuildAllMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        /// <summary>Builds every Level 2 procedure. Unsaved changes in the open scene are discarded.</summary>
        public static void BuildAll()
        {
            string previous = EditorSceneManager.GetActiveScene().path;
            try
            {
                // Clinic (Vaccine treatment room)
                SkinSurface.Load();
                EquipmentTrays.Use(EquipmentTrays.Counter);
                L1.BuildShared();
                EquipmentTrays.Use(EquipmentTrays.LegTrolley);
                BuildLacerationRepair();
                BuildAbscessDrainage();
                EquipmentTrays.Use(EquipmentTrays.Counter);
                BuildLesionExcision();

                // Theatre (Neuromonitoring operating room): the neck in the drape window.
                SkinSurface.Load(RoomTemplate.Theatre.ScenePath, "skin");
                EquipmentTrays.Use(EquipmentTrays.Mayo);
                BuildCystExcision();
                BuildNodeBiopsy();
            }
            finally
            {
                EquipmentTrays.Use(EquipmentTrays.Counter);
            }

            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            Debug.Log("OramaVR Procedures: Level 2 built (5 procedures).");
        }

        static ProcedureBuilder NewBuilder(string folder, string scene, RoomTemplate room = null)
        {
            var b = new ProcedureBuilder(folder, scene, scene + "Scenegraph");
            b.Room = room ?? RoomTemplate.Clinic;
            b.StrictMinutes = 7f;
            b.RelaxedMinutes = 10f;
            return b;
        }

        // ================================================================== geometry helpers

        /// <summary>Cylinder between two world points (thread, cut line, outline).</summary>
        static void Seg(Transform parent, Vector3 a, Vector3 b, float radius, Material m)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-8f) return;
            var go = PB.Prim(PrimitiveType.Cylinder, parent, Vector3.zero, Vector3.zero, new Vector3(radius * 2f, d.magnitude * 0.5f, radius * 2f), m);
            go.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d));
        }

        static void Polyline(Transform parent, IList<Vector3> pts, float radius, Material m, bool closed = false)
        {
            for (int i = 0; i + 1 < pts.Count; i++) Seg(parent, pts[i], pts[i + 1], radius, m);
            if (closed && pts.Count > 2) Seg(parent, pts[pts.Count - 1], pts[0], radius, m);
            foreach (var p in pts)
            {
                var j = PB.Prim(PrimitiveType.Sphere, parent, Vector3.zero, Vector3.zero, Vector3.one * radius * 2f, m);
                j.transform.position = p; // round joints
            }
        }

        static GameObject WorldPrim(PrimitiveType type, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material m)
        {
            var go = PB.Prim(type, parent, Vector3.zero, Vector3.zero, scale, m);
            go.transform.SetPositionAndRotation(pos, rot);
            return go;
        }

        /// <summary>Thin tiles that follow the skin (drape, dressing). extraLift raises them over a bump.</summary>
        static void Conform(Transform parent, Site s, float halfA, float halfB, float cell, float lift, float thick, Material m,
            Func<float, float, bool> skip = null, Func<float, float, float> extraLift = null)
        {
            for (float a = -halfA + cell * 0.5f; a < halfA; a += cell)
            for (float b = -halfB + cell * 0.5f; b < halfB; b += cell)
            {
                if (skip != null && skip(a, b)) continue;
                float l = lift + (extraLift != null ? extraLift(a, b) : 0f);
                var p = s.At(a, b, l, out var n);
                var fwd = Vector3.ProjectOnPlane(s.Along, n).normalized;
                WorldPrim(PrimitiveType.Cube, parent, p, Quaternion.LookRotation(fwd, n), new Vector3(cell * 1.06f, thick, cell * 1.06f), m);
            }
        }

        const float BedTopY = 0.865f;

        /// <summary>
        /// A sheet that lies on the skin (drape, dressing film, gauze pad) as one mesh asset at <paramref name="path"/>.
        /// Vertices are in the site's frame (the prefab root sits at s.Centre / s.Rotation). Where the grid runs
        /// off the limb it drops onto the mattress, so a drape hangs over the leg like cloth.
        /// </summary>
        /// <summary>
        /// A grid point off the side of the limb: the sheet hangs from the limb's edge at a steep cloth-like slope
        /// down to the mattress. It used to drop straight to the mattress, so the sheet between the last point on the
        /// limb and the first one off it cut through the side of the limb and the skin showed through the drape.
        /// </summary>
        static Vector3 HangPoint(Site s, float a, float b, Vector3 guess, float lift)
        {
            const float step = 0.002f, slope = 1.4f;
            float bed = BedTopY + 0.004f;
            float sign = Mathf.Sign(b);
            for (float e = b - sign * step; Mathf.Abs(e) > 0f && Mathf.Sign(e) == sign; e -= sign * step)
            {
                Vector3 g = s.Centre + s.Along * a + s.Across * e;
                if (!SkinSurface.Raycast(g + s.Normal * 0.08f, -s.Normal, 0.16f, out var edge, out _)) continue;
                float y = Mathf.Max(bed, edge.y + lift - Mathf.Abs(b - e) * slope);
                return new Vector3(guess.x, Mathf.Min(y, guess.y + 0.02f), guess.z);
            }

            return new Vector3(guess.x, Mathf.Min(guess.y, bed), guess.z);
        }

        static Mesh SkinSheet(string path, Site s, float halfA, float halfB, int nA, int nB, float lift,
            Func<float, float, bool> hole = null, Func<float, float, float> extraLift = null, float wrapRadius = 0f)
        {
            var inv = Quaternion.Inverse(s.Rotation);
            int w = nA + 1, hgt = nB + 1;
            var pts = new Vector3[w * hgt];
            var hanging = new bool[w * hgt];
            var skinWorld = new Vector3[w * hgt];
            var lifts = new float[w * hgt];
            var rims = new bool[w * hgt];
            Vector3 axisPoint = s.Centre - s.Normal * wrapRadius;
            for (int i = 0; i < w; i++)
            for (int j = 0; j < hgt; j++)
            {
                float a = -halfA + 2f * halfA * i / nA, b = -halfB + 2f * halfB * j / nB;
                Vector3 guess = s.Centre + s.Along * a + s.Across * b;
                Vector3 world;
                float l = lift + (extraLift != null ? extraLift(a, b) : 0f);

                // Vertices on the rim of a window (hole) sit almost on the skin, so the drape meets the skin at the
                // window edge instead of standing off it with a dark lip.
                bool rim = false;
                if (hole != null)
                {
                    float da = halfA / nA, db = halfB / nB;
                    rim = hole(a - da, b - db) || hole(a + da, b - db) || hole(a - da, b + db) || hole(a + da, b + db);
                    if (rim) l = Mathf.Min(l, 0.0012f);
                }

                if (wrapRadius > 0f)
                {
                    // Wrap round the limb (dressings): b is arc length round the limb axis, rays go out from inside the
                    // limb. Casting straight down slid off the sides and left torn flaps hanging off the limb.
                    Vector3 dir = Quaternion.AngleAxis(-b / wrapRadius * Mathf.Rad2Deg, s.Along) * s.Normal;
                    Vector3 origin = axisPoint + s.Along * a;
                    world = SkinSurface.Raycast(origin, dir, 0.12f, out var wh, out _) ? wh + dir * l : origin + dir * (wrapRadius + l);
                }
                // Steep skin (the sides of a slim limb) curves out between grid points: lift the sheet more there,
                // or the skin pokes through it in specks.
                // A drape (a sheet with a window) lifts straight up instead: on the steep side of the limb the skin
                // normal points sideways, so neighbouring points pushed along it crossed over each other and the
                // sheet folded into notches along the limb's edge.
                else if (SkinSurface.Raycast(guess + s.Normal * 0.08f, -s.Normal, 0.16f, out var hit, out var n))
                {
                    float steep = rim ? 0f : 0.006f * (1f - Mathf.Abs(Vector3.Dot(n, s.Normal)));
                    world = hole != null ? hit + s.Normal * (l + steep) : hit + n * (l + steep);
                }
                else
                {
                    world = guess; // placed below, once every point on the skin is known
                    hanging[i * hgt + j] = true;
                }

                skinWorld[i * hgt + j] = world;
                lifts[i * hgt + j] = l;
                rims[i * hgt + j] = rim;
            }

            // A drape tents over bumps like cloth instead of following every point of the skin under it: over the
            // hand at the end of the forearm drape, each grid point dropped straight onto the hand or past its edge,
            // so the hand's outline came out as a stepped sawtooth. Every point (except the window rim, which must
            // stay on the skin) is raised to the cone envelope of the skin points around it; nothing is lowered,
            // so the sheet still never sinks into the skin.
            if (wrapRadius <= 0f && hole != null)
            {
                const float tentSlope = 1.2f, tentReach = 0.03f;
                var before = (Vector3[])skinWorld.Clone();
                for (int k = 0; k < pts.Length; k++)
                {
                    if (hanging[k] || rims[k]) continue;
                    int ik = k / hgt, jk = k % hgt;
                    float ak = -halfA + 2f * halfA * ik / nA, bk = -halfB + 2f * halfB * jk / nB;
                    float top = before[k].y;
                    for (int m = 0; m < pts.Length; m++)
                    {
                        if (hanging[m] || m == k) continue;
                        int im = m / hgt, jm = m % hgt;
                        float dA = (-halfA + 2f * halfA * im / nA) - ak, dB = (-halfB + 2f * halfB * jm / nB) - bk;
                        float dist = Mathf.Sqrt(dA * dA + dB * dB);
                        if (dist > tentReach) continue;
                        top = Mathf.Max(top, before[m].y - dist * tentSlope);
                    }

                    skinWorld[k].y = top;
                }
            }

            // Hanging points (off the limb): the sheet falls from the nearest skin in ANY direction at a cloth-like
            // slope (a cone envelope over the skin points). HangPoint only searched along its own row, so where the
            // limb ends (the wrist, the narrowing ankle) one row found skin and the next dropped to the mattress, and
            // the drape edge came out as a sawtooth. HangPoint is still the fallback when no skin is near.
            const float hangSlope = 1.4f, hangReach = 0.05f;
            float bedY = BedTopY + 0.004f;
            for (int k = 0; k < pts.Length; k++)
            {
                if (!hanging[k]) continue;
                int ik = k / hgt, jk = k % hgt;
                float ak = -halfA + 2f * halfA * ik / nA, bk = -halfB + 2f * halfB * jk / nB;
                float best = float.NegativeInfinity;
                for (int m = 0; m < pts.Length; m++)
                {
                    if (hanging[m]) continue;
                    int im = m / hgt, jm = m % hgt;
                    float dA = (-halfA + 2f * halfA * im / nA) - ak, dB = (-halfB + 2f * halfB * jm / nB) - bk;
                    float dist = Mathf.Sqrt(dA * dA + dB * dB);
                    if (dist > hangReach) continue;
                    best = Mathf.Max(best, skinWorld[m].y + lifts[k] - dist * hangSlope);
                }

                Vector3 g = skinWorld[k];
                skinWorld[k] = float.IsNegativeInfinity(best)
                    ? HangPoint(s, ak, bk, g, lifts[k])
                    : new Vector3(g.x, Mathf.Min(Mathf.Max(bedY, best), g.y + 0.02f), g.z);
            }

            for (int k = 0; k < pts.Length; k++) pts[k] = inv * (skinWorld[k] - s.Centre);

            // Smooth the hanging part (cloth off the limb): the per-row edge search left a lumpy, quilted flank.
            // Only the height (site-local Y) of hanging points moves, and never below its own value minus 1 mm, so
            // the sheet cannot sink into the limb.
            for (int it = 0; it < 6; it++)
            {
                var next = (Vector3[])pts.Clone();
                for (int i = 0; i < w; i++)
                for (int j = 0; j < hgt; j++)
                {
                    int k = i * hgt + j;
                    if (!hanging[k]) continue;
                    float sum = 0f; int c = 0;
                    if (i > 0) { sum += pts[k - hgt].y; c++; }
                    if (i < w - 1) { sum += pts[k + hgt].y; c++; }
                    if (j > 0) { sum += pts[k - 1].y; c++; }
                    if (j < hgt - 1) { sum += pts[k + 1].y; c++; }
                    next[k].y = Mathf.Max(pts[k].y - 0.001f, (pts[k].y + sum) / (c + 1));
                }

                pts = next;
            }

            // Two layers (top and underside) so the sheet is visible from both sides with correct lighting.
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            for (int side = 0; side < 2; side++)
            for (int k = 0; k < pts.Length; k++)
            {
                verts.Add(pts[k] + (side == 0 ? Vector3.zero : Vector3.down * 0.0008f));
                uvs.Add(new Vector2((k / hgt) / (float)nA, (k % hgt) / (float)nB));
            }

            var tri = new List<int>();
            int off = pts.Length;
            for (int i = 0; i < nA; i++)
            for (int j = 0; j < nB; j++)
            {
                float a = -halfA + 2f * halfA * (i + 0.5f) / nA, b = -halfB + 2f * halfB * (j + 0.5f) / nB;
                if (hole != null && hole(a, b)) continue;
                int v00 = i * hgt + j, v10 = (i + 1) * hgt + j, v01 = i * hgt + j + 1, v11 = (i + 1) * hgt + j + 1;
                tri.AddRange(new[] { v00, v01, v11, v00, v11, v10 });                               // top
                tri.AddRange(new[] { off + v00, off + v11, off + v01, off + v00, off + v10, off + v11 }); // underside
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.Clear();
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (create)
            {
                PB.EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
                AssetDatabase.CreateAsset(mesh, path);
            }
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static void SheetVisual(Transform t, Mesh mesh, Material m)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(t, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Pose that puts a tool's local tip point at <paramref name="tip"/>, pointing along <paramref name="dir"/>.</summary>
        static Pose TipPose(Vector3 tip, Vector3 dir, Vector3 up, Vector3 tipLocal)
        {
            var rot = Quaternion.LookRotation(dir, up);
            return new Pose(tip - rot * tipLocal, rot);
        }

        /// <summary>Height of a half-ellipsoid bump (abscess, cyst) above the skin.</summary>
        static float Dome(float a, float b, float ra, float rb, float h)
        {
            float r = (a / ra) * (a / ra) + (b / rb) * (b / rb);
            return r >= 1f ? 0f : h * Mathf.Sqrt(1f - r);
        }

        static List<Vector3> Line(Site s, float from, float to, int count, Func<float, float, float> lift)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.Lerp(from, to, count == 1 ? 0.5f : i / (float)(count - 1));
                pts.Add(s.At(a, 0f, lift(a, 0f)));
            }

            return pts;
        }

        static List<Vector3> Ellipse(Site s, float halfA, float halfB, int count, float lift, bool close)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                float th = Mathf.PI * 2f * i / count;
                pts.Add(s.At(halfA * Mathf.Cos(th), halfB * Mathf.Sin(th), lift));
            }

            if (close) pts.Add(pts[0]);
            return pts;
        }

        // ================================================================== instruments (local +Z = tip end, pivot near the middle)

        // Retractor model from the Neuromonitoring sample (no grabbable prefab exists for it; tip along +X, turned to +Z).
        // The other instruments use the sample's grabbable prefabs (NeuroTool).
        const string NeuroTools = PB.Neuro + "/Resources/Raw/Models/Tools/";
        static readonly Vector3 RetractorTip = new Vector3(0, 0, 0.031f);
        static readonly Vector3 MarkerTip = new Vector3(0, 0, 0.068f);
        static readonly Vector3 SyringeTip = new Vector3(0, 0, 0.05f);
        static readonly Vector3 IrrigatorTip = new Vector3(0, 0, 0.06f);

        static void Tip(Transform t, Vector3 local)
        {
            var tip = new GameObject("Tip").transform;
            tip.SetParent(t, false);
            tip.localPosition = local;
        }

        /// <summary>
        /// Instrument model from the theatre sample, turned so its tip points along +Z and moved so the tip lands on
        /// <paramref name="tip"/>; adds the "Tip" marker the trace hooks use.
        /// </summary>
        static void ModelV(Transform t, string fbx, Vector3 tip, float yaw = -90f)
        {
            var src = PB.Load<GameObject>(NeuroTools + fbx);
            var g = (GameObject)PrefabUtility.InstantiatePrefab(src);
            g.transform.SetParent(t, false);
            g.transform.localPosition = Vector3.zero;
            g.transform.localRotation = Quaternion.Euler(0, yaw, 0) * src.transform.localRotation;
            g.transform.localScale = src.transform.localScale;
            var b = PB.LocalBounds(t, g.transform);
            g.transform.localPosition += tip - new Vector3(b.center.x, b.center.y, b.max.z);
            foreach (var r in g.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tip(t, tip);
        }

        // Turned the other way round (yaw +90): the curved blade is the working end that hooks under the skin edge.
        // With -90 the straight handle end sat in the wound and the blade stood up in the air.
        static void RetractorV(Transform t) => ModelV(t, "Retractor/Retractor.fbx", RetractorTip, 90f);

        /// <summary>Retractor in the neck incision: blade 3 mm under the near skin edge, handle rising out of the wound.</summary>
        public static float RetractorUpSign = -1f; // blade curls down under the skin edge (checked in renders)
        static Pose RetractorPose(Site s) =>
            TipPose(s.At(0f, -0.004f, -0.003f), (-s.Across * 0.6f - s.Normal * 0.8f).normalized, s.Across * RetractorUpSign, RetractorTip);

        /// <summary>Re-fits the Node Biopsy retractor prefabs in place (no scenegraph rebuild, no MAGES login).</summary>
        public static void RefreshRetractor()
        {
            string previous = EditorSceneManager.GetActiveScene().path;
            SkinSurface.Load(RoomTemplate.Theatre.ScenePath, "skin");
            var pose = RetractorPose(NeckSite());
            foreach (var name in new[] { "Retractor", "RetractorTarget", "RetractorInWound", "RetractorRemovable" })
            {
                string path = PB.Gen + "/L2_NodeBiopsy/Prefabs/" + name + ".prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (name != "Retractor") root.transform.SetPositionAndRotation(pose.position, pose.rotation);
                    var vis = root.transform.Find("Visual");
                    for (int i = vis.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(vis.GetChild(i).gameObject);
                    RetractorV(vis);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }

            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        }

        static void MarkerV(Transform t)
        {
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0), new Vector3(90, 0, 0), new Vector3(0.011f, 0.05f, 0.011f), L1.White);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.05f), new Vector3(90, 0, 0), new Vector3(0.012f, 0.012f, 0.012f), MarkerInk);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.058f), new Vector3(90, 0, 0), new Vector3(0.006f, 0.008f, 0.006f), MarkerInk);
            Tip(t, MarkerTip);
        }

        static void SyringeV(Transform t)
        {
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.015f), new Vector3(90, 0, 0), new Vector3(0.012f, 0.03f, 0.012f), L1.Clear);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.008f), new Vector3(90, 0, 0), new Vector3(0.0105f, 0.022f, 0.0105f), Lidocaine);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.052f), new Vector3(90, 0, 0), new Vector3(0.004f, 0.012f, 0.004f), L1.White);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.064f), new Vector3(90, 0, 0), new Vector3(0.014f, 0.0015f, 0.014f), L1.White);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.019f), new Vector3(90, 0, 0), new Vector3(0.005f, 0.004f, 0.005f), PB.Mat("HubOrange", new Color(0.95f, 0.55f, 0.15f), 0.4f));
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.035f), new Vector3(90, 0, 0), new Vector3(0.0009f, 0.015f, 0.0009f), L1.Steel);
            Tip(t, SyringeTip);
        }

        static void IrrigatorV(Transform t)
        {
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.01f), new Vector3(90, 0, 0), new Vector3(0.02f, 0.045f, 0.02f), L1.Clear);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.005f), new Vector3(90, 0, 0), new Vector3(0.018f, 0.035f, 0.018f), L1.Fluid);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.065f), new Vector3(90, 0, 0), new Vector3(0.006f, 0.012f, 0.006f), L1.White);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, -0.078f), new Vector3(90, 0, 0), new Vector3(0.022f, 0.0015f, 0.022f), L1.White);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.047f), new Vector3(90, 0, 0), new Vector3(0.004f, 0.012f, 0.004f), L1.Clear);
            Tip(t, IrrigatorTip);
        }

        static void ChlorhexV(Transform t)
        {
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0, -0.015f), Vector3.zero, new Vector3(0.014f, 0.012f, 0.07f), L1.White);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, -0.002f, 0.03f), Vector3.zero, new Vector3(0.026f, 0.014f, 0.024f), Chlorhex);
        }

        static void GauzeV(Transform t) => PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.04f, 0.006f, 0.04f), L1.Gauze);

        static void DrapeFoldedV(Transform t) => PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.12f, 0.012f, 0.1f), Drape);

        static void RibbonRollV(Transform t)
        {
            PB.Prim(PrimitiveType.Cylinder, t, Vector3.zero, Vector3.zero, new Vector3(0.03f, 0.006f, 0.03f), L1.Gauze);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0.025f, 0, 0), Vector3.zero, new Vector3(0.03f, 0.002f, 0.008f), L1.Gauze);
        }

        static void DressingFlatV(Transform t)
        {
            PB.Prim(PrimitiveType.Cube, t, Vector3.zero, Vector3.zero, new Vector3(0.06f, 0.0015f, 0.07f), L1.Film);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.001f, 0), Vector3.zero, new Vector3(0.03f, 0.002f, 0.035f), L1.Gauze);
        }

        // The Neuromonitoring sample's grabbable instruments: each has hand poses authored for that instrument
        // (rings on thumb and ring finger, scalpel in a pen grip) and jaw open/close animations on activate.
        const string NeuroToolPrefabs = PB.Neuro + "/Resources/Prefabs/Tools/";

        /// <summary>
        /// Instrument made from the Neuromonitoring sample's own prefab (<paramref name="tool"/> = Scalpel,
        /// Scissor, Dissector, Bipolar): its grip poses and jaw animation are kept. It is laid flat in a tray
        /// slot, tip towards the room, and gets a "Tip" marker (used by the trace steps), ToolRest and PropGuard.
        /// <paramref name="extra"/> adds parts at the tip (needle on the needle driver); it returns the new tip.
        /// </summary>
        static GameObject NeuroTool(string d, string name, string tool, int tray, float col, float row,
            Func<Transform, Vector3, Vector3, Vector3> extra = null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(PB.Load<GameObject>(NeuroToolPrefabs + tool + "/" + tool + ".prefab"));
            var t = go.transform;
            Quaternion authored = t.rotation;

            // Tip direction: the source model's tip axis (+X; the bipolar's +Z), found through its FBX instance.
            Vector3 tipAxisModel = tool == "Bipolar" ? Vector3.forward : Vector3.right;
            Vector3 dir = Vector3.zero;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                var fbxRoot = PrefabUtility.GetNearestPrefabInstanceRoot(r.gameObject);
                string src = fbxRoot != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(fbxRoot) : null;
                if (fbxRoot == null || fbxRoot == go || src == null || !src.ToLower().EndsWith(".fbx")) continue;
                dir = t.InverseTransformDirection(fbxRoot.transform.TransformDirection(tipAxisModel)).normalized;
                break;
            }

            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = name;

            // Geometry in the root's frame: tip = farthest vertex along the tip direction.
            var verts = new List<Vector3>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null) continue;
                foreach (var v in mf.sharedMesh.vertices) verts.Add(t.InverseTransformPoint(mf.transform.TransformPoint(v)));
            }
            // Hinged instruments (anatomical forceps) are skinned meshes: take the posed (baked) vertices.
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (smr.sharedMesh == null) continue;
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                foreach (var v in baked.vertices) verts.Add(t.InverseTransformPoint(smr.transform.TransformPoint(v)));
                UnityEngine.Object.DestroyImmediate(baked);
            }

            var bounds = new Bounds(verts[0], Vector3.zero);
            foreach (var v in verts) bounds.Encapsulate(v);
            if (dir == Vector3.zero)
            {
                // No FBX found: longest axis, pointing away from the heavier (handle / ring) end.
                int k = bounds.size.x >= bounds.size.y && bounds.size.x >= bounds.size.z ? 0 : (bounds.size.y >= bounds.size.z ? 1 : 2);
                Vector3 centroid = Vector3.zero;
                foreach (var v in verts) centroid += v;
                centroid /= verts.Count;
                dir = Vector3.zero;
                dir[k] = centroid[k] > bounds.center[k] ? -1f : 1f;
            }

            // The model axis points to the HANDLE in the scalpel and in the Dissector model (artery forceps /
            // needle driver): checked on renders of the built prefabs, where the tip sat on the scalpel's handle
            // end and on the forceps' finger ring, so cutting and stitching could never register on the headset.
            if (tool == "Scalpel" || tool == "Dissector") dir = -dir;

            // Tip = centre of the working end (between the jaws / prongs, on the blade point), not one vertex.
            float far = float.MinValue;
            foreach (var v in verts) far = Mathf.Max(far, Vector3.Dot(v, dir));
            Vector3 tip = Vector3.zero;
            int nTip = 0;
            foreach (var v in verts)
            {
                if (Vector3.Dot(v, dir) < far - 0.004f) continue;
                tip += v;
                nTip++;
            }

            tip = nTip > 0 ? tip / nTip : bounds.center;

            Vector3 up = Vector3.ProjectOnPlane(Quaternion.Inverse(authored) * Vector3.up, dir);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Vector3.up, dir);
            if (extra != null) tip = extra(t, tip, dir);

            var tipGo = new GameObject("Tip").transform;
            tipGo.SetParent(t, false);
            tipGo.localPosition = tip;

            // Lay it flat in the slot, tip along +X (towards the room, across the tray), resting on the tray floor.
            t.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(dir, up.normalized));
            var slot = L1.Tray(tray, col, row, 0f);
            float minY = float.MaxValue, cx = 0f, cz = 0f;
            var wb = new Bounds(t.TransformPoint(verts[0]), Vector3.zero);
            foreach (var v in verts) wb.Encapsulate(t.TransformPoint(v));
            minY = wb.min.y;
            cx = wb.center.x;
            cz = wb.center.z;
            t.position += new Vector3(slot.x - cx, EquipmentTrays.FloorY + 0.002f - minY, slot.z - cz);

            if (go.TryGetComponent<Rigidbody>(out var rb))
            {
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                if (go.GetComponent<PropGuard>() == null) go.AddComponent<PropGuard>();
            }

            go.AddComponent<ToolRest>();
            Debug.Log("OramaVR Procedures: " + name + " from " + tool + " tip " + tip.ToString("F3") + " dir " + dir.ToString("F2"));
            return PB.SavePrefab(go, d + "/" + name + ".prefab");
        }

        /// <summary>Needle driver: the sample's artery forceps (ring grip) with a curved suture needle in its jaws.</summary>
        static GameObject NeedleDriverTool(string d, int tray, float col, float row) =>
            NeuroTool(d, "NeedleDriver", "Dissector", tray, col, row, (t, tip, dir) =>
            {
                var side = Vector3.Cross(dir, Vector3.up).normalized;
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(dir, Vector3.forward).normalized;
                var down = Vector3.Cross(side, dir).normalized;
                Vector3 c = tip - dir * 0.003f;
                Vector3 prev = c + side * 0.008f;
                for (int i = 1; i <= 6; i++)
                {
                    float th = Mathf.PI * i / 6f;
                    var pt = c + side * (0.008f * Mathf.Cos(th)) + down * (0.006f * Mathf.Sin(th));
                    var seg = pt - prev;
                    var g = PB.Prim(PrimitiveType.Cylinder, t, (pt + prev) * 0.5f, Vector3.zero, new Vector3(0.0009f, seg.magnitude * 0.5f, 0.0009f), Blade, "Needle");
                    g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, seg);
                    prev = pt;
                }

                var thread = PB.Prim(PrimitiveType.Cylinder, t, c + side * 0.008f - dir * 0.03f, Vector3.zero, new Vector3(0.0007f, 0.03f, 0.0007f), Nylon, "Thread");
                thread.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                return prev; // needle point
            });

        /// <summary>Tool lying in a tray slot, long axis across the tray (tip towards the room).</summary>
        static GameObject Instrument(string d, string name, string template, Action<Transform> v, int tray, float col, float row, float h = 0.006f) =>
            Props.Grabbable(d, name, template, L1.Tray(tray, col, row, h), Quaternion.Euler(0, 90, 0), v, 0.08f);

        // ================================================================== shared step sequences

        /// <summary>Drape with a window over the site; follows the skin.</summary>
        static void DrapeStep(ProcedureBuilder b, string d, Site s, GameObject folded, float holeA, float holeB,
            Func<float, float, float> extraLift = null, float halfA = 0.11f, float halfB = 0.09f)
        {
            var mesh = DrapeMesh(d, s, holeA, holeB, extraLift, halfA, halfB);
            Action<Transform> on = t => SheetVisual(t, mesh, Drape);
            var target = Props.Target(d, "DrapeTarget", s.Centre, s.Rotation, on, 0.03f);
            var placed = Props.Placed(d, "DrapeOn", s.Centre, s.Rotation, on);
            var a1 = b.Insert("Place the sterile drape", folded, target, placed, "DrapeOn");
            b.Describe(a1, "Lay the fenestrated drape so the window frames the operating site.");
            b.SetLabel(a1, "Sterile drape - lay over the site, window on the wound");
        }

        /// <summary>Small glowing target zone lying on the skin at <paramref name="p"/> (normal <paramref name="n"/>).</summary>
        static GameObject SkinZone(string d, string name, Site s, Vector3 p, Vector3 n, float size = 0.03f)
        {
            var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(s.Along, n).normalized, n);
            return Props.Zone(d, name, p + n * (size * 0.5f - 0.002f), rot, new Vector3(size, size, size));
        }

        /// <summary>
        /// Local anaesthetic: needle in at the entry point, hold the trigger to inject (the syringe stays in the
        /// hand), then the syringe goes straight into the sharps bin.
        /// </summary>
        static void LocalAnaesthetic(ProcedureBuilder b, string d, Site s, float entryA, float entryB, float extraLift, GameObject syringe, string where, Station st)
        {
            var entry = s.At(entryA, entryB, extraLift, out var n);
            var zone = SkinZone(d, "LAZone", s, entry, n);
            b.Hold("Inject the local anaesthetic", syringe, zone, 2f, true,
                "Lidocaine 1% - needle in at " + where + ", hold the trigger to inject",
                "Insert the needle at " + where + " at about 30 degrees, aspirate, then inject slowly while withdrawing to raise a bleb around the site.");
            b.Dispose("Discard the needle in the sharps bin", syringe, st.Sharps, "Lidocaine syringe - drop in the red sharps bin");
        }

        /// <summary>Firm pressure with gauze on the wound bed, then the gauze goes in the bin.</summary>
        static void Haemostasis(ProcedureBuilder b, string d, Site s, GameObject gauze, Station st)
        {
            var zone = SkinZone(d, "PressureZone", s, s.Centre, s.Normal, 0.04f);
            b.Hold("Control the bleeding", gauze, zone, 3f, false, "Gauze - press firmly on the wound",
                "Press firmly with gauze for a few seconds until the oozing stops before you close.");
            b.Dispose("Discard the bloodied gauze", gauze, st.Bin, "Used gauze - drop in the bin");
        }

        /// <summary>The single-use scalpel goes into the sharps bin by the person who used it.</summary>
        static void ScalpelToSharps(ProcedureBuilder b, GameObject scalpel, Station st)
        {
            var a = b.Dispose("Dispose of the scalpel", scalpel, st.Sharps, "Scalpel - drop in the red sharps bin");
            b.Describe(a, "Dispose of your own sharps straight away; never leave a blade on the tray for someone else.");
        }

        /// <summary>Thread loop across the wound at <paramref name="a"/>, with long or trimmed ends and an optional knot.</summary>
        static void StitchV(Transform t, Site s, float a, float halfWidth, Func<float, float, float> lift, bool knot, bool longEnds)
        {
            var e = s.At(a, -halfWidth, lift(a, -halfWidth) + 0.0008f, out var n1);
            var x = s.At(a, halfWidth, lift(a, halfWidth) + 0.0008f, out var n2);
            var top = s.At(a, 0f, lift(a, 0f) + 0.0028f);
            var q1 = Vector3.Lerp(e, top, 0.5f) + n1 * 0.0012f;
            var q2 = Vector3.Lerp(top, x, 0.5f) + n2 * 0.0012f;
            Polyline(t, new[] { e, q1, top, q2, x }, 0.0006f, Nylon);
            var k = x + n2 * 0.0015f;
            if (knot) WorldPrim(PrimitiveType.Sphere, t, k, Quaternion.identity, Vector3.one * 0.0024f, Nylon);
            float len = longEnds ? 0.022f : 0.006f;
            var from1 = knot ? k : e;
            Seg(t, from1, from1 + (n2 * 0.7f + s.Along * 0.5f + s.Across * 0.3f).normalized * len, 0.0005f, Nylon);
            Seg(t, k, k + (n2 * 0.7f - s.Along * 0.5f + s.Across * 0.3f).normalized * len, 0.0005f, Nylon);
        }

        /// <summary>
        /// Simple interrupted sutures at the given positions along the wound. Per stitch: pass the needle with
        /// the driver's tip from the entry spot to the exit spot (the driver stays in the hand), then tie
        /// (3 throws). Finally one trim pass with the scissors over every knot.
        /// </summary>
        static void Sutures(ProcedureBuilder b, string d, Site s, float[] alongs, float halfWidth, Func<float, float, float> lift,
            GameObject driver, GameObject scissors, string firstHint)
        {
            string[] ordinal = { "first", "second", "third", "fourth" };
            var trimSpots = new List<Vector3>();
            var knotNames = new List<string>();
            for (int i = 0; i < alongs.Length; i++)
            {
                float a = alongs[i];
                var entry = s.At(a, -halfWidth, lift(a, -halfWidth) + 0.001f);
                var exit = s.At(a, halfWidth, lift(a, halfWidth) + 0.001f);
                var spots = Props.SpotZone(d, "StitchSpots_" + i, new[] { entry, exit });
                string loopName = "StitchLoop_" + i;
                var loop = Props.Placed(d, loopName, s.Centre, s.Rotation, t => StitchV(t, s, a, halfWidth, lift, false, true));
                // Instrument tie: the needle driver's tip on the stitch, trigger held for the throws; the open loop
                // becomes a knot. (Was a hand grab of the thread, which pulled it out of the wound.)
                string knotName = "SutureKnot_" + i;
                var knot = Props.Placed(d, knotName, s.Centre, s.Rotation, t => StitchV(t, s, a, halfWidth, lift, true, true));
                var knotZone = SkinZone(d, "KnotZone_" + i, s, s.At(a, 0f, lift(a, 0f)), s.Normal, 0.04f);

                var a1 = b.Trace<StitchHook>("Place the " + ordinal[i] + " suture", driver, spots,
                    "Needle driver - in at the first spot, out at the second",
                    i == 0 ? firstHint : "Enter at 90 degrees, the same distance from the edge as the first stitch, and follow the needle's curve.");
                b.Spawn(a1, "afterPerformSteps", loop, loopName);
                var a2 = b.Hold("Tie the " + ordinal[i] + " knot", driver, knotZone, 1.5f, true,
                    "Needle driver - tip on the stitch, hold the trigger to tie (instrument tie)",
                    "Instrument tie: wrap the thread twice round the driver, then two single throws in opposite directions. Bring the edges together without strangling them.");
                b.Destroy(a2, "afterPerformSteps", loopName);
                b.Spawn(a2, "afterPerformSteps", knot, knotName);

                trimSpots.Add(s.At(a, halfWidth, lift(a, halfWidth) + 0.007f));
                knotNames.Add(knotName);
            }

            var zone = Props.SpotZone(d, "TrimSpots", trimSpots);
            var done = Props.Placed(d, "SuturesDone", s.Centre, s.Rotation, t =>
            {
                foreach (float a in alongs) StitchV(t, s, a, halfWidth, lift, true, false);
            });
            var tr = b.Trace<TrimHook>("Trim the suture ends", scissors, zone, "Suture scissors - tips on each yellow spot, close them to snip",
                "Cut the ends about 5 mm long so the sutures are easy to find and remove.");
            foreach (var k in knotNames) b.Destroy(tr, "afterPerformSteps", k);
            b.Spawn(tr, "afterPerformSteps", done, "SuturesDone");
        }

        // Limb radii for wrapping dressings (a little inside the skin, so rays always start within the limb).
        const float ShinWrap = 0.035f, ForearmWrap = 0.024f;

        static (Mesh film, Mesh pad) DressingMeshes(string d, Site s, Func<float, float, float> extraLift, float wrapRadius) =>
            (SkinSheet(d + "/Meshes/DressingFilm.asset", s, 0.035f, 0.03f, 14, 12, 0.0025f, null, extraLift, wrapRadius),
             SkinSheet(d + "/Meshes/DressingPad.asset", s, 0.018f, 0.015f, 8, 6, 0.0045f, null, extraLift, wrapRadius));

        static Mesh DrapeMesh(string d, Site s, float holeA, float holeB, Func<float, float, float> extraLift = null, float halfA = 0.11f, float halfB = 0.09f) =>
            SkinSheet(d + "/Meshes/DrapeSheet.asset", s, halfA, halfB, 88, 72, 0.004f, // 2.5 mm grid: a 5 mm grid notched the fold over the hand
                (a, bb) => Mathf.Abs(a) < holeA && Mathf.Abs(bb) < holeB, extraLift);

        static void Dressing(ProcedureBuilder b, string d, Site s, GameObject dressing, Func<float, float, float> extraLift, string what, float wrapRadius = 0f)
        {
            var (film, pad) = DressingMeshes(d, s, extraLift, wrapRadius);
            Action<Transform> on = t =>
            {
                SheetVisual(t, film, L1.Film);
                SheetVisual(t, pad, L1.Gauze);
            };
            var target = Props.Target(d, "DressingTarget", s.Centre, s.Rotation, on, 0.03f);
            var placed = Props.Placed(d, "DressingOn", s.Centre, s.Rotation, on);
            var a = b.Insert("Apply the dressing", dressing, target, placed, "DressingOn");
            b.Describe(a, "Cover " + what + " with a sterile, non-adherent dressing.");
            b.SetLabel(a, "Sterile dressing - place over " + what);
        }

        static void SpecimenPot()
        {
            var root = new GameObject("SpecimenPot");
            root.transform.position = EquipmentTrays.Current.SpecimenPot;
            PB.Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0, 0.035f, 0), Vector3.zero, new Vector3(0.07f, 0.035f, 0.07f), PB.Mat("SpecimenPot", new Color(0.9f, 0.94f, 0.97f), 0.85f));
            PB.Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0, 0.03f, 0), Vector3.zero, new Vector3(0.064f, 0.028f, 0.064f), PB.Mat("Formalin", new Color(0.92f, 0.95f, 0.85f), 0.9f));
            PB.Prim(PrimitiveType.Cube, root.transform, new Vector3(0, 0.035f, -0.0352f), Vector3.zero, new Vector3(0.04f, 0.025f, 0.001f), L1.White);
            var lid = PB.Prim(PrimitiveType.Cylinder, root.transform, new Vector3(0.06f, 0.006f, 0), Vector3.zero, new Vector3(0.075f, 0.006f, 0.075f), PB.Mat("PotLidBlue", new Color(0.15f, 0.35f, 0.8f), 0.4f));
            lid.name = "Lid";
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.035f, 0);
            col.size = new Vector3(0.07f, 0.07f, 0.07f);
        }

        // ------------------------------------------------------------------ questions shared by several procedures
        // Distractors are plausible and of similar length, so the answer is never given away by its wording.

        static void LidocaineDoseQuestion(ProcedureBuilder b) =>
            b.Question("Lidocaine dose", "Plain 1% lidocaine (10 mg/mL), maximum 3 mg/kg. The patient weighs 70 kg. What is the maximum volume?",
                new[] { "21 mL", "7 mL", "30 mL", "3 mL" }, 0);

        static void TimeOutQuestion(ProcedureBuilder b, string procedure) =>
            b.Question("Consent and time-out", "Before starting the " + procedure + ", what must be confirmed?",
                new[] { "Consent, identity, site, allergies and anticoagulants", "Identity, fasting status and blood group", "Consent and the planned type of dressing", "Site marking and the instrument count only" }, 0);

        // ================================================================== 1. LACERATION REPAIR (clinic, shin)

        static void BuildLacerationRepair()
        {
            var b = NewBuilder("L2_LacerationRepair", "LacerationRepair");
            string d = b.PrefabDir;
            var st = NewStation(d);
            var s = SkinSurface.SiteOnLimb(-2.42f, 0.88f, 1.06f, 1f);
            Func<float, float, float> flat = (x, y) => 0f;
            const float halfLen = 0.021f;

            var prep = Instrument(d, "ChlorhexidineApplicator", L1.TplSmall, ChlorhexV, 0, 0, 0, 0.014f);
            var syringe = Instrument(d, "LidocaineSyringe", L1.TplPen, SyringeV, 0, 1, 0, 0.014f);
            var irrigator = Instrument(d, "IrrigationSyringe", L1.TplPen, IrrigatorV, 0, 0, 1, 0.02f);
            var irrigZone = SkinZone(d, "IrrigationZone", s, s.At(0f, 0f, 0.001f), s.Normal, 0.04f);
            var driver = NeedleDriverTool(d, 0, 1, 1);
            var scissors = NeuroTool(d, "SutureScissors", "Scissor", 0, 1, 2);
            var dressing = Instrument(d, "Dressing", L1.TplSmall, DressingFlatV, 0, 0, 2, 0.003f);
            var drape = Instrument(d, "SterileDrape", L1.TplBottle, DrapeFoldedV, 1, 0.5f, 0.4f, 0.012f);

            var irrigate = Props.SpotZone(d, "IrrigateSpots", new List<Vector3>
            {
                s.At(-0.016f, 0.004f, 0.002f), s.At(-0.005f, -0.004f, 0.002f), s.At(0.005f, 0.004f, 0.002f), s.At(0.016f, -0.004f, 0.002f),
                s.At(0f, 0.012f, 0.002f), s.At(0f, -0.012f, 0.002f),
            });
            var prepZone = Props.SpotZone(d, "PrepSpots", new List<Vector3>
            {
                s.At(0.035f, 0f, 0.002f), s.At(-0.035f, 0f, 0.002f), s.At(0.018f, 0.025f, 0.002f),
                s.At(-0.018f, 0.025f, 0.002f), s.At(0.018f, -0.025f, 0.002f), s.At(-0.018f, -0.025f, 0.002f),
            });

            b.Start();
            b.Question("Assess the wound", "A 4 cm clean laceration on the shin, 2 hours old, from a metal shelf. What must you check before closing it?",
                new[] { "Neurovascular status, foreign bodies and tetanus", "Blood group and a clotting screen", "A wound swab for culture before closing", "Whether the patient has eaten in 6 hours" }, 0);
            HandHygiene(b, st);
            b.Gloves(st.Gloves);
            b.Rub("Prep the skin with chlorhexidine", prep, prepZone, "Chlorhexidine - paint every yellow spot around the wound",
                "Paint the skin around (not into) the wound, from the wound outwards, and let it dry.");
            DrapeStep(b, d, s, drape, 0.035f, 0.02f);
            LocalAnaesthetic(b, d, s, halfLen + 0.004f, 0.006f, 0f, syringe, "the end of the wound", st);
            LidocaineDoseQuestion(b);
            b.Hold("Irrigate and explore the wound", irrigator, irrigZone, 2f, true, "Saline syringe - tip at the wound, hold the trigger to irrigate",
                "Now that it is numb, irrigate under pressure with plenty of saline and look for dirt or glass; most infections come from what is left inside.");
            Sutures(b, d, s, new[] { 0f, -0.012f, 0.012f }, 0.006f, flat, driver, scissors,
                "Start in the middle so the edges line up. Enter 5 mm from the edge at 90 degrees and exit the same distance on the other side.");
            Dressing(b, d, s, dressing, null, "the sutured wound", ShinWrap);
            b.Question("Suture removal", "When should sutures on the lower leg usually come out?",
                new[] { "After 10-14 days", "After 3-5 days", "After 5-7 days", "After 21-28 days" }, 0);
            b.HandHygieneAfter(st.Sanitizer, gloved: true);
            b.End();
            b.Finish(_ =>
            {
                L1.AddSharps();
                var wound = new GameObject("Laceration");
                var pts = new List<Vector3>();
                for (float a = -halfLen; a <= halfLen + 1e-4f; a += 0.003f) pts.Add(s.At(a, 0.0006f * Mathf.Sin(a * 300f), -0.0004f));
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    float t = (i + 0.5f) / (pts.Count - 1) * 2f - 1f;
                    Seg(wound.transform, pts[i], pts[i + 1], 0.0005f + 0.0011f * (1f - t * t), CutMat);
                }

                EquipmentTrays.Build(new[] { st.Sanitizer, st.Gloves, prep, syringe, irrigator, driver, scissors, dressing, drape });
            });
        }

        // ================================================================== 2. ABSCESS INCISION AND DRAINAGE (clinic, shin)

        // The abscess: spreading redness and the swollen dome (finer grids: the ellipse edges were stair-stepped).
        // Both wrap round the shin like the dressing (ShinWrap). Cast straight down, the redness ran off the sides of
        // the round shin and hung off it in two flaps above and below the dome.
        const float AbscessRa = 0.018f, AbscessRb = 0.015f, AbscessH = 0.007f;

        static (Mesh redness, Mesh dome) AbscessMeshes(string d, Site s)
        {
            const float er = 0.032f, ra = AbscessRa, rb = AbscessRb;
            var redness = SkinSheet(d + "/Meshes/AbscessRedness.asset", s, er, er * 0.85f, 72, 62, 0.0015f,
                (a, bb) => (a / er) * (a / er) + (bb / (er * 0.85f)) * (bb / (er * 0.85f)) > 1f, null, ShinWrap);
            var swelling = SkinSheet(d + "/Meshes/AbscessDome.asset", s, ra, rb, 48, 40, 0.0007f,
                (a, bb) => (a / ra) * (a / ra) + (bb / rb) * (bb / rb) > 1.02f, (a, bb) => Dome(a, bb, ra, rb, AbscessH), ShinWrap);
            return (redness, swelling);
        }

        /// <summary>
        /// Regenerates the skin-fitted mesh assets of the clinic procedures (drapes, dressings, abscess) in place.
        /// The prefabs reference these assets, so nothing else changes and no MAGES login is needed.
        /// Keep the sites and parameters in step with the Build* methods.
        /// </summary>
        [MenuItem("Tools/OramaVR Procedures/Refresh Level 2 skin meshes")]
        public static void RefreshSkinMeshes()
        {
            string previous = EditorSceneManager.GetActiveScene().path;
            SkinSurface.Load();
            string Dir(string f) => PB.Gen + "/" + f + "/Prefabs";

            var lac = SkinSurface.SiteOnLimb(-2.42f, 0.88f, 1.06f, 1f);
            DrapeMesh(Dir("L2_LacerationRepair"), lac, 0.035f, 0.02f);
            DressingMeshes(Dir("L2_LacerationRepair"), lac, null, ShinWrap);

            var abs = SkinSurface.SiteOnLimb(-2.32f, 0.88f, 1.06f, 1f);
            AbscessMeshes(Dir("L2_AbscessDrainage"), abs);
            DressingMeshes(Dir("L2_AbscessDrainage"), abs, (a, bb) => Dome(a, bb, AbscessRa, AbscessRb, AbscessH) + 0.002f, ShinWrap);

            var les = SkinSurface.SiteOnLimb(-3.20f, 0.70f, 0.80f, -1f);
            DrapeMesh(Dir("L2_LesionExcision"), les, 0.03f, 0.016f);
            DressingMeshes(Dir("L2_LesionExcision"), les, null, ForearmWrap);

            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            Debug.Log("OramaVR Procedures: Level 2 clinic skin meshes regenerated.");
        }

        static void BuildAbscessDrainage()
        {
            var b = NewBuilder("L2_AbscessDrainage", "AbscessDrainage");
            string d = b.PrefabDir;
            var st = NewStation(d);
            var s = SkinSurface.SiteOnLimb(-2.32f, 0.88f, 1.06f, 1f);
            const float ra = 0.018f, rb = 0.015f, h = 0.007f;
            Func<float, float, float> dome = (a, bb) => Dome(a, bb, ra, rb, h);

            var prep = Instrument(d, "ChlorhexidineApplicator", L1.TplSmall, ChlorhexV, 0, 0, 0, 0.014f);
            var syringe = Instrument(d, "LidocaineSyringe", L1.TplPen, SyringeV, 0, 1, 0, 0.014f);
            var scalpel = NeuroTool(d, "Scalpel", "Scalpel", 0, 0, 1);
            var gauze = Instrument(d, "Gauze", L1.TplSmall, GauzeV, 0, 1, 1);
            var haemostat = NeuroTool(d, "ArteryForceps", "Dissector", 0, 0, 2);
            var irrigator = Instrument(d, "IrrigationSyringe", L1.TplPen, IrrigatorV, 0, 1, 2, 0.02f);
            var ribbon = Instrument(d, "RibbonGauze", L1.TplSmall, RibbonRollV, 1, 0, 0.5f);
            var dressing = Instrument(d, "Dressing", L1.TplSmall, DressingFlatV, 1, 1, 0.5f, 0.003f);

            // Spreading redness on the skin, the swollen dome itself (both meshes follow the leg), and the yellowish
            // point where the pus is about to break through.
            var (redness, swelling) = AbscessMeshes(d, s);
            var abscess = Props.Placed(d, "Abscess", s.Centre, s.Rotation, t =>
            {
                SheetVisual(t, redness, PB.Mat("SkinRedness", new Color(0.86f, 0.5f, 0.45f), 0.3f));
                SheetVisual(t, swelling, Inflamed);
                WorldPrim(PrimitiveType.Sphere, t, s.At(0.001f, 0, h + 0.0002f), s.Rotation, new Vector3(0.006f, 0.0018f, 0.007f), PB.Mat("PusPoint", new Color(0.93f, 0.84f, 0.6f), 0.55f));
            });
            var cutPts = Line(s, -0.012f, 0.012f, 6, (a, bb) => dome(a, bb) + 0.0006f);
            var cutZone = Props.SpotZone(d, "IncisionSpots", cutPts);
            Action<Transform> openV(bool pus) => t =>
            {
                Polyline(t, Line(s, -0.012f, 0.012f, 9, (a, bb) => dome(a, bb) + 0.0004f), 0.0011f, CutMat);
                if (pus) WorldPrim(PrimitiveType.Sphere, t, s.At(0.002f, 0.001f, h + 0.0008f), s.Rotation, new Vector3(0.007f, 0.003f, 0.012f), PusMat);
            };
            var opened = Props.Placed(d, "AbscessOpen", s.Centre, s.Rotation, openV(true));
            var drained = Props.Placed(d, "AbscessDrained", s.Centre, s.Rotation, openV(false));
            var pusZone = Props.SpotZone(d, "PusSpots", new List<Vector3>
            {
                s.At(0f, 0f, h + 0.002f), s.At(0.014f, 0.006f, dome(0.014f, 0.006f) + 0.002f), s.At(-0.014f, -0.006f, dome(-0.014f, -0.006f) + 0.002f),
                s.At(0.006f, -0.012f, dome(0.006f, -0.012f) + 0.002f), s.At(-0.006f, 0.012f, dome(-0.006f, 0.012f) + 0.002f),
            });
            var prepZone = Props.SpotZone(d, "PrepSpots", new List<Vector3>
            {
                s.At(0f, 0f, h + 0.002f), s.At(0.032f, 0f, 0.002f), s.At(-0.032f, 0f, 0.002f), s.At(0.016f, 0.026f, 0.002f),
                s.At(-0.016f, 0.026f, 0.002f), s.At(0.016f, -0.026f, 0.002f), s.At(-0.016f, -0.026f, 0.002f),
            });

            // Artery forceps and irrigation syringe are held at the incision (they stay in the hand); packing is left in.
            var top = s.At(0f, 0f, h, out var n);
            // A little larger than the other skin zones: the forceps tip must stay in it for 2 s while spreading, and a
            // tight zone at skin level makes the instrument fight the leg's collider (the timer keeps resetting).
            var forcepsZone = SkinZone(d, "CavityZone", s, top, n, 0.05f);
            var irrigZone = SkinZone(d, "IrrigationZone", s, s.At(0.004f, 0f, h), n);
            Action<Transform> packingV = t =>
            {
                var pts = new List<Vector3>();
                for (int i = 0; i <= 10; i++)
                {
                    float th = i * 0.9f, r = 0.002f + i * 0.0005f;
                    pts.Add(s.At(r * Mathf.Cos(th), r * Mathf.Sin(th), h + 0.0006f));
                }

                pts.Add(s.At(0.016f, 0.004f, dome(0.016f, 0.004f) + 0.001f));
                pts.Add(s.At(0.026f, 0.006f, 0.001f));
                Polyline(t, pts, 0.0016f, L1.Gauze);
            };
            var packTarget = Props.Target(d, "PackingTarget", s.Centre, s.Rotation, packingV, 0.03f);
            var packOn = Props.Placed(d, "PackingInSitu", s.Centre, s.Rotation, packingV);

            var start = b.Start();
            b.Spawn(start, "afterPerformSteps", abscess, "Abscess");
            b.Question("Ready to drain", "A hot, red, 3 cm swelling on the shin. Which finding means it is ready for incision and drainage?",
                new[] { "Fluctuance: a soft, fluid-filled centre", "Diffuse woody hardness without a centre", "Red streaks spreading up the leg", "Pain on touch without any swelling" }, 0);
            TimeOutQuestion(b, "incision and drainage");
            HandHygiene(b, st);
            b.Gloves(st.Gloves);
            b.Rub("Prep the skin with chlorhexidine", prep, prepZone, "Chlorhexidine - paint every yellow spot, centre outwards",
                "Clean the abscess and the skin around it, centre outwards.");
            LocalAnaesthetic(b, d, s, ra + 0.008f, 0f, 0f, syringe, "the edge of the redness", st);
            b.Question("Anaesthesia in infection", "Why is the anaesthetic injected around the abscess rather than into it?",
                new[] { "Acidic pus weakens lidocaine, and injecting into it spreads infection", "Lidocaine is not licensed for use on the lower leg", "The cavity is packed later, so it needs no anaesthetic", "Injecting into the abscess makes it bleed more" }, 0);
            var cut = b.Trace<IncisionHook>("Incise the abscess", scalpel, cutZone, "Scalpel - cut over the swelling, spot by spot",
                "Make one linear incision over the most fluctuant point, along the length of the limb, deep enough to open the cavity.");
            b.Spawn(cut, "afterPerformSteps", opened, "AbscessOpen");
            var drain = b.Rub("Express the pus", gauze, pusZone, "Gauze - press each yellow spot to drain the pus",
                "Press gently around the incision and wipe the pus away. Send a swab for culture.");
            b.Destroy(drain, "afterPerformSteps", "AbscessOpen");
            b.Spawn(drain, "afterPerformSteps", drained, "AbscessDrained");
            b.Dispose("Dispose of the gauze", gauze, st.Bin, "Used gauze - drop in the bin");
            b.Hold("Break down the loculations", haemostat, forcepsZone, 2f, true, "Artery forceps - into the cut, hold the trigger to open and spread",
                "Insert the closed artery forceps into the cavity and open the jaws gently in different directions to break up pockets of pus.");
            b.Hold("Irrigate the cavity", irrigator, irrigZone, 2f, true, "Saline syringe - tip at the incision, hold the trigger to wash out",
                "Irrigate the cavity with saline until the fluid comes back clear.");
            var p = b.Insert("Pack the cavity", ribbon, packTarget, packOn, "PackingInSitu");
            b.Describe(p, "Loosely pack the cavity with ribbon gauze, leaving a tail outside so it drains and is easy to remove.");
            b.SetLabel(p, "Ribbon gauze - pack loosely into the cavity, tail outside");
            Dressing(b, d, s, dressing, (a, bb) => dome(a, bb) + 0.002f, "the packed wound", ShinWrap);
            ScalpelToSharps(b, scalpel, st);
            b.Question("After drainage", "When are antibiotics needed after draining a simple skin abscess?",
                new[] { "With spreading cellulitis, fever or immunosuppression", "Always, for every abscess that is drained", "Only when the culture grows Staphylococcus", "Only if the packing falls out within a day" }, 0);
            b.HandHygieneAfter(st.Sanitizer, gloved: true);
            b.End();
            b.Finish(_ =>
            {
                L1.AddSharps();
                EquipmentTrays.Build(new[] { st.Sanitizer, st.Gloves, prep, syringe, scalpel, gauze, haemostat, irrigator, ribbon, dressing });
            });
        }

        // ================================================================== 3. SKIN LESION EXCISION (clinic, forearm)

        static void BuildLesionExcision()
        {
            var b = NewBuilder("L2_LesionExcision", "LesionExcision");
            string d = b.PrefabDir;
            var st = NewStation(d);
            var s = SkinSurface.SiteOnLimb(-3.20f, 0.70f, 0.80f, -1f);
            Func<float, float, float> flat = (x, y) => 0f;
            const float halfA = 0.018f, halfB = 0.006f;   // 3:1 ellipse along the skin lines

            var marker = Instrument(d, "SkinMarker", L1.TplPen, MarkerV, 0, 0, 0, 0.012f);
            var prep = Instrument(d, "ChlorhexidineApplicator", L1.TplSmall, ChlorhexV, 0, 1, 0, 0.014f);
            var syringe = Instrument(d, "LidocaineSyringe", L1.TplPen, SyringeV, 0, 0, 1, 0.014f);
            var scalpel = NeuroTool(d, "Scalpel", "Scalpel", 0, 1, 1);
            var driver = NeedleDriverTool(d, 0, 0, 2);
            var scissors = NeuroTool(d, "SutureScissors", "Scissor", 0, 1, 2);
            var drape = Instrument(d, "SterileDrape", L1.TplBottle, DrapeFoldedV, 1, 0.5f, 0.4f, 0.012f);
            var dressing = Instrument(d, "Dressing", L1.TplSmall, DressingFlatV, 1, 0.5f, 1.4f, 0.003f);
            var gauze = Instrument(d, "Gauze", L1.TplSmall, GauzeV, 1, 1, 2.3f);
            var forceps = NeuroTool(d, "TissueForceps", "Anatomical Forceps", 1, 0, 2.3f);

            Action<Transform> moleV = t =>
            {
                WorldPrim(PrimitiveType.Sphere, t, s.At(0, 0, 0.0004f), s.Rotation, new Vector3(0.008f, 0.0016f, 0.0075f), MoleMat);
                WorldPrim(PrimitiveType.Sphere, t, s.At(0.0015f, 0.001f, 0.0007f), s.Rotation, new Vector3(0.004f, 0.0012f, 0.003f), MoleMat);
            };
            var mole = Props.Placed(d, "LesionMole", s.Centre, s.Rotation, moleV);
            var markPts = Ellipse(s, halfA, halfB, 12, 0.0006f, close: true);
            var markZone = Props.SpotZone(d, "MarkSpots", markPts);
            var marked = Props.Placed(d, "EllipseMarked", s.Centre, s.Rotation, t => Polyline(t, Ellipse(s, halfA, halfB, 24, 0.0004f, false), 0.0005f, MarkerInk, true));
            var cutZone = Props.SpotZone(d, "IncisionSpots", Ellipse(s, halfA, halfB, 12, 0.0006f, close: true));
            var incised = Props.Placed(d, "EllipseIncised", s.Centre, s.Rotation, t => Polyline(t, Ellipse(s, halfA, halfB, 24, 0.0003f, false), 0.0007f, CutMat, true));
            Action<Transform> specimenV = t =>
            {
                WorldPrim(PrimitiveType.Sphere, t, s.At(0, 0, -0.0005f), s.Rotation, new Vector3(halfB * 2f, 0.004f, halfA * 2f), SkinBump);
                moleV(t);
            };
            var specimen = Props.Grabbable(d, "LesionSpecimen", L1.TplSmall, s.Centre, s.Rotation, specimenV, 0.01f);
            var defect = Props.Placed(d, "ExcisionDefect", s.Centre, s.Rotation, t =>
                WorldPrim(PrimitiveType.Sphere, t, s.At(0, 0, -0.0012f), s.Rotation, new Vector3(halfB * 1.9f, 0.003f, halfA * 1.9f), L1.Wound));
            var prepZone = Props.SpotZone(d, "PrepSpots", new List<Vector3>
            {
                s.At(0f, 0f, 0.002f), s.At(0.03f, 0f, 0.002f), s.At(-0.03f, 0f, 0.002f), s.At(0.015f, 0.02f, 0.002f),
                s.At(-0.015f, 0.02f, 0.002f), s.At(0.015f, -0.02f, 0.002f), s.At(-0.015f, -0.02f, 0.002f),
            });

            var start = b.Start();
            b.Spawn(start, "afterPerformSteps", mole, "LesionMole");
            TimeOutQuestion(b, "excision");
            b.Question("Plan the excision", "A benign-looking 6 mm mole is to be excised. How is the ellipse planned?",
                new[] { "3:1 ellipse along the skin tension lines, 2 mm margin", "3:1 ellipse across the skin tension lines, 2 mm margin", "A circle cut exactly at the edge of the mole", "1:1 ellipse along the skin lines, 1 cm margin" }, 0);
            HandHygiene(b, st);
            var m = b.Trace<MarkHook>("Mark the ellipse", marker, markZone, "Skin marker - draw through the yellow spots in order",
                "Draw a 3:1 ellipse along the forearm, 2 mm clear of the lesion, before the anaesthetic distorts the skin.");
            b.Spawn(m, "afterPerformSteps", marked, "EllipseMarked");
            b.Gloves(st.Gloves);
            b.Rub("Prep the skin with chlorhexidine", prep, prepZone, "Chlorhexidine - paint every yellow spot, centre outwards",
                "Paint from the centre outwards and let it dry completely.");
            DrapeStep(b, d, s, drape, 0.03f, 0.016f);
            LocalAnaesthetic(b, d, s, halfA + 0.006f, 0f, 0f, syringe, "the tip of the ellipse", st);
            LidocaineDoseQuestion(b);
            var cut = b.Trace<IncisionHook>("Incise along the ellipse", scalpel, cutZone, "Scalpel - cut along the marked line, spot by spot",
                "Hold the blade at 90 degrees to the skin and cut through the full thickness along the marked ellipse.");
            b.Destroy(cut, "afterPerformSteps", "EllipseMarked");
            b.Spawn(cut, "afterPerformSteps", incised, "EllipseIncised");
            var lift = SpecimenWithForceps(b, d, s, st, forceps, s.At(0f, 0f, 0.001f), specimenV, "LesionInForceps",
                new[] { "LesionMole" }, "skin ellipse",
                "Grasp one tip of the ellipse with toothed forceps (never squeeze the lesion itself) and free it at the level of the subcutaneous fat.");
            b.Spawn(lift, "afterPerformSteps", defect, "ExcisionDefect");
            Haemostasis(b, d, s, gauze, st);
            Sutures(b, d, s, new[] { -0.007f, 0.007f }, halfB + 0.003f, flat, driver, scissors,
                "Close the defect with interrupted sutures; evert the edges slightly so the scar lies flat.");
            Dressing(b, d, s, dressing, null, "the wound", ForearmWrap);
            ScalpelToSharps(b, scalpel, st);
            b.Question("Send the specimen", "How is the excised lesion sent to the laboratory?",
                new[] { "In formalin, labelled, with clinical details", "Dry in a sterile pot, for microbiology", "In saline, kept in the fridge overnight", "Only if it looks suspicious to the eye" }, 0);
            b.HandHygieneAfter(st.Sanitizer, gloved: true);
            b.End();
            b.Finish(_ =>
            {
                L1.AddSharps();
                SpecimenPot();
                EquipmentTrays.Build(new[] { st.Sanitizer, st.Gloves, marker, prep, syringe, scalpel, forceps, driver, scissors, drape, dressing, gauze });
            });
        }

        // ================================================================== THEATRE: neck window of the draped patient

        /// <summary>Removes the props lying on the Mayo table (towel, kidney dish); our trays go there instead.</summary>
        static void ClearMayoTop()
        {
            var table = GameObject.Find("Scene/Tools Table");
            if (table == null) return;
            foreach (var r in table.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null && r.bounds.min.y > EquipmentTrays.Mayo.SurfaceY + 0.003f) UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
        }

        static void TheatreSetup(Station st, IEnumerable<GameObject> tools)
        {
            ClearMayoTop();
            var side = EquipmentTrays.Trolley(null, new Rect(-5.42f, 1.50f, 0.50f, 0.48f), 0.90f, PB.Mat("TraySteel", new Color(0.78f, 0.8f, 0.83f), 0.85f, 0.9f));
            side.name = "SideTrolley";
            L1.AddSharps();
            SpecimenPot();
            var list = new List<GameObject> { st.Sanitizer, st.Gloves };
            list.AddRange(tools);
            EquipmentTrays.Build(list);
        }

        /// <summary>The neck skin in the drape window (x -4.78..-4.71, z 2.77..2.91); along = across the neck (skin crease).</summary>
        static Site NeckSite() => SkinSurface.SiteAt(-4.745f, 2.84f, Vector3.forward);

        // ================================================================== 4. EPIDERMOID CYST EXCISION (theatre, neck)

        static void BuildCystExcision()
        {
            var b = NewBuilder("L2_CystExcision", "CystExcision", RoomTemplate.Theatre);
            string d = b.PrefabDir;
            var st = NewStation(d);
            var s = NeckSite();
            const float r = 0.010f, h = 0.004f;
            Func<float, float, float> dome = (a, bb) => Dome(a, bb, r, r, h);
            Func<float, float, float> flat = (x, y) => 0f;

            var syringe = Instrument(d, "LidocaineSyringe", L1.TplPen, SyringeV, 0, 0, 0, 0.014f);
            var scalpel = NeuroTool(d, "Scalpel", "Scalpel", 0, 1, 0);
            var dissector = NeuroTool(d, "DissectingScissors", "Scissor", 0, 0, 1);
            var driver = NeedleDriverTool(d, 0, 1, 1);
            var scissors = NeuroTool(d, "SutureScissors", "Scissor", 1, 0, 0);
            var dressing = Instrument(d, "Dressing", L1.TplSmall, DressingFlatV, 1, 1, 0, 0.003f);
            var forceps = NeuroTool(d, "TissueForceps", "Anatomical Forceps", 1, 0, 1);

            var cystDome = Props.Placed(d, "CystDome", s.Centre, s.Rotation, t =>
            {
                WorldPrim(PrimitiveType.Sphere, t, s.Centre, s.Rotation, new Vector3(r * 2f, h * 2f, r * 2f), SkinBump);
                WorldPrim(PrimitiveType.Sphere, t, s.At(0.001f, 0f, h - 0.0003f), s.Rotation, new Vector3(0.0018f, 0.0008f, 0.0018f), L1.Black);   // punctum
            });
            var cutZone = Props.SpotZone(d, "IncisionSpots", Line(s, -0.011f, 0.011f, 6, (a, bb) => dome(a, bb) + 0.0006f));
            var incised = Props.Placed(d, "CystIncised", s.Centre, s.Rotation, t =>
                Polyline(t, Line(s, -0.011f, 0.011f, 9, (a, bb) => dome(a, bb) + 0.0004f), 0.0008f, CutMat));
            var ring = new List<Vector3>();
            for (int i = 0; i <= 10; i++)
            {
                float th = Mathf.PI * 2f * i / 10f;
                ring.Add(s.At(0.0115f * Mathf.Cos(th), 0.0115f * Mathf.Sin(th), 0.0008f));
            }

            var dissectZone = Props.SpotZone(d, "DissectSpots", ring);
            var dissected = Props.Placed(d, "CystDissected", s.Centre, s.Rotation, t => Polyline(t, ring, 0.0009f, CutMat));
            Action<Transform> cystV = t =>
                WorldPrim(PrimitiveType.Sphere, t, s.At(0, 0, 0.001f), s.Rotation, new Vector3(r * 1.9f, h * 2.2f, r * 1.9f), CystMat);
            var cavity = Props.Placed(d, "CystCavity", s.Centre, s.Rotation, t =>
                WorldPrim(PrimitiveType.Sphere, t, s.At(0, 0, -0.0015f), s.Rotation, new Vector3(r * 1.9f, 0.003f, r * 1.9f), L1.Wound));

            var start = b.Start();
            b.Spawn(start, "afterPerformSteps", cystDome, "CystDome");
            b.Question("Recognise the lump", "A smooth, mobile 2 cm lump in the skin of the neck with a central dark punctum. What is it most likely to be?",
                new[] { "Epidermoid (sebaceous) cyst", "Lipoma", "Reactive lymph node", "Skin abscess" }, 0);
            TimeOutQuestion(b, "cyst excision");
            HandHygiene(b, st);
            var g = b.Gloves(st.Gloves);
            b.Describe(g, "The patient has been prepped and draped by the team. Put on sterile gloves without touching their outer surface.");
            LocalAnaesthetic(b, d, s, r + 0.01f, 0f, 0f, syringe, "the edge of the lump", st);
            LidocaineDoseQuestion(b);
            var cut = b.Trace<IncisionHook>("Incise over the cyst", scalpel, cutZone, "Scalpel - cut over the cyst, spot by spot",
                "A linear incision in the skin crease and through the punctum, skin only. Do not cut into the cyst wall.");
            b.Spawn(cut, "afterPerformSteps", incised, "CystIncised");
            var dis = b.Trace<DissectHook>("Dissect around the cyst", dissector, dissectZone, "Dissecting scissors - spread around the cyst, spot by spot",
                "Blunt dissection: push the closed tips in and open them to separate the cyst wall from the tissue, all the way around.");
            b.Spawn(dis, "afterPerformSteps", dissected, "CystDissected");
            var deliver = SpecimenWithForceps(b, d, s, st, forceps, s.At(0f, 0f, 0.002f), cystV, "CystInForceps",
                new[] { "CystDome", "CystIncised", "CystDissected" }, "cyst",
                "Deliver the freed cyst in one piece: hold its wall gently with the forceps, never squeeze it (a ruptured cyst recurs).");
            b.Spawn(deliver, "afterPerformSteps", cavity, "CystCavity");
            b.Question("Why remove it intact", "Why must the whole cyst wall be removed?",
                new[] { "Any wall left behind lets the cyst come back", "The wall is needed to culture the contents", "It reduces bleeding from the cyst bed", "It allows a shorter skin incision" }, 0);
            CountBeforeClosure(b);
            Sutures(b, d, s, new[] { -0.005f, 0.005f }, 0.005f, flat, driver, scissors,
                "Close the skin with interrupted sutures, 5 mm from the edges. Neck skin heals well, so small bites give a fine scar.");
            Dressing(b, d, s, dressing, null, "the wound");
            ScalpelToSharps(b, scalpel, st);
            b.Question("Sutures on the neck", "When do the neck sutures come out?",
                new[] { "After 5-7 days", "After 10-14 days", "After 1-2 days", "After 21 days" }, 0);
            b.HandHygieneAfter(st.Sanitizer, gloved: true);
            b.End();
            b.Finish(_ => TheatreSetup(st, new[] { syringe, scalpel, dissector, forceps, driver, scissors, dressing }));
        }

        // ================================================================== 5. CERVICAL LYMPH NODE EXCISION BIOPSY (theatre, neck)

        static void BuildNodeBiopsy()
        {
            var b = NewBuilder("L2_NodeBiopsy", "NodeBiopsy", RoomTemplate.Theatre);
            string d = b.PrefabDir;
            var st = NewStation(d);
            var s = NeckSite();
            Func<float, float, float> flat = (x, y) => 0f;
            const float half = 0.014f;     // 2.8 cm incision in the skin crease

            var syringe = Instrument(d, "LidocaineSyringe", L1.TplPen, SyringeV, 0, 0, 0, 0.014f);
            var scalpel = NeuroTool(d, "Scalpel", "Scalpel", 0, 1, 0);
            var retractor = Instrument(d, "Retractor", L1.TplSmall, RetractorV, 0, 0, 1, 0.014f);
            var dissector = NeuroTool(d, "DissectingScissors", "Scissor", 0, 1, 1);
            var bipolar = NeuroTool(d, "BipolarForceps", "Bipolar", 1, 0.5f, 0.2f);
            var driver = NeedleDriverTool(d, 1, 0, 1.2f);
            var scissors = NeuroTool(d, "SutureScissors", "Scissor", 1, 1, 1.2f);
            var dressing = Instrument(d, "Dressing", L1.TplSmall, DressingFlatV, 0, 0.5f, 2, 0.003f);
            var forceps = NeuroTool(d, "TissueForceps", "Anatomical Forceps", 1, 0.5f, 2.2f);

            var nodeMat = PB.Mat("LymphNode", new Color(0.78f, 0.62f, 0.6f), 0.55f);
            var cutZone = Props.SpotZone(d, "IncisionSpots", Line(s, -half, half, 7, (a, bb) => 0.0006f));
            Action<Transform> openV = t =>
            {
                // Opened skin crease: dark wound bed with the node bulging in it.
                WorldPrim(PrimitiveType.Sphere, t, s.At(0, 0, -0.0012f), s.Rotation, new Vector3(0.012f, 0.003f, half * 2f), L1.Wound);
                Polyline(t, Line(s, -half, half, 9, (a, bb) => 0.0003f), 0.0007f, CutMat);
            };
            var opened = Props.Placed(d, "NeckIncision", s.Centre, s.Rotation, openV);
            var nodeIn = Props.Placed(d, "NodeInWound", s.Centre, s.Rotation, t =>
                WorldPrim(PrimitiveType.Sphere, t, s.At(0.001f, 0f, -0.0005f), s.Rotation, new Vector3(0.009f, 0.006f, 0.012f), nodeMat));

            // Retractor holds the near skin edge back; afterwards it goes back on the tray.
            var rPose = RetractorPose(s);
            var retractorTarget = Props.Target(d, "RetractorTarget", rPose.position, rPose.rotation, RetractorV);
            var retractorIn = Props.Placed(d, "RetractorInWound", rPose.position, rPose.rotation, RetractorV);
            var retractorOut = Props.Grabbable(d, "RetractorRemovable", L1.TplSmall, rPose.position, rPose.rotation, RetractorV, 0.03f);
            Props.Rest(retractorOut, L1.Tray(0, 0, 1, 0.014f), Quaternion.Euler(0, 90, 0));

            var ring = new List<Vector3>();
            for (int i = 0; i <= 10; i++)
            {
                float th = Mathf.PI * 2f * i / 10f;
                ring.Add(s.At(0.008f * Mathf.Cos(th) + 0.001f, 0.0065f * Mathf.Sin(th), 0.0004f));
            }

            var dissectZone = Props.SpotZone(d, "DissectSpots", ring);
            var freed = Props.Placed(d, "NodeFreed", s.Centre, s.Rotation, t => Polyline(t, ring, 0.0007f, CutMat));

            // Bipolar on the small vessel at the node's hilum (deep side): held there while coagulating.
            var vessel = s.At(-0.006f, 0.002f, 0f, out var vn);
            var vesselZone = SkinZone(d, "HilarVesselZone", s, vessel, vn, 0.025f);

            Action<Transform> nodeV = t =>
                WorldPrim(PrimitiveType.Sphere, t, s.At(0.001f, 0f, -0.0005f), s.Rotation, new Vector3(0.009f, 0.006f, 0.012f), nodeMat);
            var bed = Props.Placed(d, "NodeBed", s.Centre, s.Rotation, t =>
                WorldPrim(PrimitiveType.Sphere, t, s.At(0, 0, -0.002f), s.Rotation, new Vector3(0.011f, 0.003f, 0.016f), L1.Wound));

            b.Start();
            b.Question("Why biopsy the node", "A 2.5 cm hard, painless neck node has persisted for 6 weeks. Why is it excised whole?",
                new[] { "Whole-node histology to diagnose lymphoma or metastasis", "To drain an infected node and cure the infection", "Because needle aspiration cannot be done in the neck", "To relieve pressure on the airway and vessels" }, 0);
            TimeOutQuestion(b, "lymph node biopsy");
            HandHygiene(b, st);
            var g = b.Gloves(st.Gloves);
            b.Describe(g, "The patient has been prepped and draped by the team. Put on sterile gloves without touching their outer surface.");
            LocalAnaesthetic(b, d, s, half + 0.008f, 0f, 0f, syringe, "the end of the incision line", st);
            b.Question("Know the anatomy", "Deep to a node in the anterior triangle of the neck, which structure must you protect?",
                new[] { "The internal jugular vein", "The trachea", "The thyroid gland", "The spinal accessory nerve" }, 0);
            var cut = b.Trace<IncisionHook>("Incise in the skin crease", scalpel, cutZone, "Scalpel - cut along the crease, spot by spot",
                "Cut along the natural skin crease over the node, through skin and platysma.");
            b.Spawn(cut, "afterPerformSteps", opened, "NeckIncision");
            b.Spawn(cut, "afterPerformSteps", nodeIn, "NodeInWound");
            var rt = b.Insert("Place the retractor", retractor, retractorTarget, retractorIn, "RetractorInWound");
            b.Describe(rt, "Hook the retractor under the near skin edge and hold it back to see the node.");
            b.SetLabel(rt, "Retractor - hook under the skin edge");
            var dis = b.Trace<DissectHook>("Dissect around the node", dissector, dissectZone, "Dissecting scissors - free the node, spot by spot",
                "Stay on the capsule of the node and spread gently all around it; never cut what you cannot see.");
            b.Spawn(dis, "afterPerformSteps", freed, "NodeFreed");
            b.Hold("Coagulate the hilar vessel", bipolar, vesselZone, 2f, true, "Bipolar - tips on the vessel under the node, hold the trigger to coagulate",
                "Hold the small vessel at the node's hilum between the bipolar tips and coagulate it before dividing, so the bed stays dry.");
            var lift = SpecimenWithForceps(b, d, s, st, forceps, s.At(0.001f, 0f, 0.001f), nodeV, "NodeInForceps",
                new[] { "NodeInWound", "NodeFreed" }, "lymph node",
                "Lift the freed node out intact by its surrounding fat with the forceps, never by crushing the node itself.");
            b.Spawn(lift, "afterPerformSteps", bed, "NodeBed");
            b.Question("Send the node", "Lymphoma is suspected. How should the node be sent?",
                new[] { "Fresh and urgently, for lymphoma studies", "Fixed in formalin, like any other biopsy", "In saline, with the next routine batch", "Frozen at -20 °C before it is sent" }, 0);
            var ro = b.Remove("Remove the retractor", retractorOut, "Retractor - lift it out", 0.06f, "RetractorInWound");
            b.Describe(ro, "Release the skin edge and lift the retractor out; it goes back on the tray.");
            CountBeforeClosure(b);
            Sutures(b, d, s, new[] { -0.006f, 0.006f }, 0.005f, flat, driver, scissors,
                "Close the skin in the crease with interrupted sutures, 5 mm from the edges.");
            Dressing(b, d, s, dressing, null, "the wound");
            ScalpelToSharps(b, scalpel, st);
            b.Question("Nerve at risk", "Had the node been in the posterior triangle instead, which nerve would be most at risk?",
                new[] { "Spinal accessory nerve", "Phrenic nerve", "Vagus nerve", "Marginal mandibular nerve" }, 0);
            b.HandHygieneAfter(st.Sanitizer, gloved: true);
            b.End();
            b.Finish(_ => TheatreSetup(st, new[] { syringe, scalpel, retractor, dissector, bipolar, forceps, driver, scissors, dressing }));
        }
    }
}
