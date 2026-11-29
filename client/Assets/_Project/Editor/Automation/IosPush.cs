#if UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace Kiy.EditorTools
{
    /// <summary>
    /// The Xcode project gets the Push Notifications capability (aps-environment) and the remote-notification background
    /// mode, so APNs gives the app a device token (Runtime/Net/PushClient). Development builds use the sandbox.
    /// </summary>
    public static class IosPush
    {
        [PostProcessBuild(200)]
        public static void OnPostProcess(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            string projPath = PBXProject.GetPBXProjectPath(path);
            var pbx = new PBXProject();
            pbx.ReadFromFile(projPath);
            var caps = new ProjectCapabilityManager(projPath, "Unity-iPhone/Kiy.entitlements", null, pbx.GetUnityMainTargetGuid());
            caps.AddPushNotifications(EditorUserBuildSettings.development);
            caps.AddBackgroundModes(BackgroundModesOptions.RemoteNotifications);
            caps.WriteToFile();
        }
    }
}
#endif
