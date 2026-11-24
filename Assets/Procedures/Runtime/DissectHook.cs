namespace OramaVR.Procedures
{
    using UnityEngine;

    /// <summary>Blunt dissection with scissors around the cyst, one spot after the other.</summary>
    public class DissectHook : TraceHook
    {
        protected override string Verb => "Freed";

        protected override string DoneText => "Cyst free";

        protected override Color LineColor => new Color(0.6f, 0.1f, 0.1f, 1f);
    }
}
