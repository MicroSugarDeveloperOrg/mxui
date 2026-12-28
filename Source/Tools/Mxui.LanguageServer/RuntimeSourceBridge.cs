using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using MicroSugar.Mxui.DevTools.Ide.Protocol;

namespace MicroSugar.Mxui.LanguageServer;

/// <summary>Local, current-user-only runtime channel. It can request source navigation,
/// never execution, edits or arbitrary URI schemes.</summary>
public sealed class RuntimeSourceBridge : IAsyncDisposable
{
    private readonly LanguageWorkspace _workspace;
    private readonly Func<JsonObject, CancellationToken, Task<JsonObject>> _reveal;
    private readonly string[] _roots;
    private readonly string _pipe = "mxui-ide-" + Guid.NewGuid().ToString("N");
    private readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly List<string> _descriptors = [];
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _loop;
    public RuntimeSourceBridge(LanguageWorkspace workspace, string editor, Func<JsonObject, CancellationToken, Task<JsonObject>> reveal)
    {
        _workspace = workspace; _reveal = reveal; _roots = workspace.Roots.ToArray();
        try
        {
            foreach (var root in workspace.Roots)
            {
                var directory = Path.Combine(root, ".vs", "mxui-ide");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "endpoint-" + _pipe[9..] + ".json");
                File.WriteAllText(path, Json.Object("version", 1, "pipe", _pipe, "token", _token, "editor", editor).ToJsonString());
                _descriptors.Add(path);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            var pipe = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            _loop = ListenAsync(pipe);
        }
        catch
        {
            foreach (var file in _descriptors) try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            _lifetime.Dispose(); throw;
        }
    }
    private async Task ListenAsync(NamedPipeServerStream pipe)
    {
        // Keep the listener bound across requests. On Unix a second client can
        // connect before the first response finishes, while the listener queues it.
        await using var listener = pipe;
        while (!_lifetime.IsCancellationRequested)
        {
            try
            {
                await pipe.WaitForConnectionAsync(_lifetime.Token).ConfigureAwait(false);
                await ServeAsync(pipe).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (!pipe.IsConnected && !_lifetime.IsCancellationRequested)
                    try { await Task.Delay(50, _lifetime.Token).ConfigureAwait(false); } catch (OperationCanceledException) { }
            }
            finally
            {
                if (pipe.IsConnected)
                    pipe.Disconnect();
            }
        }
    }
    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        timeout.CancelAfter(6000);
        JsonObject response;
        try
        {
            var request = await IdeBridgeWire.ReadAsync(pipe, timeout.Token).ConfigureAwait(false);
            var supplied = request["token"]?.GetValue<string>() ?? "";
            if (request["version"]?.GetValue<int>() != 1 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(supplied), Encoding.ASCII.GetBytes(_token)))
                response = Failure("IDE bridge authentication failed.");
            else if (request["ping"]?.GetValue<bool>() == true) response = Json.Object("success", true);
            else response = await RevealAsync(request, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException or System.Text.Json.JsonException or NullReferenceException)
        {
            response = Failure(error.Message);
        }
        await IdeBridgeWire.WriteAsync(pipe, response, timeout.Token).ConfigureAwait(false);
    }
    private async Task<JsonObject> RevealAsync(JsonObject request, CancellationToken token)
    {
        if (request["location"] is not JsonObject location) return Failure("A source declaration is required.");
        var path = location["path"]?.GetValue<string>(); var hash = location["hash"]?.GetValue<string>();
        if (path is null || path.Length > 4096 || hash is null || hash.Length != 64 || hash.Any(c => !Uri.IsHexDigit(c))) return Failure("Invalid source path or digest.");
        var resolved = Resolve(path);
        if (resolved is null) return Failure("Source is outside this IDE workspace or is unavailable. Configure sourceMappings for a relocated build.");
        var uri = new Uri(resolved).AbsoluteUri;
        TextDocument? document;
        lock (_workspace.SyncRoot) document = _workspace.OpenDocuments.GetValueOrDefault(uri);
        if (document is null)
        {
            if (new FileInfo(resolved).Length > 3 * TextDocument.MaximumLength) return Failure("Source exceeds the document budget.");
            document = new(uri, resolved.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase) ? "mxui-css" : "mxui-xaml", await File.ReadAllTextAsync(resolved, token).ConfigureAwait(false));
        }
        var actual = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(document.Text.TrimStart('\uFEFF'))));
        if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase)) return Failure("Source has changed since this UI was generated. Rebuild or Hot Reload before navigating.");
        var range = location["range"]!; var start = Position.Read(range["start"]!); var end = Position.Read(range["end"]!);
        if (document.Offset(end) < document.Offset(start)) return Failure("Invalid source range.");
        return await _reveal(Json.Object("uri", uri, "hash", actual, "range", range.DeepClone(), "takeFocus", request["takeFocus"]?.GetValue<bool>() ?? true), token).ConfigureAwait(false);
    }
    private string? Resolve(string path)
    {
        var candidates = new List<string>();
        if (Path.IsPathRooted(path)) candidates.Add(Path.GetFullPath(path));
        foreach (var root in _roots)
        {
            var config = Path.Combine(root, ".mxui-language.json"); if (!File.Exists(config) || new FileInfo(config).Length > 65536) continue;
            var mappings = JsonNode.Parse(File.ReadAllText(config))?["sourceMappings"] as JsonArray ?? [];
            foreach (var mapping in mappings.Take(32))
            {
                var from = mapping!["from"]!.GetValue<string>().Replace('\\', '/').TrimEnd('/'); var normalized = path.Replace('\\', '/');
                if (!normalized.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase)) continue;
                var target = Path.GetFullPath(Path.Combine(root, mapping["to"]!.GetValue<string>()));
                if (Inside(root, target)) candidates.Add(Path.GetFullPath(Path.Combine(target, normalized[(from.Length + 1)..].Replace('/', Path.DirectorySeparatorChar))));
            }
        }
        foreach (var candidate in candidates)
        {
            if (Path.GetExtension(candidate).ToLowerInvariant() is not (".mxaml" or ".mxcss") || !File.Exists(candidate)) continue;
            foreach (var root in _roots)
                if (Inside(root, candidate) && !Linked(root, candidate)) return candidate;
        }
        return null;
    }
    private static bool Inside(string root, string path) => Path.GetRelativePath(root, path) is var relative && !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    private static bool Linked(string root, string path)
    {
        for (var current = path; current != root && !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current)!)
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }
    private static JsonObject Failure(string error) => Json.Object("success", false, "error", error);
    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel(); await _loop.ConfigureAwait(false); _lifetime.Dispose();
        foreach (var file in _descriptors) try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
