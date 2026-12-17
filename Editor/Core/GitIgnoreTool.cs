using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// Keeps the big generated things out of git: the Visual Studio solution and .msix packages, and (if asked) the room scan.
    /// Everything it writes sits between two marker lines, so pressing the button again replaces its own block and never touches
    /// the rest of the file.
    /// </summary>
    internal static class GitIgnoreTool
    {
        private const string Begin = "# >>> HoloLens MRTK Kit (managed block: change it from the kit window) >>>";
        private const string End = "# <<< HoloLens MRTK Kit <<<";

        // The usual Unity .gitignore, used only when the project has none.
        private const string UnityTemplate =
@"# Unity
/[Ll]ibrary/
/[Tt]emp/
/[Oo]bj/
/[Bb]uild/
/[Ll]ogs/
/[Uu]ser[Ss]ettings/
/[Mm]emoryCaptures/
/[Rr]ecordings/
*.csproj
*.sln
*.slnx
*.suo
*.user
*.pidb
*.booproj
*.svd
*.pdb
*.mdb
*.opendb
*.VC.db
sysinfo.txt
mono_crash.*
.vs/
.idea/
.vscode/
.DS_Store
";

        public static string FilePath => Path.Combine(KitPaths.ProjectRoot, ".gitignore");

        public static bool Exists => File.Exists(FilePath);

        public static bool IsGitRepository
        {
            get
            {
                string folder = KitPaths.ProjectRoot;
                while (!string.IsNullOrEmpty(folder))
                {
                    if (Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git")))
                    {
                        return true;
                    }
                    folder = Path.GetDirectoryName(folder);
                }
                return false;
            }
        }

        public static bool HasKitBlock => Exists && File.ReadAllText(FilePath).Contains(Begin);

        /// <summary>The block that would be written, so the window can show it before anything changes.</summary>
        public static string BlockFor(bool builds, bool scan, string outputFolder)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Begin);
            if (builds)
            {
                string top = (outputFolder ?? "Builds").Replace('\\', '/').Trim('/').Split('/')[0];
                sb.AppendLine("# Visual Studio solution and packages built by the kit (they are rebuilt from the project)");
                sb.AppendLine("/" + top + "/");
                sb.AppendLine("*.msix");
                sb.AppendLine("*.msixbundle");
                sb.AppendLine("*.appx");
                sb.AppendLine("*.appxsym");
                sb.AppendLine("*.appxupload");
            }
            if (scan)
            {
                sb.AppendLine("# Room scan (big files): the imported room and the anchors. Keep a copy somewhere else!");
                sb.AppendLine("/Assets/Environments/");
                sb.AppendLine("/Assets/Environments.meta");
                sb.AppendLine("/Assets/StreamingAssets/anchors.bin");
                sb.AppendLine("/Assets/StreamingAssets/anchors.bin.meta");
            }
            sb.Append(End);
            return sb.ToString();
        }

        /// <summary>Creates the .gitignore when there is none, then writes (or replaces) the kit block. Returns what it did.</summary>
        public static string Apply(bool builds, bool scan, string outputFolder)
        {
            string text;
            string message;
            if (Exists)
            {
                text = File.ReadAllText(FilePath);
                message = "Updated the existing .gitignore";
            }
            else
            {
                text = UnityTemplate;
                message = "Created a .gitignore (the usual Unity one)";
            }

            string block = BlockFor(builds, scan, outputFolder);
            var existing = new Regex(Regex.Escape(Begin) + @"[\s\S]*?" + Regex.Escape(End));
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            block = block.Replace("\r\n", "\n").Replace("\n", newline);

            if (!builds && !scan)
            {
                text = existing.Replace(text, "").TrimEnd() + newline;
                File.WriteAllText(FilePath, text);
                return "Removed the kit block from .gitignore.";
            }

            text = existing.IsMatch(text)
                ? existing.Replace(text, block.Replace("$", "$$"), 1)
                : text.TrimEnd() + newline + newline + block + newline;

            File.WriteAllText(FilePath, text);
            return message + ": " + (builds ? "builds" : "") + (builds && scan ? " and " : "") + (scan ? "room scan" : "") + " are ignored now.";
        }
    }
}
