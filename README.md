# MRTK Configuration Kit for Unity

[![Unity](https://img.shields.io/badge/Unity-6000.0%2B-black?logo=unity)](https://unity.com)
[![Platform](https://img.shields.io/badge/platform-HoloLens%202%20(UWP%20ARM64)-blue)](#requirements)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

**From an empty Unity project to a HoloLens 2 app, from one window.**

The kit installs [MRTK 3](https://github.com/MixedRealityToolkit/MixedRealityToolkit-Unity) with every package and project setting a
HoloLens 2 app needs, turns any scene into a playable MRTK scene (simulator on the PC, real hands and eyes on the headset),
builds the `.msix` with a progress bar, and installs it on the headset over USB. Every section explains **why** it works that
way, so you learn the pipeline instead of just pressing buttons. It works **offline** and needs **no Claude, no account and no
other tool**: it is plain Unity editor code.

> Independent project, not affiliated with or endorsed by Microsoft or Unity Technologies.

## Contents
[Features](#features) · [Requirements](#requirements) · [Install](#install-the-kit) · [Quick start](#quick-start) ·
[Sections](#the-sections) · [Versions installed](#what-is-installed-and-why-these-versions) · [Room scan](#room-scan) ·
[Security](#security-and-privacy) · [Troubleshooting](#troubleshooting) · [Contributing](#contributing) · [License](#license)

## Features

| Section | What it does |
| --- | --- |
| **1. Install and configure** | Copies MRTK 3, the Microsoft OpenXR plugin, Graphics Tools, speech and spatial audio into `Packages/`, adds the Unity packages they need and sets every project setting (UWP, ARM64, IL2CPP, OpenXR, MRTK profile, URP, capabilities). No "missing signature" warning. |
| **2. Make the open scene playable** | Adds the MRTK rig, an AR session, the PC input simulator, a transparent camera and, optionally, a debug panel (voice command "Debug"), a `HololensInteractor` example cube and a lazy-follow instruction panel. |
| **2b. Passthrough** | Makes selected objects, or the real hands, see-through: they hide the holograms behind them while the real world shows through. Restorable. |
| **3. Samples and room scan** | Imports a demo scene and a Room Scan app, and imports a room scan (`.json` + `.obj`) and `anchors.bin` into your project. |
| **4. Build** | Builds the **open scene** into a Visual Studio solution and the `.msix`, with a version field that remembers the last version, options for the scan, a progress bar, a percentage and the time left. |
| **5.a Manual install** | The Device Portal in the browser, step by step, with the account creation. |
| **5.b Automatic install** | Lists every `.msix` built in the project in a drop-down and installs it, **with its dependencies**, on a headset plugged in by USB. |
| **6. Keep builds out of git** | Writes a managed block into `.gitignore` (builds, optionally the scan). |

## Requirements

* Windows 10 / 11, a HoloLens 2, a USB cable (for 5.b).
* Unity **6000.0 or newer** with the module **Universal Windows Platform Build Support** (Unity Hub > Installs > Add modules).
* **Visual Studio 2022** with the workload *Universal Windows Platform development* and the components
  *MSVC v143 - VS 2022 C++ ARM64/ARM64EC build tools* and *C++ (v143) Universal Windows Platform tools*. Visual Studio is only
  used as a compiler; you never open it.
* On the headset: Settings > Update & Security > For developers > **Developer Mode** and **Device Portal** on.

Tested with Unity 6000.3 (6000.3.10 and 6000.3.24) on Windows 11 and a HoloLens 2. Other editors are expected to work but have **not** been tested
(see [Other Unity versions](#other-unity-versions)).

## Install the kit

Any one of these:

1. **Git URL**: Window > Package Manager > **+** > *Add package from git URL...* >
   `https://github.com/LaGeneze/MRTK-Configuration-Kit-for-Unity.git`
2. **From a folder**: download or clone this repository, then Package Manager > **+** > *Add package from disk...* > `package.json`.
3. **Copy**: put the repository folder in your project's `Packages/` folder.

The repository is about 120 MB because it carries the packages the kit installs (so section 1 works offline and without a signature
warning). Use a shallow clone if you only want to try it: `git clone --depth 1 <url>`.

The window code does not use MRTK, so it opens in an **empty project**. On first install the window opens by itself once.

## Quick start

1. **HoloLens > MRTK Configuration Kit**.
2. Section **1**: *Install and configure everything*. Unity reloads its scripts a few times; wait for the green status.
3. Open your scene, section **2**: *Configure the open scene*. Press Play: the simulator runs on the PC (WASD walk, right mouse look,
   mouse = hand, left button = pinch, F2 free camera, F1 hides its panel).
4. Section **4**: choose a version, press *Build the solution and the .msix*.
5. Section **5.b**: plug the headset in, pick the app, type the Device Portal user name and password, *Install on the headset*.

## The sections

### 2. The scene
*Configure the open scene* is safe to press again: what exists is kept, nothing is added twice.
* **Debug tool** (`KitDebugPanel`): frame rate, slowest frame, CPU/GPU, memory, slow-frame counter (also logged to `hitches.txt`
  in the app's LocalState), hands and eyes, and the **app name and package version** read from the installed package (the same numbers
  the Device Portal lists). Say **"Debug"** (or press F1) to show it. The small DBG button is optional.
  **Voice has latency**: the headset's speech recognition answers about 0.5 to 1 second after the word is said. Say a command once and
  wait; never design anything that needs a faster reaction from a voice command.
* **`HololensInteractor`**: UnityEvents for head touch, eye gaze, hand / finger touch and pinch, without writing code.
* **`LazyFollowTextManager`**: messages on a panel that follows your head lazily.

### 2b. Passthrough
A HoloLens display is see-through glass that can only add light, so "passthrough" means an object drawn as **depth only**: it adds no
colour (you see the real thing) but holograms behind it fail the depth test and are hidden. Select objects in the Hierarchy, press
*Make the selected objects passthrough*; *Restore* gives the original materials back. In the editor they are tinted so you can still
select them. The *Hands* toggle adds a capsule along every finger bone, drawn in one call.

### 4. Build
* **Open scene**: the scene that is open (and saved) is built; your Build Settings list is untouched.
* **Version**: four numbers. The headset refuses to replace an installed app with a *different* package of the *same* version, and
  Unity does not rewrite the version of an existing build folder, so the kit writes it into `Package.appxmanifest` itself.
* **Create / update the solution**: *update* keeps the folder; *create* deletes it first.
* **Progress**: Unity writes the Visual Studio solution (the editor is busy), then MSBuild compiles it in a separate process. The bar
  is C++ files compiled / expected and the time left comes from your previous builds. The log is `Library/HoloKit/msbuild.log`.
* Every build re-applies the HoloLens settings of section 1, so a setting changed by accident cannot break an app.

### 5. Install on the headset
**5.a Manual**: open `https://127.0.0.1:10443/default.htm#Apps` (USB), create the account on first use, *Deploy apps > Local Storage*,
choose the `.msix`, tick *Allow me to select optional packages* and add `Dependencies/ARM64/Microsoft.VCLibs.arm64.14.00.appx`.

**5.b Automatic**: the section lists every `.msix` under `Builds/**/AppPackages` (newest first). It uploads the package **and** its
dependencies to the headset's Device Portal REST API (`http://127.0.0.1:10080`, the USB tunnel), then follows the install and shows the
headset's own answer (code, name, reason) with a hint if it is a known one. If the headset complains about trust (`0x800B0109`) tick
*also send the certificate*. Over Wi-Fi the portal uses a self-signed https certificate: use 5.a.

## What is installed, and why these versions

| Package | Version | Why |
| --- | --- | --- |
| MRTK 3 (core, input, spatial manipulation, UX core, UX components, standard assets, Windows speech) | 4.0.0-pre.2 / pre.3 (assets 3.3.0-pre.1) | The set tested together on a HoloLens 2. |
| Mixed Reality OpenXR plugin | 1.11.2 | Anchors, spatial mesh, HoloLens 2 specifics. |
| MRTK Graphics Tools, Windows TTS, Spatial Audio spatializer | as shipped | Required by MRTK UX and by the audio. |
| Unity OpenXR plugin | **1.16.1** | The Microsoft plugin does not support newer ones on the HoloLens 2. A newer one found in the project is replaced. |
| AR Foundation 6.3.5, XR Interaction Toolkit 3.3.2, XR Hands 1.7.3, XR Management 4.6.1 | pinned | Tested together. |
| Input System, URP, uGUI | the version Unity recommends for your editor | Tied to the editor version. |

**No "missing signature" warning**: the packages are copied into `Packages/` as plain folders. Unity only checks signatures for packages
that come from a registry, a tarball or git. Third-party packages are unmodified; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

### Other Unity versions
The kit asks for versions, it does not hard-code the editor. On Unity 6000.0 to 6000.3 it is expected to work. On a newer editor
(6000.4, Unity 7) the pinned Unity packages may need a bump: edit `RegistryPackages` at the top of `Editor/Core/PayloadInstaller.cs`.
MRTK 4.0.0-pre is the part most likely to break on a new major Unity version; the Console names the package.

## Room scan
A scan gives three files with three jobs: the `.obj` (the room as a mesh, for you in the editor), the `.json` (where each marker is) and
`anchors.bin` (the headset's own memory of those places, carried by the app in `StreamingAssets`). Only the headset can create anchors,
which is why the room is scanned once **on the device** with the Room Scan sample. Anchors saved by an app are erased when it is
uninstalled: keep `anchors.bin` in the project. Always take the three files from the same scan.

## Security and privacy
No telemetry, no update check, no server of the author. The only network traffic is to the headset's Device Portal on `127.0.0.1`
over USB, when you press *Install*. The Device Portal password is kept in memory only and never written to disk. Details and how to
report a vulnerability: [SECURITY.md](SECURITY.md). The bundled packages can be verified with `Payload~/SHA256SUMS.txt`.

## Troubleshooting

| Symptom | Reason and fix |
| --- | --- |
| The window says *Install the MRTK packages first* after installing | Unity did not compile the packages. Open the Console: the first red error names the package. Press *Repair*. |
| Pink text everywhere | TextMeshPro essentials are missing: Window > TextMeshPro > Import TMP Essential Resources. |
| Nothing reacts to hands in Play mode | Input handling must be *Input System Package*. Section 1 sets it and asks for **one restart of Unity**. |
| *No suitable Visual Studio* / *ARM64 not found* | Install the Visual Studio components listed in [Requirements](#requirements). |
| Build error about a path that is too long | Move the project closer to the root of the drive (`C:\Dev\Project`). |
| 5.b: headset not found | USB cable in, headset awake, Developer Mode and Device Portal on. |
| 5.b: install refused | The message shows the headset's code. `0x80073CF3` dependency, `0x80073CFB` / `0x80073D06` raise the version or uninstall first, `0x800B0109` certificate. |
| The room does not show on the headset | Look around slowly; check `anchors.bin` is in StreamingAssets and comes from the same scan as the `.json`. |

## Contributing
Issues and pull requests are welcome. Editor code is split in two assemblies on purpose: `Remi.HoloKit.Editor` (no MRTK, always compiled)
and `Remi.HoloKit.Editor.Setup` (uses MRTK / OpenXR, compiled only when those packages exist, through define constraints); the window
reaches the second through the `IKitSetup` interface. `Payload~/*.zip` are rebuilt with `python Tools~/make-payload.py` from a project that
has the packages in `Packages/` (one zip per package: git hosts refuse files over 100 MB). Report security problems privately, see
[SECURITY.md](SECURITY.md).

## License
The kit is released under the [MIT License](LICENSE). Bundled third-party packages keep their own licenses, listed in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
