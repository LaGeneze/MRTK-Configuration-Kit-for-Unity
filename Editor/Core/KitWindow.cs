using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>
    /// The only entry of the HoloLens menu. Seven sections, in the order you need them. Each one says what it does and, in a
    /// folded "Why does it work like this?" box, why.
    /// </summary>
    public sealed class KitWindow : EditorWindow
    {
        public const string DevicePortalApps = "https://127.0.0.1:10443/default.htm#Apps";

        private Vector2 scroll;
        private string message = "";
        private MessageType messageType = MessageType.Info;
        private bool showInstallLog;

        [MenuItem("HoloLens/MRTK Configuration Kit", false, 0)]
        public static void Open()
        {
            var window = GetWindow<KitWindow>("MRTK Configuration Kit");
            window.titleContent = new GUIContent("MRTK Configuration Kit"); // also renames a window that was open before the update
            window.minSize = new Vector2(430, 500);
            window.Show();
        }

        private void OnEnable()
        {
            PayloadInstaller.Changed += Repaint;
            KitBuild.Changed += Repaint;
            KitDeviceInstall.Changed += RepaintSoon;
            EditorApplication.update += RepaintWhileBusy;
        }

        private void OnSelectionChange() => Repaint();

        private void OnDisable()
        {
            PayloadInstaller.Changed -= Repaint;
            KitBuild.Changed -= Repaint;
            KitDeviceInstall.Changed -= RepaintSoon;
            EditorApplication.update -= RepaintWhileBusy;
        }

        private static volatile bool repaintRequested;

        // KitDeviceInstall reports from a background thread: only flag it, the editor's update loop repaints.
        private void RepaintSoon() { repaintRequested = true; }

        private void RepaintWhileBusy()
        {
            if (PayloadInstaller.Running || KitBuild.IsBusy || KitDeviceInstall.Busy || repaintRequested)
            {
                repaintRequested = false;
                Repaint();
            }
        }

        private void OnGUI()
        {
            KitSettings s = KitSettings.Current;
            scroll = EditorGUILayout.BeginScrollView(scroll);

            EditorGUILayout.LabelField("MRTK Configuration Kit", KitUi.Title);
            KitUi.Text("From an empty Unity project to an app on the headset: follow the sections from 1 to 5 (5.a installs by the browser, 5.b by USB). " +
                       "Open <b>Why does it work like this?</b> inside a section whenever you want the reason behind a step.");
            if (!string.IsNullOrEmpty(message))
            {
                EditorGUILayout.HelpBox(message, messageType);
            }
            EditorGUILayout.Space(4);

            Section1Install();
            Section2Scene(s);
            Section2bPassthrough(s);
            Section3Samples();
            Section4Build(s);
            Section5aManual();
            Section5bAutomatic(s);
            Section6Git(s);
            Section7Readme();

            EditorGUILayout.EndScrollView();
        }

        private void Say(string text, MessageType type = MessageType.Info)
        {
            message = text;
            messageType = type;
            Repaint();
        }

        // ============================================================================================ 1. install

        private void Section1Install()
        {
            var items = PayloadInstaller.Items();
            int installed = items.Count(i => i.Installed);
            bool complete = PayloadInstaller.Complete;
            IKitSetup setup = KitSetupLocator.Get();
            string whatIsMissing = "";
            bool configured = setup != null && setup.IsProjectConfigured(out whatIsMissing);

            string status = PayloadInstaller.Running ? "working..." : (complete && configured ? "done" : $"{installed}/{items.Count} packages");
            KitUi.Section("install", "1. Install MRTK and configure the project", status,
                PayloadInstaller.Running ? KitUi.Warn : (complete && configured ? KitUi.Good : KitUi.Bad), () =>
                {
                    KitUi.Text("One button copies MRTK 3, the Microsoft OpenXR plugin, Graphics Tools, the speech and spatial-audio plugins and the HoloDemo " +
                               "packages (interaction, PC simulator, room tools) into this project, adds the Unity packages they need, and sets every project " +
                               "setting for a HoloLens 2 app: UWP, ARM64, IL2CPP, OpenXR with hands, eyes and anchors, the MRTK profile, URP, the microphone and " +
                               "gaze capabilities.");

                    if (!PayloadInstaller.PayloadAvailable)
                    {
                        EditorGUILayout.HelpBox("The kit's Payload~ folder (the package zips) was not found. Reinstall the kit package.", MessageType.Error);
                    }

                    foreach (var item in items)
                    {
                        EditorGUILayout.LabelField((item.Installed ? "   [x] " : "   [ ] ") + item.Name, EditorStyles.miniLabel);
                    }
                    int missingUnity = PayloadInstaller.MissingRegistryPackages().Count;
                    EditorGUILayout.LabelField(missingUnity == 0
                        ? "   [x] Unity packages (OpenXR 1.16.1, AR Foundation, XR Interaction Toolkit, Hands, Input System, URP)"
                        : $"   [ ] Unity packages: {missingUnity} still to add", EditorStyles.miniLabel);
                    if (setup != null)
                    {
                        EditorGUILayout.LabelField((configured ? "   [x] " : "   [ ] ") + "project settings" + (configured ? "" : " (" + whatIsMissing + ")"), EditorStyles.miniLabel);
                    }

                    EditorGUILayout.Space(2);
                    if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WSA, BuildTarget.WSAPlayer))
                    {
                        EditorGUILayout.HelpBox("The Unity module 'Universal Windows Platform Build Support' is not installed. In Unity Hub: Installs > this editor > " +
                                                "Add modules > tick it > Install, then restart Unity. Without it the app cannot be built (everything else works).", MessageType.Warning);
                    }

                    using (new EditorGUI.DisabledScope(PayloadInstaller.Running || KitBuild.IsBusy || !PayloadInstaller.PayloadAvailable))
                    {
                        EditorGUILayout.BeginHorizontal();
                        if (GUILayout.Button(complete && configured ? "Configure again" : "Install and configure everything", GUILayout.Height(30)))
                        {
                            PayloadInstaller.Start(false);
                        }
                        if (GUILayout.Button("Repair (copy all packages again)", GUILayout.Height(30), GUILayout.Width(210)) &&
                            EditorUtility.DisplayDialog("Repair", "Every package of the kit is deleted from Packages/ and copied again. Changes you made inside those packages are lost. Continue?", "Repair", "Cancel"))
                        {
                            PayloadInstaller.Start(true);
                        }
                        EditorGUILayout.EndHorizontal();
                    }

                    if (PayloadInstaller.Running)
                    {
                        EditorGUILayout.HelpBox(PayloadInstaller.StatusText + "\nUnity may reload scripts several times: that is normal, do not close this window.", MessageType.Info);
                    }
                    if (PayloadInstaller.Error.Length > 0)
                    {
                        EditorGUILayout.HelpBox(PayloadInstaller.Error, MessageType.Error);
                    }
                    if (PayloadInstaller.Log.Length > 0)
                    {
                        showInstallLog = EditorGUILayout.Foldout(showInstallLog, "What the installer did", true);
                        if (showInstallLog)
                        {
                            EditorGUILayout.HelpBox(PayloadInstaller.Log, MessageType.None);
                        }
                    }

                    KitUi.Why("install",
                        "- The packages are copied into Packages/ as plain folders ('embedded' packages) instead of being downloaded as tarballs or git links. " +
                        "Unity only checks signatures for packages that come from a registry or an archive, so there is no 'missing signature' warning, and it works offline.\n" +
                        "- The kit carries exactly the MRTK 4.0.0-pre, Mixed Reality OpenXR 1.11.2 and Graphics Tools versions that were tested together on a real HoloLens 2. " +
                        "Newer combinations changed hand tracking and anchors, so they are not picked for you.\n" +
                        "- OpenXR stays at 1.16.1: newer Unity OpenXR versions are not supported by the Microsoft plugin for the HoloLens 2.\n" +
                        "- The Unity packages (AR Foundation, XR Interaction Toolkit, Hands, Input System, URP) are added with the Package Manager so Unity chooses " +
                        "the files for your editor version, with the versions listed in the README.\n" +
                        "- Settings are applied by code, and can be applied again at any time (it also runs before every build), so the project cannot drift from a working setup.\n" +
                        "- The kit's own window code does not use MRTK: that is why it opens before anything is installed.");
                });
        }

        // ============================================================================================ 2. scene

        private void Section2Scene(KitSettings s)
        {
            IKitSetup setup = KitSetupLocator.Get();
            KitUi.Section("scene", "2. Make the open scene playable", setup == null ? "needs step 1" : EditorSceneManager.GetActiveScene().name,
                setup == null ? KitUi.Bad : KitUi.Neutral, () =>
                {
                    KitUi.Text("Turns the scene that is open into a HoloLens + MRTK scene: the MRTK rig (camera, hands, eyes, gaze, pinch, poke), an AR session " +
                               "(needed for anchors), MRTK's input simulator, and a camera that shows the real world behind the holograms. " +
                               "Press Play: on the PC the simulator starts by itself (WASD, mouse, hands), on the headset the real tracking is used.");

                    if (setup == null)
                    {
                        EditorGUILayout.HelpBox("Do section 1 first: the MRTK packages must be installed.", MessageType.Warning);
                        return;
                    }

                    EditorGUILayout.Space(2);
                    EditorGUILayout.LabelField("Add as well", EditorStyles.boldLabel);
                    s.debugPanel = EditorGUILayout.ToggleLeft("Debug tool (performance, hands, eyes, slow frames). Say \"Debug\" on the headset or press F1 to show it", s.debugPanel);
                    using (new EditorGUI.DisabledScope(!s.debugPanel))
                    {
                        EditorGUI.indentLevel++;
                        s.debugButton = EditorGUILayout.ToggleLeft("Also show the small DBG button (leave off for a clean app: the voice command still works)", s.debugButton);
                        EditorGUI.indentLevel--;
                    }
                    EditorGUILayout.HelpBox("Voice commands (\"Debug\", or your own keywords) are never instant: the headset's speech recognition answers about 0.5 to 1 second after the word is said. Say it once, calmly, and wait; do not repeat it. Do not build gameplay that needs a reaction in less than a second from a voice command.", MessageType.Info);
                    s.interactorExample = EditorGUILayout.ToggleLeft("Example cube with a HololensInteractor (touch / gaze / pinch events)", s.interactorExample);
                    s.instructionExample = EditorGUILayout.ToggleLeft("Example instruction panel that follows you lazily (LazyFollowTextManager)", s.instructionExample);
                    s.roomAligner = EditorGUILayout.ToggleLeft("Room alignment (RoomAligner): puts an imported room scan on the real room with anchors", s.roomAligner);

                    bool simulator = setup.SimulatorEnabled;
                    bool simulatorNow = EditorGUILayout.ToggleLeft("PC simulator starts with Play", simulator);
                    if (simulatorNow != simulator)
                    {
                        setup.SimulatorEnabled = simulatorNow;
                    }

                    if (GUILayout.Button("Configure the open scene", GUILayout.Height(30)))
                    {
                        s.Save();
                        ConfigureScene(setup, s);
                    }

                    KitUi.Why("scene",
                        "- The MRTK XR Rig is MRTK's replacement for a plain camera: it holds the tracked head, the hand and eye interactors and the input actions. " +
                        "Without it nothing reacts to hands or gaze. An existing 'Main Camera' is removed so there is only one camera.\n" +
                        "- The AR Session is what lets Unity use the headset's spatial anchors (room alignment) and tracking state.\n" +
                        "- The camera background is transparent black. On a HoloLens black is drawn as 'nothing', so the real room shows through; any other colour would hide it.\n" +
                        "- The PC simulator is a separate component that only runs in the editor or a PC build and switches itself off when a real headset is active, so the same scene works everywhere.\n" +
                        "- HololensInteractor is a ready-made component: add events (like a UI button) for head touch, eye gaze, hand touch, finger touch and pinch without writing code. " +
                        "The example cube shows the next message of the lazy-follow panel when you pinch it.\n" +
                        "- The debug tool is built at runtime from code, so there is no prefab to maintain. The voice command 'Debug' works even when the button is hidden, " +
                        "because both just call the same Toggle.\n" +
                        "- Voice has latency because the recognizer only decides a word is finished after a short silence, then the result travels from the speech service back to the app. " +
                        "That is a property of the headset, not of this kit: design voice as a command (open, stop), never as a reflex.\n" +
                        "- The debug panel title shows the app name and the package version read from the installed package, the same numbers as in the Device Portal.\n" +
                        "- Pressing the button again is safe: objects that already exist are kept, nothing is added twice.");
                });
        }

        private void ConfigureScene(IKitSetup setup, KitSettings s)
        {
            try
            {
                var log = new List<string>();
                setup.ConfigureScene(new SceneOptions
                {
                    debugPanel = s.debugPanel,
                    debugButton = s.debugButton,
                    interactorExample = s.interactorExample,
                    instructionExample = s.instructionExample,
                    roomAligner = s.roomAligner,
                }, line => log.Add(line));
                Say(string.Join("\n", log) + "\nSave the scene (Ctrl+S), then press Play.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Say("The scene could not be configured: " + exception.Message, MessageType.Error);
            }
        }

        // ============================================================================================ 2b. passthrough

        private void Section2bPassthrough(KitSettings s)
        {
            IKitSetup setup = KitSetupLocator.Get();
            KitUi.Section("passthrough", "2b. Passthrough: see the real world through objects", setup == null ? "needs step 1" : "", setup == null ? KitUi.Bad : KitUi.Neutral, () =>
            {
                KitUi.Text("A <b>passthrough</b> object draws nothing, but it still hides every hologram behind it: through it you see the <b>real</b> room. " +
                           "Use it on the objects you select in the scene: the scanned room mesh (real walls and furniture then hide holograms placed behind them), " +
                           "a hole in a virtual floor, a window onto the real room... and on <b>your hands</b>.");

                if (setup == null)
                {
                    EditorGUILayout.HelpBox("Do section 1 first.", MessageType.Warning);
                    return;
                }

                GameObject[] selection = Selection.gameObjects;
                int targets = setup.CountPassthroughTargets(selection, s.passthroughChildren);
                s.passthroughChildren = EditorGUILayout.ToggleLeft("Also the children of the selected objects", s.passthroughChildren);
                s.passthroughTint = EditorGUILayout.ToggleLeft("Show a pink tint in the editor (so you can still see and select them; the headset gets the invisible version)", s.passthroughTint);
                EditorGUILayout.LabelField(selection.Length == 0 ? "   Select objects in the Hierarchy first." : $"   Selected: {selection.Length} object(s), {targets} mesh renderer(s) would change.", EditorStyles.miniLabel);

                EditorGUILayout.BeginHorizontal();
                using (new EditorGUI.DisabledScope(targets == 0))
                {
                    if (GUILayout.Button("Make the selected objects passthrough", GUILayout.Height(28)))
                    {
                        s.Save();
                        Guard(() => Say(setup.MakePassthrough(selection, s.passthroughChildren, s.passthroughTint)));
                    }
                }
                if (GUILayout.Button("Restore the selected objects", GUILayout.Height(28)))
                {
                    Guard(() => Say(setup.RestorePassthrough(selection)));
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.Space(2);
                bool hands = setup.HandPassthrough;
                bool handsNow = EditorGUILayout.ToggleLeft("Hands are passthrough (a real hand hides the holograms behind it)", hands);
                if (handsNow != hands)
                {
                    Guard(() => setup.HandPassthrough = handsNow);
                }

                KitUi.Why("passthrough",
                    "- A HoloLens screen is see-through glass: it can only <i>add</i> light. Black adds nothing, so black is how you 'draw' the real world. " +
                    "Hiding a hologram behind a real thing therefore means: draw that real thing's shape as <b>depth only</b>. Holograms behind it fail the depth test and are not drawn; " +
                    "the occluder itself adds no colour, so you see the real object. That is all 'passthrough' is here: it is not a camera image.\n" +
                    "- The kit swaps the materials of the selected renderers for a depth-only material (<i>HoloKit/DepthOccluder</i>) and stores the originals in a <i>Kit Passthrough</i> component, " +
                    "so Restore gives everything back. Shadows are switched off on them (an invisible object must not cast one).\n" +
                    "- In the editor the occluder would be invisible and impossible to select, so it is shown pink and see-through. On the headset it is invisible.\n" +
                    "- Hands: MRTK gives the position of every joint of each hand; one capsule is stretched along every finger bone and drawn depth-only in a single call, so the cost is tiny. " +
                    "In the PC simulator, tick the pink tint on the component to see them.\n" +
                    "- For real walls, import the room scan (section 3) and select its <b>mesh</b> object here: its mesh mode must be <i>in the build</i> (section 4, 'Keep the room scan mesh'), " +
                    "otherwise the mesh is not in the app and there is nothing to hide holograms with.\n" +
                    "- Only meshes (MeshRenderer, SkinnedMeshRenderer) can be passthrough. Text, UI, particles and lines are not meshes and keep their look.");
            });
        }

        // ============================================================================================ 3. samples + room scan

        private void Section3Samples()
        {
            IKitSetup setup = KitSetupLocator.Get();
            KitUi.Section("samples", "3. Samples and room scan", RoomTools.HasAnchors ? "anchors.bin " + RoomTools.AnchorsSize : "", KitUi.Neutral, () =>
            {
                EditorGUILayout.LabelField("Samples", EditorStyles.boldLabel);
                KitUi.Text("Two complete scenes, copied into <b>Assets/HoloKit Samples</b> (yours to edit).");
                EditorGUILayout.BeginHorizontal();
                using (new EditorGUI.DisabledScope(setup == null))
                {
                    if (GUILayout.Button((SamplesImporter.IsImported(SamplesImporter.HoloDemo) ? "Open" : "Import and open") + "  HoloDemo scene"))
                    {
                        Guard(() => SamplesImporter.Open(SamplesImporter.HoloDemo));
                    }
                    if (GUILayout.Button((SamplesImporter.IsImported(SamplesImporter.RoomScan) ? "Open" : "Import and open") + "  Room Scan scene"))
                    {
                        Guard(() => SamplesImporter.Open(SamplesImporter.RoomScan));
                    }
                }
                EditorGUILayout.EndHorizontal();
                KitUi.Text("<b>HoloDemo</b>: grab a cube, voice commands, a notification, a status panel and the spatial mesh. The first thing to try.\n" +
                           "<b>Room Scan</b>: the scanner app. You build it, wear it, walk around, drop markers and it saves the room mesh and the anchors.");

                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Using a room scan in your own scene", EditorStyles.boldLabel);
                KitUi.Text(
                    "<b>What a scan gives you</b>: an <b>.obj</b> (the room's walls and furniture as a mesh), a <b>.json</b> (where each marker P1, P2... is) " +
                    "and an <b>anchors.bin</b> (the headset's own memory of those places, which is what lets an app find the exact spot later).\n\n" +
                    "<b>1.</b> Open the Room Scan scene, build it (section 4) and install it (section 5). Wear it, walk slowly around the room, press <i>New marker</i>, " +
                    "put cubes on places you can recognise (the corner of a table...), at least 2 m apart, then <i>Save anchors</i> and <i>Export</i>.\n" +
                    "<b>2.</b> In the Device Portal (section 5) open System > File explorer > LocalAppData > the scanner app > LocalState and download the newest " +
                    "<b>room-....json</b>, the same-name <b>.obj</b> and <b>anchors.bin</b> to your PC.\n" +
                    "<b>3.</b> Open your scene and press <i>Import the room scan</i> below: it creates a room prefab (mesh + one point per marker) in the scene. " +
                    "Put your objects <b>inside</b> a point (P1, P2...) and they will appear on that real spot.\n" +
                    "<b>4.</b> Press <i>Copy anchors.bin into StreamingAssets</i>: the app carries the anchors, so it finds the room even after a reinstall.\n" +
                    "<b>5.</b> Press <i>Add the room alignment</i> (or tick it in section 2).");

                using (new EditorGUI.DisabledScope(setup == null))
                {
                    if (GUILayout.Button("Import the room scan (.json + .obj) into the open scene"))
                    {
                        Guard(() => { string result = RoomTools.ImportRoom(); if (result != null) Say(result); });
                    }
                    if (GUILayout.Button("Copy anchors.bin into StreamingAssets"))
                    {
                        Guard(() => { string result = RoomTools.InstallAnchors(); if (result != null) Say(result); });
                    }
                    if (GUILayout.Button("Add the room alignment (RoomAligner) to the open scene"))
                    {
                        Guard(() => Say(setup.AddRoomAligner()));
                    }
                }

                KitUi.Why("samples",
                    "- The samples are stored inside the kit and copied into Assets so you can change them; the kit's original is never modified.\n" +
                    "- The headset can only recognise a place it has saved as a <b>spatial anchor</b>. Saving anchors is done on the headset (by the scanner), " +
                    "so the room has to be scanned on the device once. The .obj and .json are only a picture of it for Unity.\n" +
                    "- anchors.bin sits in <b>StreamingAssets</b> because that folder is copied into the app untouched. It is read at start and put in the app's own anchor store, " +
                    "so uninstalling the app (which erases the store) does not lose the room.\n" +
                    "- The .obj is for you in the editor (to place objects exactly on the real walls). In a build it is left out by default (section 4); " +
                    "include it to use it as an invisible collider.\n" +
                    "- Content goes <i>inside</i> a point because each point follows its own anchor: the farther apart two places are, the more the headset's map drifts between them, " +
                    "so every point is corrected separately and the content stays exact.\n" +
                    "- A new scan needs a new <b>anchors.bin</b> too: anchors from an older scan do not match a new room file.");
            });
        }

        // ============================================================================================ 4. build

        private void Section4Build(KitSettings s)
        {
            string scene = EditorSceneManager.GetActiveScene().name;
            string status = KitBuild.IsBusy ? $"{KitBuild.Progress:P0}" : (KitBuild.Success == true ? "built" : "");
            KitUi.Section("build", "4. Build the app (open scene: " + (string.IsNullOrEmpty(scene) ? "none" : scene) + ")", status,
                KitBuild.IsBusy ? KitUi.Warn : KitUi.Good, () =>
                {
                    KitUi.Text("Builds the <b>scene that is open</b> into a Visual Studio solution and, if you want, compiles it into the <b>.msix</b> package you install on the headset.");

                    using (new EditorGUI.DisabledScope(KitBuild.IsBusy))
                    {
                        s.appName = EditorGUILayout.TextField(new GUIContent("App name", "Empty: the project's Product Name."), s.appName);
                        if (string.IsNullOrEmpty(s.appName))
                        {
                            EditorGUILayout.LabelField("   (empty = " + KitBuild.AppNameOf(s) + ")", EditorStyles.miniLabel);
                        }
                        s.outputFolder = EditorGUILayout.TextField(new GUIContent("Output folder", "Relative to the project."), s.outputFolder);

                        Version inFolder = KitBuild.VersionInFolder(s.outputFolder);
                        string remembered = s.lastBuiltVersion.Length > 0 ? s.lastBuiltVersion : (inFolder != null ? inFolder.ToString() : "");
                        if (s.version.Length == 0)
                        {
                            s.version = remembered.Length > 0 && KitBuild.TryVersion(remembered, out Version last)
                                ? new Version(last.Major, last.Minor, last.Build + 1, 0).ToString()
                                : "1.0.0.0";
                        }
                        EditorGUILayout.BeginHorizontal();
                        s.version = EditorGUILayout.TextField(new GUIContent("Version of this build", "Four numbers. The headset refuses a different package that has the same version."), s.version);
                        if (GUILayout.Button("+1", GUILayout.Width(36)) && KitBuild.TryVersion(s.version, out Version current))
                        {
                            s.version = new Version(current.Major, current.Minor, current.Build + 1, 0).ToString();
                        }
                        EditorGUILayout.EndHorizontal();
                        EditorGUILayout.LabelField("   Last build: " + (remembered.Length > 0 ? remembered : "none yet") +
                                                   (inFolder != null && inFolder.ToString() != remembered ? "   (the folder holds " + inFolder + ")" : ""), EditorStyles.miniLabel);

                        EditorGUILayout.Space(2);
                        s.keepAnchors = EditorGUILayout.ToggleLeft("Keep the anchors in the build (Assets/StreamingAssets/anchors.bin)" + (RoomTools.HasAnchors ? "" : "  - none in the project"), s.keepAnchors);
                        s.keepRoomMesh = EditorGUILayout.ToggleLeft("Keep the room scan mesh (.obj) in the build (invisible, with its collider)", s.keepRoomMesh);

                        EditorGUILayout.Space(2);
                        int mode = s.createSolution ? 0 : 1;
                        mode = GUILayout.SelectionGrid(mode, new[] { "Create the solution (delete the folder first)", "Update the solution (keep the folder)" }, 1, EditorStyles.radioButton);
                        s.createSolution = mode == 0;
                        s.packageToo = EditorGUILayout.ToggleLeft("Then compile the solution into the .msix package (what you install on the headset)", s.packageToo);
                        s.development = EditorGUILayout.ToggleLeft("Development build (Debug configuration: bigger and slower, for troubleshooting)", s.development);
                        s.openFolderWhenDone = EditorGUILayout.ToggleLeft("Show the result in Explorer when done", s.openFolderWhenDone);
                    }

                    var problems = KitBuild.Check(s);
                    foreach (string problem in problems)
                    {
                        EditorGUILayout.HelpBox(problem, MessageType.Warning);
                    }

                    EditorGUILayout.BeginHorizontal();
                    using (new EditorGUI.DisabledScope(KitBuild.IsBusy || problems.Count > 0))
                    {
                        if (GUILayout.Button(s.packageToo ? "Build the solution and the .msix" : "Build the solution", GUILayout.Height(32)))
                        {
                            if (!s.createSolution || !Directory.Exists(Path.Combine(KitPaths.ProjectRoot, s.outputFolder)) ||
                                EditorUtility.DisplayDialog("Create the solution", "The folder '" + s.outputFolder + "' will be deleted and built again from nothing. Continue?", "Delete and build", "Cancel"))
                            {
                                s.Save();
                                KitBuild.Start(s);
                            }
                        }
                    }
                    using (new EditorGUI.DisabledScope(KitBuild.Phase != KitBuildPhase.Packaging))
                    {
                        if (GUILayout.Button("Stop", GUILayout.Height(32), GUILayout.Width(70)))
                        {
                            KitBuild.Cancel();
                        }
                    }
                    EditorGUILayout.EndHorizontal();

                    if (KitBuild.IsBusy || KitBuild.Success != null)
                    {
                        Rect bar = EditorGUILayout.GetControlRect(false, 24);
                        string label = KitBuild.IsBusy
                            ? $"{KitBuild.Progress:P0}" + (KitBuild.Eta.Length > 0 ? "   -   about " + KitBuild.Eta + " left" : "")
                            : (KitBuild.Success == true ? "100%   -   done" : "stopped");
                        EditorGUI.ProgressBar(bar, KitBuild.Success == true ? 1f : KitBuild.Progress, label);
                        EditorGUILayout.LabelField(KitBuild.Step, EditorStyles.wordWrappedMiniLabel);
                    }

                    if (KitBuild.Success != null && !KitBuild.IsBusy)
                    {
                        EditorGUILayout.HelpBox(KitBuild.Headline + "\n" + string.Join("\n", KitBuild.Details), KitBuild.Success == true ? MessageType.Info : MessageType.Error);
                        if (KitBuild.OutputPath.Length > 0 && GUILayout.Button("Show in Explorer"))
                        {
                            KitBuild.Reveal();
                        }
                    }

                    KitUi.Why("build",
                        "- <b>Two steps, like a normal UWP build</b>: Unity writes a Visual Studio C++ project (the C# is converted to C++ by IL2CPP), then Visual Studio's compiler (MSBuild) " +
                        "compiles it for the headset's ARM64 processor and wraps it into the .msix. The first step blocks the editor (Unity does that for every build); the second one runs " +
                        "on its own, so you can keep working and the window follows it.\n" +
                        "- <b>The percentage</b>: during step 2 MSBuild prints every C++ file it compiles; the bar is the number compiled out of the number there are (remembered from the last build). " +
                        "During step 1 it follows Unity's own build milestones. The time left is the speed so far, started from how long your previous builds took, so the first estimate is rough.\n" +
                        "- <b>Version</b>: the headset refuses to replace an installed app by a different package with the same version number. Unity does not rewrite the version of a build folder " +
                        "that already exists, so the kit writes it into the folder's Package.appxmanifest itself. The +1 button raises the third number.\n" +
                        "- <b>Create or update</b>: 'Update' keeps the folder and only refreshes what changed (fast, keeps anything you did in Visual Studio). 'Create' deletes the folder first: use it " +
                        "when something is strangely broken or after moving the project.\n" +
                        "- <b>Anchors / room mesh toggles</b>: they only change what goes into the build, never your project files. anchors.bin is out of the way during the Unity step and put back " +
                        "afterwards; the room mesh mode of the scene is changed for the build and restored. Without anchors.bin the app uses the anchors already stored on the headset.\n" +
                        "- Every build first re-applies the HoloLens project settings (section 1), so a changed setting can never break an app by accident.\n" +
                        "- Visual Studio is only used as a compiler; you never have to open it.");
                });
        }

        // ============================================================================================ 5. deploy

        private void Section5aManual()
        {
            KitUi.Section("deploy", "5.a Manual installation (Device Portal in the browser)", "", KitUi.Neutral, () =>
            {
                KitUi.Text("No Store, no cable to the PC after the first pairing: the app goes through the headset's own web page, the <b>Windows Device Portal</b>.");
                KitUi.LinkButton("Open the Device Portal (Apps page):  " + DevicePortalApps, DevicePortalApps);
                EditorGUILayout.Space(2);
                KitUi.Text(
                    "<b>A. Once, on the headset</b>\n" +
                    "1. Settings > Update & Security > For developers > turn on <b>Developer Mode</b>.\n" +
                    "2. On the same page turn on <b>Device Portal</b>, then press <b>Pair</b>: a PIN is shown (keep it, it is used in step C).\n\n" +
                    "<b>B. Connect</b>\n" +
                    "- <b>By USB cable</b> (simplest): plug the headset into the PC, then open <b>https://127.0.0.1:10443</b> (the link above). Nothing needs to be typed in the headset.\n" +
                    "- <b>By Wi-Fi</b>: open https://&lt;the headset's IP&gt; (Settings > Network > Wi-Fi > Hardware properties > IPv4 address).\n" +
                    "- The browser says the connection is not private: that is expected (the headset signs its page itself). Choose <b>Advanced > Continue</b>.\n\n" +
                    "<b>C. Create the account, or log in</b>\n" +
                    "- First time: the page asks you to <b>create a user name and password</b> (and the PIN from step A). Remember them: they are the only way back into the portal.\n" +
                    "- Next times: log in with that user name and password.\n\n" +
                    "<b>D. Install</b>\n" +
                    "1. In the left menu choose <b>Views > Apps</b> (or use the link above).\n" +
                    "2. Under <b>Deploy apps</b> pick <b>Local Storage</b> and press <b>Browse</b>: choose the <b>.msix</b> made by section 4 " +
                    "(in Builds/.../AppPackages/&lt;app&gt;/&lt;app&gt;_&lt;version&gt;_ARM64_Test/).\n" +
                    "3. Tick <b>Allow me to select optional packages</b>, press <b>Next</b>, then add the <b>dependencies</b>: the files in the <b>Dependencies/ARM64</b> folder next to the .msix " +
                    "(at least <b>Microsoft.VCLibs.arm64.14.00.appx</b>). They are small runtime libraries the app needs; skipping them gives an error such as 0x80073CF3.\n" +
                    "4. If the page asks for a certificate, choose the <b>.cer</b> that sits next to the .msix (Unity signs test packages with a test certificate).\n" +
                    "5. Press <b>Install</b> and wait for 'Package Successfully Registered'. The app is now in the headset's app list, and in the portal's 'Installed apps' where <b>Start</b> launches it.\n\n" +
                    "<b>Updating</b>: build again with a higher version (section 4, +1) and repeat D. Installing over the old version keeps the app's saved data and anchors.\n" +
                    "<b>Uninstalling</b> erases the app's data, including anchors saved by the scanner: keep a copy of anchors.bin in the project.");

                KitUi.Why("deploy",
                    "- Developer Mode lets the headset accept apps that do not come from the Microsoft Store. The Device Portal is the web server it then runs, reachable at 127.0.0.1 " +
                    "through the USB cable (the cable carries a local network).\n" +
                    "- The PIN proves that the person making the account is holding the headset; the account is what protects the portal afterwards.\n" +
                    "- Dependencies are shipped beside the package instead of inside it so that several apps share one copy; the headset needs them present once.\n" +
                    "- The version rule exists so that two different packages never look like the same app to Windows.");
            });
        }

        // ============================================================================================ 5.b automatic install

        private List<KitBuildEntry> builds;
        private int buildIndex;
        private bool headsetPlugged;
        private double nextHeadsetCheck;
        private static string devicePassword = "";

        private void RefreshBuilds()
        {
            builds = KitDeviceInstall.FindBuilds();
            buildIndex = Mathf.Clamp(buildIndex, 0, Mathf.Max(0, builds.Count - 1));
        }

        private void Section5bAutomatic(KitSettings s)
        {
            if (builds == null) RefreshBuilds();
            if (EditorApplication.timeSinceStartup > nextHeadsetCheck && !KitDeviceInstall.Busy)
            {
                nextHeadsetCheck = EditorApplication.timeSinceStartup + 3;
                headsetPlugged = KitDeviceInstall.UsbHeadsetReachable();
            }

            string status = KitDeviceInstall.Busy ? KitDeviceInstall.Current.ToString() : (headsetPlugged ? "headset found on USB" : "no headset on USB");
            KitUi.Section("autoinstall", "5.b Automatic installation (USB cable)", status, headsetPlugged ? KitUi.Good : KitUi.Neutral, () =>
            {
                KitUi.Text("Picks one of the apps built in this project and installs it, <b>with its dependencies</b>, on the headset plugged in by USB. No browser needed.");

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(headsetPlugged ? "Headset: found (USB, Device Portal on)" : "Headset: not found. Plug the cable, wake the headset, turn on Device Portal.", KitUi.Wrapped);
                if (GUILayout.Button("Check", GUILayout.Width(60))) { headsetPlugged = KitDeviceInstall.UsbHeadsetReachable(); nextHeadsetCheck = EditorApplication.timeSinceStartup + 3; }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.Space(2);
                EditorGUILayout.BeginHorizontal();
                if (builds.Count == 0)
                {
                    EditorGUILayout.LabelField("No built app found. Build one in section 4 (it writes an .msix under Builds/.../AppPackages).");
                }
                else
                {
                    buildIndex = EditorGUILayout.Popup("App to install", buildIndex, builds.Select(b => b.label).ToArray());
                }
                if (GUILayout.Button("Refresh", GUILayout.Width(60))) RefreshBuilds();
                EditorGUILayout.EndHorizontal();

                KitBuildEntry entry = builds.Count > 0 ? builds[Mathf.Clamp(buildIndex, 0, builds.Count - 1)] : null;
                if (entry != null)
                {
                    string deps = entry.dependencies.Length == 0
                        ? "<color=#ffb347>No Dependencies folder found next to this .msix: the install may fail with 0x80073CF3.</color>"
                        : entry.dependencies.Length + " dependency file(s) will be sent too (" + string.Join(", ", entry.dependencies.Select(Path.GetFileName)) + ").";
                    KitUi.Text(deps);
                }

                EditorGUILayout.Space(2);
                s.deviceUser = EditorGUILayout.TextField("Device Portal user", s.deviceUser);
                devicePassword = EditorGUILayout.PasswordField("Device Portal password", devicePassword);
                s.sendCertificate = EditorGUILayout.ToggleLeft("Also send the test certificate (.cer) - only if the install complains about trust", s.sendCertificate);
                KitUi.Text("The user name and password are the ones you created in the Device Portal (section 5.a, step C). The password stays in memory only: it is never saved.");

                EditorGUILayout.Space(2);
                using (new EditorGUI.DisabledScope(KitDeviceInstall.Busy || entry == null || string.IsNullOrEmpty(s.deviceUser) || string.IsNullOrEmpty(devicePassword)))
                {
                    if (GUILayout.Button("Install on the headset", GUILayout.Height(30)))
                    {
                        s.Save();
                        KitDeviceInstall.Install(entry, s.deviceUser, devicePassword, s.sendCertificate);
                    }
                }

                if (KitDeviceInstall.Current != KitDeviceInstall.State.Idle)
                {
                    Rect bar = GUILayoutUtility.GetRect(10, 18, GUILayout.ExpandWidth(true));
                    EditorGUI.ProgressBar(bar, KitDeviceInstall.Progress, KitDeviceInstall.Current.ToString());
                    MessageType type = KitDeviceInstall.Current == KitDeviceInstall.State.Failed ? MessageType.Error
                        : KitDeviceInstall.Current == KitDeviceInstall.State.Done ? MessageType.Info : MessageType.None;
                    EditorGUILayout.HelpBox(KitDeviceInstall.Status, type);
                }

                KitUi.Why("autoinstall",
                    "- The headset's Device Portal is a small web server. The page you use in 5.a is only a front end for its REST API, so the kit calls the same API directly: " +
                    "it sends the package and the dependency files in one request, then asks the headset how the install went.\n" +
                    "- The USB cable carries a local network, so the portal is at http://127.0.0.1:10080 without any certificate warning. That is why this path is USB only.\n" +
                    "- The portal still wants its account, hence the user name and password. Windows does not give them to the kit, and the kit does not keep the password.\n" +
                    "- The list comes from the AppPackages folders that section 4 (or Visual Studio) wrote in the project: one entry per built .msix, newest first.\n" +
                    "- If it fails, nothing is half installed: use 5.a, which shows the headset's own error text.");
            });
        }

        // ============================================================================================ 6. git

        private void Section6Git(KitSettings s)
        {
            string status = GitIgnoreTool.Exists ? (GitIgnoreTool.HasKitBlock ? "kit block present" : ".gitignore found") : "no .gitignore";
            KitUi.Section("git", "6. Keep builds (and the scan) out of git", status, GitIgnoreTool.HasKitBlock ? KitUi.Good : KitUi.Neutral, () =>
            {
                KitUi.Text("Builds are hundreds of MB and are rebuilt from the project, so they should not be committed. This adds them to <b>.gitignore</b>" +
                           (GitIgnoreTool.Exists ? " (the file was found)." : " (none was found: a standard Unity one is created)."));
                if (!GitIgnoreTool.IsGitRepository)
                {
                    EditorGUILayout.HelpBox("This project is not in a git repository yet (no .git folder). The file can still be prepared.", MessageType.Info);
                }

                s.ignoreBuilds = EditorGUILayout.ToggleLeft("Ignore the builds (output folder '" + s.outputFolder + "', *.msix, *.appxsym ...)", s.ignoreBuilds);
                s.ignoreScan = EditorGUILayout.ToggleLeft("Also ignore the room scan (Assets/Environments and Assets/StreamingAssets/anchors.bin)", s.ignoreScan);
                EditorGUILayout.HelpBox(GitIgnoreTool.BlockFor(s.ignoreBuilds, s.ignoreScan, s.outputFolder), MessageType.None);

                if (GUILayout.Button(GitIgnoreTool.Exists ? "Update .gitignore" : "Create .gitignore"))
                {
                    s.Save();
                    Guard(() => Say(GitIgnoreTool.Apply(s.ignoreBuilds, s.ignoreScan, s.outputFolder) +
                                    "\nFiles already committed stay tracked: run  git rm -r --cached " + s.outputFolder.Split('/')[0] + "  to stop tracking them."));
                }

                KitUi.Why("git",
                    "- Everything the kit writes sits between two marker lines, so pressing the button again replaces only its own lines and never touches yours.\n" +
                    "- The room scan is optional because it is the one big thing that <i>cannot</i> be rebuilt: anchors.bin comes from the physical headset in a physical room. " +
                    "Ignoring it keeps the repository small but you must store it somewhere safe (a shared drive); keeping it in git means a teammate can build a working app.\n" +
                    "- git only ignores files it does not track yet, so builds that were committed before need <i>git rm --cached</i> once.");
            });
        }

        // ============================================================================================ 7. readme

        private void Section7Readme()
        {
            KitUi.Section("readme", "7. Help", "", KitUi.Neutral, () =>
            {
                KitUi.Text("The README of the kit explains the whole path again with the reasons, the versions it installs, how to use it in another Unity version, and how to fix the usual errors.");
                if (GUILayout.Button("Open the README"))
                {
                    string readme = Path.Combine(KitPaths.PackageRoot ?? "", "README.md");
                    if (File.Exists(readme))
                    {
                        EditorUtility.OpenWithDefaultApp(readme);
                    }
                }
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(KitWindow).Assembly);
                EditorGUILayout.LabelField("Kit " + (info != null ? info.version : "?") + "   -   Unity " + Application.unityVersion, EditorStyles.miniLabel);
            });
        }

        private void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Say(exception.Message, MessageType.Error);
            }
        }
    }
}
