using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// Unity calls these during a build. While the kit runs the build they move the progress bar, which is the only way to show
    /// progress while the editor is busy writing the Visual Studio solution.
    /// </summary>
    internal sealed class KitBuildCallbacks : IPreprocessBuildWithReport, IPostBuildPlayerScriptDLLs, IProcessSceneWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) => KitBuild.UnityProgress(0.04f, "starting the Unity build ...");

        public void OnPostBuildPlayerScriptDLLs(BuildReport report) => KitBuild.UnityProgress(0.30f, "scripts compiled, preparing the scenes ...");

        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report) => KitBuild.UnityProgress(0.45f, "processing the scene " + scene.name + " ...");

        public void OnPostprocessBuild(BuildReport report) => KitBuild.UnityProgress(0.98f, "finishing the solution ...");
    }
}
