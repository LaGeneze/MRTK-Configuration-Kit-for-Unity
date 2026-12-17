using System;
using System.Diagnostics;
using System.IO;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// Finds MSBuild from a Visual Studio that has the C++ ARM64 tools for UWP, through vswhere (the
    /// locator Visual Studio itself installs). No path is typed in; each machine answers for itself.
    /// </summary>
    internal static class VisualStudioLocator
    {
        private const string Requirement =
            "-requires Microsoft.VisualStudio.Component.UWP.VC.ARM64 -find MSBuild\\**\\Bin\\MSBuild.exe";

        private static string cached;
        private static bool searched;

        /// <summary>Full path of MSBuild.exe, or null when no suitable Visual Studio is installed.</summary>
        public static string FindMsBuild(bool forceSearch = false)
        {
            if (searched && !forceSearch)
            {
                return cached;
            }

            searched = true;
            string vswhere = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Visual Studio", "Installer", "vswhere.exe");
            cached = null;
            if (!File.Exists(vswhere))
            {
                return null;
            }

            // Same preference as build-package.bat: Visual Studio 2022 first, then anything newer or older.
            cached = Query(vswhere, "-latest -products * -version \"[17.0,18.0)\" " + Requirement)
                     ?? Query(vswhere, "-latest -products * " + Requirement);
            return cached;
        }

        private static string Query(string vswhere, string arguments)
        {
            try
            {
                var info = new ProcessStartInfo(vswhere, arguments)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };

                using (Process process = Process.Start(info))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    if (!process.WaitForExit(15000))
                    {
                        return null;
                    }

                    foreach (string line in output.Split('\n'))
                    {
                        string path = line.Trim();
                        if (path.Length > 0 && File.Exists(path))
                        {
                            return path;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // vswhere could not run: treated as "not found".
            }
            return null;
        }
    }
}
