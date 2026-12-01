using System;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// A friend's invite that went through Google Play: the invite page's Play link carries
    /// <c>referrer=kiy_ref%3D&lt;handle&gt;</c> (server Community.PlayLink), and after the install Google Play hands that string
    /// to the app through the Install Referrer API (com.android.installreferrer, the dependency of
    /// Plugins/Android/KiyShare.androidlib). It is read once per install, with no Java of our own (an AndroidJavaProxy is the
    /// listener); the handle then goes to the server like a kiy:// link's (MatchGame.Social), and the server decides whether it
    /// counts. iOS has no such thing: the game offers to type the code instead. Nothing here reads the clipboard or
    /// identifies the device.
    /// </summary>
    public static class InstallReferrer
    {
        const string ReadPref = "kiy.ref.play";   // 1 = Google Play answered (with or without an invite): never asked again

        static readonly object Gate = new object();
        static string _handle;     // the inviter's handle from the referrer, until MatchGame takes it
        static bool _pending;      // asked, no answer yet: the "Dəvət kodun var?" offer waits for it
        static bool _answered;     // Google Play answered for good: remembered on the main thread (PlayerPrefs)

        /// <summary>True while Google Play has not answered yet.</summary>
        public static bool Pending { get { lock (Gate) return _pending; } }

        /// <summary>Asks Google Play once per install (Android player only; elsewhere nothing happens).</summary>
        public static void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (PlayerPrefs.GetInt(ReadPref, 0) == 1) return;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var builderClass = new AndroidJavaClass("com.android.installreferrer.api.InstallReferrerClient"))
                using (AndroidJavaObject builder = builderClass.CallStatic<AndroidJavaObject>("newBuilder", activity))
                {
                    AndroidJavaObject client = builder.Call<AndroidJavaObject>("build");
                    lock (Gate) _pending = true;
                    client.Call("startConnection", new Listener(client));
                }
            }
            catch (Exception e)
            {
                lock (Gate) _pending = false;
                Debug.LogWarning("InstallReferrer: " + e.Message);
            }
#endif
        }

        /// <summary>On the main thread, every frame: the inviter's handle once it came (else null).</summary>
        public static string Poll()
        {
            string handle;
            bool answered;
            lock (Gate)
            {
                handle = _handle; _handle = null;
                answered = _answered; _answered = false;
            }
            if (answered) { PlayerPrefs.SetInt(ReadPref, 1); PlayerPrefs.Save(); }
            return handle;
        }

        /// <summary>
        /// The inviter's handle in a Play referrer string ("kiy_ref=&lt;12 hex&gt;", maybe among utm_ parameters, maybe still
        /// URL-encoded), or null.
        /// </summary>
        public static string HandleFrom(string referrer)
        {
            if (string.IsNullOrEmpty(referrer)) return null;
            string text = referrer.IndexOf('%') >= 0 ? Uri.UnescapeDataString(referrer) : referrer;
            foreach (string part in text.Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq < 0 || !string.Equals(part.Substring(0, eq).Trim(), "kiy_ref", StringComparison.OrdinalIgnoreCase)) continue;
                string h = part.Substring(eq + 1).Trim().ToLowerInvariant();
                if (h.Length != 12) return null;
                foreach (char ch in h)
                    if (!(ch >= '0' && ch <= '9' || ch >= 'a' && ch <= 'f')) return null;
                return h;
            }
            return null;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // InstallReferrerClient.InstallReferrerResponse
        const int Ok = 0, ServiceUnavailable = 1, ServiceDisconnected = -1;

        /// <summary>com.android.installreferrer.api.InstallReferrerStateListener (called on an Android thread).</summary>
        sealed class Listener : AndroidJavaProxy
        {
            readonly AndroidJavaObject _client;

            public Listener(AndroidJavaObject client) : base("com.android.installreferrer.api.InstallReferrerStateListener") { _client = client; }

            void onInstallReferrerSetupFinished(int response)
            {
                string handle = null;
                // unavailable or disconnected: try again on the next start; any other answer is final
                bool final = response != ServiceUnavailable && response != ServiceDisconnected;
                try
                {
                    if (response == Ok)
                        using (AndroidJavaObject details = _client.Call<AndroidJavaObject>("getInstallReferrer"))
                            handle = HandleFrom(details.Call<string>("getInstallReferrer"));
                }
                catch (Exception e)
                {
                    final = false;
                    Debug.LogWarning("InstallReferrer: " + e.Message);
                }
                try { _client.Call("endConnection"); } catch (Exception) { }
                lock (Gate)
                {
                    _pending = false;
                    if (handle != null) _handle = handle;
                    if (final) _answered = true;
                }
            }

            void onInstallReferrerServiceDisconnected()
            {
                lock (Gate) _pending = false;
            }
        }
#endif
    }
}
