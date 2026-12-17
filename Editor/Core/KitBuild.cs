using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Remi.HoloKit.Editor
{
    internal enum KitBuildPhase { Idle, Unity, Packaging, Succeeded, Failed, Cancelled }

    /// <summary>
    /// Builds the OPEN scene into a HoloLens 2 app, in two steps, and reports one progress number for both:
    ///   1. Unity writes the Visual Studio solution (BuildPipeline). Unity is busy during this step, so the progress comes from
    ///      Unity's own build callbacks (see <see cref="KitBuildCallbacks"/>) and is shown in Unity's progress dialog.
    ///   2. MSBuild compiles the solution into the .msix. This runs in its own process, the editor stays usable, the window follows it.
    ///      Progress = C++ files compiled so far / C++ files there are (MSBuild prints each file it compiles).
    /// The time left is estimated from how long the previous builds took (and refined from the current speed).
    /// </summary>
    [InitializeOnLoad]
    internal static class KitBuild
    {
        private const string StateKey = "HoloKit.build.run";
        private const string ResultMarker = "BUILD_RESULT=";
        private static readonly Regex CompiledFile = new Regex(@"^\s*(\d+>)?\s*[\w\-\.\+ ]+\.(cpp|cc|c)\s*$", RegexOptions.IgnoreCase);

        private static Run run;
        private static double nextPoll;
        private static long logOffset;
        private static readonly List<string> lines = new List<string>();

        static KitBuild()
        {
            RestoreStashedAnchors(); // after a crash in the middle of a build
            string saved = SessionState.GetString(StateKey, "");
            if (saved.Length > 0)
            {
                run = JsonUtility.FromJson<Run>(saved);
                if (run != null && run.pid > 0)
                {
                    Phase = KitBuildPhase.Packaging;
                    EditorApplication.update += Poll;
                }
            }
        }

        public static event Action Changed;

        public static KitBuildPhase Phase { get; private set; }

        /// <summary>0..1 over the whole build (Unity step and MSBuild step together).</summary>
        public static float Progress { get; private set; }

        public static string Step { get; private set; } = "";

        public static string Eta { get; private set; } = "";

        public static bool IsBusy => Phase == KitBuildPhase.Unity || Phase == KitBuildPhase.Packaging;

        public static bool? Success { get; private set; }

        public static string Headline { get; private set; } = "";

        public static List<string> Details { get; } = new List<string>();

        public static string OutputPath { get; private set; } = "";

        public static string LogPath => Path.Combine(KitPaths.WorkFolder, "msbuild.log");

        // ------------------------------------------------------------------ start

        public static List<string> Check(KitSettings s)
        {
            var problems = new List<string>();
            if (EditorApplication.isPlayingOrWillChangePlaymode) problems.Add("Leave Play mode first.");
            if (EditorApplication.isCompiling) problems.Add("Unity is compiling: wait a moment.");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WSA, BuildTarget.WSAPlayer))
                problems.Add("The Unity module 'Universal Windows Platform Build Support' is not installed: add it in Unity Hub (Installs > your editor > Add modules), restart Unity.");
            if (KitSetupLocator.Get() == null) problems.Add("Section 1 is not done: install the MRTK packages first.");
            if (string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().path) && string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().name))
                problems.Add("Open the scene to build.");
            if (!TryVersion(s.version, out _)) problems.Add("The version must look like 1.0.0.0 (four numbers).");
            if (s.packageToo && VisualStudioLocator.FindMsBuild() == null)
                problems.Add("Visual Studio 2022 with 'Universal Windows Platform development' and the 'MSVC v143 - ARM64/ARM64EC build tools' + 'C++ (v143) UWP tools' components was not found (install it with the Visual Studio Installer), or untick 'Compile the .msix'.");
            return problems;
        }

        public static void Start(KitSettings s)
        {
            if (IsBusy)
            {
                return;
            }

            Success = null;
            Headline = "";
            Details.Clear();
            OutputPath = "";
            lines.Clear();

            List<string> problems = Check(s);
            if (problems.Count > 0)
            {
                Finish(false, "The build did not start.", problems, "", KitBuildPhase.Failed);
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Finish(false, "The build was cancelled (the scene was not saved).", new List<string>(), "", KitBuildPhase.Cancelled);
                return;
            }

            string scenePath = EditorSceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(scenePath))
            {
                Finish(false, "Save the scene first (File > Save As): a build needs a scene file.", new List<string>(), "", KitBuildPhase.Failed);
                return;
            }

            TryVersion(s.version, out Version version);
            run = new Run
            {
                startTicks = DateTime.UtcNow.Ticks,
                unityShare = s.packageToo ? (float)(s.lastUnitySeconds / (s.lastUnitySeconds + s.lastMsbuildSeconds)) : 1f,
                folder = s.outputFolder,
                version = version.ToString(),
                appName = AppNameOf(s),
                openFolder = s.openFolderWhenDone,
                development = s.development,
            };

            Phase = KitBuildPhase.Unity;
            Step = "Unity is writing the Visual Studio solution (the editor is busy until it is done) ...";
            Progress = 0f;
            Changed?.Invoke();

            // one frame later, so the window shows the first message before Unity gets busy
            EditorApplication.delayCall += () => RunUnityStep(s, scenePath, version);
        }

        public static void Cancel()
        {
            if (Phase != KitBuildPhase.Packaging || run == null)
            {
                return;
            }

            try
            {
                using (Process.Start(new ProcessStartInfo("taskkill", $"/PID {run.pid} /T /F") { CreateNoWindow = true, UseShellExecute = false })) { }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("HoloKit: could not stop MSBuild: " + exception.Message);
            }
            Finish(false, "The build was cancelled.", new List<string>(), "", KitBuildPhase.Cancelled);
        }

        public static void Reveal()
        {
            if (OutputPath.Length > 0)
            {
                EditorUtility.RevealInFinder(OutputPath);
            }
        }

        // ------------------------------------------------------------------ step 1: Unity

        private static void RunUnityStep(KitSettings s, string scenePath, Version version)
        {
            string buildFolder = Path.Combine(KitPaths.ProjectRoot, s.outputFolder);
            string productName = PlayerSettings.productName;
            Version packageVersion = PlayerSettings.WSA.packageVersion;
            string bundleVersion = PlayerSettings.bundleVersion;
            var errors = new List<string>();
            Application.LogCallback capture = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    lock (errors) { errors.Add(message.Split('\n')[0].Trim()); }
                }
            };

            BuildReport report = null;
            int[] roomModes = null;
            bool stashed = false;
            IKitSetup setup = KitSetupLocator.Get();
            DateTime unityStarted = DateTime.UtcNow;
            Application.logMessageReceivedThreaded += capture;
            try
            {
                var configureLog = new List<string>();
                if (!setup.ConfigureProject(l => configureLog.Add(l)))
                {
                    throw new InvalidOperationException("The HoloLens project settings could not be applied: " + string.Join(" / ", configureLog));
                }

                PlayerSettings.productName = run.appName;
                PlayerSettings.WSA.packageVersion = version;
                PlayerSettings.bundleVersion = version.ToString(); // Application.version in the app (the debug panel prefers the installed package's version)

                // what goes into the build
                if (!s.keepAnchors && RoomTools.HasAnchors)
                {
                    StashAnchors();
                    stashed = true;
                }
                if (setup.SceneHasRoom())
                {
                    roomModes = setup.SetRoomMeshInBuild(s.keepRoomMesh);
                }

                bool existing = Directory.Exists(buildFolder) && Directory.GetFiles(buildFolder, "*.sln").Length > 0;
                if (s.createSolution && Directory.Exists(buildFolder))
                {
                    Directory.Delete(buildFolder, true); // "create": start from nothing
                    existing = false;
                }

                using (new SideEffectGuard())
                {
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = new[] { scenePath },
                        locationPathName = s.outputFolder,
                        targetGroup = BuildTargetGroup.WSA,
                        target = BuildTarget.WSAPlayer,
                        // No "AcceptExternalModificationsToPlayer": it is meant for Xcode / Android Studio projects and makes
                        // BuildPlayer return null (no message at all) on a UWP folder that already exists. For UWP an existing
                        // folder is simply updated (Append) by default, which is what "update the solution" means.
                        options = s.development ? BuildOptions.Development : BuildOptions.None,
                    });
                }
            }
            catch (Exception exception)
            {
                lock (errors) { errors.Add(exception.Message); }
            }
            finally
            {
                Application.logMessageReceivedThreaded -= capture;
                PlayerSettings.productName = productName;
                PlayerSettings.WSA.packageVersion = packageVersion;
                PlayerSettings.bundleVersion = bundleVersion;
                if (stashed) RestoreStashedAnchors();
                if (roomModes != null) setup.RestoreRoomMeshModes(roomModes);
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
            }

            if (report == null || report.summary.result != BuildResult.Succeeded)
            {
                string result = report == null ? "did not start" : report.summary.result.ToString();
                var details = BuildDiagnostics.ErrorLines(errors);
                details.AddRange(BuildDiagnostics.Hints(errors));
                if (details.Count == 0) details.Add("Open the Console window for the full list of messages.");
                Finish(false, "The Unity build " + result + ".", details, "", KitBuildPhase.Failed);
                return;
            }

            s.lastUnitySeconds = Math.Max(30, (DateTime.UtcNow - unityStarted).TotalSeconds);
            s.Save();

            string solution = Directory.GetFiles(buildFolder, "*.sln").FirstOrDefault();
            if (solution == null)
            {
                Finish(false, "Unity finished but no Visual Studio solution was written.", new List<string> { buildFolder }, "", KitBuildPhase.Failed);
                return;
            }

            // Unity does not rewrite the manifest of a build folder that already exists, and the headset refuses a changed
            // package that has the same version number: so the version is written here.
            string manifest = PackageManifest.FindIn(buildFolder);
            if (manifest != null && PackageManifest.ReadVersion(manifest) != version)
            {
                PackageManifest.WriteVersion(manifest, version);
            }

            if (!s.packageToo)
            {
                s.lastBuiltVersion = version.ToString();
                s.Save();
                Finish(true, "The Visual Studio solution is ready.", new List<string> { solution, "Version " + version }, solution, KitBuildPhase.Succeeded);
                return;
            }

            StartMsBuild(s, solution);
        }

        // ------------------------------------------------------------------ step 2: MSBuild

        private static void StartMsBuild(KitSettings s, string solution)
        {
            string msbuild = VisualStudioLocator.FindMsBuild();
            if (msbuild == null)
            {
                Finish(false, "MSBuild was not found.", new List<string> { "Install Visual Studio 2022 with the UWP ARM64 tools." }, "", KitBuildPhase.Failed);
                return;
            }

            Directory.CreateDirectory(KitPaths.WorkFolder);
            File.WriteAllText(LogPath, "");
            string configuration = s.development ? "Debug" : "Release";
            string log = LogPath;

            // The extra outer quotes are how cmd /c wants a command that itself has quotes.
            string command = $"\"\"{msbuild}\" \"{solution}\" /p:Configuration={configuration} /p:Platform=ARM64 /m /v:minimal /nologo > \"{log}\" 2>&1 " +
                             $"&& echo {ResultMarker}OK >> \"{log}\" || echo {ResultMarker}FAILED >> \"{log}\"\"";
            var info = new ProcessStartInfo("cmd.exe", "/c " + command)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = KitPaths.ProjectRoot,
            };

            try
            {
                using (Process process = Process.Start(info))
                {
                    run.pid = process.Id;
                }
            }
            catch (Exception exception)
            {
                Finish(false, "MSBuild could not be started.", new List<string> { exception.Message }, "", KitBuildPhase.Failed);
                return;
            }

            run.msbuildStartTicks = DateTime.UtcNow.Ticks;
            run.solution = solution;
            run.cppExpected = s.lastCppFiles > 0 ? s.lastCppFiles : CountCppFiles(Path.GetDirectoryName(solution));
            run.msbuildSecondsExpected = s.lastMsbuildSeconds;
            run.configuration = configuration;
            SessionState.SetString(StateKey, JsonUtility.ToJson(run));
            Phase = KitBuildPhase.Packaging;
            Step = "Step 2/2: compiling the app with MSBuild ...";
            logOffset = 0;
            lines.Clear();
            nextPoll = 0;
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            Changed?.Invoke();
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextPoll)
            {
                return;
            }
            nextPoll = EditorApplication.timeSinceStartup + 0.5;

            if (Phase != KitBuildPhase.Packaging || run == null)
            {
                EditorApplication.update -= Poll;
                return;
            }

            ReadNewLines();
            string marker = lines.LastOrDefault(l => l.StartsWith(ResultMarker, StringComparison.Ordinal))?.Trim();
            bool alive = IsAlive(run.pid);

            UpdateMsBuildProgress(marker != null);
            if (marker == null && alive)
            {
                Changed?.Invoke();
                return;
            }

            if (marker == null)
            {
                ReadNewLines();
                marker = lines.LastOrDefault(l => l.StartsWith(ResultMarker, StringComparison.Ordinal))?.Trim(); // cmd's echo leaves a trailing space
            }

            if (marker == ResultMarker + "OK")
            {
                FinishPackaging();
                return;
            }

            var details = BuildDiagnostics.ErrorLines(lines);
            if (details.Count == 0)
            {
                details = lines.Where(l => l.Trim().Length > 0 && !l.StartsWith(ResultMarker, StringComparison.Ordinal)).Reverse().Take(5).Reverse().ToList();
            }
            details.AddRange(BuildDiagnostics.Hints(lines.Where(l => l.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0))); // only error lines: a file name must not trigger a hint
            details.Add("Full log: " + LogPath);
            Finish(false, marker == null ? "The build process stopped unexpectedly." : "Compiling the package failed.", details, LogPath, KitBuildPhase.Failed);
        }

        private static void UpdateMsBuildProgress(bool finished)
        {
            double elapsed = (DateTime.UtcNow - new DateTime(run.msbuildStartTicks, DateTimeKind.Utc)).TotalSeconds;
            int compiled = lines.Count(l => CompiledFile.IsMatch(l));
            run.cppSeen = compiled;

            // 0..0.88 while C++ files compile, then linking (0.88..0.95), then the .msix is written (0.95..1)
            float p;
            if (finished) p = 1f;
            else if (lines.Any(l => l.Contains(".msix"))) p = 0.97f;
            else if (lines.Any(l => Regex.IsMatch(l, @"\.vcxproj\s*->\s*.*\.exe", RegexOptions.IgnoreCase))) p = 0.94f;
            else if (compiled > 0 && run.cppExpected > 0) p = Mathf.Min(0.88f, 0.88f * compiled / run.cppExpected);
            else p = (float)Math.Min(0.3, elapsed / Math.Max(60, run.msbuildSecondsExpected) * 0.3); // nothing compiled yet: restoring, preparing

            double remaining = p > 0.05f ? elapsed * (1 - p) / p : run.msbuildSecondsExpected - elapsed;
            remaining = Math.Max(5, remaining);

            Progress = run.unityShare + (1f - run.unityShare) * p;
            Step = compiled > 0 && !finished
                ? $"Step 2/2: compiling the app with MSBuild ({compiled} of about {run.cppExpected} C++ files) ..."
                : "Step 2/2: compiling the app with MSBuild ...";
            Eta = finished ? "" : FormatSpan(remaining);
        }

        private static void FinishPackaging()
        {
            double seconds = (DateTime.UtcNow - new DateTime(run.msbuildStartTicks, DateTimeKind.Utc)).TotalSeconds;
            string packages = Path.Combine(KitPaths.ProjectRoot, run.folder, "AppPackages");
            DateTime started = new DateTime(run.startTicks, DateTimeKind.Utc).AddMinutes(-1);
            string package = Directory.Exists(packages)
                ? Directory.GetFiles(packages, "*.msix", SearchOption.AllDirectories)
                    .Where(f => f.IndexOf(Path.DirectorySeparatorChar + "Dependencies" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0)
                    .OrderBy(File.GetLastWriteTimeUtc).LastOrDefault()
                : null;

            if (package == null || File.GetLastWriteTimeUtc(package) < started)
            {
                Finish(false, "MSBuild finished but no new .msix package was written.", new List<string> { "Look in " + packages, "Full log: " + LogPath }, LogPath, KitBuildPhase.Failed);
                return;
            }

            KitSettings s = KitSettings.Current;
            s.lastMsbuildSeconds = Math.Max(30, seconds);
            s.lastCppFiles = Math.Max(run.cppSeen, 0);
            s.lastBuiltVersion = run.version;
            s.Save();

            long megabytes = new FileInfo(package).Length / 1048576;
            Finish(true, "The package is ready.", new List<string>
            {
                package,
                $"Version {run.version}, {megabytes} MB, MSBuild took {FormatSpan(seconds)}.",
                "Install it from the Device Portal (section 5).",
            }, package, KitBuildPhase.Succeeded);
        }

        // ------------------------------------------------------------------ helpers

        public static bool TryVersion(string text, out Version version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(text) || !Version.TryParse(text.Trim(), out Version parsed))
            {
                return false;
            }
            version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0), Math.Max(parsed.Revision, 0));
            return true;
        }

        public static string AppNameOf(KitSettings s)
        {
            string name = string.IsNullOrWhiteSpace(s.appName) ? PlayerSettings.productName : s.appName;
            name = Regex.Replace(name, "[^A-Za-z0-9]", "");
            return name.Length == 0 ? "HoloLensApp" : name;
        }

        /// <summary>The version of the build folder's manifest, to remind what was built last. Null when there is none.</summary>
        public static Version VersionInFolder(string outputFolder)
        {
            string manifest = PackageManifest.FindIn(Path.Combine(KitPaths.ProjectRoot, outputFolder));
            return manifest == null ? null : PackageManifest.ReadVersion(manifest);
        }

        public static string FormatSpan(double seconds)
        {
            var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return span.TotalMinutes >= 1 ? $"{(int)span.TotalMinutes} min {span.Seconds:00} s" : $"{span.Seconds} s";
        }

        private static int CountCppFiles(string folder)
        {
            try
            {
                string il2cpp = Path.Combine(folder, "Il2CppOutputProject");
                int count = Directory.Exists(il2cpp) ? Directory.GetFiles(il2cpp, "*.cpp", SearchOption.AllDirectories).Length : 0;
                return Math.Max(count + 5, 200);
            }
            catch (Exception)
            {
                return 1500;
            }
        }

        private static void ReadNewLines()
        {
            try
            {
                using (var stream = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length < logOffset) logOffset = 0;
                    stream.Seek(logOffset, SeekOrigin.Begin);
                    using (var reader = new StreamReader(stream))
                    {
                        string text = reader.ReadToEnd();
                        logOffset = stream.Position;
                        foreach (string line in text.Split('\n'))
                        {
                            if (line.Length > 0) lines.Add(line.TrimEnd('\r'));
                        }
                    }
                }
            }
            catch (IOException)
            {
                // the file is busy for a moment: the next poll reads it
            }
        }

        private static bool IsAlive(int pid)
        {
            try
            {
                using (Process process = Process.GetProcessById(pid)) { return !process.HasExited; }
            }
            catch (Exception) { return false; }
        }

        private static void Finish(bool success, string headline, List<string> details, string outputPath, KitBuildPhase phase)
        {
            Success = success;
            Headline = headline;
            Details.Clear();
            Details.AddRange(details);
            OutputPath = outputPath;
            Phase = phase;
            Progress = success ? 1f : Progress;
            Eta = "";
            Step = headline;
            string open = run != null && run.openFolder && success ? outputPath : "";
            EditorApplication.update -= Poll;
            SessionState.EraseString(StateKey);
            run = null;
            EditorUtility.ClearProgressBar();
            Changed?.Invoke();
            if (success || phase == KitBuildPhase.Cancelled) Debug.Log("HoloKit build: " + headline);
            else Debug.LogError("HoloKit build: " + headline + (details.Count > 0 ? "\n" + string.Join("\n", details) : ""));
            if (open.Length > 0)
            {
                EditorUtility.RevealInFinder(open);
            }
        }

        // ------------------------------------------------------------------ anchors.bin out of the build

        private static string StashPath => Path.Combine(KitPaths.WorkFolder, "anchors.bin.stash");

        private static void StashAnchors()
        {
            Directory.CreateDirectory(KitPaths.WorkFolder);
            File.Copy(RoomTools.AnchorsFullPath, StashPath, true);
            if (File.Exists(RoomTools.AnchorsFullPath + ".meta"))
            {
                File.Copy(RoomTools.AnchorsFullPath + ".meta", StashPath + ".meta", true); // the .meta keeps the guid
            }
            AssetDatabase.DeleteAsset(RoomTools.AnchorsAsset);
            AssetDatabase.Refresh();
        }

        private static void RestoreStashedAnchors()
        {
            try
            {
                if (File.Exists(StashPath))
                {
                    if (!File.Exists(RoomTools.AnchorsFullPath))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(RoomTools.AnchorsFullPath));
                        File.Copy(StashPath, RoomTools.AnchorsFullPath);
                        if (File.Exists(StashPath + ".meta"))
                        {
                            File.Copy(StashPath + ".meta", RoomTools.AnchorsFullPath + ".meta", true);
                        }
                        AssetDatabase.Refresh();
                    }
                    File.Delete(StashPath);
                    if (File.Exists(StashPath + ".meta"))
                    {
                        File.Delete(StashPath + ".meta");
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("HoloKit: could not put anchors.bin back from " + StashPath + ": " + exception.Message);
            }
        }

        /// <summary>Called by <see cref="KitBuildCallbacks"/> while Unity builds.</summary>
        public static void UnityProgress(float fraction, string message)
        {
            if (Phase != KitBuildPhase.Unity || run == null)
            {
                return;
            }

            Progress = Mathf.Clamp01(fraction) * run.unityShare;
            double elapsed = (DateTime.UtcNow - new DateTime(run.startTicks, DateTimeKind.Utc)).TotalSeconds;
            double total = KitSettings.Current.lastUnitySeconds + (KitSettings.Current.packageToo ? KitSettings.Current.lastMsbuildSeconds : 0);
            double left = Math.Max(5, total - elapsed);
            Eta = FormatSpan(left);
            Step = "Step 1/2: " + message;
            EditorUtility.DisplayProgressBar("MRTK Configuration Kit - build", $"{message}   {Progress:P0}  -  about {Eta} left", Progress);
        }

        [Serializable]
        private sealed class Run
        {
            public int pid;
            public long startTicks;
            public long msbuildStartTicks;
            public float unityShare = 0.3f;
            public string folder = "";
            public string version = "";
            public string appName = "";
            public string solution = "";
            public string configuration = "";
            public int cppExpected;
            public int cppSeen;
            public double msbuildSecondsExpected = 480;
            public bool openFolder;
            public bool development;
        }
    }
}
