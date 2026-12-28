using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.DevTools.Ide.Protocol;

internal static class IdeBridgeWire
{
    internal const int MaximumBytes = 16384;
    internal static async Task WriteAsync(Stream output, JsonObject message, CancellationToken token)
    {
        var body = Encoding.UTF8.GetBytes(message.ToJsonString());
        if (body.Length > MaximumBytes) throw new InvalidDataException("IDE bridge message exceeds 16 KiB.");
        var header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await output.WriteAsync(header, token).ConfigureAwait(false); await output.WriteAsync(body, token).ConfigureAwait(false); await output.FlushAsync(token).ConfigureAwait(false);
    }
    internal static async Task<JsonObject> ReadAsync(Stream input, CancellationToken token)
    {
        var header = new byte[4]; await input.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size < 2 || size > MaximumBytes) throw new InvalidDataException("Invalid IDE bridge message length.");
        var body = new byte[size]; await input.ReadExactlyAsync(body, token).ConfigureAwait(false);
        return JsonNode.Parse(body, documentOptions: new JsonDocumentOptions { MaxDepth = 12 }) as JsonObject ?? throw new InvalidDataException("Expected an IDE bridge object.");
    }
}
