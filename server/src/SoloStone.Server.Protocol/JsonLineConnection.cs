using System.Buffers;
using System.Net.Sockets;
using System.Text.Json;

namespace SoloStone.Server.Protocol;

// One reader per connection. A single buffered read may contain several frames or part of a UTF-8 character.
public sealed class JsonLineConnection : IMatchTransport
{
    private readonly TcpClient? client;
    private readonly Stream stream;
    private readonly SemaphoreSlim sendLock = new(1, 1);
    private readonly byte[] input = new byte[16 * 1024];
    private int start, end;

    public JsonLineConnection(TcpClient client)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        client.NoDelay = true;
        stream = client.GetStream();
    }

    // Supports an already-connected duplex stream supplied by the embedding application.
    public JsonLineConnection(Stream stream)
    {
        if (stream is not { CanRead: true, CanWrite: true })
            throw new ArgumentException("A duplex stream is required", nameof(stream));
        this.stream = stream;
    }

    public async Task<ProtocolEnvelope?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        var line = new ArrayBufferWriter<byte>();
        while (true)
        {
            if (start == end)
            {
                start = 0;
                end = await stream.ReadAsync(input, cancellationToken);
                if (end == 0)
                {
                    if (line.WrittenCount == 0) return null;
                    throw new InvalidDataException("truncated protocol line");
                }
            }
            int newline = Array.IndexOf(input, (byte)'\n', start, end - start);
            int length = (newline == -1 ? end : newline) - start;
            if (line.WrittenCount + length > ProtocolConstants.MaxLineBytes)
                throw new InvalidDataException("protocol line too large");
            line.Write(input.AsSpan(start, length));
            start += length;
            if (newline < 0) continue;
            start++;
            return Decode(line.WrittenSpan);
        }
    }

    internal static ProtocolEnvelope Decode(ReadOnlySpan<byte> line)
    {
        if (line.EndsWith("\r"u8)) line = line[..^1];
        if (line.IsEmpty || line.Contains((byte)'\r')) throw new InvalidDataException("invalid protocol line");
        try
        {
            // JsonElement can defer decoding string values. Reject malformed UTF-8 even in an unused field.
            if (!System.Text.Unicode.Utf8.IsValid(line)) throw new InvalidDataException("invalid UTF-8");
            return JsonSerializer.Deserialize<ProtocolEnvelope>(line, ProtocolJson.Options)
                ?? throw new InvalidDataException("null protocol envelope");
        }
        catch (JsonException error) { throw new InvalidDataException("invalid protocol JSON", error); }
    }

    public async Task SendAsync(ProtocolEnvelope envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
            JsonSerializer.Serialize(writer, envelope, ProtocolJson.Options);
        if (buffer.WrittenCount > ProtocolConstants.MaxLineBytes)
            throw new InvalidDataException("protocol line too large");
        buffer.Write("\n"u8);
        await sendLock.WaitAsync(cancellationToken);
        try { await stream.WriteAsync(buffer.WrittenMemory, cancellationToken); }
        finally { sendLock.Release(); }
    }

    public ValueTask DisposeAsync()
    {
        // Closing the socket interrupts reads/writes. A writer in flight can still release its semaphore.
        if (client == null) return stream.DisposeAsync();
        client.Dispose();
        return ValueTask.CompletedTask;
    }
}
