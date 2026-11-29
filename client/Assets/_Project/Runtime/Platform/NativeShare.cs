using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The phone's own share sheet, with no plugin: Android sends Intent.ACTION_SEND through the system chooser, iOS
    /// presents UIActivityViewController (Plugins/iOS/KiyShare.mm). A picture (a PNG, ShareCard) can go with the text:
    /// Android hands it out as a content:// link from the FileProvider "&lt;applicationId&gt;.kiyshare"
    /// (Plugins/Android/KiyShare.androidlib), iOS as a UIImage. Without a picture, or when it cannot be read, the share is
    /// text and link only. In the editor, on other platforms and when the native call fails the text goes to the
    /// clipboard instead, and the caller shows its "copied" toast.
    /// </summary>
    public static class NativeShare
    {
        /// <summary>True where the share sheet can take a picture (iOS and Android players): worth drawing one.</summary>
        public static bool SupportsImage
        {
            get
            {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Shares <paramref name="text"/> and <paramref name="url"/> (either may be empty), with the PNG at
        /// <paramref name="imagePath"/> when given and readable. <paramref name="copy"/> is what the clipboard gets
        /// when there is no share sheet (by default the link, else the text).
        /// True when the share sheet was opened; false when the clipboard was used.
        /// </summary>
        public static bool Share(string text, string url = null, string copy = null, string imagePath = null)
        {
            text = text ?? "";
            url = url ?? "";
            if (text.Length == 0 && url.Length == 0) return false;
            string image = !string.IsNullOrEmpty(imagePath) && File.Exists(imagePath) ? imagePath : null;
            bool shown = false;
            try
            {
#if UNITY_IOS && !UNITY_EDITOR
                if (image != null) KiyShare_Image(text, url, image);
                else KiyShare_Text(text, url);
                shown = true;
#elif UNITY_ANDROID && !UNITY_EDITOR
                shown = Android(text, url, image);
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
        [DllImport("__Internal")] static extern void KiyShare_Image(string text, string url, string imagePath);
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        const int GrantReadUriPermission = 1;   // Intent.FLAG_GRANT_READ_URI_PERMISSION

        static bool Android(string text, string url, string image)
        {
            string body = url.Length == 0 ? text : text.Length == 0 ? url : text + "\n" + url;
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                if (activity == null) return false;
                AndroidJavaObject uri = null;
                if (image != null)
                {
                    try { uri = ContentUri(activity, image); }
                    catch (Exception e) { Debug.LogWarning("NativeShare: picture left out: " + e.Message); uri = null; }
                }
                try
                {
                    using (var intentClass = new AndroidJavaClass("android.content.Intent"))
                    using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.SEND"))
                    {
                        // the setters return the intent itself: dispose those references at once
                        intent.Call<AndroidJavaObject>("setType", uri != null ? "image/png" : "text/plain").Dispose();
                        intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", body).Dispose();
                        intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.SUBJECT", "Kiy").Dispose();
                        if (uri != null)
                        {
                            intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.STREAM", uri).Dispose();
                            // the ClipData carries the read grant through the chooser to the app picked (and its preview)
                            using (var clipClass = new AndroidJavaClass("android.content.ClipData"))
                            using (AndroidJavaObject clip = clipClass.CallStatic<AndroidJavaObject>("newRawUri", "", uri))
                                intent.Call("setClipData", clip);
                            intent.Call<AndroidJavaObject>("addFlags", GrantReadUriPermission).Dispose();
                        }
                        using (AndroidJavaObject chooser = intentClass.CallStatic<AndroidJavaObject>("createChooser", intent, Loc.T("Paylaş")))
                        {
                            if (chooser == null) return false;
                            if (uri != null) chooser.Call<AndroidJavaObject>("addFlags", GrantReadUriPermission).Dispose();
                            activity.Call("startActivity", chooser);
                        }
                    }
                }
                finally
                {
                    if (uri != null) uri.Dispose();
                }
            }
            return true;
        }

        /// <summary>content://&lt;applicationId&gt;.kiyshare/… for a file in the cache (res/xml/provider_paths.xml).</summary>
        static AndroidJavaObject ContentUri(AndroidJavaObject activity, string path)
        {
            string authority = activity.Call<string>("getPackageName") + ".kiyshare";
            using (var file = new AndroidJavaObject("java.io.File", path))
            using (var provider = new AndroidJavaClass("androidx.core.content.FileProvider"))
                return provider.CallStatic<AndroidJavaObject>("getUriForFile", activity, authority, file);
        }
#endif
    }
}
