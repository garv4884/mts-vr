namespace OramaVR.Procedures
{
    using UnityEngine;

    /// <summary>
    /// Suture scissors: put the scissor tips on each suture end and close them (trigger / glove squeeze) to
    /// snip it, in turn (no line). Touching alone does not cut.
    /// </summary>
    public class TrimHook : TraceHook
    {
        protected override bool RequiresSqueeze => true;

        protected override string Verb => "Trimmed";

        protected override string DoneText => "Ends trimmed";

        protected override Color LineColor => new Color(0f, 0f, 0f, 0f);
    }
}
