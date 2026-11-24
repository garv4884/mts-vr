namespace OramaVR.RokokoMAGES
{
    using UnityEngine;

    /// <summary>
    /// How the trainee's hands are driven.
    /// Gloves: Rokoko Smartgloves (+ Coil Pro) through the Rokoko Integration prefab (default).
    /// Controllers: plain MAGES with Meta Quest controllers - the Rokoko Integration prefab never starts,
    /// so no Rokoko driver, retargeter, wrist pads or controller suppression is installed.
    /// The choice is saved on the device (PlayerPrefs) and applies from the next scene load.
    /// </summary>
    public enum HandInputMode
    {
        Gloves = 0,
        Controllers = 1,
    }

    public static class RokokoInputMode
    {
        private const string PrefKey = "OramaVR.HandInputMode";

        public static HandInputMode Current
        {
            get => (HandInputMode)PlayerPrefs.GetInt(PrefKey, (int)HandInputMode.Gloves);
            set
            {
                PlayerPrefs.SetInt(PrefKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static bool GlovesEnabled => Current == HandInputMode.Gloves;

        public static HandInputMode Toggle()
        {
            Current = GlovesEnabled ? HandInputMode.Controllers : HandInputMode.Gloves;
            return Current;
        }
    }
}
