namespace OramaVR.RokokoMAGES.Editor
{
    using UnityEditor;
    using UnityEditor.Build;
    using UnityEditor.Build.Reporting;

    /// <summary>
    /// UDP data from Rokoko Studio requires Android's INTERNET permission. This runs
    /// before every Android build so the standalone Quest APK can receive the stream.
    /// </summary>
    public sealed class RokokoQuestBuildPreprocessor : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android)
            {
                return;
            }

            PlayerSettings.Android.forceInternetPermission = true;
        }
    }
}
