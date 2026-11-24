namespace OramaVR.Procedures
{
    using UnityEngine;

    /// <summary>
    /// Passing a suture: the needle driver's tip goes in at the entry spot, through the wound and out at the
    /// exit spot on the other side, in order; a thin nylon line follows the needle. The driver stays in the hand.
    /// </summary>
    public class StitchHook : TraceHook
    {
        protected override string Verb => "Stitch";

        protected override string DoneText => "Suture passed";

        protected override Color LineColor => new Color(0.08f, 0.1f, 0.35f, 1f);

        protected override float LineWidth => 0.0012f;
    }
}
