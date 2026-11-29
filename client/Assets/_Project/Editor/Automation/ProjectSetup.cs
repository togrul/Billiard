using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kiy.EditorTools
{
    /// <summary>One-time project configuration. Idempotent: safe to run again.</summary>
    public static class ProjectSetup
    {
        // Working title. Change the name and bundle id before the first store upload.
        public const string CompanyName = "Kiy";
        public const string ProductName = "Kiy";
        public const string BundleId = "com.kiy.game";
        public const string SettingsFolder = "Assets/_Project/Settings";

        public static void Apply()
        {
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BundleId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, BundleId);
            PlayerSettings.bundleVersion = "0.1.0";

            // the whole game is portrait
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.colorSpace = ColorSpace.Gamma;   // the UI is blended like the browser blends the design (gamma), so glows match

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26; // Android 8
            PlayerSettings.Android.forceInternetPermission = true;                       // the match server
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneOnly;
            // kiy://watch/<id> links open a shared stroke (Runtime/Game/MatchGame.Watch); Android: DeepLinkManifest
            PlayerSettings.iOS.iOSUrlSchemes = new[] { "kiy" };

            // touches are read through the Input System; 1 = "Input System Package (New)"
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var handler = settings.FindProperty("activeInputHandler");
            if (handler != null && handler.intValue != 1)
            {
                handler.intValue = 1;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSettings.serializationMode = SerializationMode.ForceText;
            EnsureRenderPipeline();
            AssetDatabase.SaveAssets();
            Debug.Log("[KIY] ProjectSetup applied");
        }

        /// <summary>Universal Render Pipeline asset tuned for a phone: one soft shadow, HDR for bloom, 4x MSAA.</summary>
        static void EnsureRenderPipeline()
        {
            if (!AssetDatabase.IsValidFolder(SettingsFolder)) AssetDatabase.CreateFolder("Assets/_Project", "Settings");
            const string rendererPath = SettingsFolder + "/KiyRenderer.asset", pipelinePath = SettingsFolder + "/KiyPipeline.asset";

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, rendererPath);
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
                EditorUtility.SetDirty(renderer);

                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }

            pipeline.supportsHDR = true;
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 14f;
            var so = new SerializedObject(pipeline);
            Set(so, "m_MainLightShadowmapResolution", 2048);
            Set(so, "m_ShadowCascadeCount", 1);
            Set(so, "m_SoftShadowsSupported", 1);
            Set(so, "m_SoftShadowQuality", 3);
            Set(so, "m_AdditionalLightsRenderingMode", 0);
            // the table is drawn into a texture over the menu's background: keep alpha through HDR and post
            Set(so, "m_HDRColorBufferPrecision", 1);          // 64-bit buffer (the 32-bit one has no alpha)
            Set(so, "m_AllowPostProcessAlphaOutput", 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int level = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
                QualitySettings.antiAliasing = 4;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            }
            QualitySettings.SetQualityLevel(level, false);
        }

        static void Set(SerializedObject so, string property, int value)
        {
            var p = so.FindProperty(property);
            if (p == null) { Debug.LogWarning("[KIY] pipeline property not found: " + property); return; }
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0; else p.intValue = value;
        }
    }
}
