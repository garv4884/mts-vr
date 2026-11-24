// Vaccine sample layout, matching the Level 1 procedures:
// - the cotton ball, alcohol bottle and syringe start in the equipment trays on the counter beside the bed
//   head (instead of one by one on the far counter);
// - the skin-pad / scalpel setup that used to occupy that counter is turned 90 degrees and moved to the
//   long counter on the left.
// Edits the sample's prefabs and scene in place (originals backed up in the session scratchpad). Safe to run
// again: only objects still in their original place are moved.
namespace OramaVR.Procedures.EditorTools
{
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;

    public static class VaccineLayout
    {
        private const string P = PB.VPrefabs;

        // Rigid move of the surgical setup: from the counter beside the bed head to the left counter.
        private static readonly Vector3 SetupFrom = new Vector3(-4.32f, 1.0f, -0.25f);
        private static readonly Vector3 SetupTo = new Vector3(-3.60f, 1.0f, -1.10f);
        private static readonly Quaternion SetupTurn = Quaternion.Euler(0f, -90f, 0f); // "away from you" stays away (towards the wall)
        private const float FrontCounterMaxX = -4.0f; // anything still beyond this x has not been moved yet

        private static readonly string[] SetupPrefabs =
        {
            "Scalpel/Scalpel.prefab", "Scalpel/ScalpelGhost.prefab", "Scalpel/ScalpelFinal.prefab", "CutLine/CutLine.prefab",
            "PliersCotton/PliersCotton.prefab", "SterilizeAreaCollider/SterilizeAreaCollider.prefab",
        };

        [MenuItem("Tools/OramaVR Procedures/Apply Vaccine Layout (trays)")]
        public static void Apply()
        {
            // Tools into the trays (pivot height above the surface is kept).
            var cotton = MoveTo("Cotton_Ball/Cotton_Ball.prefab", EquipmentTrays.Slot(0, 0, 0, 0f));
            var bottle = MoveTo("Alcohol_Bottle/Alcohol_Bottle.prefab", EquipmentTrays.Slot(0, 1, 0.3f, 0f));
            var syringe = MoveTo("Syringe/SyringeInteractable.prefab", EquipmentTrays.Slot(1, 0, 1.5f, 0f));

            foreach (var rel in SetupPrefabs)
            {
                string path = FindPrefab(rel);
                if (path == null) continue;
                EditPrefab(path, t => MoveSetup(t));
            }

            var scene = EditorSceneManager.OpenScene(PB.VaccineScene, OpenSceneMode.Single);
            foreach (var path in new[] { "Scene/SkinBox", "Scene/Tray" })
            {
                var go = GameObject.Find(path);
                if (go != null) MoveSetup(go.transform);
                else Debug.LogWarning("VaccineLayout: " + path + " not found");
            }

            EquipmentTrays.Build(new[] { cotton, bottle, syringe });

            // The sample's "less than 30 seconds" objective cannot be met by a trainee and now costs points
            // (ReportScoreFix): use 2 and 4 minutes.
            ProcedureBuilder.TuneTimeLimits(PB.VAnalytics + "Objectives/OperationObjectives.asset", key => key.EndsWith("2") ? 120f : 240f, -1f,
                t => "Finish the operation in less than " + Mathf.RoundToInt(t / 60f) + " minutes.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("OramaVR Procedures: Vaccine layout applied (trays + setup on the left counter).");
        }

        private static void MoveSetup(Transform t)
        {
            if (t.position.x > FrontCounterMaxX) return; // already on the left counter
            t.SetPositionAndRotation(SetupTo + SetupTurn * (t.position - SetupFrom), SetupTurn * t.rotation);
        }

        private static GameObject MoveTo(string rel, Vector3 slot)
        {
            string path = FindPrefab(rel);
            if (path == null) return null;
            EditPrefab(path, t =>
            {
                if (t.position.x < -4.2f) return; // already in a tray
                float lift = t.position.y - EquipmentTrays.CounterY; // pivot height above the counter
                t.position = new Vector3(slot.x, EquipmentTrays.FloorY + Mathf.Max(0f, lift), slot.z);
            });
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static string FindPrefab(string rel)
        {
            string path = P + rel;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return path;

            // Fall back to a search by file name (folder names differ between sample versions).
            string name = System.IO.Path.GetFileNameWithoutExtension(rel);
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Prefab", new[] { PB.Vaccine }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(p) == name) return p;
            }

            Debug.LogWarning("VaccineLayout: prefab not found: " + rel);
            return null;
        }

        private static void EditPrefab(string path, System.Action<Transform> edit)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                edit(root.transform);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
