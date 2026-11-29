using System;
using UnityEditor;
using UnityEngine;

namespace Kiy.EditorTools
{
    /// <summary>Batchmode entry points (tools/unity.sh). Each logs "[KIY] OK" / "[KIY] FAIL" and exits 0 / 1.</summary>
    public static class CLI
    {
        [MenuItem("Kiy/1. Setup project")]
        public static void Setup() => Run("Setup", ProjectSetup.Apply);

        [MenuItem("Kiy/2. Build scene")]
        public static void BuildScene() => Run("BuildScene", SceneBuilder.BuildMain);

        [MenuItem("Kiy/3. Render preview shots")]
        public static void Shots() => Run("Shots", () => { SceneBuilder.BuildMain(); PreviewShots.Render(); });

        [MenuItem("Kiy/4. Build Android APK")]
        public static void BuildAndroid() => Run("BuildAndroid", () => { SceneBuilder.BuildMain(); BuildRunner.Android(); });

        [MenuItem("Kiy/5. Build iOS Xcode project")]
        public static void BuildIOS() => Run("BuildIOS", () => { SceneBuilder.BuildMain(); BuildRunner.IOS(); });

        /// <summary>Store builds (docs/LAUNCH.md): signed .aab for Google Play, release Xcode project for TestFlight.</summary>
        public static void BuildAndroidRelease() => Run("BuildAndroidRelease", () => { SceneBuilder.BuildMain(); BuildRunner.AndroidRelease(); });

        public static void BuildIOSRelease() => Run("BuildIOSRelease", () => { SceneBuilder.BuildMain(); BuildRunner.IOSRelease(); });

        static void Run(string name, Action action)
        {
            try
            {
                action();
                AssetDatabase.SaveAssets();
                Debug.Log($"[KIY] OK {name}");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError($"[KIY] FAIL {name}: {e}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
        }
    }
}
