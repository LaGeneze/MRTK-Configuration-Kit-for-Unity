using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// A UWP player build leaves traces in the project: it can empty the Preloaded Assets list in
    /// Player Settings and delete the Performance Testing json files in Assets/Resources. This
    /// remembers both before the build and puts them back afterwards, so a build changes no other file.
    /// </summary>
    internal sealed class SideEffectGuard : IDisposable
    {
        private const string ResourcesFolder = "Assets/Resources";

        private readonly UnityEngine.Object[] preloaded;
        private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();

        public SideEffectGuard()
        {
            preloaded = PlayerSettings.GetPreloadedAssets();

            string folder = Path.Combine(KitPaths.ProjectRoot, ResourcesFolder);
            if (Directory.Exists(folder))
            {
                foreach (string file in Directory.GetFiles(folder, "PerformanceTestRun*"))
                {
                    files[file] = File.ReadAllBytes(file);
                }
            }
        }

        /// <summary>What was put back, one line each. Empty when the build left everything alone.</summary>
        public List<string> Restored { get; } = new List<string>();

        public void Dispose()
        {
            if (!SamePreloadedAssets(PlayerSettings.GetPreloadedAssets(), preloaded))
            {
                PlayerSettings.SetPreloadedAssets(preloaded);
                Restored.Add("Preloaded Assets in Player Settings");
            }

            int restoredFiles = 0;
            foreach (KeyValuePair<string, byte[]> file in files)
            {
                if (!File.Exists(file.Key))
                {
                    File.WriteAllBytes(file.Key, file.Value);
                    restoredFiles++;
                }
            }

            if (restoredFiles > 0)
            {
                Restored.Add($"{restoredFiles} Performance Testing file(s) in {ResourcesFolder}");
                AssetDatabase.Refresh();
            }

            if (Restored.Count > 0)
            {
                Debug.Log("Build Manager put back what the build removed: " + string.Join(", ", Restored) + ".");
            }
        }

        private static bool SamePreloadedAssets(UnityEngine.Object[] now, UnityEngine.Object[] before)
        {
            if (now.Length != before.Length)
            {
                return false;
            }

            for (int i = 0; i < now.Length; i++)
            {
                if (now[i] != before[i])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
