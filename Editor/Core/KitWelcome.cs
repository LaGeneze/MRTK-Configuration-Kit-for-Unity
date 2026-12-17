using System.IO;
using UnityEditor;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// Opens the kit window once, the first time the kit is loaded in a project. A marker file in Library/HoloKit (which is per
    /// project and never committed) remembers that it was shown, so it does not come back at every start. Reopen it any time from
    /// HoloLens > MRTK Configuration Kit.
    /// </summary>
    internal static class KitWelcome
    {
        [InitializeOnLoadMethod]
        private static void ShowOnce()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            string marker = Path.Combine(KitPaths.WorkFolder, "welcome.shown");
            if (File.Exists(marker))
            {
                return;
            }

            // A moment later: the editor layout is not ready while scripts are still loading.
            EditorApplication.delayCall += () =>
            {
                try
                {
                    Directory.CreateDirectory(KitPaths.WorkFolder);
                    File.WriteAllText(marker, "The MRTK Configuration Kit window was shown once.");
                    KitWindow.Open();
                }
                catch (System.Exception exception)
                {
                    Debug.LogWarning("HoloKit: could not show the welcome window: " + exception.Message);
                }
            };
        }
    }
}
