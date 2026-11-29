using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The phone's own share sheet, with no plugin: Android sends Intent.ACTION_SEND (text/plain) through the system
    /// chooser, iOS presents UIActivityViewController (Plugins/iOS/KiyShare.mm). In the editor, on other platforms
    /// and when the native call fails the text goes to the clipboard instead, and the caller shows its "copied" toast.
    /// Text and link only: an image would need a FileProvider in the Android manifest.
    /// </summary>
    public static class NativeShare
    {
        /// <summary>
        /// Shares <paramref name="text"/> and <paramref name="url"/> (either may be empty). <paramref name="copy"/> is
        /// what the clipboard gets when there is no share sheet (by default the link, else the text).
        /// True when the share sheet was opened; false when the clipboard was used.
        /// </summary>
        public static bool Share(string text, string url = null, string copy = null)
        {
            text = text ?? "";
            url = url ?? "";
            if (text.Length == 0 && url.Length == 0) return false;
            bool shown = false;
            try
            {
#if UNITY_IOS && !UNITY_EDITOR
                KiyShare_Text(text, url);
                shown = true;
#elif UNITY_ANDROID && !UNITY_EDITOR
                shown = Android(text, url);
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("NativeShare: " + e.Message);
            }
            if (shown) return true;
            GUIUtility.systemCopyBuffer = !string.IsNullOrEmpty(copy) ? copy : url.Length > 0 ? url : text;
            return false;
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void KiyShare_Text(string text, string url);
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool Android(string text, string url)
        {
            string body = url.Length == 0 ? text : text.Length == 0 ? url : text + "\n" + url;
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                if (activity == null) return false;
                using (var intentClass = new AndroidJavaClass("android.content.Intent"))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.SEND"))
                {
                    // the setters return the intent itself: dispose those references at once
                    intent.Call<AndroidJavaObject>("setType", "text/plain").Dispose();
                    intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", body).Dispose();
                    intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.SUBJECT", "Kiy").Dispose();
                    using (AndroidJavaObject chooser = intentClass.CallStatic<AndroidJavaObject>("createChooser", intent, Loc.T("Paylaş")))
                    {
                        if (chooser == null) return false;
                        activity.Call("startActivity", chooser);
                    }
                }
            }
            return true;
        }
#endif
    }
}
