using System.IO;
using UnityEditor;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>The two files a room scan gives, and where each one goes in the project.</summary>
    internal static class RoomTools
    {
        public const string AnchorsAsset = "Assets/StreamingAssets/anchors.bin";

        public static string AnchorsFullPath => Path.Combine(KitPaths.ProjectRoot, AnchorsAsset);

        public static bool HasAnchors => File.Exists(AnchorsFullPath);

        public static string AnchorsSize => HasAnchors ? (new FileInfo(AnchorsFullPath).Length / 1048576f).ToString("0.0") + " MB" : "";

        /// <summary>Copies the anchors.bin downloaded from the headset into Assets/StreamingAssets, where the app reads it.</summary>
        public static string InstallAnchors()
        {
            string source = EditorUtility.OpenFilePanel("Choose anchors.bin (downloaded from the headset)", "", "bin");
            if (string.IsNullOrEmpty(source))
            {
                return null;
            }

            if (HasAnchors && !EditorUtility.DisplayDialog("Replace anchors.bin?",
                    "Assets/StreamingAssets/anchors.bin already exists. Replace it with the chosen file?", "Replace", "Cancel"))
            {
                return null;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(AnchorsFullPath));
            File.Copy(source, AnchorsFullPath, true);
            AssetDatabase.Refresh();
            return "anchors.bin copied to " + AnchorsAsset + " (" + AnchorsSize + ")";
        }

        public static string ImportRoom()
        {
            IKitSetup setup = KitSetupLocator.Get();
            if (setup == null)
            {
                return "Install the MRTK packages first (section 1).";
            }

            string json = EditorUtility.OpenFilePanel("Choose the room .json file (the .obj must be next to it)", "", "json");
            return string.IsNullOrEmpty(json) ? null : setup.ImportRoom(json);
        }
    }
}
