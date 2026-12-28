using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.LanguageServer;

public static class Json
{
    public static JsonObject Object(params object?[] pairs)
    {
        var value = new JsonObject();
        for (var i = 0; i < pairs.Length; i += 2) value[(string)pairs[i]!] = Node(pairs[i + 1]);
        return value;
    }
    public static JsonNode? Node(object? value) => value switch
    {
        null => null, JsonNode node => node, string text => JsonValue.Create(text),
        int number => JsonValue.Create(number), bool flag => JsonValue.Create(flag),
        double number => JsonValue.Create(number), _ => throw new ArgumentException("Unsupported protocol value.")
    };
    public static JsonArray Array(IEnumerable<JsonNode?> values) => new(values.ToArray());
}

/// <summary>Bounded LSP framing. stdout is exclusively JSON-RPC; diagnostics go to stderr.</summary>
public static class Protocol
{
    public const int MaximumMessageBytes = 4 * 1024 * 1024;
    public static async Task<JsonObject?> ReadAsync(Stream input)
    {
        var header = new List<byte>(); var one = new byte[1];
        while (true)
        {
            if (await input.ReadAsync(one) == 0)
            { if (header.Count == 0) return null; throw new InvalidDataException("Incomplete LSP header."); }
            header.Add(one[0]);
            var n = header.Count;
            if (n > 8192) throw new InvalidDataException("LSP header exceeds budget.");
            if (n >= 4 && header[n - 4] == 13 && header[n - 3] == 10 && header[n - 2] == 13 && header[n - 1] == 10) break;
        }
        int? length = null;
        foreach (var line in Encoding.ASCII.GetString(header.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = line.IndexOf(':');
            if (colon < 0) throw new InvalidDataException("Invalid LSP header.");
            if (!line[..colon].Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) continue;
            if (length is not null || !int.TryParse(line[(colon + 1)..].Trim(), out var parsed) || parsed < 1 || parsed > MaximumMessageBytes)
                throw new InvalidDataException("Invalid LSP content length.");
            length = parsed;
        }
        if (length is null) throw new InvalidDataException("Missing LSP content length.");
        var body = new byte[length.Value]; await input.ReadExactlyAsync(body);
        return JsonNode.Parse(body, documentOptions: new JsonDocumentOptions { MaxDepth = 64 }) as JsonObject
            ?? throw new JsonException("Expected a JSON-RPC object.");
    }
    public static async Task WriteAsync(Stream output, JsonObject message)
    {
        var bytes = Encoding.UTF8.GetBytes(message.ToJsonString());
        await output.WriteAsync(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"));
        await output.WriteAsync(bytes); await output.FlushAsync();
    }
}
