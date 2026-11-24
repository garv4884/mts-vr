// Steel trays beside the patient holding every tool a procedure needs.
// MAGES spawns each tool only when its step starts, so on their own the trays would fill up one item at a
// time. Each tray slot therefore also gets a look-alike copy of its tool (no interaction) from the start; the
// runtime TrayPreview hides that copy the moment MAGES spawns the real tool in the same spot.
//
// Layouts: the counter beside the bed head (Level 1 default), a trolley beside the legs (shin procedures)
// and the Mayo table in the operating theatre. Pick one with Use() before building a procedure.
namespace OramaVR.Procedures.EditorTools
{
    using System.Collections.Generic;
    using UnityEditor;
    using UnityEngine;

    public static class EquipmentTrays
    {
        /// <summary>Where the trays, sanitizer, sharps container and specimen pot go.</summary>
        public sealed class Layout
        {
            public string Name;
            public float SurfaceY;                 // top of the counter / trolley / Mayo table
            public Vector2[] Trays;                // tray centres (x, z); col runs along -x, rows along -z
            public float TrayLength = 0.48f;       // z
            public Vector3 Sanitizer;              // pump pivot
            public Vector3 Sharps;                 // container base centre
            public Vector3 SpecimenPot;            // pot base centre
            public Vector3 Gloves;                 // sterile glove packet (centre of its base)
            public Rect? Trolley;                  // build a steel trolley under the trays (x, z rect)
            public Vector3? Bin;                   // build a clinical waste bin here (base centre) instead of using the room's
        }

        // Counter beside the bed head: x -4.85..-4.25, z -1.45..0.35, top y 1.0 (measured with ray casts).
        public static readonly Layout Counter = new Layout
        {
            Name = "Counter",
            SurfaceY = 1.0f,
            Trays = new[] { new Vector2(-4.50f, 0.07f), new Vector2(-4.50f, -0.45f) },
            Sanitizer = new Vector3(-4.50f, 1.069f, -1.18f),
            Sharps = new Vector3(-4.52f, 1.0f, -0.88f),
            SpecimenPot = new Vector3(-4.68f, 1.0f, -1.05f),
            Gloves = new Vector3(-4.36f, 1.0f, -1.30f),
        };

        // Trolley on the near side of the bed by the shins (clear of the floor bin at x -2.0..-1.66, z 0.2..0.65).
        public static readonly Layout LegTrolley = new Layout
        {
            Name = "LegTrolley",
            SurfaceY = 0.92f,
            Trays = new[] { new Vector2(-2.43f, -0.07f), new Vector2(-2.81f, -0.07f) },
            Sanitizer = new Vector3(-2.13f, 0.92f + 0.069f, 0.07f),
            Sharps = new Vector3(-2.14f, 0.92f, -0.20f),
            SpecimenPot = new Vector3(-2.14f, 0.92f, 0.07f),
            Gloves = new Vector3(-2.13f, 0.92f, -0.05f),
            Trolley = new Rect(-3.02f, -0.345f, 1.0f, 0.55f),
        };

        // Theatre: two trays on the Mayo table top (x -4.58..-4.09, z 1.55..2.41, y 0.91); sanitizer, sharps and
        // specimen pot on a side trolley at the trainee's left; a clinical waste bin beside it.
        public static readonly Layout Mayo = new Layout
        {
            Name = "Mayo",
            SurfaceY = 0.912f,
            Trays = new[] { new Vector2(-4.335f, 2.17f), new Vector2(-4.335f, 1.77f) },
            TrayLength = 0.40f,
            Sanitizer = new Vector3(-5.30f, 0.90f + 0.069f, 1.70f),
            Sharps = new Vector3(-5.05f, 0.90f, 1.66f),
            SpecimenPot = new Vector3(-5.16f, 0.90f, 1.88f),
            Gloves = new Vector3(-5.33f, 0.90f, 1.88f),
            Bin = new Vector3(-5.00f, 0f, 1.20f),
        };

        public static Layout Current { get; private set; } = Counter;

        public static void Use(Layout layout) => Current = layout ?? Counter;

        public static float CounterY => Current.SurfaceY;
        public static float FloorY => Current.SurfaceY + 0.008f;   // tray floor

        /// <summary>Hand sanitizer pump and sharps container of the current layout.</summary>
        public static Vector3 SanitizerPos => Current.Sanitizer;
        public static Vector3 SharpsPos => Current.Sharps;

        private const float TrayWidth = 0.36f;

        /// <summary>
        /// World position of a tray slot. tray 0 is nearest the patient. col 0 is the trainee side of the tray,
        /// col 1 the far side; row 0..2 runs along the tray. Fractions are allowed.
        /// </summary>
        public static Vector3 Slot(int tray, float col, float row, float height)
        {
            var c = Current.Trays[Mathf.Min(tray, Current.Trays.Length - 1)];
            float step = Current.TrayLength / 3.2f;
            float x = c.x + 0.09f - col * 0.18f;
            float z = c.y + step - row * step;
            return new Vector3(x, FloorY + height * 0.5f + 0.002f, z);
        }

        /// <summary>Adds the trays (and trolley / bin for the layout) and look-alike copies of <paramref name="tools"/>.</summary>
        public static GameObject Build(IEnumerable<GameObject> tools)
        {
            var old = GameObject.Find("EquipmentTrays");
            if (old != null) Object.DestroyImmediate(old);

            var root = new GameObject("EquipmentTrays");
            var steel = PB.Mat("TraySteel", new Color(0.78f, 0.8f, 0.83f), 0.85f, 0.9f);
            foreach (var c in Current.Trays) Tray(root.transform, new Vector3(c.x, CounterY, c.y), Current.TrayLength, steel);
            if (Current.Trolley.HasValue) Trolley(root.transform, Current.Trolley.Value, Current.SurfaceY, steel);
            if (Current.Bin.HasValue) WasteBin(root.transform, Current.Bin.Value);

            var seen = new HashSet<GameObject>();
            foreach (var prefab in tools)
            {
                if (prefab == null || !seen.Add(prefab)) continue;
                var copy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                copy.transform.SetPositionAndRotation(prefab.transform.position, prefab.transform.rotation);
                StripToVisual(copy);
                copy.name = TrayPreview.GhostPrefix + prefab.name;
                copy.transform.SetParent(root.transform, true);
            }

            root.AddComponent<TrayPreview>();
            return root;
        }

        private static void Tray(Transform parent, Vector3 pos, float length, Material m)
        {
            var t = new GameObject("Tray").transform;
            t.SetParent(parent, false);
            t.position = pos;
            float w = TrayWidth, l = length, h = 0.025f, th = 0.006f;
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.004f, 0), Vector3.zero, new Vector3(w, 0.008f, l), m, "Base");
            PB.Prim(PrimitiveType.Cube, t, new Vector3(w * 0.5f, h * 0.5f, 0), Vector3.zero, new Vector3(th, h, l), m, "Rim");
            PB.Prim(PrimitiveType.Cube, t, new Vector3(-w * 0.5f, h * 0.5f, 0), Vector3.zero, new Vector3(th, h, l), m, "Rim");
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, h * 0.5f, l * 0.5f), Vector3.zero, new Vector3(w, h, th), m, "Rim");
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, h * 0.5f, -l * 0.5f), Vector3.zero, new Vector3(w, h, th), m, "Rim");
            // Floor collider only, so loose items rest on the tray instead of sinking to the counter.
            var col = t.gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.004f, 0);
            col.size = new Vector3(w, 0.008f, l);
        }

        /// <summary>Steel instrument trolley: top shelf at <paramref name="top"/>, lower shelf, four legs on castors.</summary>
        public static GameObject Trolley(Transform parent, Rect r, float top, Material steel)
        {
            var t = new GameObject("InstrumentTrolley").transform;
            t.SetParent(parent, false);
            t.position = new Vector3(r.center.x, 0f, r.center.y);
            var dark = PB.Mat("RubberBlack", new Color(0.06f, 0.06f, 0.07f), 0.45f);
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, top - 0.01f, 0), Vector3.zero, new Vector3(r.width, 0.02f, r.height), steel, "Top");
            PB.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.25f, 0), Vector3.zero, new Vector3(r.width, 0.015f, r.height), steel, "Shelf");
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -1 : 1) * (r.width * 0.5f - 0.02f), z = (i < 2 ? -1 : 1) * (r.height * 0.5f - 0.02f);
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(x, (top - 0.02f) * 0.5f + 0.04f, z), Vector3.zero, new Vector3(0.022f, (top - 0.06f) * 0.5f, 0.022f), steel, "Leg");
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(x, 0.03f, z), new Vector3(0, 0, 90), new Vector3(0.05f, 0.012f, 0.05f), dark, "Castor");
            }

            var col = t.gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0, top * 0.5f, 0);
            col.size = new Vector3(r.width, top, r.height);
            return t.gameObject;
        }

        private static void WasteBin(Transform parent, Vector3 pos)
        {
            var t = new GameObject("ClinicalWasteBin").transform;
            t.SetParent(parent, false);
            t.position = pos;
            var yellow = PB.Mat("ClinicalWasteYellow", new Color(0.95f, 0.78f, 0.1f), 0.4f);
            var dark = PB.Mat("RubberBlack", new Color(0.06f, 0.06f, 0.07f), 0.45f);
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.22f, 0), Vector3.zero, new Vector3(0.34f, 0.22f, 0.34f), yellow, "Body");
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.442f, 0), Vector3.zero, new Vector3(0.355f, 0.006f, 0.355f), dark, "Rim");
            PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.44f, 0), Vector3.zero, new Vector3(0.3f, 0.004f, 0.3f), dark, "Opening");
        }

        /// <summary>Removes everything but transforms, meshes and renderers (also colliders and particles).</summary>
        public static void StripToVisual(GameObject go)
        {
            for (int pass = 0; pass < 5; pass++)
            {
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer) continue;
                    if (pass == 0 && !(c is MonoBehaviour)) continue; // scripts first: they [RequireComponent] the rest
                    if (IsRequiredByAnother(c)) continue; // removed in a later pass, once its dependants are gone
                    Object.DestroyImmediate(c);
                }
            }
        }

        // True when another component on the same GameObject [RequireComponent]s this one. Destroying it now
        // would fail and log "Can't remove X because Y depends on it" (e.g. Grabbable under ToolInteractor).
        internal static bool IsRequiredByAnother(Component c)
        {
            foreach (var other in c.GetComponents<Component>())
            {
                if (other == null || other == c) continue;
                foreach (RequireComponent rc in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if ((rc.m_Type0 != null && rc.m_Type0.IsInstanceOfType(c)) ||
                        (rc.m_Type1 != null && rc.m_Type1.IsInstanceOfType(c)) ||
                        (rc.m_Type2 != null && rc.m_Type2.IsInstanceOfType(c)))
                        return true;
                }
            }

            return false;
        }
    }
}
