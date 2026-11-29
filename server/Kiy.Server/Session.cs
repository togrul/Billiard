using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Kiy.Core;

namespace Kiy.Server;

public static class Wire
{
    public static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public static string Write(Msg m) => JsonSerializer.Serialize(m, Json);

    public static Msg Read(string text)
    {
        try { return JsonSerializer.Deserialize<Msg>(text, Json); }
        catch (JsonException) { return null; }
    }
}

/// <summary>One connected device. Messages go out through a queue so game logic never waits on the network.</summary>
public sealed class Session
{
    public const int MaxMessageBytes = 4096;
    private const int MaxQueued = 256;

    public readonly Player Player;
    /// <summary>Names this connection across servers (queue entries, friend codes, relayed seats).</summary>
    public readonly string Key = Guid.NewGuid().ToString("N");
    private readonly WebSocket _ws;
    private readonly Channel<string> _out = Channel.CreateBounded<string>(new BoundedChannelOptions(MaxQueued) { FullMode = BoundedChannelFullMode.Wait });
    private readonly Action<string> _relay;
    private readonly Action _onKick;

    public Session(WebSocket ws, Player player) { _ws = ws; Player = player; }

    /// <summary>
    /// A seat or viewer whose socket is on another server (ADR 0004): what is sent goes to <paramref name="relay"/>,
    /// which forwards it to that server; <paramref name="key"/> is the key of the real session there.
    /// </summary>
    public Session(Player player, string key, string instance, Action<string> relay, Action kick)
    {
        Player = player; Key = key; Instance = instance; _relay = relay; _onKick = kick;
    }

    /// <summary>Relayed sessions: the server holding the socket (null for a socket of this server).</summary>
    public readonly string Instance;
    public bool Relayed => _relay != null;

    public void Send(Msg m)
    {
        if (_relay != null) { _relay(Wire.Write(m)); return; }
        if (!_out.Writer.TryWrite(Wire.Write(m))) Kick();   // a client this far behind is gone
    }

    /// <summary>A message already in wire form (relayed from another server).</summary>
    public void SendText(string text)
    {
        if (_relay != null) { _relay(text); return; }
        if (!_out.Writer.TryWrite(text)) Kick();
    }

    public void Error(string code) => Send(new Msg { t = "error", error = code });

    /// <summary>Drops the connection, for example when the same account connects from another device.</summary>
    public void Kick()
    {
        _out.Writer.TryComplete();
        _ws?.Abort();
        _onKick?.Invoke();
    }

    public async Task WriteLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (string text in _out.Reader.ReadAllAsync(ct))
                await _ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    public void CloseOutgoing() => _out.Writer.TryComplete();

    /// <summary>Reads whole text messages until the socket closes. Oversized messages end the connection.</summary>
    public static async Task<string> ReceiveAsync(WebSocket ws, CancellationToken ct, int maxBytes = MaxMessageBytes)
    {
        var buffer = new byte[maxBytes];
        int used = 0;
        while (true)
        {
            WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer, used, buffer.Length - used), ct);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            used += r.Count;
            if (r.EndOfMessage) return Encoding.UTF8.GetString(buffer, 0, used);
            if (used >= buffer.Length) return null;
        }
    }
}
