using System.Text.Json.Nodes;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.LanguageServer;

public sealed partial class LanguageFeatures(LanguageWorkspace workspace)
{
    private CSharpModel? _activeModel;
    private TextDocument? _activeDocument;
    private CSharpModel Model=>_activeModel??workspace.ProjectModel;
    private void Context(TextDocument document){_activeDocument=document;_activeModel=workspace.ModelFor(document);}
    private IEnumerable<TextDocument> ScopedDocuments(TextDocument document)
    {var scope=workspace.Scope(document);return workspace.Documents().Where(d=>DocumentUris.Instance.Equals(d.Uri, document.Uri)||scope.Error is null&&scope.ContainsPath(d.Uri));}
    private static readonly string[] Structural = ["Binding", "MultiBinding", "ResourceDictionary", "Styles", "Style", "ControlTheme", "ControlTemplate", "DataTemplate", "TreeDataTemplate", "ItemsPanelTemplate", "Setter", "StyleInclude", "ResourceInclude", "SolidColorBrush", "Color", "String", "Double"];
    private static readonly string[] Markups = ["Binding", "DynamicResource", "StaticResource", "TemplateBinding", "RelativeSource", "x:Type", "x:Static", "x:Null", "OnPlatform", "OnIdiom", "OnInteraction", "OnWidth"];
    public JsonObject Complete(TextDocument document, Position position, bool visualStudio = false)
    {
        Context(document);var offset = document.Offset(position); var text = document.Text; var start = offset;
        while (start > 0 && Analysis.NameChar(text[start - 1])) start--;
        var prefix = text[start..offset]; var analysis = workspace.Analyze(document); var catalog = workspace.Catalog;
        var values = new Dictionary<string, (int Kind, string Detail, string Insert, bool Secondary)>(StringComparer.Ordinal);
        void Add(string label, int kind, string detail, string? insert = null, bool secondary = false) => values.TryAdd(label, (kind, detail, insert ?? label, secondary));
        void AddTypes(ElementContext? context)
        {
            foreach (var type in catalog.Types.Where(t => !t.Key.StartsWith('{')))
            {
                if (context is null || context.Prefixes.Count == 0) Add(type.Key, 7, type.Value.ClrName);
                else foreach (var ns in context.Prefixes)
                {
                    var qualified = ns.Key.Length == 0 ? type.Key : ns.Key + ":" + type.Key;
                    if (catalog.Resolve(qualified, context.Prefixes)?.ClrName == type.Value.ClrName) Add(qualified, 7, type.Value.ClrName);
                }
            }
            if (context is not null)
                foreach (var mapping in context.Prefixes)
                {
                    var namespaces = workspace.ControlNamespaces(document, mapping.Value);
                    foreach (var ns in namespaces)
                        foreach (var source in Model.Symbols.Concat(workspace.Sources.Model.Symbols).Concat(Model.NamespaceTypes(ns)).Where(symbol => symbol.Kind == "type" && symbol.Id.LastIndexOf('.') is var dot && dot >= 0 && symbol.Id[..dot] == ns))
                            Add((mapping.Key.Length == 0 ? "" : mapping.Key + ":") + source.Id.Split('.').Last(), 7, source.Id);
                }
        }
        var token = analysis.Tokens.LastOrDefault(t => t.Start < offset && offset <= t.Start + t.Length);
        if (token?.Kind == "comment") return Json.Object("isIncomplete", false, "items", new JsonArray());
        var before = text[..offset];
        if (document.Language == "mxui-css")
        {
            var resourceCall = before.LastIndexOf("resource(", StringComparison.Ordinal);
            var lastBrace = before.LastIndexOf('{'); var lastClose = before.LastIndexOf('}');
            var boundary = Math.Max(lastBrace, before.LastIndexOf(';'));
            if (resourceCall > before.LastIndexOf(')'))
                foreach (var symbol in Declarations("resource")) Add(symbol.Name, 6, "Resource key");
            else if (prefix.StartsWith("--", StringComparison.Ordinal))
                foreach (var symbol in Declarations("variable")) Add(symbol.Name, 6, "CSS variable");
            else if (lastBrace > lastClose && before.LastIndexOf(':') > boundary)
            {
                foreach (var word in new[] { "var", "resource", "rgb", "rgba", "thickness", "font-family", "true", "false", "null", "auto", "stretch", "center", "start", "end", "normal", "bold", "transparent" }) Add(word, 12, "Mxui CSS value");
            }
            else if (lastBrace > lastClose)
            {
                foreach (var property in catalog.Properties) Add(property.Key, 10, property.Value, property.Key + ": ");
                foreach (var owner in CssOwners(document, analysis, offset))
                    foreach (var member in workspace.ControlMembers(document, owner).Where(member => member.Kind == "property" && member.IndexType is null))
                    {
                        var name = LanguageCatalog.PropertyAlias(member.Id.Split('.').Last());
                        Add(name, 10, member.Type ?? "Property", name + ": ");
                    }
            }
            else
                foreach (var type in catalog.Types.Where(t => !t.Key.StartsWith('{'))) Add(type.Key, 7, type.Value.ClrName);
        }
        else
        {
            var element = analysis.Elements.LastOrDefault(e => e.Start <= offset && offset <= e.End);
            if (token?.Kind == "string" && IsAfterBindingOption(element, text, token.Start, offset)) token = null;
            var brace = before.LastIndexOf('{'); var quote = Math.Max(before.LastIndexOf('"'), before.LastIndexOf('\''));
            var markupText = brace >= 0 ? before[brace..] : "";
            if (brace >= 0 && brace > before.LastIndexOf('}') && (token?.Kind == "string" || brace > quote))
            {
                if (markupText.StartsWith("{DynamicResource ", StringComparison.Ordinal) || markupText.StartsWith("{StaticResource ", StringComparison.Ordinal))
                    foreach (var symbol in Declarations("resource")) Add(symbol.Name, 6, "Resource key");
                else if (markupText.StartsWith("{TemplateBinding ", StringComparison.Ordinal))
                    foreach (var property in catalog.Properties.Where(p => !p.Key.Contains('-'))) Add(property.Key, 10, property.Value);
                else if (markupText.StartsWith("{x:Type ", StringComparison.Ordinal)) AddTypes(element);
                else if (markupText.Contains("ElementName=", StringComparison.Ordinal))
                    foreach (var symbol in analysis.Declarations.Where(s => s.Kind == "element")) Add(symbol.Name, 6, "Named element");
                else foreach (var word in Markups) Add(word, 14, "Mxui markup extension");
            }
            else if (token?.Kind == "string")
            {
                var attribute = analysis.Tokens.LastOrDefault(t => t.Start < token.Start && t.Kind is "property" or "namespace");
                if (attribute?.Text == "Property")
                    foreach (var property in catalog.Properties.Where(p => !p.Key.Contains('-'))) Add(property.Key, 10, property.Value);
                else if (attribute?.Text.StartsWith("xmlns", StringComparison.Ordinal) == true)
                {
                    start = token.Start + 1; prefix = text[start..offset];
                    foreach (var uri in catalog.Namespaces.Keys.Concat(new[] { "http://www.microsugar.com/mxui", "urn:mxui:drawing", "urn:mxui:native", "urn:mxui:drawing-resources", "http://schemas.microsoft.com/winfx/2006/xaml" })) Add(uri, 9, "XML namespace");
                }
                else if (IsColorProperty(attribute?.Text == "Value" && element?.Name.Split(':').Last() == "Setter"
                    ? element.Values.GetValueOrDefault("Property", "") : attribute?.Text ?? ""))
                    foreach (var name in DrawingColorLiteral.Names) Add(name, 16, "Mxui color");
                else foreach (var word in new[] { "True", "False", "Auto", "Stretch", "Center", "Left", "Right", "Top", "Bottom", "Wrap", "NoWrap", "Start", "End", "Horizontal", "Vertical", "Transparent" }) Add(word, 12, "Property value");
            }
            else
            {
                var tagStart = before.LastIndexOf('<'); var afterTag = tagStart >= 0 ? before[(tagStart + 1)..].TrimStart('/') : "";
                var typePosition = tagStart >= 0 && tagStart > before.LastIndexOf('>') && !afterTag.Any(char.IsWhiteSpace);
                if (typePosition)
                {
                    AddTypes(element);
                    foreach (var structural in Structural) Add(structural, 7, "Mxui markup structure");
                }
                else if (element is not null && element.Name.Split(':').Last() is "Binding" or "MultiBinding")
                {
                    void Option(string name)
                    {
                        if (!element.Attributes.Contains(name) || name == prefix)
                            Add(name, 10, "Binding option", name + "=\"\"");
                    }
                    foreach (var name in new[] { "Mode", "Converter", "ConverterParameter", "StringFormat", "FallbackValue", "TargetNullValue" })
                        Option(name);
                    if (element.Name.Split(':').Last() == "Binding")
                        foreach (var name in new[] { "Path", "ElementName", "Source", "RelativeSource", "UpdateSourceTrigger" })
                            Option(name);
                }
                else
                {
                    var type = element is null ? null : catalog.Resolve(element.Name, element.Prefixes);
                    var resolved = element is null ? null : workspace.ResolveControl(document, element.Name, element.Prefixes);
                    var inherited = type ?? (resolved is null ? null : workspace.CataloguedControl(document, resolved));
                    // A source control has its own inherited contract. Falling back to
                    // every framework property can fill the response before its own members.
                    if (element is not null && resolved is not null)
                        foreach (var member in workspace.ControlMembers(document, resolved).Where(member => member.Kind == "property" && member.IndexType is null))
                        {
                            var name = member.Id.Split('.').Last();
                            if (!element.Attributes.Contains(name) || name == prefix) Add(name, 10, member.Type ?? "Property", name + "=\"\"");
                        }
                    foreach (var name in (inherited is not null || resolved is null ? catalog.Attributes(inherited) : [])
                        .Concat(inherited?.CollectionMembers?.Keys ?? []))
                        if (element?.Attributes.Contains(name) != true || name == prefix) Add(name, 10, catalog.Properties.GetValueOrDefault(name, "Object"), name + "=\"\"");
                    foreach (var name in new[] { "x:Name", "x:Key", "x:Class", "xmlns", "xmlns:x" }) Add(name, 10, "XAML directive", name + "=\"\"");
                    foreach (var name in (catalog.Metadata["attachedProperties"] as JsonObject ?? []).Select(p => p.Key)) Add(name, 10, "Attached property", name + "=\"\"", secondary: true);
                }
            }
        }
        if (SmartCompletions(document, analysis, offset, out var smartStart) is { } smart)
        {
            values.Clear(); start = smartStart; prefix = text[start..offset];
            foreach (var item in smart) Add(item.Label, item.Kind, item.Detail);
        }
        var replacementEnd = offset;
        while (replacementEnd < text.Length && Analysis.NameChar(text[replacementEnd])) replacementEnd++;
        var matching = values.Where(v => v.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(v => v.Value.Secondary).ThenBy(v => v.Key, StringComparer.Ordinal).Take(301).ToArray();
        var items = matching.Take(300).Select(v =>
            {
                var item = Json.Object("label", v.Key, "kind", v.Value.Kind, "detail", v.Value.Detail,
                    "textEdit", Json.Object("range", document.Range(start, replacementEnd - start).ToJson(), "newText", v.Value.Insert));
                // VS otherwise lets Return insert a newline after accepting the
                // item. This is a VS protocol extension, not a global key hook.
                if (visualStudio) item["_vs_commitCharacters"] = Json.Array(new[] { "\r", "\n", "\t" }
                    .Select(c => (JsonNode)Json.Object("_vs_character", c, "_vs_insert", false)));
                return (JsonNode)item;
            });
        return Json.Object("isIncomplete", matching.Length > 300, "items", Json.Array(items));
    }
    private IEnumerable<Declaration> Declarations(string kind) => (_activeDocument is null ? workspace.Documents() : ScopedDocuments(_activeDocument)).SelectMany(d => workspace.Analyze(d).Declarations).Where(d => d.Kind == kind).DistinctBy(d => d.Name);
    public JsonNode? Hover(TextDocument document, Position position)
    {
        Context(document);var offset = document.Offset(position); var analysis = workspace.Analyze(document);
        if (BindingMember(document, offset) is { } binding)
            return Json.Object("contents", Json.Object("kind", "plaintext", "value", binding.Id + " : " + binding.Type));
        var reference = analysis.References.FirstOrDefault(r => r.Start <= offset && offset <= r.Start + r.Length);
        var token = analysis.Tokens.FirstOrDefault(t => t.Start <= offset && offset < t.Start + t.Length);
        if (token is null) return null;
        var description = "";
        if (reference is not null) description = $"Mxui {reference.Kind}: {reference.Name}";
        else if (token.Kind == "type")
        {
            var context = analysis.Elements.LastOrDefault(e => e.Start <= offset && offset <= e.End);
            var type = context is not null ? workspace.Catalog.Resolve(token.Text, context.Prefixes) : workspace.Catalog.Types.GetValueOrDefault(token.Text);
            description = type?.ClrName.Replace("global::", "", StringComparison.Ordinal) ?? (context is null ? null : workspace.ResolveControl(document, token.Text, context.Prefixes)) ?? "Mxui markup: " + token.Text;
        }
        else if (workspace.Catalog.Properties.TryGetValue(token.Text, out var kind)) description = token.Text + " : " + kind;
        if (description.Length == 0 && token.Kind == "property")
        {
            var context = analysis.Elements.LastOrDefault(element => element.Start <= offset && offset <= element.End);
            if (context is not null && workspace.ResolveControl(document, context.Name, context.Prefixes) is { } owner &&
                workspace.ControlMembers(document, owner).FirstOrDefault(member => member.Kind == "property" && member.Id.Split('.').Last() == token.Text) is { } member)
                description = member.Id + " : " + member.Type;
        }
        if (description.Length == 0) return null;
        return Json.Object("contents", Json.Object("kind", "plaintext", "value", description), "range", document.Range(token.Start, token.Length).ToJson());
    }
    private static (string Kind, string Name)? Symbol(Analysis analysis, int offset, string text)
    {
        bool Hit(string kind, int start, int length) => start <= offset && (offset < start + length ||
            offset == start + length && (kind != "style-class" || offset == text.Length || !char.IsWhiteSpace(text[offset])));
        if (analysis.References.FirstOrDefault(r => Hit(r.Kind, r.Start, r.Length)) is { } r) return (r.Kind, r.Name);
        if ((analysis.Declarations.FirstOrDefault(d => d.Kind == "style-class" && Hit(d.Kind, d.Start, d.Length)) ??
            analysis.Declarations.FirstOrDefault(d => Hit(d.Kind, d.Start, d.Length))) is { } d) return (d.Kind, d.Name);
        return null;
    }
    public JsonArray Locations(TextDocument document, Position position, bool references, bool includeDeclarations)
    {
        Context(document);
        if (!references && BindingMember(document, document.Offset(position)) is { } binding) return BindingLocations(binding);
        var symbol = Symbol(workspace.Analyze(document), document.Offset(position), document.Text);
        if (symbol is null) return references ? [] : ClrDefinition(document, position);
        var result = new JsonArray();
        foreach (var file in ScopedDocuments(document).Where(d => !DocumentUris.Instance.Equals(d.Uri, document.Uri)).Prepend(document)
            .OrderBy(d => DocumentUris.Instance.Equals(d.Uri, document.Uri) ? 0 : 1).ThenBy(d => d.Uri, StringComparer.Ordinal))
        {
            if (symbol.Value.Kind == "element" && !DocumentUris.Instance.Equals(file.Uri, document.Uri)) continue;
            var analysis = workspace.Analyze(file);
            if (!references || includeDeclarations)
                foreach (var item in analysis.Declarations.Where(d => d.Kind == symbol.Value.Kind && d.Name == symbol.Value.Name && (d.Kind != "element" || NameScope(workspace.Analyze(file),d.Start)==NameScope(workspace.Analyze(document),document.Offset(position)))).Take(1000 - result.Count))
                    result.Add(Json.Object("uri", file.Uri, "range", file.Range(item.Start, item.Length).ToJson()));
            if (references)
                foreach (var item in analysis.References.Where(d => d.Kind == symbol.Value.Kind && d.Name == symbol.Value.Name && (d.Kind != "element" || NameScope(workspace.Analyze(file),d.Start)==NameScope(workspace.Analyze(document),document.Offset(position)))).Take(1000 - result.Count))
                    result.Add(Json.Object("uri", file.Uri, "range", file.Range(item.Start, item.Length).ToJson()));
            if (result.Count >= 1000) break;
        }
        return result;
    }
    private JsonArray ClrDefinition(TextDocument document, Position position)
    {
        Context(document);var offset = document.Offset(position); var analysis = workspace.Analyze(document); var catalog = workspace.Catalog;
        var token = analysis.Tokens.FirstOrDefault(t => t.Start <= offset && offset < t.Start + t.Length);
        if (token is null || token.Kind == "operator")
            token = analysis.Tokens.LastOrDefault(t => t.Start + t.Length == offset && t.Kind is "type" or "property") ?? token;
        if (token is null || token.Kind == "comment") return [];
        var context = analysis.Elements.LastOrDefault(e => e.Start <= offset && offset <= e.End);
        var owner = context is null ? null : catalog.Resolve(context.Name, context.Prefixes);
        var name = token.Text;
        if (context is not null && workspace.ResolveControl(document, token.Kind == "type" ? name : context.Name, context.Prefixes) is { } sourceType)
        {
            owner ??= workspace.CataloguedControl(document, sourceType);
            if (token.Kind == "type")
            {
                var declared = Model.Find(sourceType); if (declared.Count > 0) return declared;
            }
            else if (token.Kind == "property" && workspace.ControlMembers(document, sourceType).FirstOrDefault(member => member.Kind == "property" && member.Id.Split('.').Last() == name) is { } controlMember)
            {
                var declared = Model.Find(controlMember.Id); if (declared.Count > 0) return declared;
                // Built-in owner metadata identifies the concrete CLR wrapper, while
                // inheritance traversal can encounter the matching interface first.
                if (owner?.Properties.Contains(name) != true)
                { declared = workspace.Sources.Find(controlMember.Id, workspace.Roots); if (declared.Count > 0) return declared; }
            }
        }
        if (token.Kind == "type")
        {
            if (document.Language == "mxui-css" && ResolveModel(name.Split('.')[0], null) is { } cssType)
            {
                var declared = Model.Find(cssType); if (declared.Count > 0) return declared;
            }
            var type = context is null ? catalog.Types.GetValueOrDefault(name.Split('.')[0]) : catalog.Resolve(name, context.Prefixes);
            if (type is not null) return workspace.Sources.Find(type.ClrName, workspace.Roots);
            var propertyDot = name.LastIndexOf('.');
            if (context is null || propertyDot < 1) return [];
            owner = catalog.Resolve(name[..propertyDot], context.Prefixes); name = name[(propertyDot + 1)..];
            if (owner is null) return [];
        }
        if (token.Kind == "string")
        {
            var start = offset; var end = offset;
            while (start > token.Start && Analysis.NameChar(document.Text[start - 1])) start--;
            while (end < token.Start + token.Length && end < document.Text.Length && Analysis.NameChar(document.Text[end])) end++;
            name = document.Text[start..end];
            var attribute = analysis.Tokens.LastOrDefault(t => t.Start < token.Start && t.Kind == "property");
            var preceding = document.Text[token.Start..start];
            if (preceding.Contains("{x:Type ", StringComparison.Ordinal) && context is not null)
            {
                var type = catalog.Resolve(name, context.Prefixes); return type is null ? [] : workspace.Sources.Find(type.ClrName, workspace.Roots);
            }
            if (preceding.Contains("{x:Static ", StringComparison.Ordinal) && context is not null && name.LastIndexOf('.') is var dot && dot > 0)
            {
                var type = catalog.Resolve(name[..dot], context.Prefixes);
                return type is null ? [] : workspace.Sources.Find(type.ClrName + name[dot..], workspace.Roots);
            }
            if (attribute?.Text != "Property" && !preceding.Contains("{TemplateBinding ", StringComparison.Ordinal)) return [];
            owner = null;
        }
        else if (token.Kind is not ("property" or "type")) return [];
        if (document.Language != "mxui-css" && owner?.CollectionMembers?.TryGetValue(name, out var member) == true)
        {
            var implementation = workspace.Sources.Model.Members(owner.ClrName.Replace("global::", "", StringComparison.Ordinal))
                .FirstOrDefault(symbol => symbol.Id.EndsWith("." + member, StringComparison.Ordinal));
            return workspace.Sources.Find(implementation?.Id ?? owner.ClrName + "." + member, workspace.Roots);
        }
        if (document.Language == "mxui-css")
        {
            var sourceOwners = CssOwners(document, analysis, token.Start);
            if (sourceOwners.Length == 1 && workspace.ControlMembers(document, sourceOwners[0]).FirstOrDefault(member =>
                member.Kind == "property" && LanguageCatalog.PropertyAlias(member.Id.Split('.').Last()) == name) is { } cssMember)
            {
                var declared = Model.Find(cssMember.Id); if (declared.Count > 0) return declared;
                if (!catalog.Properties.ContainsKey(name))
                { declared = workspace.Sources.Find(cssMember.Id, workspace.Roots); if (declared.Count > 0) return declared; }
            }
            var brace = document.Text.LastIndexOf('{', Math.Max(0, token.Start - 1));
            if (brace >= 0)
            {
                var previousRule = document.Text.LastIndexOf('}', brace);
                var selectors = analysis.Tokens.Where(t => t.Start > previousRule && t.Start < brace && t.Kind == "type")
                    .Select(t => catalog.Types.GetValueOrDefault(t.Text.Split('.')[0])).OfType<LanguageType>().DistinctBy(t => t.ClrName).Take(2).ToArray();
                if (selectors.Length == 1) owner = selectors[0];
            }
        }
        var fields = new List<string>();
        var attachedName = name.Contains(':') ? name[(name.IndexOf(':') + 1)..] : name;
        if (name.Contains('.') && catalog.Metadata["attachedProperties"]?[attachedName] is JsonObject attached)
        {
            var field = attached["field"]?.GetValue<string>();
            if (context is not null)
            {
                var attachedOwner = catalog.Resolve(name[..name.LastIndexOf('.')], context.Prefixes);
                if (attachedOwner is null || field?.StartsWith(attachedOwner.ClrName + ".", StringComparison.Ordinal) != true) return [];
            }
            if (!string.IsNullOrWhiteSpace(field)) return workspace.Sources.Find(field, workspace.Roots);
        }
        fields.AddRange(catalog.DefinitionFields(name, owner?.ClrName));
        var result = new JsonArray();
        if (owner is not null)
            foreach (var location in workspace.Sources.Find(owner.ClrName + "." + name, workspace.Roots)) result.Add(location?.DeepClone());
        if (result.Count == 0)
            foreach (var field in fields.Distinct(StringComparer.Ordinal))
            {
                var locations = field.EndsWith("Property", StringComparison.Ordinal) ? workspace.Sources.Find(field[..^8], workspace.Roots) : new JsonArray();
                if (locations.Count == 0) locations = workspace.Sources.Find(field, workspace.Roots);
                foreach (var location in locations) result.Add(location?.DeepClone());
            }
        return Json.Array(result.DistinctBy(n => n!.ToJsonString()).Select(n => n?.DeepClone()));
    }
    public JsonArray Symbols(TextDocument document) => Json.Array(workspace.Analyze(document).Declarations.Select(d => (JsonNode)Json.Object(
        "name", d.Name, "kind", d.Kind == "rule" ? 5 : 13, "location", Json.Object("uri", document.Uri, "range", document.Range(d.Start, d.Length).ToJson()))));
    public JsonArray Folds(TextDocument document) => Json.Array(workspace.Analyze(document).Folds.Select(f => (Start: document.At(f.Start), End: document.At(Math.Max(f.Start, f.End - 1))))
        .Where(f => f.End.Line > f.Start.Line).Select(f => (JsonNode)Json.Object("startLine", f.Start.Line, "startCharacter", f.Start.Character, "endLine", f.End.Line, "endCharacter", f.End.Character)));
    private static JsonArray CheckShader(TextDocument document)
    {
        var name = Uri.TryCreate(document.Uri, UriKind.Absolute, out var uri) && uri.IsFile
            ? Path.GetFileNameWithoutExtension(DocumentUris.LocalPath(uri)) : null;
        if (MxuiShaderCompiler.TryCompile(document.Text, name, null, out _, out var error))
            return new JsonArray();

        // The compiler normalizes newlines. Resolve its line/column against the
        // original snapshot, keeping UTF-16 pairs intact and allowing EOF.
        var start = document.Offset(new Position(error.Line - 1, error.Column - 1));
        var text = document.Text;
        var length = start == text.Length || text[start] is '\r' or '\n' ? 0 :
            char.IsSurrogatePair(text, start) ? 2 : 1;
        return new JsonArray(Json.Object("range", document.Range(start, length).ToJson(),
            "severity", 1, "code", error.Code, "source", "Mxui", "message", error.Message));
    }

    public JsonArray Diagnostics(TextDocument document)
    {
        if (document.IsShader) return (document.ShaderDiagnostics ??= CheckShader(document)).DeepClone().AsArray();
        Context(document);
        var result = Json.Array(workspace.Analyze(document).Issues.Concat(BindingChecks(document).Select(c=>c.Issue)).Select(i => (JsonNode)Json.Object("range", document.Range(i.Start, i.Length).ToJson(),
            "severity", i.Severity, "code", i.Code, "source", "Mxui", "message", i.Message)));
        if (workspace.ConfigurationError is { } error) result.Add(Json.Object("range", document.Range(0, 0).ToJson(), "severity", 2, "code", "MXUIL1099", "source", "Mxui", "message", error));
        return result;
    }
    public JsonObject SemanticTokens(TextDocument document)
    {
        var data = new JsonArray(); var previousLine = 0; var previousCharacter = 0;
        foreach (var token in workspace.Analyze(document).Tokens)
        {
            // TextMate owns lexical colors, including nested markup inside strings.
            // A whole-string semantic token would hide those more precise scopes.
            if (token.Kind is "string" or "comment" or "operator" or "keyword" or "number") continue;
            var end = token.Start + token.Length; var offset = token.Start;
            while (offset < end)
            {
                var newline = document.Text.IndexOf('\n', offset, end - offset); var stop = newline < 0 ? end : newline;
                if (stop > offset && document.Text[stop - 1] == '\r') stop--;
                if (stop > offset)
                {
                    var p = document.At(offset); data.Add(p.Line - previousLine); data.Add(p.Line == previousLine ? p.Character - previousCharacter : p.Character);
                    data.Add(stop - offset); data.Add(Array.IndexOf(Analysis.TokenTypes, token.Kind)); data.Add(0);
                    previousLine = p.Line; previousCharacter = p.Character;
                }
                offset = newline < 0 ? end : newline + 1;
            }
        }
        return Json.Object("data", data);
    }
}
