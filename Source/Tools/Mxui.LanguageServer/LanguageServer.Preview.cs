using System.Text.Json.Nodes;
namespace MicroSugar.Mxui.LanguageServer;
public sealed partial class LanguageServer
{
    private PreviewCoordinator? _preview;
    private bool _previewEnabled;
    private JsonObject? _previewSettings;
    private CancellationTokenSource? _previewDebounce;
    private readonly CancellationTokenSource _previewLifetime = new();
    private int _previewRevision;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, CancellationTokenSource> _previewRequests = new();
    private bool TryPreviewRequest(string method, JsonObject parameters, JsonNode? id)
    {
        if (TryEmbeddedDesignerRequest(method, parameters, id)) return true;
        if (method == "$/cancelRequest")
        {
            if (_previewRequests.TryGetValue(parameters["id"]?.ToJsonString() ?? "", out var request)) try { request.Cancel(); } catch (ObjectDisposedException) { }
            return false;
        }
        if (method is not ("mxui/preview" or "mxui/preview/pick" or "mxui/preview/stop" or "workspace/executeCommand")) return false;
        if (method == "workspace/executeCommand")
        {
            if (parameters["command"]?.GetValue<string>() != "mxui.preview.open") return false;
            parameters = parameters["arguments"]?.AsArray().FirstOrDefault()?.DeepClone() as JsonObject ?? new(); parameters["show"] = true; method = "mxui/preview";
        }
        if (id is null) return true;
        var requestId = id.DeepClone(); var key = id.ToJsonString();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_previewLifetime.Token); _previewRequests[key] = cancellation;
        _ = ReplyAsync(); return true;
        async Task ReplyAsync()
        {
            JsonObject result;
            try
            {
                if (!_previewEnabled) throw new InvalidOperationException("Enable the IDE preview integration in this trusted session first.");
                _preview ??= new(Workspace);
                if (method == "mxui/preview/stop")
                { _previewSettings = null; Interlocked.Increment(ref _previewRevision); _previewDebounce?.Cancel(); await _preview.StopAsync(); result = Json.Object("success", true); }
                else if (method == "mxui/preview/pick")
                {
                    if (parameters["revision"]?.GetValue<int>() != _previewRevision) throw new ArgumentException("The preview is stale; wait for the current frame.");
                    var revision = _previewRevision;
                    result = await _preview.PickAsync(parameters, cancellation.Token);
                    if (revision != _previewRevision) result = PreviewCoordinator.Failure("Preview changed while picking.");
                    else if (result["location"] is JsonObject location) await RequestClientAsync("mxui/revealSource", location, cancellation.Token);
                }
                else
                {
                    lock (Workspace.SyncRoot) Workspace.DiscoverRoot(parameters["uri"]!.GetValue<string>());
                    var show = parameters["show"]?.GetValue<bool>() == true;
                    _previewSettings = (JsonObject)parameters.DeepClone(); result = await RenderPreviewAsync(_previewSettings, show, cancellation.Token, open: show);
                }
            }
            catch (Exception error) { result = PreviewCoordinator.Failure(error is OperationCanceledException ? "Preview cancelled." : error.Message); }
            try { if (_output is { } output) await WriteAsync(output, Json.Object("jsonrpc", "2.0", "id", requestId, "result", result)); }
            catch (IOException) { }
            finally { _previewRequests.TryRemove(key, out _); cancellation.Dispose(); }
        }
    }
    private async Task<JsonObject> RenderPreviewAsync(JsonObject settings, bool show, CancellationToken token, bool open = false)
    {
        var revision = Interlocked.Increment(ref _previewRevision);
        var result = await _preview!.RenderAsync(settings, token); result["revision"] = revision;
        if (revision != _previewRevision) return Json.Object("success", false, "superseded", true, "revision", revision, "error", "Preview superseded.");
        result["open"] = open;
        if (show)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(5000);
            await RequestClientAsync("mxui/showPreview", result, timeout.Token);
        }
        return result;
    }
    private void SchedulePreview()
    {
        if (!_previewEnabled || _previewSettings is not { } settings || _preview is null) return;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_previewLifetime.Token);
        var old = Interlocked.Exchange(ref _previewDebounce, cancellation); try { old?.Cancel(); } catch (ObjectDisposedException) { }
        _ = UpdateAsync();
        async Task UpdateAsync()
        {
            try { await Task.Delay(300, cancellation.Token); await RenderPreviewAsync(settings, true, cancellation.Token); }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or TimeoutException) { }
            finally { Interlocked.CompareExchange(ref _previewDebounce, null, cancellation); cancellation.Dispose(); }
        }
    }
}
