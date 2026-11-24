// Adds the floating one-line instruction (MAGES LabelEffect) to every interactive step of the Vaccine
// sample procedure, matching the generated Level 1 procedures. Safe to run again (labels are overwritten).
// Menu: Tools > OramaVR Procedures > Add Vaccine Step Labels. Runs automatically before Build Level 1.
namespace OramaVR.Procedures.EditorTools
{
    using MAGES;
    using UnityEditor;
    using UnityEngine;

    public static class VaccineLabels
    {
        private static readonly string[,] Labels =
        {
            { "Pour Alcohol on cotton ball", "Alcohol bottle - tilt over the cotton ball to pour" },
            { "Disinfect skin area", "Cotton ball - rub on the highlighted area of the arm" },
            { "Insert the syringe into the arm", "Syringe - insert into the highlighted spot" },
            { "Activate Syringe", "Syringe - press to push the plunger" },
            { "Remove the syringe from the arm", "Syringe - pull straight out of the arm" },
            { "Dispose the Syringe", "Syringe - drop in the bin" },
            { "Dispose the Cotton Ball", "Cotton ball - drop in the bin" },
            { "Cut the fake skin", "Scalpel - draw along the line on the skin pad" },
            { "Sterilize the cut with alcohol", "Swab - wipe the cut" },
            { "Place the scalpel in the tray", "Scalpel - put back in the tray" },
        };

        [MenuItem("Tools/OramaVR Procedures/Add Vaccine Step Labels")]
        public static void Apply()
        {
            for (int i = 0; i < Labels.GetLength(0); i++)
            {
                string path = PB.TemplateNodes + Labels[i, 0] + ".asset";
                var node = AssetDatabase.LoadAssetAtPath<BaseActionData>(path);
                if (node == null)
                {
                    Debug.LogWarning("VaccineLabels: missing node " + path);
                    continue;
                }

                ProcedureBuilder.SetLabelOn(node, Labels[i, 1]);

                // Same interaction upgrades as the Level 1 procedures: rub-off spots on cleaning steps,
                // instruction + arrow over the bin on disposal steps.
                string type = node.GetType().Name;
                if (type.StartsWith("Use") && (Labels[i, 0].StartsWith("Disinfect") || Labels[i, 0].StartsWith("Sterilize")))
                    ProcedureBuilder.AddScriptTo<RubHook>(node);
                if (type.StartsWith("Use") && Labels[i, 0].StartsWith("Dispose"))
                {
                    ProcedureBuilder.AddScriptTo<BinHintHook>(node);
                    ProcedureBuilder.AddScriptTo<DisposeHook>(node); // drops into the bin instead of vanishing
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log("OramaVR Procedures: Vaccine step labels applied.");
        }
    }
}
