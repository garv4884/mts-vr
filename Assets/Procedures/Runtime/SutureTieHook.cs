namespace OramaVR.Procedures
{
    using MAGES;
    using UnityEngine;

    /// <summary>
    /// Attached script on "tie the knot" steps. The suture thread stays fixed in the wound while the trainee
    /// holds it and presses (it used to come out of the skin into the hand, and was destroyed in the hand when
    /// the knot was done). When the knot is tied, the same thread object shows its knotted form ("Knot") in
    /// place of the open loop ("Loop"); nothing is swapped or destroyed while it is held.
    /// Once the trainee lets go, the tied knot becomes scenery: its grab collider is switched off so it cannot
    /// be grabbed again by mistake (instead of the next suture) and does not push the needle driver or the
    /// scissors away from the next stitch's spots or the trim spots right next to it.
    /// </summary>
    public class SutureTieHook : MonoBehaviour
    {
        public void ActionInitialized(BaseActionData data)
        {
        }

        public void ActionPerformed(BaseActionData data)
        {
            var tie = ProcedureHookUtil.GetSpawnedInteractable(data);
            if (tie == null) return;
            foreach (var t in tie.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Loop") t.gameObject.SetActive(false);
                else if (t.name == "Knot") t.gameObject.SetActive(true);
            }

            RetireHook.Retire(tie, this);
        }
    }
}
