using UnityEngine;

namespace Remi.HoloKit
{
    /// <summary>
    /// The name and version of the app that is running, as the headset knows them. On the headset this is read from the installed
    /// package itself (the same numbers the Device Portal lists), so the debug panel can never show a stale version; in the editor and
    /// on other platforms it falls back to Unity's Product Name and Bundle Version.
    /// </summary>
    public static class KitAppInfo
    {
        private static string name, version;

        /// <summary>The app's display name (the Product Name used by the build).</summary>
        public static string Name { get { Load(); return name; } }

        /// <summary>The package version, for example 1.0.4.0.</summary>
        public static string Version { get { Load(); return version; } }

        /// <summary>"AppName  v1.0.4.0".</summary>
        public static string Label => Name + "  v" + Version;

        private static void Load()
        {
            if (name != null) return;
            name = Application.productName;
            version = Application.version;
#if ENABLE_WINMD_SUPPORT && !UNITY_EDITOR
            try
            {
                var package = Windows.ApplicationModel.Package.Current;
                var v = package.Id.Version;
                version = v.Major + "." + v.Minor + "." + v.Build + "." + v.Revision;
                if (!string.IsNullOrEmpty(package.DisplayName)) name = package.DisplayName;
            }
            catch (System.Exception)
            {
                // not running as an installed package: keep Unity's values
            }
#endif
        }
    }
}
