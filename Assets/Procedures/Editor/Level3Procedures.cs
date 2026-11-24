// Level 3 - robotic surgery. The task itself runs in the separate STEVE app (da Vinci simulator, Rokoko glove
// teleoperation, VR without MAGES); this MAGES scene is the frame around it: the start panel, the hand-off
// step (SteveConsoleHook opens STEVE by deep link and waits for its metrics) and the MAGES report, which shows
// STEVE's score and a "Robotic console" results card (SteveReportPanel).
// See Docs/Level3-STEVE-Integration.md.

namespace OramaVR.Procedures.EditorTools
{
    using OramaVR.SteveLink;
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;
    using L1 = Level1Procedures;

    public static class Level3Procedures
    {
        [MenuItem("Tools/OramaVR Procedures/Build Level 3 (Robotic)")]
        public static void BuildAllMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        public static void BuildAll()
        {
            var b = new ProcedureBuilder("L3_RoboticSurgery", SteveLink.RoboticScene, SteveLink.RoboticScene + "Scenegraph")
            {
                Room = RoomTemplate.Theatre,
                // The robotic task's own time is judged by STEVE; these only bound the whole session.
                StrictMinutes = 20f,
                RelaxedMinutes = 30f,
            };
            string d = b.PrefabDir;

            // Surgeon console to the trainee's right-rear, about 1 m from the spawn (theatre spawn (-4.76, 0, 2.22)
            // facing +z): out of the line of sight to the bed, the start panel and the report, turned to face the trainee.
            var consolePos = new Vector3(-3.90f, 1.02f, 1.70f);
            var consoleRot = Quaternion.Euler(0f, 121f, 0f);
            var dark = PB.Mat("ConsoleBody", new Color(0.16f, 0.18f, 0.21f), 0.5f, 0.3f);
            var steel = PB.Mat("ConsoleSteel", new Color(0.7f, 0.72f, 0.75f), 0.8f, 0.9f);
            var glow = PB.Mat("ConsoleGlow", new Color(0.2f, 0.75f, 1f), 0.3f, 0f, new Color(0.15f, 0.6f, 1f) * 2.2f);

            var pedestal = Props.Placed(d, "ConsolePedestal", consolePos, consoleRot, t =>
            {
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0f, -0.52f, 0.02f), Vector3.zero, new Vector3(0.62f, 0.04f, 0.5f), dark, "Base");
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0f, -0.28f, 0.08f), Vector3.zero, new Vector3(0.16f, 0.46f, 0.16f), steel, "Column");
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0f, -0.04f, 0.1f), Vector3.zero, new Vector3(0.6f, 0.05f, 0.34f), dark, "Armrest");
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0f, 0.3f, 0.2f), new Vector3(-20f, 0f, 0f), new Vector3(0.56f, 0.26f, 0.22f), dark, "Viewer");
                PB.Prim(PrimitiveType.Cube, t, new Vector3(0f, 0.27f, 0.085f), new Vector3(-20f, 0f, 0f), new Vector3(0.3f, 0.07f, 0.01f), glow, "Eyepieces");
            });

            // The press target: the glowing "start console" button on the armrest (fixed in place).
            var console = Props.Grabbable(d, "SurgeonConsole", L1.TplBottle, consolePos + consoleRot * new Vector3(0f, 0f, -0.02f), consoleRot, t =>
            {
                PB.Prim(PrimitiveType.Cylinder, t, Vector3.zero, Vector3.zero, new Vector3(0.08f, 0.012f, 0.08f), steel, "Rim");
                PB.Prim(PrimitiveType.Cylinder, t, new Vector3(0f, 0.012f, 0f), Vector3.zero, new Vector3(0.064f, 0.008f, 0.064f), glow, "Button");
            }, 0.5f);

            var start = b.Start();
            b.Spawn(start, "afterPerformSteps", pedestal, "ConsolePedestal");

            // Never completes by pressing (STEVE's result completes it); pressing re-opens STEVE.
            var handoff = b.Activate("Robotic console", console, 1000,
                "Surgeon console - STEVE opens; press to open it again", keepObject: true, fixedInPlace: true);
            b.Describe(handoff, "Perform the robotic task at the da Vinci console (STEVE). Your gloves drive the instruments; " +
                                "the clutch repositions your hands. Your results return here when the task ends.");
            b.Script<SteveConsoleHook>(handoff);

            b.End();
            b.Finish(_ => { });
        }
    }
}
