using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using MicroSugar.Mxui.Tools.Preview;
namespace MicroSugar.Mxui.LanguageServer;

/// <summary>One owned, bounded preview worker. Language analysis never loads rendering or generated assemblies.</summary>
internal sealed class PreviewCoordinator(LanguageWorkspace workspace) : IAsyncDisposable
{
    private readonly SemaphoreSlim _serial = new(1, 1);
    private Process? _worker;
    private CancellationTokenSource? _current;
    private string? _referenceIdentity;
    // Collectible contexts cannot promise to unload everything generated code touched. Recycle on real
    // growth: a restart costs seconds, one more edit about a megabyte.
    private const long RecycleGrowth = 256L * 1024 * 1024;
    private long? _workerBaseline;
    private static readonly TimeSpan ReplyLimit = TimeSpan.FromSeconds(90);
    // The reply being produced. It outlives a superseded request: the worker keeps its loaded types and
    // compiled state, and the next request reads that reply first so the stream stays aligned.
    private Task<JsonObject?>? _reply;
    private long _replyStarted;
    private bool _rendered;
    private string _stderr = "";
    internal static JsonObject Failure(string message) => Json.Object("success", false, "error", message);
    internal async Task<JsonObject> RenderAsync(JsonObject options, CancellationToken token, JsonObject? designerSnapshot = null)
    {
        var elapsed=Stopwatch.StartNew();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token); request.CancelAfter(ReplyLimit);
        var previous = Interlocked.Exchange(ref _current, request); try { previous?.Cancel(); } catch (ObjectDisposedException) { }
        var entered = false; var exchanging = false;
        try
        {
            await _serial.WaitAsync(request.Token); entered = true; _rendered = false;
            JsonObject snapshot;bool native;string? nativeRoot=null;string? nativeFile=null;Dictionary<string,string>? buffers=null;
            native = designerSnapshot is not null;
            if (designerSnapshot is null) lock(workspace.SyncRoot){var uri=new Uri(options["uri"]!.GetValue<string>());var file=DocumentUris.LocalPath(uri);var source=workspace.OpenDocuments.TryGetValue(uri.AbsoluteUri,out var opened)?opened.Text:File.ReadAllText(file);native=file.EndsWith(".mxaml",StringComparison.OrdinalIgnoreCase)&&DesignDocumentContext.Native(source);
                if(native){nativeFile=Path.GetFullPath(file);nativeRoot=workspace.Roots.Where(r=>Inside(r,nativeFile)).OrderByDescending(r=>r.Length).FirstOrDefault()??throw new ArgumentException("Native preview source must be inside its workspace.");buffers=workspace.OpenMarkupDocuments.Where(d=>new Uri(d.Uri).IsFile).ToDictionary(d=>DocumentUris.LocalPath(new Uri(d.Uri)),d=>d.Text,StringComparer.OrdinalIgnoreCase);}}
            if(native){snapshot=designerSnapshot??await DesignDocumentContext.SnapshotAsync(nativeRoot!,nativeFile!,buffers,request.Token);snapshot["theme"]=options["theme"]?.DeepClone()??JsonValue.Create("light");}
            else {lock(workspace.SyncRoot)snapshot=Snapshot(options);}
            await DrainAsync(request.Token);
            exchanging = true;
            var identity = native + snapshot["root"]!.ToJsonString() + snapshot["references"]!.ToJsonString();
            if (_worker is null || _worker.HasExited || WorkerOutgrown() || identity != _referenceIdentity)
            { StopWorker(); StartWorker(native); _referenceIdentity = identity; }
            var result = await ExchangeAsync(snapshot, request.Token) ?? throw new IOException("Preview worker exited. " + _stderr);
            if(native)result["elapsedMs"]=elapsed.Elapsed.TotalMilliseconds;
            _rendered = result["success"]?.GetValue<bool>() == true;
            result["uri"] = options["uri"]!.DeepClone(); return result;
        }
        catch (OperationCanceledException) { if (entered && ReplyOverdue) StopWorker(); return Failure("Preview superseded, closed or timed out. " + _stderr); }
        // Unfinished markup fails before it reaches the worker, which then has nothing to recover from.
        catch (Exception error) { if (exchanging) StopWorker(); return Failure(error.Message); }
        finally { Interlocked.CompareExchange(ref _current, null, request); if (entered) _serial.Release(); }
    }
    internal async Task<JsonObject> PickAsync(JsonObject options, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(3000);
        await _serial.WaitAsync(timeout.Token);
        try
        {
            await DrainAsync(timeout.Token);
            if (!_rendered || _worker is null || _worker.HasExited) return Failure("No current successful preview.");
            return await ExchangeAsync(Json.Object("method", "pick", "x", options["x"]!.DeepClone(), "y", options["y"]!.DeepClone()), timeout.Token) ?? Failure("Preview worker exited.");
        }
        catch (OperationCanceledException) { if (ReplyOverdue) StopWorker(); return Failure("Preview is still rendering."); }
        catch (Exception error) { StopWorker(); return Failure(error.Message); }
        finally { _serial.Release(); }
    }
    private bool WorkerOutgrown()
    {
        _worker!.Refresh(); var size = _worker.WorkingSet64;
        return size - (_workerBaseline ??= size) > RecycleGrowth; // The first check follows the first frame.
    }
    private bool ReplyOverdue => _reply is not null && Stopwatch.GetElapsedTime(_replyStarted) >= ReplyLimit;
    private async Task<JsonObject?> ExchangeAsync(JsonObject message, CancellationToken token)
    {
        _replyStarted = Stopwatch.GetTimestamp(); var reply = _reply = Send(_worker!, message);
        var result = await reply.WaitAsync(token); _reply = null; return result;

        // A frame is written and read whole. Abandoning one halfway would corrupt every later frame.
        static async Task<JsonObject?> Send(Process worker, JsonObject message)
        {
            await PreviewWire.WriteAsync(worker.StandardInput.BaseStream, message);
            return await PreviewWire.ReadAsync(worker.StandardOutput.BaseStream);
        }
    }
    private async Task DrainAsync(CancellationToken token)
    {
        if (_reply is not { } pending) return;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        var remaining = ReplyLimit - Stopwatch.GetElapsedTime(_replyStarted); limit.CancelAfter(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
        try { await pending.WaitAsync(limit.Token); _reply = null; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { StopWorker(); } // Never answered: start a new worker.
        catch (Exception error) when (error is not OperationCanceledException) { StopWorker(); }
    }
    private JsonObject Snapshot(JsonObject options)
    {
        var uri = new Uri(options["uri"]!.GetValue<string>()); if (!uri.IsFile) throw new ArgumentException("Save the preview document inside the workspace first.");
        var path = DocumentUris.LocalPath(uri); var root = workspace.Roots.Where(r => Inside(r, path)).OrderByDescending(r => r.Length).FirstOrDefault() ?? throw new ArgumentException("Preview source must be inside the workspace.");
        if (Path.GetExtension(path).ToLowerInvariant() is not (".mxaml" or ".mxcss")) throw new ArgumentException("Preview accepts .mxaml / .mxcss.");
        var files = new JsonObject(); var pending = new Queue<string>(); pending.Enqueue(path); var characters = 0;
        string Read(string file)
        {
            if (!Inside(root, file) || Linked(root, file)) throw new ArgumentException("Preview input escapes the workspace or uses a link.");
            var uri = new Uri(file).AbsoluteUri;
            if (workspace.OpenDocuments.TryGetValue(uri, out var document)) return document.Text;
            if (!File.Exists(file) || new FileInfo(file).Length > 3 * TextDocument.MaximumLength) throw new ArgumentException("Preview input is missing or exceeds budget: " + file);
            var text = File.ReadAllText(file); if (text.Length > TextDocument.MaximumLength) throw new ArgumentException("Preview input exceeds 1 Mi UTF16 characters."); return text;
        }
        while (pending.TryDequeue(out var file))
        {
            var relative = Path.GetRelativePath(root, file); if (files.ContainsKey(relative)) continue;
            var text = Read(file); characters += text.Length;
            if (files.Count >= 64 || characters > 3 * TextDocument.MaximumLength) throw new ArgumentException("Preview include graph exceeds 64 files / 3 Mi UTF16 characters.");
            files[relative] = text;
            if (!file.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase)) continue;
            var companion = Path.ChangeExtension(file, ".mxcss");
            if (File.Exists(companion) || workspace.OpenDocuments.ContainsKey(new Uri(companion).AbsoluteUri)) pending.Enqueue(companion);
            try
            {
                using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                var document = XDocument.Load(reader);
                foreach (var source in document.Descendants().Attributes("Source").Select(a => a.Value).Where(s => s.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase) || s.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase)))
                {
                    if (Uri.TryCreate(source, UriKind.Absolute, out _)) throw new ArgumentException("Preview includes must be workspace-relative files.");
                    pending.Enqueue(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, source)));
                }
            }
            catch (XmlException) { } // The build compiler returns the precise source diagnostic.
        }
        var references = new JsonArray(); var config = Path.Combine(root, ".mxui-language.json");
        if (File.Exists(config))
        {
            if (Linked(root, config)) throw new ArgumentException("Preview configuration must not use a link.");
            if (new FileInfo(config).Length > 65536) throw new ArgumentException("Language configuration exceeds budget.");
            var names = JsonNode.Parse(File.ReadAllText(config))?["preview"]?["references"] as JsonArray ?? [];
            if (names.Count > 32) throw new ArgumentException("At most 32 explicit preview assemblies.");
            foreach (var item in names)
            {
                var reference = Path.GetFullPath(Path.Combine(root, item!.GetValue<string>()));
                if (!Inside(root, reference) || Linked(root, reference) || !File.Exists(reference) || !reference.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Preview references must be workspace DLLs.");
                references.Add(reference);
            }
        }
        return Json.Object("root", root, "entry", Path.GetRelativePath(root, path), "files", files, "references", references,
            "width", options["width"]?.DeepClone() ?? Json.Node(800), "height", options["height"]?.DeepClone() ?? Json.Node(600),
            "scale", options["scale"]?.DeepClone() ?? Json.Node(1), "theme", options["theme"]?.DeepClone() ?? Json.Node("light"));
    }
    private void StartWorker(bool native)
    {
        var worker = native ? DesignerHostPaths.Resolve(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../designer"))) : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../preview/Mxui.Preview.dll"));
        if (!File.Exists(worker)) throw new FileNotFoundException("Preview worker is missing. Build the IDE extension with its preview host.", worker);
        _stderr = "";
        var managed=worker.EndsWith(".dll",StringComparison.OrdinalIgnoreCase);
        var info = new ProcessStartInfo(managed?"dotnet":worker) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(worker)! };
        if(managed)info.ArgumentList.Add(worker); info.ArgumentList.Add(native ? "--preview-stdio" : "--stdio");
        var process = new Process { StartInfo = info };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) { var text = _stderr + e.Data + "\n"; _stderr = text.Length > 8192 ? text[^8192..] : text; } };
        if (!process.Start()) { process.Dispose(); throw new IOException("Could not start preview worker."); }
        process.BeginErrorReadLine(); _worker = process;
    }
    private void StopWorker()
    {
        _ = _reply?.ContinueWith(static reply => reply.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        _reply = null; _workerBaseline = null; var process = _worker; _worker = null; if (process is null) return;
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } finally { process.Dispose(); }
    }
    internal async Task StopAsync()
    {
        var current = Interlocked.Exchange(ref _current, null); try { current?.Cancel(); } catch (ObjectDisposedException) { }
        await _serial.WaitAsync(); try { StopWorker(); } finally { _serial.Release(); }
    }
    public async ValueTask DisposeAsync() => await StopAsync();
    private static bool Inside(string root, string path) => Path.GetRelativePath(root, path) is var r && !Path.IsPathRooted(r) && r != ".." && !r.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    private static bool Linked(string root, string path)
    {
        for (var current = path; !string.Equals(current, root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current)!)
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }
}
