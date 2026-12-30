using System.Text.Json;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.LanguageServer;

public sealed partial class LanguageServer
{
    public LanguageWorkspace Workspace { get; } = new();
    private readonly LanguageFeatures _features;
    private bool _initialized, _shutdown;
    private readonly SemaphoreSlim _outputGate = new(1, 1);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<JsonObject>> _outbound = new();
    private Stream? _output;
    private RuntimeSourceBridge? _runtimeBridge;
    private bool _navigationRequested, _bridgeAttempted;
    private string _editor = "IDE";
    private int _navigationId;
    public LanguageServer() => _features = new(Workspace);
    public async Task<int> RunAsync(Stream input, Stream output)
    {
        _output = output;
        try
        {
            while (await Protocol.ReadAsync(input) is { } message)
            {
                var method = message["method"]?.GetValue<string>();
                if (method is null && message["id"] is JsonValue responseId && responseId.TryGetValue<string>(out var key) && _outbound.TryRemove(key, out var completion))
                {
                    completion.TrySetResult(message["result"] as JsonObject ?? Json.Object("success", false, "error", message["error"]?["message"]?.GetValue<string>() ?? "IDE rejected source navigation."));
                    continue;
                }
                if (method == "exit") return _shutdown ? 0 : 1;
                var id = message["id"]; var notification = id is null;
                try
                {
                    if (message["jsonrpc"]?.GetValue<string>() != "2.0" || method is null) throw new RpcException(-32600, "Invalid JSON-RPC request.");
                    if (!_initialized && method != "initialize") throw new RpcException(-32002, "Server not initialized.");
                    if (_shutdown && method != "shutdown") throw new RpcException(-32600, "Server is shutting down.");
                    var parameters = message["params"] as JsonObject ?? new JsonObject();
                    if (TryPreviewRequest(method, parameters, id)) continue;
                    var result = Handle(method, parameters);
                    if (!notification) await WriteAsync(output, Json.Object("jsonrpc", "2.0", "id", id!.DeepClone(), "result", result));
                    if (_navigationRequested && !_bridgeAttempted && Workspace.Roots.Any())
                    {
                        _bridgeAttempted = true;
                        try { _runtimeBridge = new RuntimeSourceBridge(Workspace, _editor, RevealAsync); }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                        { await WriteAsync(output, Json.Object("jsonrpc", "2.0", "method", "window/logMessage", "params", Json.Object("type", 2, "message", "Mxui source bridge unavailable: " + error.Message))); }
                    }
                    if (method == "workspace/didChangeWatchedFiles") SchedulePreview();
                    if (method is "textDocument/didOpen" or "textDocument/didChange" or "textDocument/didSave")
                    {
                        var uri = parameters["textDocument"]!["uri"]!.GetValue<string>();
                        if (Workspace.OpenDocuments.TryGetValue(uri, out var document))
                        {
                            if (!document.IsShader && method != "textDocument/didOpen") SchedulePreview();
                            await Publish(output, document);
                        }
                    }
                    else if (method == "textDocument/didClose")
                        await WriteAsync(output, Json.Object("jsonrpc", "2.0", "method", "textDocument/publishDiagnostics", "params", Json.Object("uri", parameters["textDocument"]!["uri"]!.GetValue<string>(), "diagnostics", new JsonArray())));
                    else if (method is "workspace/didChangeWatchedFiles" or "workspace/didChangeConfiguration" or "workspace/didChangeWorkspaceFolders")
                        foreach (var document in Workspace.OpenMarkupDocuments) await Publish(output, document);
                }
                catch (Exception error) when (error is RpcException or ArgumentException or InvalidOperationException or KeyNotFoundException or JsonException or FormatException or NullReferenceException or System.Text.RegularExpressions.RegexMatchTimeoutException or IOException or UnauthorizedAccessException)
                {
                    if (!notification) await WriteAsync(output, Json.Object("jsonrpc", "2.0", "id", id!.DeepClone(), "error", Json.Object("code", error is RpcException rpc ? rpc.Code : -32602, "message", error.Message)));
                    else await WriteAsync(output, Json.Object("jsonrpc", "2.0", "method", "window/logMessage", "params", Json.Object("type", 2, "message", "Mxui: " + error.Message)));
                }
            }
            return 0;
        }
        catch (Exception error) when (error is IOException or JsonException)
        { Console.Error.WriteLine("Mxui language transport: " + error.Message); return 1; }
        finally
        {
            _previewLifetime.Cancel(); if (_preview is not null) await _preview.DisposeAsync();
            foreach (var designer in _designers.Values) await designer.DisposeAsync();
            _designers.Clear();
            if (_runtimeBridge is not null) await _runtimeBridge.DisposeAsync();
            foreach (var pending in _outbound.Values) pending.TrySetCanceled(); _outbound.Clear(); _output = null;
        }
    }
    private async Task WriteAsync(Stream output, JsonObject message)
    { await _outputGate.WaitAsync(); try { await Protocol.WriteAsync(output, message); } finally { _outputGate.Release(); } }
    private Task<JsonObject> RevealAsync(JsonObject location, CancellationToken token) => RequestClientAsync("mxui/revealSource", location, token);
    private async Task<JsonObject> RequestClientAsync(string method, JsonObject location, CancellationToken token)
    {
        var id = "mxui-source-" + Interlocked.Increment(ref _navigationId);
        var pending = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously); _outbound[id] = pending;
        try
        {
            await WriteAsync(_output!, Json.Object("jsonrpc", "2.0", "id", id, "method", method, "params", location.DeepClone()));
            return await pending.Task.WaitAsync(token);
        }
        finally { _outbound.TryRemove(id, out _); }
    }
    private Task Publish(Stream output, TextDocument document) => WriteAsync(output, Json.Object("jsonrpc", "2.0", "method", "textDocument/publishDiagnostics", "params",
        Json.Object("uri", document.Uri, "version", document.Version, "diagnostics", _features.Diagnostics(document))));
    public JsonNode? Handle(string method, JsonObject p)
    { lock (Workspace.SyncRoot) return HandleCore(method, p); }
    private JsonNode? HandleCore(string method, JsonObject p)
    {
        // The client advertises capabilities once for all languages. Shader buffers
        // use TextMate and diagnostics only. Never send them through XAML editing.
        if (method is not ("textDocument/didOpen" or "textDocument/didChange" or "textDocument/didSave" or "textDocument/didClose") &&
            p["textDocument"] is JsonObject descriptor && descriptor["uri"] is JsonValue value &&
            value.TryGetValue<string>(out var targetUri) &&
            Workspace.OpenDocuments.TryGetValue(targetUri, out var target) && target.IsShader)
            return method is "textDocument/documentColor" or "textDocument/colorPresentation" or "mxui/documentColor"
                ? new JsonArray() : null;

        switch (method)
        {
            case "initialize":
                if (_initialized) throw new RpcException(-32600, "Already initialized.");
                Workspace.Initialize((p["workspaceFolders"] as JsonArray)?.Select(f => f!["uri"]!.GetValue<string>()) ??
                    (p["rootUri"] is { } root ? [root.GetValue<string>()] :
                        p["rootPath"] is { } legacy && !string.IsNullOrWhiteSpace(legacy.GetValue<string>()) ? [new Uri(Path.GetFullPath(legacy.GetValue<string>())).AbsoluteUri] : []));
                _initialized = true;
                _previewEnabled = p["initializationOptions"]?["mxuiPreview"]?.GetValue<bool>() == true;
                _navigationRequested = p["initializationOptions"]?["mxuiSourceNavigation"]?.GetValue<bool>() == true;
                _editor = p["initializationOptions"]?["editor"]?.GetValue<string>() ?? "IDE";
                var capabilities = Json.Object(
                    "positionEncoding", "utf-16", "textDocumentSync", Json.Object("openClose", true, "change", 2, "save", Json.Object("includeText", false)),
                    "completionProvider", Json.Object("triggerCharacters", Json.Array(new[] { "<", ":", ".", "{", "-", " ", "=", "\"", "," }.Select(s => Json.Node(s)))),
                    "codeLensProvider", Json.Object("resolveProvider", false), "executeCommandProvider", Json.Object("commands", Json.Array(new[] { Json.Node("mxui.preview.open") })),
                    "renameProvider",Json.Object("prepareProvider",true),"codeActionProvider",Json.Object("codeActionKinds",new JsonArray("quickfix")),
                    "documentFormattingProvider",true,"documentRangeFormattingProvider",true,
                    "hoverProvider", true, "definitionProvider", true, "referencesProvider", true, "documentSymbolProvider", true, "foldingRangeProvider", true,
                    "colorProvider", _editor != "Visual Studio");
                // VS uses the packaged TextMate -> named IDE classification
                // mapping. Generic semantic properties would obscure that map.
                if (_editor != "Visual Studio") capabilities["semanticTokensProvider"] = Json.Object("legend",
                    Json.Object("tokenTypes", Json.Array(Analysis.TokenTypes.Select(s => Json.Node(s))), "tokenModifiers", new JsonArray()), "full", true);
                return Json.Object("serverInfo", Json.Object("name", "Mxui Language Server", "version", "0.1.0"), "capabilities", capabilities);
            case "initialized": case "$/cancelRequest": case "$/setTrace": return null;
            case "shutdown": _shutdown = true; return null;
            case "textDocument/didOpen":
                var item = p["textDocument"]!;
                var uri = item["uri"]!.GetValue<string>();
                var id = item["languageId"]?.GetValue<string>();
                var language = id == "mxui-shader" || uri.EndsWith(".mxshader", StringComparison.OrdinalIgnoreCase) ? "mxui-shader" :
                    id == "mxui-css" || uri.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase) ? "mxui-css" : "mxui-xaml";
                if (language != "mxui-shader") Workspace.DiscoverRoot(uri);
                Workspace.Open(new(uri, language, item["text"]!.GetValue<string>(), item["version"]!.GetValue<int>())); return null;
            case "textDocument/didChange":
                Workspace.Change(p["textDocument"]!["uri"]!.GetValue<string>(), p["textDocument"]!["version"]!.GetValue<int>(), p["contentChanges"]!.AsArray()); return null;
            case "textDocument/didSave": return null;
            case "mxui/designer/context":
                try { return DesignerContext.Create(Workspace, p["uri"]!.GetValue<string>()); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException) { throw new RpcException(-32602, error.Message); }
            case "textDocument/didClose": Workspace.Close(p["textDocument"]!["uri"]!.GetValue<string>()); return null;
            case "workspace/didChangeConfiguration": Workspace.ReloadCatalog(); return null;
            case "workspace/didChangeWatchedFiles":
                foreach (var change in p["changes"]!.AsArray()) Workspace.UpdateFile(change!["uri"]!.GetValue<string>());
                if (p["changes"]!.AsArray().Any(change => Workspace.IsCatalog(change!["uri"]!.GetValue<string>()))) Workspace.ReloadCatalog(); return null;
            case "textDocument/codeLens": return _previewEnabled ? new JsonArray(Json.Object("range", Document(p).Range(0, 0).ToJson(), "command", Json.Object("title", "Open Mxui Preview", "command", "mxui.preview.open", "arguments", new JsonArray(Json.Object("uri", Document(p).Uri))))) : new JsonArray();
            case "textDocument/completion": return _features.Complete(Document(p), Position.Read(p["position"]!), _editor == "Visual Studio");
            case "textDocument/prepareRename": return new LanguageEditing(Workspace).Prepare(Document(p),Position.Read(p["position"]!));
            case "textDocument/rename": return new LanguageEditing(Workspace).Rename(Document(p),Position.Read(p["position"]!),p["newName"]!.GetValue<string>())["edit"]!.DeepClone();
            case "textDocument/codeAction": return new LanguageEditing(Workspace).Actions(Document(p),new(Position.Read(p["range"]!["start"]!),Position.Read(p["range"]!["end"]!)));
            case "mxui/rename":
                var renameDocument=Document(p);var renameSnapshot=new TextDocument(renameDocument.Uri,renameDocument.Language,p["text"]!.GetValue<string>(),renameDocument.Version);
                return new LanguageEditing(Workspace).Rename(renameSnapshot,Position.Read(p["position"]!),p["newName"]!.GetValue<string>());
            case "mxui/codeAction":
                var actionDocument=Document(p);var actionSnapshot=new TextDocument(actionDocument.Uri,actionDocument.Language,p["text"]!.GetValue<string>(),actionDocument.Version);
                return new LanguageEditing(Workspace).Actions(actionSnapshot,new(Position.Read(p["range"]!["start"]!),Position.Read(p["range"]!["end"]!)));
            case "mxui/format":
                var formatDocument=Document(p);return LanguageFormatting.Format(new(formatDocument.Uri,formatDocument.Language,p["text"]!.GetValue<string>(),formatDocument.Version),p["options"]!.AsObject(),p["range"] is null?null:new TextRange(Position.Read(p["range"]!["start"]!),Position.Read(p["range"]!["end"]!)));
            case "textDocument/formatting": return LanguageFormatting.Format(Document(p),p["options"]!.AsObject());
            case "textDocument/rangeFormatting": return LanguageFormatting.Format(Document(p),p["options"]!.AsObject(),new(Position.Read(p["range"]!["start"]!),Position.Read(p["range"]!["end"]!)));
            case "textDocument/hover": return _features.Hover(Document(p), Position.Read(p["position"]!));
            case "textDocument/definition": return _features.Locations(Document(p), Position.Read(p["position"]!), false, true);
            case "mxui/definition":
                // Navigation can overtake the editor's asynchronous didChange.
                // Analyze its captured snapshot without advancing LSP versions.
                var current = Document(p);
                var snapshot = new TextDocument(current.Uri, current.Language, p["text"]!.GetValue<string>(), current.Version);
                return _features.Locations(snapshot, Position.Read(p["position"]!), false, true);
            case "textDocument/references": return _features.Locations(Document(p), Position.Read(p["position"]!), true, p["context"]?["includeDeclaration"]?.GetValue<bool>() ?? false);
            case "textDocument/documentSymbol": return _features.Symbols(Document(p));
            case "textDocument/foldingRange": return _features.Folds(Document(p));
            case "textDocument/semanticTokens/full": return _features.SemanticTokens(Document(p));
            case "textDocument/documentColor": return _features.DocumentColors(Document(p));
            case "textDocument/colorPresentation": return _features.ColorPresentations(Document(p), p);
            case "mxui/documentColor":
                var colorUri = p["textDocument"]!["uri"]!.GetValue<string>();
                return _features.DocumentColors(new TextDocument(colorUri,
                    colorUri.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase) ? "mxui-css" : "mxui-xaml", p["text"]!.GetValue<string>()));
            default:
                if (method.StartsWith("$/", StringComparison.Ordinal)) return null;
                throw new RpcException(-32601, "Method not supported: " + method);
        }
    }
    private TextDocument Document(JsonObject p) => Workspace.OpenDocuments.TryGetValue(p["textDocument"]!["uri"]!.GetValue<string>(), out var document)
        ? document : throw new ArgumentException("Document is not open.");
    private sealed class RpcException(int code, string message) : Exception(message) { public int Code { get; } = code; }
}
