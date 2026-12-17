using System;
using System.IO;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>What the window remembers, per user and per project (UserSettings is not committed by the usual .gitignore).</summary>
    [Serializable]
    internal sealed class KitSettings
    {
        // build
        public string appName = "";
        public string version = "";           // the version of the NEXT build
        public string lastBuiltVersion = "";  // shown as a reminder
        public string outputFolder = "Builds/HoloLens";
        public bool keepAnchors = true;       // Assets/StreamingAssets/anchors.bin goes into the build
        public bool keepRoomMesh = false;     // the scanned room mesh goes into the build (invisible, with its collider)
        public bool createSolution = false;   // false = update the existing solution
        public bool development = false;      // Debug configuration
        public bool packageToo = true;        // also compile the .msix
        public bool openFolderWhenDone = true;

        // what the last builds took, to estimate the next one
        public double lastUnitySeconds = 150;
        public double lastMsbuildSeconds = 480;
        public int lastCppFiles = 0;

        // scene section
        public bool debugPanel = true;
        public bool debugButton = false;
        public bool interactorExample = true;
        public bool instructionExample = true;
        public bool roomAligner = false;

        // passthrough section
        public bool passthroughChildren = true;
        public bool passthroughTint = true;

        // install section (the password is never saved)
        public string deviceUser = "";
        public bool sendCertificate = false;

        // git section
        public bool ignoreBuilds = true;
        public bool ignoreScan = false;

        private static KitSettings current;

        private static string FilePath => Path.Combine(KitPaths.ProjectRoot, "UserSettings", "HoloKitSettings.json");

        public static KitSettings Current => current ?? (current = Load());

        private static KitSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var loaded = JsonUtility.FromJson<KitSettings>(File.ReadAllText(FilePath));
                    if (loaded != null)
                    {
                        return loaded;
                    }
                }
            }
            catch (Exception)
            {
                // a damaged file is replaced by the defaults
            }
            return new KitSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            }
            catch (Exception exception)
            {
                Debug.LogWarning("HoloKit: could not save its settings: " + exception.Message);
            }
        }
    }
}
