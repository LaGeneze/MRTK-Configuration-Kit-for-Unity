using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// Reads and edits the app manifest of a Unity UWP build. Unity does not rewrite the manifest of a
    /// build folder that already exists, and the headset refuses a changed package that has the same
    /// version number, so the version is set here.
    /// </summary>
    internal static class PackageManifest
    {
        private const string FileName = "Package.appxmanifest";

        private static readonly Regex VersionPattern = new Regex("(<Identity[^>]*?\\bVersion=\")([^\"]*)(\")");
        private static readonly Regex NamePattern = new Regex("<Identity[^>]*?\\bName=\"([^\"]*)\"");

        /// <summary>The manifest of a build folder (it sits in the folder named after the app), or null.</summary>
        public static string FindIn(string buildFolder)
        {
            if (!Directory.Exists(buildFolder))
            {
                return null;
            }

            foreach (string directory in Directory.GetDirectories(buildFolder))
            {
                string candidate = Path.Combine(directory, FileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            return null;
        }

        public static Version ReadVersion(string manifest)
        {
            Match match = VersionPattern.Match(File.ReadAllText(manifest));
            return match.Success && Version.TryParse(match.Groups[2].Value, out Version version) ? version : null;
        }

        public static string ReadName(string manifest)
        {
            Match match = NamePattern.Match(File.ReadAllText(manifest));
            return match.Success ? match.Groups[1].Value : null;
        }

        public static void WriteVersion(string manifest, Version version)
        {
            string text = File.ReadAllText(manifest);
            File.WriteAllText(manifest, VersionPattern.Replace(text, "${1}" + version + "${3}", 1));
        }

        /// <summary>The highest version of any build under Builds that uses this package name, or null.</summary>
        public static Version HighestVersionOf(string buildsRoot, string packageName, string ignoreFolder)
        {
            if (!Directory.Exists(buildsRoot))
            {
                return null;
            }

            Version highest = null;
            foreach (string folder in Directory.GetDirectories(buildsRoot))
            {
                if (string.Equals(Path.GetFullPath(folder), Path.GetFullPath(ignoreFolder), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string manifest = FindIn(folder);
                if (manifest == null || ReadName(manifest) != packageName)
                {
                    continue;
                }

                Version version = ReadVersion(manifest);
                if (version != null && (highest == null || version > highest))
                {
                    highest = version;
                }
            }
            return highest;
        }

        /// <summary>The next installable version: one more on the third number, revision 0.</summary>
        public static Version Next(Version version)
        {
            return new Version(version.Major, version.Minor, Math.Max(version.Build, 0) + 1, 0);
        }
    }
}
