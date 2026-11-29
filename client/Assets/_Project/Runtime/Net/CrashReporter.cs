using System;
using System.Collections.Generic;
using System.IO;
using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Sends crash reports to our own server (no outside service): unhandled exceptions as they happen, and on the
    /// next start a report when the last session ended in the foreground without a clean exit (on a phone that is
    /// a native crash or the system killing the app for memory). The admin panel groups them (Çökmələr).
    /// A session flag file marks "running in the foreground"; going to the background or quitting clears it, so
    /// a player swiping the app away from the background is not counted.
    /// </summary>
    public static class CrashReporter
    {
        [Serializable] class Report { public string m, s, v, p, d, sc; }

        const int MaxStack = 2400, MaxPerSession = 15;
        static readonly object Gate = new object();
        static readonly List<KeyValuePair<string, Report>> Pending = new List<KeyValuePair<string, Report>>();
        static readonly HashSet<string> Seen = new HashSet<string>();
        static string _flag, _version, _platform, _device;
        static int _sent;
        static bool _installed;

        public static void Install()
        {
            if (_installed) return;
            _installed = true;
            _version = Application.version;
            _platform = Application.platform.ToString();
            _device = SystemInfo.deviceModel;
            _flag = Path.Combine(Application.persistentDataPath, "session.running");
            try
            {
                if (File.Exists(_flag))
                {
                    string last = File.ReadAllText(_flag);   // the screen the last session was on
                    Queue("unclean_exit", "the last session ended without a clean exit", "", last);
                }
            }
            catch (Exception) { }
            Foreground(true);
            Application.logMessageReceivedThreaded += OnLog;
        }

        /// <summary>Call from OnApplicationPause / focus: only a foreground session that vanishes counts as a crash.</summary>
        public static void Foreground(bool on, string screen = "")
        {
            if (_flag == null) return;
            try
            {
                if (on) File.WriteAllText(_flag, screen ?? "");
                else if (File.Exists(_flag)) File.Delete(_flag);
            }
            catch (Exception) { }
        }

        /// <summary>The screen the player is on, kept in the flag so an unclean exit says where it happened.</summary>
        public static void OnScreen(string screen) { Foreground(true, screen); _screen = screen ?? ""; }

        static string _screen = "";

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Assert) return;
            Queue("exception", condition, stack, _screen);
        }

        static void Queue(string kind, string message, string stack, string screen)
        {
            message = message ?? "";
            stack = stack ?? "";
            if (stack.Length > MaxStack) stack = stack.Substring(0, MaxStack);
            if (message.Length > 400) message = message.Substring(0, 400);
            lock (Gate)
            {
                if (!Seen.Add(kind + "|" + message + "|" + (stack.Length > 200 ? stack.Substring(0, 200) : stack))) return;   // once a session
                if (Pending.Count >= MaxPerSession) return;
                Pending.Add(new KeyValuePair<string, Report>(kind, new Report { m = message, s = stack, v = _version, p = _platform, d = _device, sc = screen ?? "" }));
            }
        }

        /// <summary>Main thread, every frame: sends what is waiting once the server is reachable.</summary>
        public static void Flush(GameClient net)
        {
            if (net == null || net.Status != GameClient.Link.Online || _sent >= MaxPerSession) return;
            KeyValuePair<string, Report> next;
            lock (Gate)
            {
                if (Pending.Count == 0) return;
                next = Pending[0];
                Pending.RemoveAt(0);
            }
            _sent++;
            net.Send(new Msg { t = "crash", code = next.Key, data = JsonUtility.ToJson(next.Value) });
        }
    }
}
