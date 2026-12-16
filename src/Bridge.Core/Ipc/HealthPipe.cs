using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;

namespace Bridge.Core.Ipc;

// v1 health-only transport. No authorization grants, commands or sensitive data.
// Each connection handles exactly one request and closes.
public static class HealthPipe
{
    public const int MaxFrame = 1024;
    public const int Version = 1;

    public static async Task ServeOnceAsync(string pipeName, CancellationToken cancellation)
    {
        using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.WaitForConnectionAsync(cancellation).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        var token = deadline.Token;
        try {
            var request = await ReadFrameAsync(pipe, token).ConfigureAwait(false);
            byte[] response = IsHealthRequest(request)
                ? """{"v":1,"status":"ok","capability":"health-only"}"""u8.ToArray()
                : """{"v":1,"status":"denied"}"""u8.ToArray();
            await WriteFrameAsync(pipe, response, token).ConfigureAwait(false);
        } catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException) {
            // Close malformed, truncated or idle clients. No elevated fallback.
        }
    }

    public static bool IsHealthRequest(ReadOnlyMemory<byte> data)
    {
        if(data.Length is < 1 or > MaxFrame) return false;
        try {
            using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 4 });
            if(doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            bool version=false, operation=false;
            foreach(var field in doc.RootElement.EnumerateObject()) {
                if(field.NameEquals("v") && !version && field.Value.ValueKind==JsonValueKind.Number &&
                   field.Value.TryGetInt32(out int v) && v==Version) version=true;
                else if(field.NameEquals("op") && !operation && field.Value.ValueKind==JsonValueKind.String &&
                    field.Value.GetString()=="health") operation=true;
                else return false;
            }
            return version && operation;
        } catch(JsonException) { return false; }
    }

    public static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken cancellation)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellation).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if(size is < 1 or > MaxFrame) throw new InvalidDataException("Invalid frame length");
        byte[] data = new byte[size];
        await stream.ReadExactlyAsync(data, cancellation).ConfigureAwait(false);
        return data;
    }

    public static async Task WriteFrameAsync(Stream stream, ReadOnlyMemory<byte> data, CancellationToken cancellation)
    {
        if(data.Length is < 1 or > MaxFrame) throw new InvalidDataException("Invalid frame length");
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, data.Length);
        await stream.WriteAsync(header, cancellation).ConfigureAwait(false);
        await stream.WriteAsync(data, cancellation).ConfigureAwait(false);
        await stream.FlushAsync(cancellation).ConfigureAwait(false);
    }
}
