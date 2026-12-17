using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// The two sample projects live in the package (folder Samples~, which Unity ignores). Importing copies them
    /// into Assets/HoloKit Samples with their .meta files, so every reference between their scenes, prefabs and
    /// scripts keeps working, and the copy belongs to the project: edit it freely.
    /// </summary>
    internal static class SamplesImporter
    {
        public const string DestinationRoot = "Assets/HoloKit Samples";

        public const string HoloDemo = "HoloDemo";
        public const string RoomScan = "RoomScan";

        public static string ScenePath(string sample)
        {
            return sample == HoloDemo
                ? DestinationRoot + "/HoloDemo/Scenes/HoloDemo.unity"
                : DestinationRoot + "/RoomScan/Scenes/EnvironmentProbe.unity";
        }

        public static bool IsImported(string sample) => File.Exists(Path.Combine(KitPaths.ProjectRoot, ScenePath(sample)));

        public static bool SourceExists(string sample) => Directory.Exists(Path.Combine(KitPaths.SamplesFolder, sample));

        /// <summary>Copies a sample into the project (what is already there is left alone) and returns its scene path.</summary>
        public static string Import(string sample)
        {
            if (sample == RoomScan)
            {
                Import(HoloDemo); // the room scanner uses the demo's spatial-mesh script and prefab
            }

            string source = Path.Combine(KitPaths.SamplesFolder, sample);
            if (!Directory.Exists(source))
            {
                throw new DirectoryNotFoundException("The kit has no sample called " + sample + " (" + source + ").");
            }

            string destination = Path.Combine(KitPaths.ProjectRoot, DestinationRoot, sample);
            int copied = Copy(source, destination);
            AssetDatabase.Refresh();
            if (copied > 0)
            {
                Debug.Log($"HoloKit: {sample} sample imported into {DestinationRoot}/{sample} ({copied} files).");
            }
            return ScenePath(sample);
        }

        public static void Open(string sample)
        {
            string scene = Import(sample);
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(scene);
            }
        }

        private static int Copy(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            int count = 0;
            foreach (string file in Directory.GetFiles(source))
            {
                string target = Path.Combine(destination, Path.GetFileName(file));
                if (!File.Exists(target))
                {
                    File.Copy(file, target);
                    count++;
                }
            }
            foreach (string directory in Directory.GetDirectories(source))
            {
                count += Copy(directory, Path.Combine(destination, Path.GetFileName(directory)));
            }
            return count;
        }
    }
}
