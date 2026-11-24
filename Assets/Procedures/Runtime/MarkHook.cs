namespace OramaVR.Procedures
{
    using UnityEngine;

    /// <summary>Skin marker: draws the excision outline (purple) through the spots in order.</summary>
    public class MarkHook : TraceHook
    {
        protected override string Verb => "Marked";

        protected override string DoneText => "Marked";

        protected override Color LineColor => new Color(0.42f, 0.12f, 0.62f, 1f);
    }
}
