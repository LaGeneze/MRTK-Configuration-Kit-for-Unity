using System;

namespace Remi.HoloKit.Editor
{
    /// <summary>What to add to the open scene. Chosen with the toggles of the window.</summary>
    public sealed class SceneOptions
    {
        public bool debugPanel = true;
        public bool debugButton;
        public bool interactorExample = true;
        public bool instructionExample = true;
        public bool roomAligner;
    }

    /// <summary>
    /// Everything that needs MRTK, OpenXR and the other installed packages lives behind this interface, in the
    /// assembly "Remi.HoloKit.Editor.Setup". That assembly only exists once the packages are installed, so the
    /// window (which must work BEFORE they are) never refers to MRTK directly.
    /// </summary>
    public interface IKitSetup
    {
        /// <summary>Project-wide settings: input, URP, UWP / ARM64 / IL2CPP, OpenXR features, XR loader, MRTK profile, capabilities.</summary>
        bool ConfigureProject(Action<string> log);

        /// <summary>Is the project configured? When not, says what is missing.</summary>
        bool IsProjectConfigured(out string whatIsMissing);

        /// <summary>Makes the open scene playable: MRTK rig, AR session, simulator, debug tool, examples.</summary>
        void ConfigureScene(SceneOptions options, Action<string> log);

        /// <summary>Imports a room exported by the scanning app (.json + .obj) into the open scene. Returns a message.</summary>
        string ImportRoom(string jsonPath);

        /// <summary>Adds the object that puts the room on the real one (needs anchors).</summary>
        string AddRoomAligner();

        /// <summary>True when the open scene contains an imported room.</summary>
        bool SceneHasRoom();

        /// <summary>How many renderers the passthrough would change for this selection.</summary>
        int CountPassthroughTargets(UnityEngine.GameObject[] selection, bool includeChildren);

        /// <summary>Makes the selected scene objects passthrough (invisible, hide holograms behind them). Returns a message.</summary>
        string MakePassthrough(UnityEngine.GameObject[] selection, bool includeChildren, bool tintInEditor);

        /// <summary>Gives the original materials back to the selected objects and removes the passthrough component.</summary>
        string RestorePassthrough(UnityEngine.GameObject[] selection);

        /// <summary>The user's real hands hide holograms behind them (a depth-only mesh follows each hand).</summary>
        bool HandPassthrough { get; set; }

        /// <summary>Is the PC simulator started with Play?</summary>
        bool SimulatorEnabled { get; set; }

        /// <summary>
        /// Sets the mesh mode of every room of the open scene (false = left out of the build, true = in the build, invisible when
        /// it was left out before), saves the scene and returns the previous modes, or null when the scene has no room.
        /// </summary>
        int[] SetRoomMeshInBuild(bool included);

        /// <summary>Puts back what <see cref="SetRoomMeshInBuild"/> changed (and saves the scene).</summary>
        void RestoreRoomMeshModes(int[] previousModes);
    }

    internal static class KitSetupLocator
    {
        private static IKitSetup cached;

        /// <summary>The setup, or null while the packages are not installed (the Setup assembly does not exist yet).</summary>
        public static IKitSetup Get()
        {
            if (cached != null)
            {
                return cached;
            }

            foreach (Type type in UnityEditor.TypeCache.GetTypesDerivedFrom<IKitSetup>())
            {
                if (!type.IsAbstract && !type.IsInterface)
                {
                    cached = (IKitSetup)Activator.CreateInstance(type);
                    return cached;
                }
            }
            return null;
        }
    }
}
