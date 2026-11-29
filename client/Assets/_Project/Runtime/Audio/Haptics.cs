using System.Runtime.InteropServices;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Short taps of the phone's motor (HANDOFF §8): light for a button, medium/heavy for a stroke by its
    /// power, success for a potted ball and a league promotion. iOS uses the Taptic Engine (KiyHaptics.mm),
    /// Android the vibrator with an amplitude; the editor does nothing. Off when the player turned it off.
    /// </summary>
    public static class Haptics
    {
        public enum Kind { Light = 0, Medium = 1, Heavy = 2, Success = 3 }

        public static bool Enabled { get { return PlayerPrefs.GetInt("kiy.vibrate", 1) == 1; } }

        static float _last;

        public static void Play(Kind kind)
        {
            if (!Enabled) return;
            // a burst of ball contacts must not become one long buzz
            if (Time.unscaledTime - _last < 0.05f) return;
            _last = Time.unscaledTime;
#if UNITY_IOS && !UNITY_EDITOR
            KiyHaptic((int)kind);
#elif UNITY_ANDROID && !UNITY_EDITOR
            Android(kind);
#endif
        }

        /// <summary>A stroke: the harder, the stronger.</summary>
        public static void Stroke(float power01) { Play(power01 > 0.6f ? Kind.Heavy : Kind.Medium); }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void KiyHaptic(int kind);
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject _vibrator;
        static bool _looked;

        static void Android(Kind kind)
        {
            try
            {
                if (!_looked)
                {
                    _looked = true;
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (_vibrator == null) return;
                // never runs; the reference makes Unity add the VIBRATE permission to the Android manifest
                if (ms < 0) Handheld.Vibrate();
                long ms = kind == Kind.Light ? 10 : kind == Kind.Medium ? 18 : kind == Kind.Heavy ? 30 : 24;
                int amp = kind == Kind.Light ? 60 : kind == Kind.Medium ? 140 : kind == Kind.Heavy ? 255 : 180;
                using (var effect = new AndroidJavaClass("android.os.VibrationEffect"))
                using (AndroidJavaObject e = effect.CallStatic<AndroidJavaObject>("createOneShot", ms, amp))
                    _vibrator.Call("vibrate", e);
            }
            catch (System.Exception) { _vibrator = null; }   // no motor, or an old Android: stay quiet
        }
#endif
    }
}
