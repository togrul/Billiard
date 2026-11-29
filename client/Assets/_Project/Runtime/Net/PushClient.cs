using System;
using System.Collections;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using Unity.Notifications.iOS;
#elif UNITY_ANDROID && !UNITY_EDITOR
using Unity.Notifications.Android;
#endif

namespace Kiy
{
    /// <summary>
    /// Notifications (com.unity.mobile.notifications). iOS: asks once, registers for remote pushes and hands the APNs
    /// device token to the server ("push_token"); the server sends the Grand Prix final, the daily cup and announcements.
    /// Android: remote pushes need Firebase (not in the project yet), so the phone keeps a local daily reminder for the
    /// puzzle instead; the server's FCM sender is ready for the day Firebase is added.
    /// </summary>
    public static class PushClient
    {
        const string AskedPref = "kiy.push.asked";
        const string ReminderChannel = "kiy_daily";
        const int ReminderId = 4101;

        /// <summary>Asks for permission (the first time) and reports the device token; call once a connection is up.</summary>
        public static IEnumerator Register(Action<string, string> sendToken)
        {
#if UNITY_IOS && !UNITY_EDITOR
            var options = AuthorizationOption.Alert | AuthorizationOption.Badge | AuthorizationOption.Sound;
            using (var req = new AuthorizationRequest(options, true))
            {
                while (!req.IsFinished) yield return null;
                PlayerPrefs.SetInt(AskedPref, 1);
                if (req.Granted && !string.IsNullOrEmpty(req.DeviceToken)) sendToken("ios", req.DeviceToken);
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            AndroidNotificationCenter.RegisterNotificationChannel(new AndroidNotificationChannel(ReminderChannel, "Kiy", "Günün zərbəsi və turnirlər", Importance.Default));
            var permission = new PermissionRequest();
            while (permission.Status == PermissionStatus.RequestPending) yield return null;
            PlayerPrefs.SetInt(AskedPref, 1);
#else
            yield break;
#endif
        }

        /// <summary>A local reminder tomorrow at the given local hour (replaces the previous one).</summary>
        public static void RemindTomorrow(string title, string body, int hour)
        {
            DateTime at = DateTime.Today.AddDays(1).AddHours(hour);
#if UNITY_IOS && !UNITY_EDITOR
            iOSNotificationCenter.RemoveScheduledNotification(ReminderId.ToString());
            iOSNotificationCenter.ScheduleNotification(new iOSNotification(ReminderId.ToString())
            {
                Title = title, Body = body, ShowInForeground = false,
                Trigger = new iOSNotificationCalendarTrigger { Year = at.Year, Month = at.Month, Day = at.Day, Hour = at.Hour, Minute = 0, Repeats = false },
            });
#elif UNITY_ANDROID && !UNITY_EDITOR
            AndroidNotificationCenter.CancelNotification(ReminderId);
            AndroidNotificationCenter.SendNotificationWithExplicitID(new AndroidNotification(title, body, at), ReminderChannel, ReminderId);
#endif
        }
    }
}
