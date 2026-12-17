using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HoloDemo.Interaction;
using HoloDemo.Rooms;
using HoloDemo.Rooms.Editor;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Editor;
using MixedReality.Toolkit.SpatialManipulation;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Remi.HoloKit.Editor.Setup
{
    /// <summary>
    /// Everything of the kit that touches MRTK, OpenXR, URP or the HoloDemo packages. It lives in its own assembly, which Unity only
    /// compiles once those packages are installed (see the define constraints in the .asmdef), so the kit window opens in an empty project.
    /// </summary>
    public sealed class KitSetup : IKitSetup
    {
        private const string SettingsFolder = "Assets/HoloKit/Settings";
        private const string MrtkProfilePath = SettingsFolder + "/HoloKit_MRTKProfile.asset";
        private const string UrpPath = SettingsFolder + "/HoloKit_URP.asset";
        private const string UrpRendererPath = SettingsFolder + "/HoloKit_URP_Renderer.asset";
        private const string OpenXRLoaderName = "UnityEngine.XR.OpenXR.OpenXRLoader";

        private const string RigPrefab = "Packages/org.mixedrealitytoolkit.input/Assets/Prefabs/MRTK XR Rig.prefab";
        private const string InputSimulatorPrefab = "Packages/org.mixedrealitytoolkit.input/Simulation/Prefabs/MRTKInputSimulator.prefab";

        // Matched by type name because two of these features share the same feature ID.
        private static readonly string[] RequiredFeatures =
        {
            "Microsoft.MixedReality.OpenXR.MixedRealityFeaturePlugin",         // anchors, spatial mesh
            "UnityEngine.XR.OpenXR.Features.Interactions.EyeGazeInteraction",
            "UnityEngine.XR.OpenXR.Features.Interactions.MicrosoftHandInteraction",
            "UnityEngine.XR.Hands.OpenXR.HandTracking",                        // articulated hands for MRTK
        };

        private static bool UwpInstalled => BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WSA, BuildTarget.WSAPlayer);

        // ============================================================================================ project

        public bool IsProjectConfigured(out string whatIsMissing)
        {
            if (AssetDatabase.LoadAssetAtPath<MRTKProfile>(MrtkProfilePath) == null) { whatIsMissing = "MRTK profile"; return false; }
            if (GraphicsSettings.defaultRenderPipeline == null) { whatIsMissing = "render pipeline (URP)"; return false; }
            if (ActiveInputHandler == 0) { whatIsMissing = "Input System is not the active input handling"; return false; }
            if (!UwpInstalled) { whatIsMissing = "UWP build module not installed"; return false; }
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.WindowsStoreApps) != ScriptingImplementation.IL2CPP) { whatIsMissing = "UWP scripting backend"; return false; }
            whatIsMissing = "";
            return true;
        }

        public bool ConfigureProject(Action<string> log)
        {
            bool ok = true;

            try
            {
                EnsureFolder(SettingsFolder);
                AssignMrtkProfile(log);
                ConfigureInputHandling(log);
                PlayerSettings.colorSpace = ColorSpace.Linear;
                ConfigureRenderPipeline(log);
                ImportTmpEssentials(log);

                if (UwpInstalled)
                {
                    ConfigurePlayer();
                    ConfigureXRLoader();
                    ConfigureOpenXR(log);
                    log("HoloLens 2 settings applied (UWP, ARM64, IL2CPP, Direct3D 11, OpenXR with hands, eyes and anchors, microphone / gaze / spatial perception).");
                }
                else
                {
                    log("The Unity module 'Universal Windows Platform Build Support' is NOT installed: add it in Unity Hub (Installs > Add modules), restart Unity and press the button again. The rest is done.");
                }
                AssetDatabase.SaveAssets();
            }
            catch (Exception exception)
            {
                log("Error: " + exception.Message);
                Debug.LogException(exception);
                ok = false;
            }
            return ok;
        }

        private static int ActiveInputHandler
        {
            get
            {
                var settings = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("ProjectSettings/ProjectSettings.asset"));
                SerializedProperty property = settings.FindProperty("activeInputHandler");
                return property != null ? property.intValue : 1;
            }
        }

        // MRTK reads its input through the Input System package. "Old only" (0) would leave hands and gaze dead.
        private static void ConfigureInputHandling(Action<string> log)
        {
            var settings = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("ProjectSettings/ProjectSettings.asset"));
            SerializedProperty property = settings.FindProperty("activeInputHandler");
            if (property != null && property.intValue == 0)
            {
                property.intValue = 1;
                settings.ApplyModifiedPropertiesWithoutUndo();
                log("Active Input Handling set to 'Input System Package (New)'. RESTART UNITY once (File > Exit, reopen) so it takes effect.");
            }
        }

        private static void AssignMrtkProfile(Action<string> log)
        {
            string kitProfile = Path.Combine(KitSettingsFolder(), "HoloKit_MRTKProfile.asset");
            string target = Path.Combine(ProjectRoot, MrtkProfilePath);
            if (!File.Exists(target))
            {
                if (!File.Exists(kitProfile))
                {
                    throw new FileNotFoundException("The kit's MRTK profile is missing: " + kitProfile);
                }
                File.Copy(kitProfile, target);
                AssetDatabase.ImportAsset(MrtkProfilePath, ImportAssetOptions.ForceSynchronousImport);
            }

            MRTKProfile profile = AssetDatabase.LoadAssetAtPath<MRTKProfile>(MrtkProfilePath);
            if (profile == null)
            {
                throw new InvalidOperationException("The MRTK profile could not be loaded from " + MrtkProfilePath);
            }

            // Reading a profile creates Assets/MRTK.Generated/MRTKSettings.asset on first use.
            MRTKSettings.ProfileForBuildTarget(BuildTargetGroup.Standalone);
            MRTKSettings settings = AssetDatabase.LoadAssetAtPath<MRTKSettings>("Assets/MRTK.Generated/MRTKSettings.asset");
            settings.SetProfileForBuildTarget(BuildTargetGroup.Standalone, profile);
            settings.SetProfileForBuildTarget(BuildTargetGroup.WSA, profile);
            EditorUtility.SetDirty(settings);
            log("MRTK profile assigned (voice keywords, hands, speech): " + MrtkProfilePath);
        }

        private static void ConfigureRenderPipeline(Action<string> log)
        {
            if (GraphicsSettings.defaultRenderPipeline != null)
            {
                log("A render pipeline asset is already assigned (" + GraphicsSettings.defaultRenderPipeline.name + "): kept. For the headset use MSAA 2x, no HDR, no depth / opaque texture.");
                return;
            }

            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(UrpRendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, UrpRendererPath);
            }

            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpPath);
            if (asset == null)
            {
                asset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(asset, UrpPath);
            }

            // Light settings for the headset: the GPU is small, so no HDR, no extra copies of the frame, no shadows.
            var so = new SerializedObject(asset);
            SetBool(so, "m_SupportsHDR", false);
            SetInt(so, "m_MSAA", 2);
            SetBool(so, "m_RequireDepthTexture", false);
            SetBool(so, "m_RequireOpaqueTexture", false);
            SetBool(so, "m_MainLightShadowsSupported", false);
            SetInt(so, "m_AdditionalLightsRenderingMode", 0);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            GraphicsSettings.defaultRenderPipeline = asset;
            int original = QualitySettings.GetQualityLevel();
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(original, false);
            log("Created and assigned a light URP asset for the headset: " + UrpPath);
        }

        private static void SetBool(SerializedObject so, string name, bool value)
        {
            SerializedProperty p = so.FindProperty(name);
            if (p != null) p.boolValue = value;
        }

        private static void SetInt(SerializedObject so, string name, int value)
        {
            SerializedProperty p = so.FindProperty(name);
            if (p != null) p.intValue = value;
        }

        // TextMeshPro needs its default font and shaders in the project, or every text is a pink rectangle.
        private static void ImportTmpEssentials(Action<string> log)
        {
            if (File.Exists(Path.Combine(ProjectRoot, "Assets/TextMesh Pro/Resources/TMP Settings.asset")))
            {
                return;
            }

            string package = Path.Combine(ProjectRoot, "Library/PackageCache");
            string essentials = null;
            foreach (string candidate in new[] { "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage" })
            {
                string full = Path.GetFullPath(candidate);
                if (File.Exists(full)) essentials = full;
            }
            if (essentials == null && Directory.Exists(package))
            {
                essentials = Directory.GetFiles(package, "TMP Essential Resources.unitypackage", SearchOption.AllDirectories).FirstOrDefault();
            }

            if (essentials == null)
            {
                log("TextMeshPro essentials were not found: use Window > TextMeshPro > Import TMP Essential Resources.");
                return;
            }

            AssetDatabase.ImportPackage(essentials, false);
            log("TextMeshPro essential resources imported (default font and shaders).");
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.WindowsStoreApps, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WSAPlayer, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WSAPlayer, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });

            PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.Microphone, true);
            PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.GazeInput, true);
            PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.SpatialPerception, true);

            EditorUserBuildSettings.wsaSubtarget = WSASubtarget.HoloLens;
            EditorUserBuildSettings.wsaArchitecture = "ARM64";
            EditorUserBuildSettings.wsaUWPBuildType = WSAUWPBuildType.D3D;
            SelectVisualStudio();
        }

        // Left on "Latest installed", Burst takes the newest Visual Studio even when it lacks the ARM64 UWP tools and the build fails.
        // So the newest one that has them is picked.
        private static void SelectVisualStudio()
        {
            string vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");
            if (!File.Exists(vswhere))
            {
                return;
            }

            var info = new ProcessStartInfo(vswhere,
                "-latest -products * -property installationVersion -requires Microsoft.VisualStudio.Component.UWP.VC.ARM64 Microsoft.VisualStudio.Component.VC.Tools.ARM64")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };

            using (Process process = Process.Start(info))
            {
                string version = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();
                if (version.Length > 0)
                {
                    EditorUserBuildSettings.wsaUWPVisualStudioVersion = version;
                }
            }
        }

        private static void ConfigureXRLoader()
        {
            const BuildTargetGroup Group = BuildTargetGroup.WSA;

            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget))
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                EnsureFolder("Assets/XR");
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }

            if (!perTarget.HasSettingsForBuildTarget(Group))
            {
                perTarget.CreateDefaultSettingsForBuildTarget(Group);
            }
            if (!perTarget.HasManagerSettingsForBuildTarget(Group))
            {
                perTarget.CreateDefaultManagerSettingsForBuildTarget(Group);
            }

            perTarget.SettingsForBuildTarget(Group).InitManagerOnStart = true;
            XRManagerSettings manager = perTarget.ManagerSettingsForBuildTarget(Group);
            if (!manager.activeLoaders.Any(loader => loader.GetType().FullName == OpenXRLoaderName)
                && !XRPackageMetadataStore.AssignLoader(manager, OpenXRLoaderName, Group))
            {
                throw new InvalidOperationException("Could not enable the OpenXR loader for UWP.");
            }
            EditorUtility.SetDirty(perTarget);
        }

        private static void ConfigureOpenXR(Action<string> log)
        {
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.WSA);
            OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.WSA);
            if (settings == null)
            {
                throw new InvalidOperationException("OpenXR settings for UWP were not created. Restart Unity and press the button again.");
            }

            settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            settings.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.Depth16Bit;

            var missing = new HashSet<string>(RequiredFeatures);
            foreach (var feature in settings.GetFeatures())
            {
                if (missing.Remove(feature.GetType().FullName))
                {
                    feature.enabled = true;
                    EditorUtility.SetDirty(feature);
                }
            }
            EditorUtility.SetDirty(settings);

            if (missing.Count > 0)
            {
                log("OpenXR features not found: " + string.Join(", ", missing));
            }
        }

        // ============================================================================================ scene

        public void ConfigureScene(SceneOptions options, Action<string> log)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid())
            {
                throw new InvalidOperationException("Open a scene first.");
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("HoloKit: configure scene");

            // 1. the MRTK rig replaces any plain camera
            XROrigin origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null)
            {
                foreach (Camera camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (camera.gameObject.scene == scene && camera.transform.parent == null && camera.CompareTag("MainCamera"))
                    {
                        Undo.DestroyObjectImmediate(camera.gameObject);
                        log("Removed the scene's plain Main Camera (the MRTK rig has its own).");
                    }
                }

                GameObject rig = Instantiate(RigPrefab, scene);
                origin = rig.GetComponentInChildren<XROrigin>(true);
                log("Added the MRTK XR Rig (head, hands, gaze, interactors).");
            }
            else
            {
                log("MRTK XR Rig: already in the scene.");
            }

            Camera cam = origin.Camera != null ? origin.Camera : Camera.main;
            if (cam != null)
            {
                Undo.RecordObject(cam, "HoloKit camera");
                cam.tag = "MainCamera";
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // black = transparent on a HoloLens
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = Mathf.Min(cam.farClipPlane, 50f);
                EditorUtility.SetDirty(cam);
                log("Camera: transparent black background, near plane 0.1 m.");
            }

            // 2. AR session (anchors, tracking state)
            if (Object.FindFirstObjectByType<ARSession>(FindObjectsInactive.Include) == null)
            {
                var session = new GameObject("AR Session");
                session.AddComponent<ARSession>();
                Undo.RegisterCreatedObjectUndo(session, "AR Session");
                log("Added an AR Session.");
            }

            // 3. MRTK's input simulator (editor Play mode)
            if (!Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(t => t.name.StartsWith("MRTKInputSimulator")))
            {
                Instantiate(InputSimulatorPrefab, scene);
                log("Added MRTK's input simulator (the kit's PC simulator uses it).");
            }

            if (Object.FindFirstObjectByType<Light>(FindObjectsInactive.Include) == null)
            {
                var lightObject = new GameObject("Directional Light");
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                Undo.RegisterCreatedObjectUndo(lightObject, "Light");
                log("Added a directional light.");
            }

            // 4. debug tool
            GameObject debugObject = FindRoot(scene, "Kit Debug Panel");
            if (options.debugPanel)
            {
                if (debugObject == null)
                {
                    debugObject = new GameObject("Kit Debug Panel");
                    Undo.RegisterCreatedObjectUndo(debugObject, "Debug panel");
                    debugObject.AddComponent<KitDebugPanel>();
                    log("Added the debug tool: say \"Debug\" (or F1 in the editor) to show it.");
                }
                KitDebugPanel panel = debugObject.GetComponent<KitDebugPanel>();
                Undo.RecordObject(panel, "Debug panel");
                panel.showButton = options.debugButton;
                EditorUtility.SetDirty(panel);
                log(options.debugButton ? "Debug tool: the DBG button is shown." : "Debug tool: no button, voice command only.");
            }
            else if (debugObject != null)
            {
                Undo.DestroyObjectImmediate(debugObject);
                log("Removed the debug tool.");
            }

            // 5. examples
            LazyFollowTextManager lazy = null;
            if (options.instructionExample)
            {
                lazy = EnsureInstructionPanel(scene, log);
            }
            if (options.interactorExample)
            {
                EnsureInteractorCube(scene, lazy, log);
            }

            if (options.roomAligner)
            {
                log(AddRoomAligner());
            }

            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static GameObject Instantiate(string prefabPath, Scene scene)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                throw new FileNotFoundException("Prefab not found: " + prefabPath + " (is section 1 complete?)");
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(instance, prefab.name);
            return instance;
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            return scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
        }

        private static LazyFollowTextManager EnsureInstructionPanel(Scene scene, Action<string> log)
        {
            GameObject existing = FindRoot(scene, "Instruction Panel (lazy follow)");
            if (existing != null)
            {
                log("Instruction panel: already in the scene.");
                return existing.GetComponent<LazyFollowTextManager>();
            }

            var go = new GameObject("Instruction Panel (lazy follow)", typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Instruction panel");
            go.transform.position = new Vector3(0f, 1.5f, 1.5f);

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(500f, 140f);
            rect.localScale = Vector3.one * 0.0008f;

            var background = new GameObject("Background", typeof(RectTransform)).AddComponent<Image>();
            background.transform.SetParent(go.transform, false);
            background.color = new Color(0.04f, 0.06f, 0.1f, 0.85f);
            background.raycastTarget = false;
            var backgroundRect = (RectTransform)background.transform;
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.offsetMin = backgroundRect.offsetMax = Vector2.zero;

            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(go.transform, false);
            text.fontSize = 34f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
            var textRect = (RectTransform)text.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(20f, 10f);
            textRect.offsetMax = new Vector2(-20f, -10f);

            // follows the head lazily: stays in view without being glued to it
            go.AddComponent<SolverHandler>().TrackedTargetType = TrackedObjectType.Head;
            Follow follow = go.AddComponent<Follow>();
            follow.OrientationType = SolverOrientationType.FaceTrackedObject;
            follow.MinDistance = 1.0f;
            follow.DefaultDistance = 1.5f;
            follow.MaxDistance = 2.0f;
            follow.MaxViewHorizontalDegrees = 25f;
            follow.MaxViewVerticalDegrees = 15f;
            follow.AngularClampMode = Follow.AngularClampType.ViewDegrees;
            follow.IgnoreReferencePitchAndRoll = true;
            follow.Smoothing = true;
            follow.MoveLerpTime = 0.8f;
            follow.RotateLerpTime = 0.6f;

            var manager = go.AddComponent<LazyFollowTextManager>();
            var so = new SerializedObject(manager);
            so.FindProperty("showFirstOnStart").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            log("Added the lazy-follow instruction panel (shows the messages of LazyFollowTextManager).");
            return manager;
        }

        private static void EnsureInteractorCube(Scene scene, LazyFollowTextManager lazy, Action<string> log)
        {
            if (FindRoot(scene, "Interactor Example") != null)
            {
                log("Interactor example: already in the scene.");
                return;
            }

            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Interactor Example";
            Undo.RegisterCreatedObjectUndo(cube, "Interactor example");
            cube.transform.position = new Vector3(0f, 1.3f, 1.0f);
            cube.transform.localScale = Vector3.one * 0.15f;

            var interactor = cube.AddComponent<HololensInteractor>();
            if (lazy != null)
            {
                // look at it -> "Pinch to interact."  pinch it -> the next message
                UnityEventTools.AddIntPersistentListener(interactor.OnHeadTouch, lazy.Show, 2);
                UnityEventTools.AddVoidPersistentListener(interactor.OnHandPinch, lazy.ShowNext);
            }
            EditorUtility.SetDirty(interactor);
            log("Added an example cube with a HololensInteractor" + (lazy != null ? ": look at it, then pinch it, and the panel changes its message." : ". Add events with the + of each event in the Inspector."));
        }

        // ============================================================================================ passthrough

        private const string MaterialsFolder = "Assets/HoloKit/Materials";

        private static Material EnsureOccluderMaterial(bool tint)
        {
            string path = MaterialsFolder + (tint ? "/HoloKit_PassthroughTint.mat" : "/HoloKit_Passthrough.mat");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                return material;
            }

            Shader shader = Shader.Find("HoloKit/DepthOccluder");
            if (shader == null)
            {
                throw new InvalidOperationException("The shader HoloKit/DepthOccluder was not found (is the kit package complete?).");
            }

            EnsureFolder(MaterialsFolder);
            material = new Material(shader) { name = tint ? "HoloKit_PassthroughTint" : "HoloKit_Passthrough" };
            if (tint)
            {
                material.SetFloat("_ColorMask", 15f);                               // draw colour...
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); // ...see-through pink
                material.SetColor("_DebugColor", new Color(1f, 0.1f, 0.8f, 0.3f));
            }
            else
            {
                material.SetFloat("_ColorMask", 0f);                                // depth only: invisible
                material.SetFloat("_SrcBlend", 1f);
                material.SetFloat("_DstBlend", 0f);
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static List<Renderer> PassthroughTargets(GameObject[] selection, bool includeChildren)
        {
            var result = new List<Renderer>();
            foreach (GameObject go in selection ?? new GameObject[0])
            {
                if (go == null || EditorUtility.IsPersistent(go) || !go.scene.IsValid())
                {
                    continue; // a prefab asset in the Project window is not a scene object
                }

                Renderer[] found = includeChildren ? go.GetComponentsInChildren<Renderer>(true) : go.GetComponents<Renderer>();
                foreach (Renderer r in found)
                {
                    bool mesh = r is MeshRenderer || r is SkinnedMeshRenderer;
                    if (mesh && !result.Contains(r))
                    {
                        result.Add(r);
                    }
                }
            }
            return result;
        }

        public int CountPassthroughTargets(GameObject[] selection, bool includeChildren) => PassthroughTargets(selection, includeChildren).Count;

        public string MakePassthrough(GameObject[] selection, bool includeChildren, bool tintInEditor)
        {
            Material occluder = EnsureOccluderMaterial(false);
            Material tint = EnsureOccluderMaterial(true);
            int objects = 0, renderers = 0;

            foreach (GameObject go in selection ?? new GameObject[0])
            {
                List<Renderer> targets = PassthroughTargets(new[] { go }, includeChildren);
                if (targets.Count == 0)
                {
                    continue;
                }

                KitPassthrough component = go.GetComponent<KitPassthrough>();
                if (component == null)
                {
                    component = Undo.AddComponent<KitPassthrough>(go);
                }
                Undo.RecordObject(component, "Passthrough");
                component.occluder = occluder;
                component.tint = tint;
                component.tintInEditor = tintInEditor;

                var saved = new List<KitPassthrough.Saved>(component.originals);
                foreach (Renderer renderer in targets)
                {
                    if (saved.Any(s => s.renderer == renderer))
                    {
                        continue; // already passthrough: keep the true originals
                    }

                    Undo.RecordObject(renderer, "Passthrough");
                    saved.Add(new KitPassthrough.Saved
                    {
                        renderer = renderer,
                        materials = renderer.sharedMaterials,
                        shadows = renderer.shadowCastingMode,
                        receiveShadows = renderer.receiveShadows,
                    });
                    renderers++;
                }
                component.originals = saved.ToArray();
                component.Apply(tintInEditor ? tint : occluder);
                EditorUtility.SetDirty(component);
                objects++;
            }

            if (objects == 0)
            {
                return "Nothing changed: select objects of the scene (in the Hierarchy) that have a mesh.";
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            return $"{objects} object(s), {renderers} renderer(s) are passthrough now" + (tintInEditor ? " (pink in the editor, invisible on the headset)." : " (invisible).");
        }

        public string RestorePassthrough(GameObject[] selection)
        {
            int count = 0;
            foreach (GameObject go in selection ?? new GameObject[0])
            {
                if (go == null || EditorUtility.IsPersistent(go))
                {
                    continue;
                }

                foreach (KitPassthrough component in go.GetComponentsInChildren<KitPassthrough>(true).ToArray())
                {
                    foreach (var saved in component.originals)
                    {
                        if (saved.renderer != null)
                        {
                            Undo.RecordObject(saved.renderer, "Restore passthrough");
                        }
                    }
                    component.RestoreOriginals();
                    Undo.DestroyObjectImmediate(component);
                    count++;
                }
            }

            if (count > 0)
            {
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            }
            return count == 0 ? "No passthrough object in the selection." : $"{count} object(s) restored to their own materials.";
        }

        public bool HandPassthrough
        {
            get
            {
                var hands = Object.FindFirstObjectByType<KitHandPassthrough>(FindObjectsInactive.Include);
                return hands != null && hands.enabled;
            }
            set
            {
                var hands = Object.FindFirstObjectByType<KitHandPassthrough>(FindObjectsInactive.Include);
                if (!value)
                {
                    if (hands != null)
                    {
                        Undo.DestroyObjectImmediate(hands.gameObject);
                        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                    }
                    return;
                }

                if (hands == null)
                {
                    var go = new GameObject("Hand Passthrough");
                    Undo.RegisterCreatedObjectUndo(go, "Hand passthrough");
                    hands = go.AddComponent<KitHandPassthrough>();
                }
                hands.material = EnsureOccluderMaterial(false);
                hands.tint = EnsureOccluderMaterial(true);
                hands.enabled = true;
                EditorUtility.SetDirty(hands);
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            }
        }

        // ============================================================================================ rooms

        public string ImportRoom(string jsonPath)
        {
            GameObject room = RoomImporter.Import(jsonPath);
            Selection.activeGameObject = room;
            return "Room imported: " + room.name + ". P1 is the centre of the scene (put it on the floor). Put your objects inside the points P1, P2...";
        }

        public bool SceneHasRoom() => Object.FindFirstObjectByType<RoomEnvironment>(FindObjectsInactive.Include) != null;

        public string AddRoomAligner()
        {
            RoomEnvironment room = Object.FindFirstObjectByType<RoomEnvironment>(FindObjectsInactive.Include);
            if (room == null)
            {
                return "Import a room scan first (it adds the room to the scene).";
            }
            if (Object.FindFirstObjectByType<RoomAligner>(FindObjectsInactive.Include) != null)
            {
                return "Room alignment: already in the scene.";
            }

            XROrigin origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null)
            {
                return "Configure the scene first (the MRTK rig is needed for anchors).";
            }

            ARAnchorManager anchors = origin.GetComponent<ARAnchorManager>();
            if (anchors == null)
            {
                anchors = Undo.AddComponent<ARAnchorManager>(origin.gameObject);
            }

            var go = new GameObject("Room Aligner");
            Undo.RegisterCreatedObjectUndo(go, "Room Aligner");
            var aligner = go.AddComponent<RoomAligner>();
            var so = new SerializedObject(aligner);
            so.FindProperty("anchorManager").objectReferenceValue = anchors;
            so.FindProperty("room").objectReferenceValue = room.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(go.scene);
            return "Room alignment added. In the editor the room is shown where it was scanned; on the headset it appears once its anchors are found (look around the room).";
        }

        public int[] SetRoomMeshInBuild(bool included)
        {
            RoomEnvironment[] rooms = Object.FindObjectsByType<RoomEnvironment>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (rooms.Length == 0)
            {
                return null;
            }

            var previous = new int[rooms.Length];
            for (int i = 0; i < rooms.Length; i++)
            {
                var so = new SerializedObject(rooms[i]);
                SerializedProperty mode = so.FindProperty("meshMode");
                previous[i] = mode.intValue;
                if (!included)
                {
                    mode.intValue = (int)RoomMeshMode.EditorOnly;
                }
                else if (mode.intValue == (int)RoomMeshMode.EditorOnly)
                {
                    mode.intValue = (int)RoomMeshMode.HiddenInBuild;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                rooms[i].ApplyMeshTag();
            }
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            return previous;
        }

        public void RestoreRoomMeshModes(int[] previousModes)
        {
            RoomEnvironment[] rooms = Object.FindObjectsByType<RoomEnvironment>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < rooms.Length && previousModes != null && i < previousModes.Length; i++)
            {
                var so = new SerializedObject(rooms[i]);
                so.FindProperty("meshMode").intValue = previousModes[i];
                so.ApplyModifiedPropertiesWithoutUndo();
                rooms[i].ApplyMeshTag();
            }
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }

        public bool SimulatorEnabled
        {
            get => HoloDemo.Simulator.SimulatorBootstrap.Enabled;
            set => HoloDemo.Simulator.SimulatorBootstrap.Enabled = value;
        }

        // ============================================================================================ helpers

        private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        private static string KitSettingsFolder()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(KitSetup).Assembly);
            return Path.Combine(info.resolvedPath, "Settings~");
        }

        private static void EnsureFolder(string assetFolder)
        {
            string[] parts = assetFolder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }

    /// <summary>
    /// Editor-only workaround for the MRTK pre-release: entering Play mode reloads the domain and nothing loads MRTKSettings again, so
    /// MRTKProfile.Instance stays null and no MRTK subsystem (hands, voice) starts. Device builds are not affected.
    /// </summary>
    internal static class MrtkProfilePlayModeFix
    {
        private const string SettingsPath = "Assets/MRTK.Generated/MRTKSettings.asset";

        [InitializeOnLoadMethod]
        private static void LoadProfileForPlayMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                AssetDatabase.LoadAssetAtPath<MRTKSettings>(SettingsPath);
            }
        }
    }
}
