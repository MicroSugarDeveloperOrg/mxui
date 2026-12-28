namespace MicroSugar.Mxui.LanguageServer;

public sealed partial class LanguageWorkspace
{
    private readonly HashSet<string> _controlReferenceFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(CSharpModel Model, string Type, string? Alias, bool Complete), LanguageControlProperties> _controlContracts = new();
    private IEnumerable<string> ControlReferencePaths(ProjectScope scope, CSharpModel model)
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in scope.Projects)
        {
            try
            {
                var directory = Path.GetDirectoryName(project)!;
                using var reader = System.Xml.XmlReader.Create(project, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = TextDocument.MaximumLength });
                var xml = System.Xml.Linq.XDocument.Load(reader);
                foreach (var hint in xml.Descendants().Where(node => node.Name.LocalName == "HintPath").Select(node => node.Value))
                    if (!hint.Contains("$(", StringComparison.Ordinal)) candidates.Add(Path.GetFullPath(Path.Combine(directory, hint.Replace('\\', Path.DirectorySeparatorChar))));
                var assets = Path.Combine(directory, "obj", "project.assets.json");
                if (!File.Exists(assets) || new FileInfo(assets).Length > 8 * 1024 * 1024) continue;
                using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(assets)); var root = json.RootElement;
                if (!root.TryGetProperty("targets", out var targets) || !root.TryGetProperty("libraries", out var libraries) || !root.TryGetProperty("packageFolders", out var folders)) continue;
                foreach (var target in targets.EnumerateObject()) foreach (var package in target.Value.EnumerateObject())
                    if (package.Value.TryGetProperty("compile", out var compile) && libraries.TryGetProperty(package.Name, out var library) && library.TryGetProperty("path", out var relative))
                        foreach (var file in compile.EnumerateObject().Where(file => file.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                            foreach (var folder in folders.EnumerateObject()) candidates.Add(Path.GetFullPath(Path.Combine(folder.Name, relative.GetString()!, file.Name)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException or System.Text.Json.JsonException or ArgumentException) { model.ReferenceContextComplete = false; }
        }
        long total = 0; var count = 0;
        foreach (var file in candidates.OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(file)) continue; var length = new FileInfo(file).Length;
            if (length > 32 * 1024 * 1024 || total + length > 128 * 1024 * 1024 || count == 128) { model.ReferenceContextComplete = false; continue; }
            total += length; count++; _controlReferenceFiles.Add(file); yield return file;
        }
    }
    internal IEnumerable<string> ControlNamespaces(TextDocument document, string uri) => ControlNamespaces(ModelFor(document), uri);
    private IEnumerable<string> ControlNamespaces(CSharpModel model, string uri)
    {
        if (uri.StartsWith("using:", StringComparison.Ordinal)) return [uri[6..]];
        if (uri.StartsWith("clr-namespace:", StringComparison.Ordinal)) return [uri[14..].Split(';')[0]];
        return Catalog.Namespaces.GetValueOrDefault(uri, []).Concat(model.XmlNamespaces().Where(mapping => mapping.Xml == uri).Select(mapping => mapping.Clr)).Distinct(StringComparer.Ordinal);
    }
    internal string? ResolveControl(TextDocument document, string name, IReadOnlyDictionary<string, string> prefixes) => ResolveControl(ModelFor(document), name, prefixes);
    private string? ResolveControl(CSharpModel model, string name, IReadOnlyDictionary<string, string> prefixes)
    {
        if (Catalog.Resolve(name, prefixes) is { } catalogued) return catalogued.ClrName.Replace("global::", "", StringComparison.Ordinal);
        var split = name.IndexOf(':'); var prefix = split < 0 ? "" : name[..split]; var local = name[(split + 1)..];
        if (prefixes.TryGetValue(prefix, out var uri))
        {
            var namespaces = ControlNamespaces(model, uri);
            foreach (var ns in namespaces) if ((model.Resolve(ns + "." + local) ?? Sources.Model.Resolve(ns + "." + local)) is { } found) return found;
            return null; // Never resolve a different project/namespace merely by its short name.
        }
        return model.Resolve(name) ?? Sources.Model.Resolve(name);
    }
    private IEnumerable<string> ControlTypes(CSharpModel model, string type)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal); var pending = new Queue<string>(); pending.Enqueue(type);
        while (pending.TryDequeue(out var current) && seen.Count < 64)
        {
            if (!seen.Add(current)) continue;
            yield return current;
            foreach (var declaration in new[] { model.DeclaredType(current), Sources.Model.DeclaredType(current) }.OfType<CSharpModel.Symbol>())
                foreach (var parent in declaration.Bases)
                    if ((model.Resolve(parent, current) ?? Sources.Model.Resolve(parent, current)) is { } resolved) pending.Enqueue(resolved);
        }
    }
    internal IEnumerable<CSharpModel.Symbol> ControlMembers(TextDocument document, string type) => ControlMembers(ModelFor(document), type);
    private IEnumerable<CSharpModel.Symbol> ControlMembers(CSharpModel model, string type)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var current in ControlTypes(model, type))
            foreach (var member in model.Members(current).Concat(Sources.Model.Members(current)))
                if (names.Add(member.Id.Split('.').Last() + "/" + member.IndexType)) yield return member;
    }
    internal LanguageType? CataloguedControl(TextDocument document, string type)
    {
        foreach (var current in ControlTypes(ModelFor(document), type))
            if (Catalog.Types.Values.FirstOrDefault(known => known.Properties.Count > 0 && known.ClrName.Replace("global::", "", StringComparison.Ordinal) == current) is { } found) return found;
        return null;
    }
    private LanguageControlProperties? ControlProperties(CSharpModel model, string name, IReadOnlyDictionary<string, string> prefixes)
    {
        var known = Catalog.Resolve(name, prefixes);
        var resolved = ResolveControl(model, name, prefixes);
        if (resolved is null) return known is null ? null : new(known.Properties, !ModelIndexIncomplete && model.ReferenceContextComplete);
        var key = (model, resolved, known?.Name, !ModelIndexIncomplete && model.ReferenceContextComplete);
        if (_controlContracts.TryGetValue(key, out var cached)) return cached;
        var members = ControlMembers(model, resolved).Where(member => member.Kind == "property" && member.IndexType is null).Select(member => member.Id.Split('.').Last());
        var contract = new LanguageControlProperties((known?.Properties ?? new HashSet<string>()).Concat(members).ToHashSet(StringComparer.Ordinal), key.Item4);
        if (_controlContracts.Count >= 4096) _controlContracts.Clear();
        _controlContracts[key] = contract; return contract;
    }
    private void InvalidateAnalyses() { _controlContracts.Clear(); foreach (var document in Documents()) document.Analysis = null; }
}
