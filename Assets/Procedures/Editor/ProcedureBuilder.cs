// Code-driven authoring for MAGES procedures.
//
// A MAGES procedure is: a chain of action-node assets (BaseActionData ScriptableObjects linked through
// nextActions/prevActions) + a SceneGraphData asset whose root is the first node + a "Project" bundle
// asset that points the Hub at that scenegraph + per-node analytics assets under
// Resources/Analytics/Resources/<scenegraph name>/ + a scene whose Hub uses the bundle.
//
// Instead of hand-placing nodes in the graph editor, this builder COPIES the Vaccine sample's nodes as
// templates (so every MAGES default, effect and UI reference stays exactly as ORamaVR authored it) and
// only rewrites the fields that differ. Re-running a build regenerates the procedure from scratch.
namespace OramaVR.Procedures.EditorTools
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using MAGES;
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;
    using Object = UnityEngine.Object;

    /// <summary>Paths, materials and primitive helpers shared by all procedure builds.</summary>
    public static class PB
    {
        public const string Root = "Assets/Procedures";
        public const string Gen = Root + "/Generated";
        public const string Shared = Gen + "/Shared";
        public const string Vaccine = "Assets/Samples/ORamaVR Creator - Core/5.5.4/Vaccine Scene";
        public const string TemplateNodes = Vaccine + "/Resources/Nodes/";
        public const string VPrefabs = Vaccine + "/Resources/Prefabs/";
        public const string VAnalytics = Vaccine + "/Resources/Analytics/Resources/VaccineScenegraph/";
        public const string VaccineScene = Vaccine + "/Scenes/MAGESVaccineScene.unity";
        public const string VaccineBundle = Vaccine + "/Vaccine Project.asset";
        public const string Neuro = "Assets/Samples/ORamaVR Creator - Core/5.5.4/Neuromonitoring Scene";

        public static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) throw new Exception("Missing asset: " + path);
            return a;
        }

        public static Material Mat(string name, Color color, float smoothness = 0.35f, float metallic = 0f, Color? emission = null)
        {
            string dir = Shared + "/Materials";
            EnsureFolder(dir);
            string path = dir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create) mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (create) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Visual-only primitive (its collider is removed).</summary>
        public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 scale, Material mat, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (name != null) go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = localEuler;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // small props: no shadow cost on Quest
            return go;
        }

        public static GameObject SavePrefab(GameObject go, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>Bounds of all meshes under <paramref name="content"/>, in <paramref name="root"/>'s local space.</summary>
        public static Bounds LocalBounds(Transform root, Transform content)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in content.GetComponentsInChildren<MeshFilter>())
            {
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        public static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName);
                if (t != null) return t;
            }
            throw new Exception("Type not found: " + fullName);
        }
    }

    /// <summary>Creates the props (prefabs) that actions spawn. Positions are WORLD positions in the treatment room.</summary>
    public static class Props
    {
        /// <summary>
        /// A grabbable tool built from an existing MAGES interactable template (keeps its Rigidbody, Grabbable settings
        /// and authored hand poses) with the visuals/colliders replaced by <paramref name="visual"/>.
        /// </summary>
        public static GameObject Grabbable(string dir, string name, string templatePrefab, Vector3 pos, Quaternion rot, Action<Transform> visual, float mass = 0.15f)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(PB.Load<GameObject>(templatePrefab));
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, UnityEditor.InteractionMode.AutomatedAction);
            go.name = name;
            for (int i = go.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(go.transform.GetChild(i).gameObject);
            RemoveComponent(go, "InteractableAnimationController");
            RemoveComponent(go, "Animator");
            RemoveComponent(go, "LiquidRenderer");
            foreach (var c in go.GetComponents<Collider>()) Object.DestroyImmediate(c);
            if (go.TryGetComponent<MeshRenderer>(out var mr)) Object.DestroyImmediate(mr);
            if (go.TryGetComponent<MeshFilter>(out var mf)) Object.DestroyImmediate(mf);

            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one;
            var vis = new GameObject("Visual").transform;
            vis.SetParent(go.transform, false);
            visual(vis);

            // The pen-grip template (Vaccine syringe) has its plunger on +Z and needle on -Z, and its hand pose is
            // authored for that; our syringe-like visuals point the needle along +Z, so the hand held them back to
            // front (needle towards the palm, Quest feedback). Turn the visual round to match the pose.
            // (Not the cannula needle, which starts already inserted in the vein in its own pose.)
            if (templatePrefab == Level1Procedures.TplPen && name != "CannulaNeedle") vis.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var bounds = PB.LocalBounds(go.transform, vis);
            var colGo = new GameObject("Colliders");
            colGo.transform.SetParent(go.transform, false);
            var box = colGo.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = GrabSize(bounds.size);
            SetGrabbableColliders(go, box);

            if (go.TryGetComponent<Rigidbody>(out var rb))
            {
                rb.mass = mass;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.maxAngularVelocity = 20f; // thin, light props have a tiny inertia; keep spins bounded
                go.AddComponent<PropGuard>();
            }

            // Released tools glide back to where they spawned (their tray slot) instead of being destroyed.
            go.AddComponent<ToolRest>();
            return PB.SavePrefab(go, dir + "/" + name + ".prefab");
        }

        /// <summary>
        /// Makes an interactable stay exactly where it spawns (kinematic) instead of dropping onto whatever is
        /// below it. <paramref name="movableWhenGrabbed"/>: true for Remove objects (attached to the patient /
        /// pole until the trainee pulls them off), false for Activate objects (held in place and pressed).
        /// </summary>
        public static void Anchor(GameObject prefab, bool movableWhenGrabbed)
        {
            if (prefab == null) return;
            string path = AssetDatabase.GetAssetPath(prefab);
            if (string.IsNullOrEmpty(path)) return;

            // Never modify shared sample prefabs (e.g. the Vaccine scene's SyringeAdminister, already kinematic).
            if (!path.StartsWith(PB.Gen + "/")) return;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.TryGetComponent<Rigidbody>(out var rb))
                {
                    rb.isKinematic = true;
                    rb.useGravity = true;
                }

                var grabbable = root.GetComponent("Grabbable");
                if (grabbable != null)
                {
                    SetProperty(grabbable, "DisableKinematicOnSelectEnter", movableWhenGrabbed);
                    SetProperty(grabbable, "EnableKinematicOnSelectExit", false);
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Where a tool returns when the trainee lets go of it (<see cref="ToolRest"/>). Used for items that
        /// spawn on the patient (cuff, oximeter, retractor ...) so they go back onto the tray, not the body.
        /// </summary>
        public static void Rest(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            if (string.IsNullOrEmpty(path) || !path.StartsWith(PB.Gen + "/")) return;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var rest = root.GetComponent<ToolRest>() ?? root.AddComponent<ToolRest>();
                rest.SetRest(pos, rot);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetProperty(Component c, string property, bool value)
        {
            var p = c.GetType().GetProperty(property);
            if (p != null && p.CanWrite) p.SetValue(c, value);
            else Debug.LogWarning("ProcedureBuilder: " + c.GetType().Name + "." + property + " not writable");
        }

        /// <summary>
        /// Grab volume for a prop: the two larger axes are at least 4.5 cm so small items (finger clip,
        /// cannula, swab) are easy to hover and grab with a hand; the thinnest axis keeps the real thickness
        /// (min 1.5 cm) so flat items still lie flat on the counter / patient.
        /// </summary>
        internal static Vector3 GrabSize(Vector3 size)
        {
            const float minGrab = 0.045f, minThin = 0.015f;
            int thin = size.x <= size.y && size.x <= size.z ? 0 : (size.y <= size.z ? 1 : 2);
            for (int i = 0; i < 3; i++) size[i] = Mathf.Max(size[i], i == thin ? minThin : minGrab);
            return size;
        }

        /// <summary>An exact copy of an existing interactable prefab, moved to a new world pose.</summary>
        public static GameObject CopyAt(string dir, string name, string sourcePrefab, Vector3 pos, Quaternion rot)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(PB.Load<GameObject>(sourcePrefab));
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, UnityEditor.InteractionMode.AutomatedAction);
            go.name = name;
            go.transform.SetPositionAndRotation(pos, rot);
            return PB.SavePrefab(go, dir + "/" + name + ".prefab");
        }

        /// <summary>Insert target: the visual (MAGES turns it into the green hologram) plus a trigger collider.</summary>
        public static GameObject Target(string dir, string name, Vector3 pos, Quaternion rot, Action<Transform> visual, float padding = 0.015f)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, rot);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(go.transform, false);
            visual(vis);
            var b = PB.LocalBounds(go.transform, vis);
            var colGo = new GameObject("Collider");
            colGo.transform.SetParent(go.transform, false);
            var box = colGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = b.center;
            box.size = b.size + Vector3.one * padding;
            return PB.SavePrefab(go, dir + "/" + name + ".prefab");
        }

        /// <summary>A non-interactive object left in place after an action (spawned with a SpawnStep).</summary>
        public static GameObject Placed(string dir, string name, Vector3 pos, Quaternion rot, Action<Transform> visual)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, rot);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(go.transform, false);
            visual(vis);
            return PB.SavePrefab(go, dir + "/" + name + ".prefab");
        }

        /// <summary>Use-action target zone: trigger box with a glowing ring marking where to apply the tool.</summary>
        public static GameObject Zone(string dir, string name, Vector3 pos, Quaternion rot, Vector3 size, bool ring = true)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, rot);
            var colGo = new GameObject("Collider");
            colGo.transform.SetParent(go.transform, false);
            var box = colGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            if (ring)
            {
                // Thin glowing ring (segments) lying at the bottom of the zone: marks the spot without hiding it.
                var m = PB.Mat("ZoneRing", new Color(0.2f, 1f, 0.45f, 1f), 0.2f, 0f, new Color(0.15f, 0.9f, 0.35f) * 1.5f);
                float r = Mathf.Min(size.x, size.z) * 0.5f;
                const int segs = 24;
                float segLen = 2f * Mathf.PI * r / segs * 1.05f;
                for (int i = 0; i < segs; i++)
                {
                    var segRot = Quaternion.Euler(0, 360f * i / segs, 0);
                    var seg = PB.Prim(PrimitiveType.Cube, go.transform, segRot * new Vector3(r, -size.y * 0.5f + 0.002f, 0), Vector3.zero, new Vector3(0.005f, 0.002f, segLen), m, "Ring");
                    seg.transform.localRotation = segRot;
                }
            }
            return PB.SavePrefab(go, dir + "/" + name + ".prefab");
        }

        /// <summary>
        /// Use zone whose children "Spot_00", "Spot_01" ... (world points on the skin, in order) are the spots
        /// RubHook / TraceHook show. The trigger box covers all points (MAGES needs one; the hook disables it).
        /// </summary>
        public static GameObject SpotZone(string dir, string name, IList<Vector3> points)
        {
            var b = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) b.Encapsulate(p);
            var go = new GameObject(name);
            go.transform.position = b.center;
            var colGo = new GameObject("Collider");
            colGo.transform.SetParent(go.transform, false);
            var box = colGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = b.size + new Vector3(0.03f, 0.03f, 0.03f);
            for (int i = 0; i < points.Count; i++)
            {
                var s = new GameObject("Spot_" + i.ToString("00"));
                s.transform.SetParent(go.transform, false);
                s.transform.position = points[i];
            }

            return PB.SavePrefab(go, dir + "/" + name + ".prefab");
        }

        private static void RemoveComponent(GameObject go, string typeName)
        {
            foreach (var c in go.GetComponents<Component>())
            {
                if (c != null && c.GetType().Name == typeName) Object.DestroyImmediate(c);
            }
        }

        private static void SetGrabbableColliders(GameObject go, Collider col)
        {
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null || c.GetType().Name != "Grabbable") continue;
                var so = new SerializedObject(c);
                var list = so.FindProperty("grabbableColliders");
                if (list != null && list.isArray)
                {
                    list.arraySize = 1;
                    list.GetArrayElementAtIndex(0).objectReferenceValue = col;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    /// <summary>
    /// The room a procedure is built in: the sample scene that is copied, the MAGES bundle (UI theme and
    /// module settings made for that room), the start / end nodes and where question panels appear.
    /// </summary>
    public sealed class RoomTemplate
    {
        public string Name;
        public string ScenePath;
        public string BundlePath;
        public string StartNode;   // full asset path of the "Operation Start" node to copy
        public string EndNode;
        public bool KeepStartSteps;
        public string[] DestroyOnStart = new string[0];   // UI clones the start node removes (when its steps are not kept)
        public Vector3? QuestionPosition;

        // Panels from another sample made for this room (prefab positions are authored per room). The start / end
        // nodes and analytics stay the Vaccine ones (they score and close the session correctly); only the panel
        // prefabs they spawn are taken from these sample assets.
        public string UiStartNode;      // node whose operationStartUI / avatarCustomizationUI are used
        public string UiEndNode;        // node whose operationEndUI is used
        public string UiAnalytics;      // analytics module whose Session Overview prefab is used

        /// <summary>Vaccine treatment room (Level 1 and the clinic procedures of Level 2).</summary>
        public static readonly RoomTemplate Clinic = new RoomTemplate
        {
            Name = "Clinic",
            ScenePath = PB.VaccineScene,
            BundlePath = PB.VaccineBundle,
            StartNode = PB.TemplateNodes + "Operation Start.asset",
            EndNode = PB.TemplateNodes + "Operation End.asset",
            KeepStartSteps = true,
        };

        /// <summary>Neuromonitoring operating theatre: draped patient with the neck exposed, Mayo table, OR lights.</summary>
        public static readonly RoomTemplate Theatre = new RoomTemplate
        {
            Name = "Theatre",
            ScenePath = PB.Neuro + "/Scenes/Neuromonitoring.unity",
            // The Neuromonitoring bundle / nodes never close the analytics session for our scenegraphs (no
            // Session Overview, and the main menu breaks on return), so the theatre uses the Vaccine ones.
            BundlePath = PB.VaccineBundle,
            StartNode = PB.TemplateNodes + "Operation Start.asset",
            EndNode = PB.TemplateNodes + "Operation End.asset",
            KeepStartSteps = true,
            // The Neuromonitoring sample's own start menu, exit panel and report: they appear exactly where they do
            // in that sample (start menu in front of the grey monitor box, report beside the hanging monitor).
            UiStartNode = PB.Neuro + "/Resources/Nodes/Operation Start.asset",
            UiEndNode = PB.Neuro + "/Resources/Nodes/Operation End.asset",
            UiAnalytics = PB.Neuro + "/Modules/MAGESAnalytics.asset",
            DestroyOnStart = new[] { "OperationStartNeuromonitoring(Clone)", "NetworkingUINeuromonitoring(Clone)", "CharacterCustomizationCanvasNeuromonitoring(Clone)" },
            // Questions appear where the Neuromonitoring start menu was (in front of the grey monitor box), a little higher.
            QuestionPosition = new Vector3(-4.64f, 1.62f, 3.39f),
        };
    }

    /// <summary>Builds one procedure: nodes, scenegraph, analytics, bundle and scene.</summary>
    public sealed class ProcedureBuilder
    {
        private static readonly string[] StepPhases =
            { "beforeInitializeSteps", "afterInitializeSteps", "beforePerformSteps", "afterPerformSteps", "beforeUndoSteps", "afterUndoSteps" };

        private readonly List<BaseActionData> nodes = new List<BaseActionData>();
        private readonly Dictionary<BaseActionData, string> analyticsTemplate = new Dictionary<BaseActionData, string>();

        public string Name { get; }
        public string SceneName { get; }
        public string SceneGraphName { get; }
        public string Folder { get; }
        public string PrefabDir => Folder + "/Prefabs";

        /// <summary>Room (scene, bundle, start/end nodes) this procedure is built in.</summary>
        public RoomTemplate Room { get; set; } = RoomTemplate.Clinic;

        /// <summary>Overall time objectives (minutes): strict and relaxed. Level 2 procedures are longer.</summary>
        public float StrictMinutes { get; set; } = 5f;

        public float RelaxedMinutes { get; set; } = 8f;
        private string NodeDir => Folder + "/Nodes";

        /// <param name="sceneName">Scene file name, also used by SceneManager.LoadScene from the menu.</param>
        public ProcedureBuilder(string folderName, string sceneName, string sceneGraphName)
        {
            Name = folderName;
            SceneName = sceneName;
            SceneGraphName = sceneGraphName;
            Folder = PB.Gen + "/" + folderName;

            // Fresh nodes / analytics each build; prefabs are overwritten in place (keeps GUIDs stable).
            AssetDatabase.DeleteAsset(NodeDir);
            AssetDatabase.DeleteAsset(Folder + "/Resources");
            PB.EnsureFolder(NodeDir);
            PB.EnsureFolder(PrefabDir);
        }

        // ------------------------------------------------------------------ nodes

        public BaseActionData Start()
        {
            var a = Copy(Room.StartNode, "Operation Start", null, keepSteps: Room.KeepStartSteps);
            foreach (var ui in Room.DestroyOnStart) Destroy(a, "afterPerformSteps", ui);
            if (Room.UiStartNode != null) CopyFields(Room.UiStartNode, a, "operationStartUI", "avatarCustomizationUI");
            return a;
        }

        public BaseActionData End()
        {
            // The Session Overview appears where its prefab says: clinic back wall (ReportGuide points the trainee to
            // it), or beside the hanging monitor in the theatre (Neuromonitoring report prefab).
            var a = Copy(Room.EndNode, "Operation End", null);
            if (Room.UiEndNode != null) CopyFields(Room.UiEndNode, a, "operationEndUI");
            return a;
        }

        /// <summary>Copies object-reference fields (UI prefabs) from another node asset onto <paramref name="a"/>.</summary>
        private static void CopyFields(string sourceNode, Object a, params string[] fields)
        {
            var src = new SerializedObject(PB.Load<Object>(sourceNode));
            Edit(a, so =>
            {
                foreach (var f in fields)
                {
                    var from = src.FindProperty(f);
                    var to = so.FindProperty(f);
                    if (from == null || to == null) throw new Exception("UI field " + f + " not found");
                    to.objectReferenceValue = from.objectReferenceValue;
                }
            });
        }

        public BaseActionData Question(string title, string question, string[] answers, int correctIndex)
        {
            var a = Copy("Injection Question", title, "Injection Question");

            // Shuffle: the correct answer goes to a position derived from the title (stable across rebuilds).
            int k = ShuffleSlot(title, answers.Length);
            var ordered = new List<string>();
            for (int i = 0; i < answers.Length; i++) if (i != correctIndex) ordered.Add(answers[i]);
            ordered.Insert(k, answers[correctIndex]);
            answers = ordered.ToArray();
            correctIndex = k;
            if (Room.QuestionPosition.HasValue) Script<QuestionFaceHook>(a); // panel rotation is made for the Vaccine room
            Edit(a, so =>
            {
                if (Room.QuestionPosition.HasValue) so.FindProperty("questionPosition").vector3Value = Room.QuestionPosition.Value;
                so.FindProperty("question").stringValue = question;
                var list = so.FindProperty("answers");
                list.arraySize = answers.Length;
                for (int i = 0; i < answers.Length; i++)
                {
                    var el = list.GetArrayElementAtIndex(i);
                    el.FindPropertyRelative("answerText").stringValue = answers[i];
                    el.FindPropertyRelative("correct").boolValue = i == correctIndex;
                }
            });
            return a;
        }

        /// <param name="placed">Optional object left in place after the insert (spawned by a SpawnStep, named <paramref name="placedName"/>).</param>
        public BaseActionData Insert(string title, GameObject tool, GameObject target, GameObject placed = null, string placedName = null)
        {
            var a = Copy("Insert the syringe into the arm", title, "Insert the syringe into the arm");
            Edit(a, so =>
            {
                so.FindProperty("insertObject.actionObject").objectReferenceValue = tool;
                so.FindProperty("finalPosition.actionObject").objectReferenceValue = target;
            });
            if (placed != null) Spawn(a, "afterPerformSteps", placed, placedName);
            return a;
        }

        /// <param name="keepTool">Leave the tool in the hand after the step (default). Only disposal steps
        /// remove it (it then drops into the bin, see DisposeHook); a tool must never vanish from the hand.</param>
        public BaseActionData Use(string title, GameObject tool, GameObject[] zones, float seconds, bool requiresTrigger = false, bool keepTool = true)
        {
            var a = Copy("Disinfect skin area", title, "Insert the syringe into the arm");
            Edit(a, so =>
            {
                so.FindProperty("useObject.actionObject").objectReferenceValue = tool;
                so.FindProperty("useObject.destroyOnPerform").boolValue = !keepTool;
                var list = so.FindProperty("useColliders.actionGameObjectList");
                list.arraySize = zones.Length;
                for (int i = 0; i < zones.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = zones[i];
                so.FindProperty("useTime").floatValue = seconds;
                so.FindProperty("requiresActivation").boolValue = requiresTrigger;
            });
            return a;
        }

        /// <param name="replacesPlaced">Name of a placed object to delete when this step starts (the removable copy replaces it).</param>
        /// <param name="lockAxis">RemoveActionData.LockAxis: 0 None (pull off in any direction - default; a cuff,
        /// clip, dressing or bag has no meaningful local axis), 5 Z (slide along local Z, e.g. a needle).</param>
        public BaseActionData Remove(string title, GameObject removable, string label, float pullDistance = 0.08f, string replacesPlaced = null, bool keepObject = true, int lockAxis = 0)
        {
            var a = Copy("Remove the syringe from the arm", title, "Insert the syringe into the arm");
            Props.Anchor(removable, movableWhenGrabbed: true);
            Edit(a, so =>
            {
                so.FindProperty("removeObject.actionObject").objectReferenceValue = removable;
                so.FindProperty("removeObject.destroyOnPerform").boolValue = !keepObject;
                so.FindProperty("releaseDistance").floatValue = pullDistance;
                so.FindProperty("axisToLock").enumValueIndex = lockAxis;
            });
            SetLabel(a, label);
            if (replacesPlaced != null) Destroy(a, "beforeInitializeSteps", replacesPlaced);
            return a;
        }

        /// <param name="fixedInPlace">The object stays where it is (suture in the wound, clamp on the tubing,
        /// pump on the counter) and the hand locks onto it while pressing, as with the Vaccine syringe. Otherwise
        /// it follows the hand and glides back to its spot on release (bulb, glove pack).</param>
        public BaseActionData Activate(string title, GameObject tool, int presses, string label, bool keepObject = true, bool fixedInPlace = false)
        {
            var a = Copy("Activate Syringe", title, "Insert the syringe into the arm");
            if (fixedInPlace)
            {
                Props.Anchor(tool, movableWhenGrabbed: false);
                Script<FreezeInPlaceHook>(a);
            }
            else
            {
                // Rests in place until grabbed, then follows the hand; PressableTool squeezes it on each press
                // and returns it to its spot on release. (Sample prefabs such as the vaccine syringe are left alone.)
                Props.Anchor(tool, movableWhenGrabbed: true);
                if (AssetDatabase.GetAssetPath(tool).StartsWith(PB.Gen + "/")) Script<PressableHook>(a);
            }
            Edit(a, so =>
            {
                so.FindProperty("activateObject.actionObject").objectReferenceValue = tool;
                so.FindProperty("activateObject.destroyOnPerform").boolValue = !keepObject;
                so.FindProperty("numberOfActivations").intValue = presses;
            });
            SetLabel(a, label);
            return a;
        }

        // ------------------------------------------------------------------ node extras

        public ProcedureBuilder Script<T>(BaseActionData a) where T : MonoBehaviour
        {
            AddScriptTo<T>(a);
            return this;
        }

        /// <summary>Adds an attached script to any node (also the Vaccine sample nodes); no duplicates.</summary>
        public static void AddScriptTo<T>(Object node) where T : MonoBehaviour
        {
            string name = typeof(T).AssemblyQualifiedName;
            Edit(node, so =>
            {
                var list = so.FindProperty("attachedScripts");
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).stringValue == name) return;
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = name;
            });
        }

        public void Spawn(BaseActionData a, string phase, GameObject what, string objectName)
        {
            AddStep(a, phase, "MAGES.SceneGraph.SpawnStep", p =>
            {
                p.FindPropertyRelative("description").stringValue = "Spawn " + objectName;
                p.FindPropertyRelative("what").objectReferenceValue = what;
                p.FindPropertyRelative("objectName").stringValue = objectName;
            });
        }

        public void Destroy(BaseActionData a, string phase, string scenePath)
        {
            AddStep(a, phase, "MAGES.SceneGraph.DestroyStep", p =>
            {
                p.FindPropertyRelative("description").stringValue = "Destroy";
                p.FindPropertyRelative("scenePath").stringValue = scenePath;
            });
        }

        /// <summary>
        /// One-line instruction floating over the step's object (MAGES LabelEffect). Templates without a label
        /// effect get one copied from the Vaccine "Dispose the Syringe" node.
        /// </summary>
        public void SetLabel(BaseActionData a, string text) => SetLabelOn(a, text);

        public static void SetLabelOn(Object node, string text)
        {
            Edit(node, so =>
            {
                var fx = so.FindProperty("effects.effects");
                var label = FindLabel(fx);
                if (label == null)
                {
                    fx.arraySize++;
                    label = fx.GetArrayElementAtIndex(fx.arraySize - 1);
                    label.managedReferenceValue = LabelTemplate();
                }

                label.FindPropertyRelative("showOnInteractable").boolValue = true;
                label.FindPropertyRelative("interactableItemLabel").stringValue = text;
                label.FindPropertyRelative("interactableTextAppearance").enumValueIndex = 3;
            });
        }

        private static SerializedProperty FindLabel(SerializedProperty fx)
        {
            for (int i = 0; i < fx.arraySize; i++)
            {
                var el = fx.GetArrayElementAtIndex(i);
                if (el.managedReferenceFullTypename != null && el.managedReferenceFullTypename.Contains("LabelEffectData")) return el;
            }
            return null;
        }

        private static object LabelTemplate()
        {
            var src = new SerializedObject(PB.Load<BaseActionData>(PB.TemplateNodes + "Dispose the Syringe.asset"));
            var label = FindLabel(src.FindProperty("effects.effects"));
            if (label == null) throw new Exception("Label template not found");
            var clone = typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var copy = clone.Invoke(label.managedReferenceValue, null);
            var dataField = copy.GetType().GetField("labelData", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            if (dataField != null && dataField.GetValue(copy) != null) dataField.SetValue(copy, clone.Invoke(dataField.GetValue(copy), null));
            return copy;
        }

        private static int ShuffleSlot(string title, int count)
        {
            int h = 7;
            foreach (char c in title) h = unchecked(h * 31 + c);
            return (int)((uint)h % (uint)count);
        }

        /// <summary>Clean / wipe step: glowing spots on the zone that the trainee rubs off with the tool (<see cref="RubHook"/>).</summary>
        public BaseActionData Rub(string title, GameObject tool, GameObject zone, string label, string description, bool keepTool = true)
        {
            var a = Use(title, tool, new[] { zone }, 1f, keepTool: keepTool);
            Script<RubHook>(a);
            SetLabel(a, label);
            Describe(a, description);
            return a;
        }

        /// <summary>
        /// Ordered trace with the tool's "Tip" through the zone's Spot children (<see cref="Props.SpotZone"/>):
        /// incision, skin marking, dissection, trimming suture ends. <typeparamref name="T"/> picks the look.
        /// </summary>
        public BaseActionData Trace<T>(string title, GameObject tool, GameObject spotZone, string label, string description, bool keepTool = true)
            where T : RubHook
        {
            var a = Use(title, tool, new[] { spotZone }, 1f, keepTool: keepTool);
            Script<T>(a);
            SetLabel(a, label);
            Describe(a, description);
            return a;
        }

        /// <summary>Drop an object into the bin / sharps container (it falls when released).</summary>
        public BaseActionData Dispose(string title, GameObject tool, GameObject zone, string label)
        {
            var a = Use(title, tool, new[] { zone }, 0f, keepTool: false); // completes as soon as it reaches the bin opening (as in the Vaccine sample)
            Script<DisposeHook>(a);
            Script<BinHintHook>(a);
            SetLabel(a, label);
            return a;
        }

        /// <summary>
        /// Hold a tool at a spot on the patient for <paramref name="seconds"/> (optionally pressing the trigger):
        /// thermometer reading, gauze pressure, injecting, flushing, coagulating. The tool stays in the hand.
        /// </summary>
        public BaseActionData Hold(string title, GameObject tool, GameObject zone, float seconds, bool trigger, string label, string description)
        {
            var a = Use(title, tool, new[] { zone }, seconds, trigger, keepTool: true);
            SetLabel(a, label);
            Describe(a, description);
            return a;
        }

        /// <summary>Open the sterile glove packet and put the gloves on: the hands become gloved (GloveHook).</summary>
        public BaseActionData Gloves(GameObject packet, bool sterile = true)
        {
            var a = sterile
                ? Activate("Put on sterile gloves", packet, 1, "Sterile gloves - open the packet (press once) and put them on")
                : Activate("Put on gloves", packet, 1, "Gloves - take a pair from the box (press once) and put them on");
            Script<GloveHook>(a);
            Describe(a, sterile
                ? "Open the packet without touching the gloves' outer surface and put on the sterile gloves."
                : "Clean (non-sterile) examination gloves protect you and the patient from blood and body fluid; put them on after hand hygiene.");
            return a;
        }

        /// <summary>
        /// Closing step (WHO moments 3/4): gloves off into clinical waste, then an alcohol hand rub
        /// (<see cref="GloveOffHook"/> + <see cref="HandRubHook"/>; the press count is never reached).
        /// </summary>
        public BaseActionData HandHygieneAfter(GameObject sanitizer, bool gloved)
        {
            var a = Activate(gloved ? "Remove gloves and clean your hands" : "Clean your hands",
                sanitizer, 1000,
                gloved ? "Gloves off into clinical waste - then hand rub: spray once, rub hands"
                       : "Hand rub - spray once into your palm, then rub hands together");
            if (gloved) Script<GloveOffHook>(a);
            Script<HandRubHook>(a);
            Describe(a, gloved
                ? "Peel the gloves off inside out without touching their outer surface, discard them as clinical waste, then perform hand hygiene."
                : "Perform hand hygiene after touching the patient.");
            return a;
        }

        public void Describe(BaseActionData a, string description) => Edit(a, so => so.FindProperty("actionDescription").stringValue = description);

        // ------------------------------------------------------------------ finish

        /// <summary>Links the nodes in order and writes scenegraph, analytics, bundle and scene.</summary>
        public void Finish(Action<ProcedureBuilder> sceneSetup)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                int idx = i;
                Edit(nodes[i], so =>
                {
                    var next = so.FindProperty("nextActions");
                    next.arraySize = idx + 1 < nodes.Count ? 1 : 0;
                    if (idx + 1 < nodes.Count) next.GetArrayElementAtIndex(0).objectReferenceValue = nodes[idx + 1];
                    var prev = so.FindProperty("prevActions");
                    prev.arraySize = idx > 0 ? 1 : 0;
                    if (idx > 0) prev.GetArrayElementAtIndex(0).objectReferenceValue = nodes[idx - 1];
                });
            }

            // Scenegraph
            string sgPath = Folder + "/" + SceneGraphName + ".asset";
            var sgType = PB.FindType("MAGES.SceneGraph.SceneGraphData");
            var sg = AssetDatabase.LoadAssetAtPath(sgPath, sgType) as ScriptableObject;
            if (sg == null)
            {
                sg = ScriptableObject.CreateInstance(sgType);
                AssetDatabase.CreateAsset(sg, sgPath);
            }
            var sgSo = new SerializedObject(sg);
            sgSo.FindProperty("root").objectReferenceValue = nodes[0];
            sgSo.FindProperty("groups").ClearArray();
            sgSo.ApplyModifiedPropertiesWithoutUndo();

            WriteAnalytics();

            // Bundle (copy of the Vaccine project: same modules/theme, our scenegraph)
            string bundlePath = Folder + "/" + Name + " Project.asset";
            AssetDatabase.DeleteAsset(bundlePath); // the room may have changed
            AssetDatabase.CopyAsset(Room.BundlePath, bundlePath);
            var bundle = AssetDatabase.LoadMainAssetAtPath(bundlePath);
            bundle.name = Name + " Project";
            var bSo = new SerializedObject(bundle);
            bSo.FindProperty("sceneGraphData").objectReferenceValue = sg;
            if (Room.UiAnalytics != null)
            {
                // A copy of the bundle's analytics module that shows the room's own Session Overview prefab.
                var module = bSo.FindProperty("analyticsModule").objectReferenceValue;
                string copyPath = Folder + "/" + Name + " Analytics.asset";
                AssetDatabase.DeleteAsset(copyPath);
                AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(module), copyPath);
                var copy = AssetDatabase.LoadMainAssetAtPath(copyPath);
                var src = new SerializedObject(PB.Load<Object>(Room.UiAnalytics));
                Edit(copy, so => so.FindProperty("<SessionOverviewPrefab>k__BackingField").objectReferenceValue =
                    src.FindProperty("<SessionOverviewPrefab>k__BackingField").objectReferenceValue);
                bSo.FindProperty("analyticsModule").objectReferenceValue = copy;
            }
            bSo.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.SaveAssets();
            BuildScene(bundle, sceneSetup);
        }

        // The vaccine objectives include "don't drop the cotton ball", an ErrorCollider objective that
        // spawns Cotton_Ball + FloorCollider at start. Keep only the generic time/score objectives.
        private static void StripVaccineCollisionObjectives(string path)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            var so = new SerializedObject(asset);
            // Also drops the vaccine's "pour alcohol on the cotton ball" / "disinfect the skin" PerformAction objectives.
            foreach (var field in new[] { "<AllObjects>k__BackingField", "<ErrorColliderObjects>k__BackingField", "<PerformedWrongActionObjects>k__BackingField", "<DidNotPerformRequiredActionObjects>k__BackingField" })
            {
                var list = so.FindProperty(field + ".serializedData");
                if (list == null) { Debug.LogWarning("Objectives list " + field + " not found in " + path); continue; }
                for (int i = list.arraySize - 1; i >= 0; i--)
                {
                    var key = list.GetArrayElementAtIndex(i).FindPropertyRelative("Key");
                    if (key != null && (key.stringValue.StartsWith("Collision") || key.stringValue.StartsWith("PerformAction"))) list.DeleteArrayElementAtIndex(i);
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private void WriteAnalytics()
        {
            string baseDir = Folder + "/Resources/Analytics/Resources/" + SceneGraphName;
            PB.EnsureFolder(baseDir + "/Errors");
            PB.EnsureFolder(baseDir + "/Events");
            PB.EnsureFolder(baseDir + "/Objectives");
            AssetDatabase.CopyAsset(PB.VAnalytics + "Events/OperationEvents.asset", baseDir + "/Events/OperationEvents.asset");
            string objectives = baseDir + "/Objectives/OperationObjectives.asset";
            AssetDatabase.CopyAsset(PB.VAnalytics + "Objectives/OperationObjectives.asset", objectives);
            StripVaccineCollisionObjectives(objectives);
            TuneTimeLimits(objectives, key => key.EndsWith("2") ? StrictMinutes * 60f : RelaxedMinutes * 60f, -1f,
                t => "Finish the operation in less than " + Mathf.RoundToInt(t / 60f) + " minutes.");
            foreach (var kv in analyticsTemplate)
            {
                string dst = baseDir + "/Errors/" + ActionName(kv.Key) + ".asset";
                AssetDatabase.CopyAsset(PB.VAnalytics + "Errors/" + kv.Value + ".asset", dst);
                var a = AssetDatabase.LoadMainAssetAtPath(dst);
                a.name = ActionName(kv.Key);
                EditorUtility.SetDirty(a);
                // The question template's error says "...in the Injection Question": name this question instead.
                if (kv.Value == "Injection Question") ReplaceText(a, "the Injection Question", "\"" + ActionName(kv.Key) + "\"");

                // The vaccine template allows 10 s per action with a 50 % penalty - fine for one syringe push,
                // far too strict for nursing steps that involve walking to the patient and timed cleaning.
                TuneTimeLimits(dst, _ => StepTimeLimit, StepTimePenalty, t => "Step took more than " + Mathf.RoundToInt(t) + " s.");
            }
        }

        private static void ReplaceText(Object asset, string from, string to)
        {
            var so = new SerializedObject(asset);
            var it = so.GetIterator();
            while (it.Next(true))
            {
                if (it.propertyType == SerializedPropertyType.String && it.stringValue.Contains(from)) it.stringValue = it.stringValue.Replace(from, to);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private const float StepTimeLimit = 60f;
        private const float StepTimePenalty = 15f;

        private static void SetNumber(SerializedProperty p, float v)
        {
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Integer) p.intValue = Mathf.RoundToInt(v);
            else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = v;
        }

        // Rewrites every TimeLimit entry (Time / Info / optionally Penalty) in an analytics asset.
        internal static void TuneTimeLimits(string path, Func<string, float> seconds, float penalty, Func<float, string> info)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset == null) return;
            var so = new SerializedObject(asset);
            foreach (var field in new[] { "<AllObjects>k__BackingField", "<TimeLimitObjects>k__BackingField" })
            {
                var list = so.FindProperty(field + ".serializedData");
                if (list == null) continue;
                for (int i = 0; i < list.arraySize; i++)
                {
                    var el = list.GetArrayElementAtIndex(i);
                    string key = el.FindPropertyRelative("Key").stringValue;
                    if (!key.StartsWith("TimeLimit")) continue;
                    var value = el.FindPropertyRelative("Value");
                    float t = seconds(key);
                    var time = value.FindPropertyRelative("<Time>k__BackingField");
                    SetNumber(time, t);
                    var inf = value.FindPropertyRelative("<Info>k__BackingField");
                    if (inf != null) inf.stringValue = info(t);
                    var pen = value.FindPropertyRelative("<Penalty>k__BackingField");
                    if (penalty >= 0f) SetNumber(pen, penalty);
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private void BuildScene(Object bundle, Action<ProcedureBuilder> sceneSetup)
        {
            string scenePath = Folder + "/" + SceneName + ".unity";
            AssetDatabase.DeleteAsset(scenePath);
            AssetDatabase.CopyAsset(Room.ScenePath, scenePath);
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            foreach (var root in scene.GetRootGameObjects())
            {
                var hub = root.GetComponent("Hub");
                if (hub != null)
                {
                    var so = new SerializedObject(hub);
                    so.FindProperty("baseBundle").objectReferenceValue = bundle;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // Vaccine-only props (loose spray/vial, fake-skin incision pad).
                if (root.name == "Alcohol_Spray" || root.name == "Medicine_Bottle") Object.DestroyImmediate(root);
            }
            DestroyIfFound("Scene/SkinBox");
            DestroyIfFound("Scene/Tray");

            // The Neuromonitoring room's "Operation Progress" board (TV Stand) only tracks that sample's own
            // steps: in our procedures it read "Actions 00/00" and stood in front of the patient's head.
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name.StartsWith("TV Stand")) Object.DestroyImmediate(t.gameObject);
                }
            }

            sceneSetup?.Invoke(this);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AddToBuildSettings(scenePath);
        }

        public static void DestroyIfFound(string path)
        {
            var go = GameObject.Find(path);
            if (go != null) Object.DestroyImmediate(go);
        }

        public static void AddToBuildSettings(string scenePath)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (list.Exists(s => s.path == scenePath)) return;
            list.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        // ------------------------------------------------------------------ internals

        private BaseActionData Copy(string template, string title, string analytics, bool keepSteps = false)
        {
            foreach (var n in nodes)
            {
                if (ActionName(n) == title) throw new Exception("Duplicate step title in " + Name + ": " + title);
            }

            string file = NodeDir + "/" + title + ".asset";
            string source = template.EndsWith(".asset") ? template : PB.TemplateNodes + template + ".asset";
            if (!AssetDatabase.CopyAsset(source, file))
                throw new Exception("Could not copy node template " + template);
            var a = AssetDatabase.LoadAssetAtPath<BaseActionData>(file);
            a.name = title;
            int index = nodes.Count;
            Edit(a, so =>
            {
                so.FindProperty("actionName").stringValue = title;
                so.FindProperty("id").stringValue = Guid.NewGuid().ToString();
                so.FindProperty("nodePosition").vector2Value = new Vector2(index * 340f, 200f);
                so.FindProperty("nextActions").ClearArray();
                so.FindProperty("prevActions").ClearArray();
                so.FindProperty("attachedScripts").ClearArray();
                so.FindProperty("actionDescription").stringValue = string.Empty;
                if (!keepSteps)
                {
                    foreach (var phase in StepPhases) so.FindProperty("steps." + phase).ClearArray();
                }
            });
            nodes.Add(a);
            if (analytics != null) analyticsTemplate[a] = analytics;
            return a;
        }

        private static void AddStep(BaseActionData a, string phase, string typeName, Action<SerializedProperty> init)
        {
            Edit(a, so =>
            {
                var arr = so.FindProperty("steps." + phase);
                arr.arraySize++;
                var el = arr.GetArrayElementAtIndex(arr.arraySize - 1);
                el.managedReferenceValue = Activator.CreateInstance(PB.FindType(typeName));
                init(el);
            });
        }

        private static string ActionName(BaseActionData a) => new SerializedObject(a).FindProperty("actionName").stringValue;

        internal static void Edit(Object a, Action<SerializedObject> edit)
        {
            var so = new SerializedObject(a);
            so.Update();
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(a);
        }
    }
}
