using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Kiy.EditorTools
{
    public static class BuildRunner
    {
        static string BuildsDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "builds"));

        /// <summary>Development .apk for testing on a phone.</summary>
        public static void Android()
        {
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, Path.Combine(BuildsDir, "android", "kiy.apk"), BuildOptions.Development);
        }

        /// <summary>Xcode project. KIY_IOS_SIMULATOR=1 (make ios-sim) targets the iPhone Simulator, which needs no
        /// Apple Developer account; the device SDK setting comes back afterwards.</summary>
        public static void IOS()
        {
            bool sim = Environment.GetEnvironmentVariable("KIY_IOS_SIMULATOR") == "1";
            var sdk = PlayerSettings.iOS.sdkVersion;
            try
            {
                if (sim) PlayerSettings.iOS.sdkVersion = iOSSdkVersion.SimulatorSDK;
                Build(BuildTarget.iOS, Path.Combine(BuildsDir, sim ? "ios-sim" : "ios"), BuildOptions.Development);
            }
            finally { PlayerSettings.iOS.sdkVersion = sdk; }
        }

        // ---------------------------------------------------------------- store builds (docs/LAUNCH.md)

        /// <summary>
        /// Google Play: a signed release .aab. Version from KIY_VERSION ("1.0.0") and KIY_BUILD (version code); the upload
        /// key from KIY_KEYSTORE, KIY_KEYSTORE_PASS, KIY_KEY_ALIAS, KIY_KEY_PASS (never in the repository).
        /// </summary>
        public static void AndroidRelease()
        {
            Version();
            string store = Need("KIY_KEYSTORE");
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = store;
            PlayerSettings.Android.keystorePass = Need("KIY_KEYSTORE_PASS");
            PlayerSettings.Android.keyaliasName = Need("KIY_KEY_ALIAS");
            PlayerSettings.Android.keyaliasPass = Need("KIY_KEY_PASS");
            PlayerSettings.Android.bundleVersionCode = int.Parse(Need("KIY_BUILD"));
            EditorUserBuildSettings.buildAppBundle = true;
            try { Build(BuildTarget.Android, Path.Combine(BuildsDir, "android-release", "kiy.aab"), BuildOptions.None); }
            finally
            {
                // the passwords do not stay in the project settings
                PlayerSettings.Android.keystorePass = ""; PlayerSettings.Android.keyaliasPass = "";
                PlayerSettings.Android.useCustomKeystore = false;
                EditorUserBuildSettings.buildAppBundle = false;
            }
        }

        /// <summary>App Store / TestFlight: a release Xcode project signed automatically with the team in KIY_APPLE_TEAM.</summary>
        public static void IOSRelease()
        {
            Version();
            PlayerSettings.iOS.buildNumber = Need("KIY_BUILD");
            PlayerSettings.iOS.appleDeveloperTeamID = Need("KIY_APPLE_TEAM");
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            Build(BuildTarget.iOS, Path.Combine(BuildsDir, "ios-release"), BuildOptions.None);
        }

        static void Version()
        {
            string v = Environment.GetEnvironmentVariable("KIY_VERSION");
            if (!string.IsNullOrEmpty(v)) PlayerSettings.bundleVersion = v;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KIY_SERVER_URL")) || !Environment.GetEnvironmentVariable("KIY_SERVER_URL").StartsWith("wss://"))
                throw new Exception("A store build needs KIY_SERVER_URL=wss://… (the production server over TLS)");
        }

        static string Need(string name)
        {
            string v = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrEmpty(v)) throw new Exception("Missing environment variable " + name + " (docs/LAUNCH.md)");
            return v;
        }

        static void Build(BuildTarget target, string output, BuildOptions options)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output) ?? BuildsDir);
            PlayerSettings.iOS.iOSUrlSchemes = new[] { "kiy" };   // shared-stroke links (ProjectSetup sets it too)
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { SceneBuilder.MainScene },
                locationPathName = output,
                target = target,
                options = options,
            });
            var s = report.summary;
            if (s.result != BuildResult.Succeeded) throw new Exception($"Build {target} failed: {s.result}, errors={s.totalErrors}");
            var bytes = File.Exists(output) ? new FileInfo(output).Length : (long)s.totalSize;
            Debug.Log($"[KIY] Build {target} OK → {output} ({bytes / (1024 * 1024)} MB)");
        }
    }
}
