namespace OramaVR.Procedures
{
    using System.Collections.Generic;
    using OramaVR.RokokoMAGES;

    /// <summary>
    /// The step instructions name controller actions ("hold the trigger to inject", "press to push the plunger"),
    /// which mean nothing to a trainee wearing the Rokoko Smartgloves. This rewrites an instruction for the current
    /// input mode (main menu: Gloves / Controllers):
    ///  * Controllers: every action names its button (trigger).
    ///  * Gloves: every action names the hand movement the glove driver reads: closing the hand (or a thumb-index
    ///    pinch) picks a tool up, and bending the index finger while holding it presses (plunger, valve, pump,
    ///    the jaws of forceps and scissors).
    /// The labels are authored once, in the controller wording; <see cref="LabelTidy"/> applies this to each
    /// floating label at runtime. Plain verbs such as "pull out" or "hold on the forehead" need no change: they are
    /// the same movement with either input.
    /// </summary>
    public static class InputWording
    {
        // Order matters: the longer, more specific phrases first.
        private static readonly KeyValuePair<string, string>[] ToGloves =
        {
            P("squeeze (trigger) to grasp and lift", "bend your index finger to close the jaws and lift"),
            P("hold the trigger to", "keep your index finger bent to"),
            P("(press once)", "(bend your index finger once)"),
            P("press once to", "bend your index finger once to"),
            P("press to", "bend your index finger to"),
            P("squeeze twice", "bend your index finger twice"),
            P("squeeze 5 times", "bend your index finger 5 times"),
            P("close them to snip", "bend your index finger to close them and snip"),
            P("Press the console", "Touch the console and bend your index finger"),
        };

        private static readonly KeyValuePair<string, string>[] ToControllers =
        {
            P("squeeze (trigger) to grasp and lift", "pull the trigger to grasp and lift"),
            P("(press once)", "(pull the trigger once)"),
            P("press once to", "pull the trigger once to"),
            P("press to", "pull the trigger to"),
            P("squeeze twice", "pull the trigger twice"),
            P("squeeze 5 times", "pull the trigger 5 times"),
            P("close them to snip", "pull the trigger to close them and snip"),
            P("Press the console", "Pull the trigger on the console"),
        };

        public static bool Gloves => RokokoInputMode.GlovesEnabled;

        /// <summary>The instruction in the current input mode's words. Safe to call on any text.</summary>
        public static string ForCurrentMode(string authored) => For(authored, Gloves);

        public static string For(string authored, bool gloves)
        {
            if (string.IsNullOrEmpty(authored)) return authored;
            var rules = gloves ? ToGloves : ToControllers;
            string s = authored;
            foreach (var r in rules)
                if (s.Contains(r.Key)) s = s.Replace(r.Key, r.Value);
            return s;
        }

        private static KeyValuePair<string, string> P(string from, string to) => new KeyValuePair<string, string>(from, to);
    }
}
