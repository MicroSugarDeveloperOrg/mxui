using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace MicroSugar.Mxui.Tools.Preview;
internal static class PreviewWire
{
    internal const int MaximumBytes = 32 * 1024 * 1024;
    internal static async Task<JsonObject?> ReadAsync(Stream stream, CancellationToken token = default)
    {
        var header = new byte[4]; var read = await stream.ReadAsync(header.AsMemory(0, 1), token); if (read == 0) return null;
        await stream.ReadExactlyAsync(header.AsMemory(1), token); var size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size < 2 || size > MaximumBytes) throw new InvalidDataException("Preview message exceeds budget.");
        var bytes = new byte[size]; await stream.ReadExactlyAsync(bytes, token);
        return JsonNode.Parse(bytes, documentOptions: new JsonDocumentOptions { MaxDepth = 64 }) as JsonObject ?? throw new InvalidDataException("Expected preview object.");
    }
    internal static async Task WriteAsync(Stream stream, JsonObject value, CancellationToken token = default)
    {
        var bytes = Encoding.UTF8.GetBytes(value.ToJsonString()); if (bytes.Length > MaximumBytes) throw new InvalidDataException("Preview message exceeds budget.");
        var header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await stream.WriteAsync(header, token); await stream.WriteAsync(bytes, token); await stream.FlushAsync(token);
    }
}
