using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// Installs MRTK 3 and everything around it, then configures the project. It survives the script reloads that
    /// Unity does in between (the current step is kept in SessionState).
    ///
    /// 1. extract: every zip of Payload~ becomes a folder in Packages/. A folder in Packages/ is an "embedded" package, so
    ///    Unity does not check a signature for it (a tarball or a git package would show the "missing signature" warning).
    /// 2. registry: the Unity packages the others depend on are added with the Package Manager API.
    /// 3. wait: until Unity has compiled everything (the assembly "Remi.HoloKit.Editor.Setup" appears).
    /// 4. configure: <see cref="IKitSetup.ConfigureProject"/>.
    /// </summary>
    internal static class PayloadInstaller
    {
        /// <summary>The Unity packages the payload needs. Version null = the one Unity recommends for this editor.</summary>
        private static readonly (string Id, string Version)[] RegistryPackages =
        {
            ("com.unity.xr.openxr", "1.16.1"),            // the HoloLens 2 plugin needs 1.16.1 or older: newer ones broke hand tracking
            ("com.unity.xr.arfoundation", "6.3.5"),
            ("com.unity.xr.hands", "1.7.3"),
            ("com.unity.xr.interaction.toolkit", "3.3.2"),
            ("com.unity.xr.management", "4.6.1"),
            ("com.unity.inputsystem", null),
            ("com.unity.render-pipelines.universal", null),
            ("com.unity.ugui", null),
        };

        private const string StageKey = "HoloKit.install.stage";
        private const string WaitStartKey = "HoloKit.install.waitStart";
        private const string ErrorKey = "HoloKit.install.error";
        private const string LogKey = "HoloKit.install.log";

        private static AddAndRemoveRequest request;
        private static double nextTick;

        public static event Action Changed;

        public static string Stage => SessionState.GetString(StageKey, "");

        public static bool Running => Stage.Length > 0;

        public static string Error => SessionState.GetString(ErrorKey, "");

        /// <summary>What happened during the last installation, one line each.</summary>
        public static string Log => SessionState.GetString(LogKey, "");

        public static string StatusText
        {
            get
            {
                switch (Stage)
                {
                    case "extract": return "Step 1/4: copying the MRTK packages into Packages/ ...";
                    case "registry": return "Step 2/4: Unity is adding its own packages (OpenXR, AR Foundation, XR Interaction Toolkit ...) ...";
                    case "wait": return "Step 3/4: Unity is compiling the new packages ...";
                    case "configure": return "Step 4/4: configuring the project ...";
                    default: return "";
                }
            }
        }

        [InitializeOnLoadMethod]
        private static void Resume()
        {
            if (Running)
            {
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
            }
        }

        // ------------------------------------------------------------------ what is installed

        public sealed class Item
        {
            public string Name;
            public string ZipPath;
            public bool Installed;
        }

        public static bool PayloadAvailable => Directory.Exists(KitPaths.PayloadFolder) && Directory.GetFiles(KitPaths.PayloadFolder, "*.zip").Length > 0;

        public static List<Item> Items()
        {
            var list = new List<Item>();
            if (!Directory.Exists(KitPaths.PayloadFolder))
            {
                return list;
            }

            foreach (string zip in Directory.GetFiles(KitPaths.PayloadFolder, "*.zip").OrderBy(f => f))
            {
                string name = Path.GetFileNameWithoutExtension(zip);
                list.Add(new Item { Name = name, ZipPath = zip, Installed = File.Exists(Path.Combine(KitPaths.ProjectRoot, "Packages", name, "package.json")) });
            }
            return list;
        }

        public static List<string> MissingRegistryPackages()
        {
            string manifest = ReadManifest();
            var missing = new List<string>();
            foreach ((string id, string version) in RegistryPackages)
            {
                Match match = Regex.Match(manifest, "\"" + Regex.Escape(id) + "\"\\s*:\\s*\"([^\"]*)\"");
                if (!match.Success)
                {
                    missing.Add(version == null ? id : id + "@" + version);
                }
                else if (id == "com.unity.xr.openxr" && IsNewerThan(match.Groups[1].Value, new Version(1, 16, 1)))
                {
                    missing.Add(id + "@" + version); // see the comment above: go back to 1.16.1
                }
            }
            return missing;
        }

        public static bool Complete => PayloadAvailable && Items().All(i => i.Installed) && MissingRegistryPackages().Count == 0;

        // ------------------------------------------------------------------ the installation

        public static void Start(bool repair)
        {
            if (Running)
            {
                return;
            }
            if (!PayloadAvailable)
            {
                SessionState.SetString(ErrorKey, "The kit has no Payload~ folder with the package zips. Reinstall the kit package.");
                Changed?.Invoke();
                return;
            }

            SessionState.SetString(ErrorKey, "");
            SessionState.SetString(LogKey, "");
            SessionState.SetBool("HoloKit.install.repair", repair);
            SessionState.SetString(StageKey, "extract");
            request = null;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            Changed?.Invoke();
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextTick)
            {
                return;
            }
            nextTick = EditorApplication.timeSinceStartup + 0.5;

            try
            {
                switch (Stage)
                {
                    case "extract": Extract(); break;
                    case "registry": AddRegistryPackages(); break;
                    case "wait": WaitForCompile(); break;
                    case "configure": Configure(); break;
                    default: EditorApplication.update -= Tick; break;
                }
            }
            catch (Exception exception)
            {
                Fail(exception.Message);
                Debug.LogException(exception);
            }
            Changed?.Invoke();
        }

        private static void Extract()
        {
            bool repair = SessionState.GetBool("HoloKit.install.repair", false);
            string packages = Path.Combine(KitPaths.ProjectRoot, "Packages");
            var items = Items();

            try
            {
                for (int i = 0; i < items.Count; i++)
                {
                    Item item = items[i];
                    EditorUtility.DisplayProgressBar("MRTK Configuration Kit", "Copying " + item.Name, (float)i / items.Count);

                    string target = Path.Combine(packages, item.Name);
                    if (item.Installed && !repair)
                    {
                        AppendLog("kept " + item.Name + " (already in Packages/)");
                        continue;
                    }

                    if (Directory.Exists(target))
                    {
                        DeleteWithRetries(target);
                    }

                    // Every zip holds one top-level folder named like the package, so it is extracted straight into Packages/.
                    // (Extracting somewhere else and moving the folder fails when an antivirus scans the fresh DLLs.)
                    ZipFile.ExtractToDirectory(item.ZipPath, packages);
                    AppendLog("installed " + item.Name);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            SessionState.SetString(StageKey, "registry");
        }

        private static void DeleteWithRetries(string folder)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    {
                        File.SetAttributes(file, FileAttributes.Normal); // a read-only file blocks the delete
                    }
                    Directory.Delete(folder, true);
                    return;
                }
                catch (IOException) when (attempt < 5)
                {
                    System.Threading.Thread.Sleep(400);
                }
                catch (UnauthorizedAccessException) when (attempt < 5)
                {
                    System.Threading.Thread.Sleep(400);
                }
            }
        }

        private static void AddRegistryPackages()
        {
            if (request == null)
            {
                List<string> missing = MissingRegistryPackages();
                if (missing.Count == 0)
                {
                    SessionState.SetString(StageKey, "wait");
                    SessionState.SetString(WaitStartKey, EditorApplication.timeSinceStartup.ToString("R"));
                    return;
                }

                AppendLog("asking Unity for: " + string.Join(", ", missing));
                request = Client.AddAndRemove(missing.ToArray());
                return;
            }

            if (!request.IsCompleted)
            {
                return;
            }

            if (request.Status == StatusCode.Failure)
            {
                string message = request.Error != null ? request.Error.message : "unknown error";
                request = null;
                Fail("Unity could not add its packages: " + message + " (is the computer online?)");
                return;
            }

            AppendLog("Unity packages added");
            request = null;
            SessionState.SetString(StageKey, "wait");
            SessionState.SetString(WaitStartKey, EditorApplication.timeSinceStartup.ToString("R"));
        }

        private static void WaitForCompile()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            if (KitSetupLocator.Get() != null)
            {
                SessionState.SetString(StageKey, "configure");
                return;
            }

            // Not there yet: a package may still be resolving. Give it a minute, then say what to look at.
            double.TryParse(SessionState.GetString(WaitStartKey, "0"), out double started);
            if (EditorApplication.timeSinceStartup - started > 90)
            {
                Fail("Unity finished compiling but the kit's setup code did not appear. Open the Console: a compile error in one of the new packages is the usual reason.");
            }
        }

        private static void Configure()
        {
            IKitSetup setup = KitSetupLocator.Get();
            if (setup == null)
            {
                SessionState.SetString(StageKey, "wait");
                return;
            }

            var log = new List<string>();
            bool ok = setup.ConfigureProject(line => log.Add(line));
            foreach (string line in log)
            {
                AppendLog(line);
            }

            if (!ok)
            {
                Fail("The project was only partly configured. Read the lines below, fix them, then press the button again.");
                return;
            }

            SessionState.SetString(StageKey, "");
            EditorApplication.update -= Tick;
            AppendLog("done");
        }

        private static void Fail(string message)
        {
            SessionState.SetString(ErrorKey, message);
            SessionState.SetString(StageKey, "");
            EditorApplication.update -= Tick;
            EditorUtility.ClearProgressBar();
        }

        private static void AppendLog(string line)
        {
            SessionState.SetString(LogKey, Log + line + "\n");
        }

        // ------------------------------------------------------------------ helpers

        private static string ReadManifest()
        {
            string path = Path.Combine(KitPaths.ProjectRoot, "Packages", "manifest.json");
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }

        private static bool IsNewerThan(string text, Version than)
        {
            Match match = Regex.Match(text, @"^(\d+)\.(\d+)\.(\d+)");
            if (!match.Success)
            {
                return false;
            }
            var version = new Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value));
            return version > than;
        }
    }
}
