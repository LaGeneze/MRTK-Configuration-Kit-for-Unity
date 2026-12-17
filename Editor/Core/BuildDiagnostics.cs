using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// Turns raw build output into something readable: the error lines, and a plain explanation for the
    /// problems that come up most often on a HoloLens build.
    /// </summary>
    internal static class BuildDiagnostics
    {
        private const int MaxErrors = 8;
        private const int MaxLineLength = 240;

        // "file.cpp(12,3): error C2065: ...", "LINK : fatal error LNK1104: ...", "error MSB8036: ..."
        private static readonly Regex ErrorLine = new Regex(@"(?i)(\bfatal error\b|\berror\b)\s*[A-Za-z]*\d*\s*:");

        private static readonly (Regex Pattern, string Hint)[] KnownProblems =
        {
            (new Regex("MSB8036"),
                "A Windows SDK the project needs is not installed. In the Visual Studio Installer add a Windows 10 or 11 SDK."),
            (new Regex("MSB8020|v143"),
                "The C++ v143 build tools for UWP are missing. In the Visual Studio Installer add 'C++ (v143) Universal Windows Platform tools'."),
            (new Regex("(?i)arm64.*(not found|missing|cannot)|(not found|missing|cannot).*arm64"),
                "The ARM64 compiler is missing. In the Visual Studio Installer add 'MSVC v143 ARM64 build tools'."),
            (new Regex("LNK1104|LNK1181|(?i)cannot open file"),
                "A file could not be opened. Close Visual Studio and any running copy of the app, and keep the project path short."),
            (new Regex("(?i)path.*too long|MAX_PATH|C1083.*Il2Cpp|PathTooLong"),
                "A file path is too long for Windows. Move the project closer to the root of the drive (for example C:\\Dev\\Project)."),
            (new Regex("(?i)signtool|certificate|\\.pfx|APPX\\d+"),
                "Signing the package failed. Check the test certificate set in Player Settings > Publishing Settings."),
            (new Regex("NU1101|NU1301|(?i)unable to load the service index|nuget"),
                "NuGet could not download a package. Check the internet connection and run the build again."),
            (new Regex("(?i)burst.*(visual studio|vcvars|arm64|linker)"),
                "Burst could not find the Visual Studio C++ tools. Install the ARM64 components in the Visual Studio Installer."),
            (new Regex("(?i)unable to find a suitable visual studio|visual studio.*not (found|installed)"),
                "Unity cannot find a suitable Visual Studio. Install it with the 'Universal Windows Platform development' workload."),
        };

        /// <summary>The error lines of a log, without repeats, shortest form first.</summary>
        public static List<string> ErrorLines(IEnumerable<string> lines)
        {
            return lines
                .Where(line => !string.IsNullOrWhiteSpace(line) && ErrorLine.IsMatch(line))
                .Select(line => Shorten(line.Trim()))
                .Distinct()
                .Take(MaxErrors)
                .ToList();
        }

        /// <summary>Plain-language hints for the known problems found in the text.</summary>
        public static List<string> Hints(IEnumerable<string> lines)
        {
            string text = string.Join("\n", lines);
            return KnownProblems
                .Where(problem => problem.Pattern.IsMatch(text))
                .Select(problem => problem.Hint)
                .Distinct()
                .ToList();
        }

        private static string Shorten(string line)
        {
            return line.Length <= MaxLineLength ? line : line.Substring(0, MaxLineLength) + "...";
        }
    }
}
