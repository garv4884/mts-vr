namespace OramaVR.Procedures
{
    using UnityEngine;

    /// <summary>Scalpel incision along the marked line: a dark red cut line follows the blade.</summary>
    public class IncisionHook : TraceHook
    {
        protected override string Verb => "Cut";

        protected override string DoneText => "Incision complete";

        protected override Color LineColor => new Color(0.55f, 0.02f, 0.03f, 1f);
    }
}
