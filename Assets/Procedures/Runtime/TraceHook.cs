namespace OramaVR.Procedures
{
    using UnityEngine;

    /// <summary>
    /// Ordered version of <see cref="RubHook"/>: the spots form a path (incision line, ellipse, dissection
    /// ring, suture ends). Only the next spot glows full size and only the tool's tip can take it, so the
    /// trainee draws the path in order; a line grows behind the tip. Base class of the Level 2 trace hooks.
    /// </summary>
    public class TraceHook : RubHook
    {
        protected override bool Ordered => true;

        protected override string Verb => "Traced";

        protected override string DoneText => "Done";

        protected override float SpotSize => 0.008f;
    }
}
