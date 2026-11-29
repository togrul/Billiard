using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The connection to the match server. It keeps reconnecting on its own; messages arrive on a
    /// background thread and wait in a queue until the game reads them on the main thread.
    /// </summary>
    public sealed class GameClient : IDisposable
    {
        public enum Link { Connecting, Online, Offline }

        public struct Incoming
        {
            public Msg Msg;
            public double ReceivedAt;   // seconds on the client's own monotonic clock
        }

        static readonly Stopwatch Clock = Stopwatch.StartNew();
        public static double Now { get { return Clock.Elapsed.TotalSeconds; } }

        public volatile Link Status = Link.Connecting;
        public readonly string Url;

        readonly string _id, _secret, _name;
        readonly string _country = LiveEvents.CountryGuess();   // on the main thread (PlayerPrefs); for country events
        readonly ConcurrentQueue<Incoming> _in = new ConcurrentQueue<Incoming>();
        readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        volatile ClientWebSocket _ws;

        public GameClient(string url, string id, string secret, string name)
        {
            Url = url; _id = id; _secret = secret; _name = name;
        }

        public void Start() { Task.Run(RunAsync); }

        public bool TryRead(out Incoming m) { return _in.TryDequeue(out m); }

        async Task RunAsync()
        {
            int backoff = 1;
            while (!_stop.IsCancellationRequested)
            {
                var ws = new ClientWebSocket();
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                try
                {
                    Status = Link.Connecting;
                    using (var connect = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
                    {
                        connect.CancelAfter(TimeSpan.FromSeconds(8));
                        await ws.ConnectAsync(new Uri(Url), connect.Token);
                    }
                    _ws = ws;
                    await SendRaw(ws, JsonUtility.ToJson(new Msg { t = "login", id = _id, secret = _secret, name = _name, country = _country }));
                    backoff = 1;
                    await ReceiveLoop(ws);
                }
                catch (Exception e)
                {
                    if (!(e is OperationCanceledException)) UnityEngine.Debug.Log("[KIY] connection: " + e.Message);
                }
                _ws = null;
                Status = Link.Offline;
                try { ws.Abort(); ws.Dispose(); } catch (Exception) { }
                try { await Task.Delay(TimeSpan.FromSeconds(backoff), _stop.Token); } catch (OperationCanceledException) { return; }
                backoff = Math.Min(backoff * 2, 8);
            }
        }

        async Task ReceiveLoop(ClientWebSocket ws)
        {
            var buffer = new byte[64 * 1024];
            while (ws.State == WebSocketState.Open && !_stop.IsCancellationRequested)
            {
                int used = 0;
                WebSocketReceiveResult r;
                do
                {
                    if (used == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
                    r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer, used, buffer.Length - used), _stop.Token);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    used += r.Count;
                } while (!r.EndOfMessage);

                Msg m = JsonUtility.FromJson<Msg>(Encoding.UTF8.GetString(buffer, 0, used));
                if (m == null || string.IsNullOrEmpty(m.t)) continue;
                if (m.t == "hello") Status = Link.Online;
                // the shot clock credits our round trip: answer at once, here, not after the next frame
                if (m.t == "ping") { Send(new Msg { t = "pong", seq = m.seq }); continue; }
                _in.Enqueue(new Incoming { Msg = m, ReceivedAt = Now });
            }
        }

        /// <summary>Sends if connected; otherwise the message is dropped (the caller sees Status).</summary>
        public void Send(Msg m)
        {
            ClientWebSocket ws = _ws;
            if (ws == null || Status != Link.Online) return;
            string json = JsonUtility.ToJson(m);
            Task.Run(async () =>
            {
                try { await SendRaw(ws, json); }
                catch (Exception e) { UnityEngine.Debug.Log("[KIY] send failed: " + e.Message); }
            });
        }

        async Task SendRaw(ClientWebSocket ws, string json)
        {
            await _sendLock.WaitAsync();
            try { await ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(json)), WebSocketMessageType.Text, true, _stop.Token); }
            finally { _sendLock.Release(); }
        }

        public void Dispose()
        {
            _stop.Cancel();
            try { _ws?.Abort(); } catch (Exception) { }
        }

        /// <summary>Device account kept in PlayerPrefs: made up once, shown to the server on every connection.</summary>
        public static GameClient ForThisDevice()
        {
            string id = PlayerPrefs.GetString("kiy.id", ""), secret = PlayerPrefs.GetString("kiy.secret", "");
            if (id.Length == 0)
            {
                id = "d-" + Guid.NewGuid().ToString("N");
                secret = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString("kiy.id", id);
                PlayerPrefs.SetString("kiy.secret", secret);
                PlayerPrefs.Save();
            }
            var config = Resources.Load<TextAsset>("server");
            string url = config != null ? config.text.Trim() : "ws://127.0.0.1:8787/ws";
            return new GameClient(url, id, secret, PlayerPrefs.GetString("kiy.name", ""));
        }
    }
}
