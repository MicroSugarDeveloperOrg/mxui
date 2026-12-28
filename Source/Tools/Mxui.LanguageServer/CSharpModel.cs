using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MicroSugar.Mxui.LanguageServer;

/// <summary>Bounded syntax-only IntelliSense input; never loads user assemblies.</summary>
public sealed partial class CSharpModel
{
    public sealed record Symbol(string Id, string Kind, string? Type, string[] Bases) { public string? IndexType {get;init;} }
    private readonly Dictionary<string, JsonObject> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Symbol> _symbols = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, Symbol>> _members = new(StringComparer.Ordinal);
    // Qualified identities by last name segment. Base lists name most types without their namespace.
    private readonly Dictionary<string, HashSet<string>> _typesByName = new(StringComparer.Ordinal);
    public IEnumerable<Symbol> Symbols => _symbols.Values;
    internal Symbol? DeclaredType(string identity) => _symbols.TryGetValue(identity, out var symbol) && symbol.Kind == "type" ? symbol : null;
    internal int Generation {get;private set;}
    public JsonArray Find(string identity)
    {
        var locations = new JsonArray();
        foreach (var (file, declarations) in _files)
            if (declarations[identity] is JsonArray items)
                foreach (var item in items)
                    locations.Add(Json.Object("uri", new Uri(Path.GetFullPath(file)).AbsoluteUri, "range", item!["range"]!.DeepClone()));
        return locations;
    }
    public void Add(string id, JsonObject declaration)
    {
        var kind = declaration["kind"]?.GetValue<string>() ?? "";
        var bases = (declaration["bases"] as JsonArray ?? []).Select(v => v!.GetValue<string>()).ToArray();
        if (_symbols.TryGetValue(id, out var old)) bases = old.Bases.Concat(bases).Distinct().ToArray();
        var symbol = new Symbol(id, kind, declaration["resultType"]?.GetValue<string>(), bases);
        _symbols[id] = symbol;
        var dot = id.LastIndexOf('.');
        if (kind == "type" && dot >= 0)
        {
            var name = id[(dot + 1)..]; if (!_typesByName.TryGetValue(name, out var types)) _typesByName[name] = types = new(StringComparer.Ordinal);
            types.Add(id);
        }
        if (kind != "type" && dot > 0)
        {
            var owner = id[..dot]; if (!_members.TryGetValue(owner, out var members)) _members[owner] = members = new(StringComparer.Ordinal);
            members[id[(dot + 1)..]] = symbol;
        }
    }
    public void SetFile(string path, string? source)
    {
        if (source is null) { _files.Remove(path); _sourceTexts.Remove(path); } else { _files[path] = Read(source); _sourceTexts[path]=source; }
        Rebuild();
    }
    public void SetFiles(IEnumerable<KeyValuePair<string, string>> files)
    {
        foreach (var file in files) { _files[file.Key] = Read(file.Value);_sourceTexts[file.Key]=file.Value; }
        Rebuild();
    }
    private void Rebuild()
    {
        Generation++;_symbols.Clear(); _members.Clear();_typesByName.Clear();_compilation=null;_semanticTypes.Clear();
        foreach (var file in _files.Values) foreach (var item in file) foreach (var declaration in item.Value!.AsArray()) Add(item.Key, declaration!.AsObject());
    }
    public string? Resolve(string name, string? owner = null)
    {
        name = NormalizeType(name);
        if(SemanticType(name) is { } semantic)return Remember(semantic);
        var generic = name.IndexOf('<'); if (generic >= 0) name = name[..generic];
        if (_symbols.TryGetValue(name, out var exact) && exact.Kind == "type") return name;
        var dot = owner?.LastIndexOf('.') ?? -1;
        if (dot >= 0 && _symbols.TryGetValue(owner![..dot] + "." + name, out var scoped) && scoped.Kind == "type") return scoped.Id;
        if (!_typesByName.TryGetValue(name[(name.LastIndexOf('.') + 1)..], out var candidates)) return null;
        // A later declaration may have replaced the type with another kind of symbol.
        return candidates.Where(id => id.EndsWith("." + name, StringComparison.Ordinal) && _symbols[id].Kind == "type").Take(2).ToArray() is { Length: 1 } found ? found[0] : null;
    }
    public IEnumerable<Symbol> Members(string type)
    {
        if(SemanticType(type) is { } semantic){foreach(var member in SemanticMembers(semantic))yield return member;yield break;}
        var visited = new HashSet<string>(StringComparer.Ordinal); var names = new HashSet<string>(StringComparer.Ordinal); var pending = new Queue<string>(); pending.Enqueue(type);
        while (pending.TryDequeue(out var current) && visited.Count < 64)
        {
            if (!visited.Add(current)) continue;
            foreach (var member in _members.TryGetValue(current, out var members) ? members.Values : Enumerable.Empty<Symbol>())
                if (names.Add(member.Id[(current.Length + 1)..])) yield return member;
            if (_symbols.TryGetValue(current, out var declaration)) foreach (var parent in declaration.Bases)
                if (Resolve(parent, current) is { } resolved) pending.Enqueue(resolved);
        }
    }
    public static JsonObject Read(string source)
    {
        var symbols = new JsonObject();
        var root = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();
        foreach (var type in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
        {

            var ns = string.Join('.', type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()));
            var name = string.Join('.', type.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.ValueText).Append(type.Identifier.ValueText));
            var identity = ns.Length == 0 ? name : ns + "." + name;
            Add(identity, "type", type.Identifier, null, type.BaseList?.Types.Select(t => t.Type.ToString()).ToArray());
            if (type is EnumDeclarationSyntax enumeration)
                foreach (var member in enumeration.Members) Add(identity + "." + member.Identifier.ValueText, "enumMember", member.Identifier, identity);
            if (type is not TypeDeclarationSyntax declaration) continue;
            if (declaration is RecordDeclarationSyntax { ParameterList: { } parameters })
                foreach (var parameter in parameters.Parameters.Where(p => p.Type is not null)) Add(identity + "." + parameter.Identifier.ValueText, "property", parameter.Identifier, parameter.Type!.ToString());
            foreach (var member in declaration.Members)
            {
                if (declaration is not InterfaceDeclarationSyntax && !member.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword))) continue;
                if (member is PropertyDeclarationSyntax property) Add(identity + "." + property.Identifier.ValueText, "property", property.Identifier, property.Type.ToString());
                else if(member is IndexerDeclarationSyntax indexer)Add(identity+".Item","property",indexer.ThisKeyword,indexer.Type.ToString());
                else if (member is FieldDeclarationSyntax field) foreach (var variable in field.Declaration.Variables) Add(identity + "." + variable.Identifier.ValueText, "field", variable.Identifier, field.Declaration.Type.ToString());
                else if (member is MethodDeclarationSyntax method) Add(identity + "." + method.Identifier.ValueText, "method", method.Identifier, method.ReturnType.ToString());
            }
            void Add(string id, string kind, SyntaxToken token, string? resultType, string[]? bases = null)
            {
                var span = token.GetLocation().GetLineSpan();
                var item = Json.Object("kind", kind, "resultType", resultType, "range", new TextRange(new(span.StartLinePosition.Line, span.StartLinePosition.Character), new(span.EndLinePosition.Line, span.EndLinePosition.Character)).ToJson());
                if (bases is { Length: > 0 }) item["bases"] = Json.Array(bases.Select(b => Json.Node(b)));
                if (symbols[id] is not JsonArray list) symbols[id] = list = new JsonArray(); list.Add(item);
            }
        }
        return symbols;
    }
}
