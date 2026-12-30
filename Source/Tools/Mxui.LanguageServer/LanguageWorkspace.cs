using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.LanguageServer;

public sealed partial class LanguageWorkspace
{
    public LanguageWorkspace() { Catalog.MergeSourceProperties(Sources.Model); }
    public object SyncRoot { get; } = new();
    public const int MaximumDocuments = 128;
    public const int MaximumWorkspaceFiles = 4096;
    public Dictionary<string, TextDocument> OpenDocuments { get; } = new(DocumentUris.Instance);
    private readonly Dictionary<string, TextDocument> _files = new(DocumentUris.Instance);
    private readonly List<string> _roots = [];
    private int _indexedCharacters;
    private HashSet<string> _catalogFiles = new(StringComparer.OrdinalIgnoreCase);
    public LanguageCatalog Catalog { get; private set; } = new();
    public SourceNavigation Sources { get; private set; } = new();
    public CSharpModel ProjectModel { get; private set; } = new();
    private readonly HashSet<string> _modelRoots = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _modelFiles = new(StringComparer.OrdinalIgnoreCase);
    private int _modelCharacters;
    internal bool ModelIndexIncomplete { get; private set; }
    private void IndexModels(string uri)
    {
        if (_modelRoots.Count >= 128) { ModelIndexIncomplete=true;return; }
        if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !parsed.IsFile) return;
        var directory = Path.GetDirectoryName(DocumentUris.LocalPath(parsed));
        try
        {
            for (var depth = 0; directory is not null && depth < 16; depth++, directory = Path.GetDirectoryName(directory))
            {
                if (!_roots.Any(root => Inside(root, directory) && !HasLink(root, directory))) break;
                var projects = Directory.EnumerateFiles(directory, "*.csproj").Concat(Directory.EnumerateFiles(directory, "*.shproj")).Take(32).ToArray();
                if (projects.Length == 0) continue;
                if (!_modelRoots.Add(directory)) return;
                var files = new List<KeyValuePair<string, string>>(); var pending = new Stack<string>(); pending.Push(directory); var visited = 0;
                while (pending.TryPop(out var path) && _modelFiles.Count < 1024 && visited++ < 2048)
                {
                    foreach (var file in Directory.EnumerateFiles(path, "*.cs"))
                    {
                        if (_modelFiles.ContainsKey(file))continue;
                        if(_modelFiles.Count>=1024||HasLink(directory,file)||new FileInfo(file).Length>TextDocument.MaximumLength){ModelIndexIncomplete=true;continue;}
                        var source = File.ReadAllText(file); if (_modelCharacters + source.Length > 16 * TextDocument.MaximumLength) {ModelIndexIncomplete=true;continue;}
                        files.Add(new(file, source)); _modelFiles[file] = source.Length; _modelCharacters += source.Length;
                    }
                    foreach (var child in Directory.EnumerateDirectories(path))
                        if (Path.GetFileName(child) is not (".git" or ".vs" or "bin" or "obj" or "node_modules" or "Binary") && !HasLink(directory, child) && !Directory.EnumerateFiles(child,"*.csproj").Any()) pending.Push(child);
                }
                if(pending.Count>0||_modelFiles.Count>=1024||_modelCharacters>=16*TextDocument.MaximumLength)ModelIndexIncomplete=true;
                ProjectModel.SetFiles(files); InvalidateAnalyses();
                foreach (var project in projects)
                {
                    if (new FileInfo(project).Length > TextDocument.MaximumLength) continue;
                    using var reader = System.Xml.XmlReader.Create(project, new System.Xml.XmlReaderSettings
                        { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = TextDocument.MaximumLength });
                    var tree = System.Xml.Linq.XDocument.Load(reader);
                    foreach (var reference in tree.Descendants().Where(e => e.Name.LocalName is "ProjectReference" or "Import").Take(128))
                    {
                        var relative = reference.Attribute(reference.Name.LocalName == "Import" ? "Project" : "Include")?.Value;
                        if (string.IsNullOrWhiteSpace(relative) || relative.Contains("$(", StringComparison.Ordinal)) continue;
                        var target = Path.GetFullPath(Path.Combine(directory, relative.Replace('\\', Path.DirectorySeparatorChar)));
                        if (!File.Exists(target) || !_roots.Any(root => Inside(root, target) && !HasLink(root, target))) continue;
                        IndexModels(new Uri(Path.Combine(Path.GetDirectoryName(target)!, ".mxui-model-input")).AbsoluteUri);
                    }
                }
                return;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Xml.XmlException) { ModelIndexIncomplete=true; }
    }
    public IEnumerable<string> Roots => _roots;
    public string? ConfigurationError { get; private set; }
    public void DiscoverRoot(string uri)
    {
        if (_roots.Count != 0 || !System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !parsed.IsFile) return;
        var directory = Path.GetDirectoryName(DocumentUris.LocalPath(parsed)); string? project = null;
        for (var depth = 0; depth < 16 && directory is not null; depth++, directory = Path.GetDirectoryName(directory))
        {
            try
            {
                if (File.Exists(Path.Combine(directory, ".mxui-language.json")) || Directory.EnumerateFiles(directory, "*.sln*").Any())
                { Initialize([new Uri(directory + Path.DirectorySeparatorChar).AbsoluteUri]); return; }
                if (project is null && Directory.EnumerateFiles(directory, "*.csproj").Any()) project = directory;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        if (project is not null) Initialize([new Uri(project + Path.DirectorySeparatorChar).AbsoluteUri]);
    }
    public void Initialize(IEnumerable<string> roots)
    {
        _scopedModels.Clear();_roots.Clear(); _modelRoots.Clear();ModelIndexIncomplete=false; _modelFiles.Clear(); _modelCharacters = 0; ProjectModel = new();
        foreach (var uri in roots.Take(32))
            if (System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile && Directory.Exists(DocumentUris.LocalPath(parsed)))
                _roots.Add(DocumentUris.LocalPath(parsed));
        ReloadCatalog(); _files.Clear(); _indexedCharacters = 0;
        var count = 0;
        foreach (var root in _roots)
        {
            var pending = new Stack<string>(); pending.Push(root); var directories = 0;
            while (pending.TryPop(out var path) && count < MaximumWorkspaceFiles && directories++ < 8192)
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(path))
                    {
                        if (count >= MaximumWorkspaceFiles) break;
                        if (!IsSource(file)) continue;
                        var uri = new Uri(Path.GetFullPath(file)).AbsoluteUri;
                        UpdateFile(uri); count++;
                    }
                    foreach (var child in Directory.EnumerateDirectories(path))
                        if (Path.GetFileName(child) is not (".git" or ".vs" or "Binary" or "bin" or "obj" or "node_modules" or ".idea") &&
                            (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) pending.Push(child);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }
    public void ReloadCatalog()
    {
        try
        {
            var catalogs = new List<string>();
            var sources = new List<string>();
            foreach (var root in _roots)
            {
                var config = Path.Combine(root, ".mxui-language.json"); if (!File.Exists(config)) continue;
                if (new FileInfo(config).Length > 65536) throw new FormatException(".mxui-language.json exceeds 64 KiB.");
                var data = JsonNode.Parse(File.ReadAllText(config))!.AsObject();
                if (data["version"]?.GetValue<int>() != 1) throw new FormatException("Unsupported language configuration version.");
                foreach (var item in data["catalogs"]?.AsArray() ?? [])
                {
                    if (catalogs.Count >= 64) throw new FormatException("Too many language catalogs (maximum 64).");
                    var file = Path.GetFullPath(Path.Combine(root, item!.GetValue<string>()));
                    if (!Inside(root, file) || HasLink(root, file)) throw new FormatException("Catalogs must stay within their workspace root.");
                    catalogs.Add(file);
                }
                foreach (var item in data["sourceIndexes"]?.AsArray() ?? [])
                {
                    if (sources.Count >= 64) throw new FormatException("Too many source indexes (maximum 64).");
                    var file = Path.GetFullPath(Path.Combine(root, item!.GetValue<string>()));
                    if (!Inside(root, file) || HasLink(root, file)) throw new FormatException("Source indexes must stay within their workspace root.");
                    sources.Add(file);
                }
            }
            _catalogFiles = catalogs.Concat(sources).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var replacement = new LanguageCatalog(catalogs); var navigation = new SourceNavigation(sources, _roots);
            replacement.MergeSourceProperties(navigation.Model);
            _scopedModels.Clear();Catalog = replacement; Sources = navigation; ConfigurationError = null;
            InvalidateAnalyses();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or System.Text.Json.JsonException or InvalidOperationException or ArgumentException)
        { ConfigurationError = error.Message; } // Keep the last complete catalog.
    }
    public void Open(TextDocument document)
    {
        if (OpenDocuments.Count >= MaximumDocuments && !OpenDocuments.ContainsKey(document.Uri)) throw new ArgumentException("Too many open Mxui documents.");
        if (OpenDocuments.Values.Sum(d => d.Text.Length) - (OpenDocuments.GetValueOrDefault(document.Uri)?.Text.Length ?? 0) + document.Text.Length > 16 * TextDocument.MaximumLength)
            throw new ArgumentException("Open documents exceed 16 Mi UTF-16 characters.");
        if (!document.IsShader) IndexModels(document.Uri);
        OpenDocuments[document.Uri] = document;
    }
    public void Change(string uri, int version, JsonArray changes)
    {
        if (!OpenDocuments.TryGetValue(uri, out var previous)) throw new ArgumentException("Document is not open.");
        if (version <= previous.Version) return;
        var next = new TextDocument(previous.Uri, previous.Language, previous.Text, previous.Version);
        next.Change(version, changes); Open(next);
    }
    public bool IsCatalog(string uri) => System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile &&
        (Path.GetFileName(DocumentUris.LocalPath(parsed)) == ".mxui-language.json" || _catalogFiles.Contains(DocumentUris.LocalPath(parsed)));
    public void Close(string uri) { OpenDocuments.Remove(uri); UpdateFile(uri); }
    internal IEnumerable<TextDocument> OpenMarkupDocuments => OpenDocuments.Values.Where(d => !d.IsShader);
    public IEnumerable<TextDocument> Documents() => OpenMarkupDocuments.Concat(_files.Where(p => !OpenDocuments.ContainsKey(p.Key)).Select(p => p.Value));
    public Analysis Analyze(TextDocument document)
    {
        if (document.Analysis is { } current) return current;
        // Finding the project model walks directories and reads the project graph. One analysis
        // describes one snapshot, so do that once rather than for every element.
        CSharpModel? model = null;
        return document.Analysis = Analysis.Parse(document, Catalog, (name, prefixes) => ControlProperties(model ??= ModelFor(document), name, prefixes));
    }
    public void UpdateFile(string uri)
    {
        if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !parsed.IsFile) return;
        var path = DocumentUris.LocalPath(parsed);
        if (_controlReferenceFiles.Contains(path) || Path.GetFileName(path) == "project.assets.json") { _scopedModels.Clear(); InvalidateAnalyses(); }
        if (!_roots.Any(root => Inside(root, path) && !HasLink(root, path))) return;
        if(Path.GetExtension(path).ToLowerInvariant() is ".csproj" or ".shproj" or ".projitems" or ".props" or ".targets")
        {
            _scopedModels.Clear();_modelRoots.Clear();_modelFiles.Clear();_modelCharacters=0;ModelIndexIncomplete=false;ProjectModel=new();
            foreach(var document in OpenMarkupDocuments)IndexModels(document.Uri);
            InvalidateAnalyses(); return;
        }
        if (Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase))
        {
            if (!_modelRoots.Any(root => Inside(root, path))) return;
            try
            {
                string? source = null;
                if (File.Exists(path))
                {
                    if (new FileInfo(path).Length > TextDocument.MaximumLength || _modelFiles.Count >= 1024 && !_modelFiles.ContainsKey(path)) return;
                    source = File.ReadAllText(path);
                }
                var nextSize = _modelCharacters - _modelFiles.GetValueOrDefault(path) + (source?.Length ?? 0);
                if (nextSize > 16 * TextDocument.MaximumLength) return;
                ProjectModel.SetFile(path, source); InvalidateAnalyses(); _modelCharacters = nextSize;
                if (source is null) _modelFiles.Remove(path); else _modelFiles[path] = source.Length;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
            return;
        }
        if (!File.Exists(path)) { if (_files.Remove(uri, out var removed)) _indexedCharacters -= removed.Text.Length; return; }
        if (!IsSource(path) || _files.Count >= MaximumWorkspaceFiles && !_files.ContainsKey(uri)) return;
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 3 * TextDocument.MaximumLength || (info.Attributes & FileAttributes.ReparsePoint) != 0) return;
            var document = new TextDocument(uri, path.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase) ? "mxui-css" : "mxui-xaml", File.ReadAllText(path));
            var nextSize = _indexedCharacters - (_files.GetValueOrDefault(uri)?.Text.Length ?? 0) + document.Text.Length;
            if (nextSize > 32 * TextDocument.MaximumLength) return;
            _files[uri] = document; _indexedCharacters = nextSize;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
    }
    private static bool IsSource(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mxaml" or ".mxcss";
    internal static bool Inside(string root, string file) => Path.GetRelativePath(root, file) is var relative &&
        !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    internal static bool HasLink(string root, string file)
    {
        for (var current = file; current != root && !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current)!)
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }
}
