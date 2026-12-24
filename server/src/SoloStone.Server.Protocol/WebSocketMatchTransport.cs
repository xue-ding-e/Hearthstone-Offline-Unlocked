using System.Buffers;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;

namespace SoloStone.Server.Protocol;

// One v3 JSON object per text message, with the same size, UTF-8 and envelope checks as TCP.
// This is a player transport. The endpoint is a named HTTPS site, never an arbitrary TCP destination.
public sealed class WebSocketMatchTransport : IMatchTransport
{
    public const string Subprotocol = "hou.match.v3";
    public const string TicketHeader = "X-Hou-Access";
    private readonly WebSocket socket;
    private readonly HttpMessageInvoker? invoker;
    private readonly SemaphoreSlim outgoing = new(1, 1);
    private readonly int receiveLimit;

    private WebSocketMatchTransport(WebSocket socket, HttpMessageInvoker? invoker, int limit)
    {
        this.socket = socket;
        this.invoker = invoker;
        receiveLimit = limit;
    }

    public static WebSocketMatchTransport FromAcceptedSocket(WebSocket socket) =>
        socket.State == WebSocketState.Open && socket.SubProtocol == Subprotocol
            ? new(socket, null, 64 * 1024) : throw new InvalidDataException("player_subprotocol_required");

    public static Uri Site(string host)
    {
        if (host is not { Length: >= 4 and <= 253 } || !host.Contains('.') ||
            host.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) ||
            host.Split('.').Any(s => s.Length is 0 or > 63 || s[0] == '-' || s[^1] == '-') ||
            Uri.CheckHostName(host) != UriHostNameType.Dns)
            throw new InvalidDataException("invalid_named_gateway");
        return new Uri("wss://" + host.ToLowerInvariant() + "/hs/play");
    }

    public static bool ValidTicket(string? token) => token is { Length: 24 } && token.All(char.IsAsciiHexDigit);

    public static async Task<MatchClient> ConnectAsync(string host, string ticket, IReadOnlyList<string> rulesets,
        CancellationToken token, string build = "hou-player")
    {
        var uri = Site(host);
        if (!ValidTicket(ticket)) throw new InvalidDataException("invalid_test_code");
        var http = new HttpMessageInvoker(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false });
        var ws = new ClientWebSocket();
        try
        {
            ws.Options.CollectHttpResponseDetails = true;
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            ws.Options.AddSubProtocol(Subprotocol);
            ws.Options.SetRequestHeader(TicketHeader, ticket.ToLowerInvariant());
            await ws.ConnectAsync(uri, http, token);
            if (ws.SubProtocol != Subprotocol) throw new InvalidDataException("gateway_version_mismatch");
        }
        catch (WebSocketException e)
        {
            var status = (int)ws.HttpStatusCode;
            ws.Dispose();
            http.Dispose();
            if (status is 401 or 403) throw new InvalidDataException("测试码未通过，请重新输入。");
            if (status == 429) throw new IOException("请求太频繁，请稍后再试。");
            throw new IOException("无法连接测试服，请检查地址和网络。", e);
        }
        catch { ws.Dispose(); http.Dispose(); throw; }
        return await MatchClient.NegotiateAsync(new WebSocketMatchTransport(ws, http, ProtocolConstants.MaxLineBytes),
            build, rulesets, token);
    }

    public async Task<ProtocolEnvelope?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        var data = new ArrayBufferWriter<byte>(4096);
        try
        {
            int fragments = 0;
            while (true)
            {
                var block = data.GetMemory(4096);
                var read = await socket.ReceiveAsync(block[..Math.Min(block.Length, 16384)], cancellationToken);
                if (read.MessageType == WebSocketMessageType.Close) return null;
                if (read.MessageType != WebSocketMessageType.Text || data.WrittenCount + read.Count > receiveLimit ||
                    ++fragments > 1024) throw new InvalidDataException("invalid_websocket_frame");
                data.Advance(read.Count);
                if (read.EndOfMessage)
                {
                    if (data.WrittenSpan.Contains((byte)'\n')) throw new InvalidDataException("multiple_messages");
                    return JsonLineConnection.Decode(data.WrittenSpan);
                }
            }
        }
        catch (WebSocketException e) { throw new IOException("player_connection_closed", e); }
    }

    public async Task SendAsync(ProtocolEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var buffer = JsonSerializer.SerializeToUtf8Bytes(envelope, ProtocolJson.Options);
        if (buffer.Length > ProtocolConstants.MaxLineBytes) throw new InvalidDataException("message_too_large");
        await outgoing.WaitAsync(cancellationToken);
        try { await socket.SendAsync(buffer.AsMemory(), WebSocketMessageType.Text, true, cancellationToken); }
        catch (WebSocketException e) { throw new IOException("player_connection_closed", e); }
        finally { outgoing.Release(); }
    }

    public ValueTask DisposeAsync()
    {
        socket.Dispose();
        invoker?.Dispose();
        return ValueTask.CompletedTask;
    }
}
