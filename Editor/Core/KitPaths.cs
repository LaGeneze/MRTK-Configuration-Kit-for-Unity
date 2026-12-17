using System.IO;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Remi.HoloKit.Editor
{
    /// <summary>Where things are: the kit itself (wherever Unity put it) and the project it is used in.</summary>
    internal static class KitPaths
    {
        /// <summary>The folder of this package. Works for a git install (PackageCache), a local folder and an embedded copy.</summary>
        public static string PackageRoot
        {
            get
            {
                PackageInfo info = PackageInfo.FindForAssembly(typeof(KitPaths).Assembly);
                return info != null ? info.resolvedPath : null;
            }
        }

        public static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        /// <summary>One zip per MRTK / Microsoft / HoloDemo package. A folder ending with ~ is ignored by Unity's importer.</summary>
        public static string PayloadFolder => Path.Combine(PackageRoot ?? "", "Payload~");

        public static string SamplesFolder => Path.Combine(PackageRoot ?? "", "Samples~");

        public static string SettingsFolder => Path.Combine(PackageRoot ?? "", "Settings~");

        public static string WorkFolder => Path.Combine(ProjectRoot, "Library", "HoloKit");

        public static string Combine(params string[] parts) => Path.Combine(parts).Replace('\\', '/');
    }
}
