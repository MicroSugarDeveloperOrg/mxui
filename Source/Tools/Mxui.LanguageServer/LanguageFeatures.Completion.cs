using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.LanguageServer;

public sealed partial class LanguageFeatures
{
    private sealed record Suggestion(string Label, string Detail, int Kind = 12);
    private static readonly Regex BindingOption = new(@"(?:^|,)\s*(\w+)\s*=\s*([^,{}]*)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private static readonly Regex ConditionalExpression = new(@"\{(OnPlatform|OnIdiom|OnInteraction|OnWidth)\b([^{}]*)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private IEnumerable<ElementContext> Scopes(Analysis analysis, int offset) => analysis.Elements.Where(e => e.Start <= offset && offset <= e.ScopeEnd).OrderByDescending(e => e.Start);
    private string? ResolveModel(string? name, ElementContext? context, string? owner = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        name = name.Trim();
        if (name.StartsWith("{x:Type ", StringComparison.Ordinal)) name = name[8..].TrimEnd('}').Trim();
        if (context is not null && workspace.Catalog.Resolve(name, context.Prefixes) is { } type) name = type.ClrName;
        else if (context is not null && name.IndexOf(':') is var colon && colon >= 0 && context.Prefixes.TryGetValue(name[..colon], out var ns))
        {
            var namespaces = ns.StartsWith("using:", StringComparison.Ordinal) ? new[] { ns[6..] } :
                ns.StartsWith("clr-namespace:", StringComparison.Ordinal) ? new[] { ns[14..].Split(';')[0] } : _activeDocument is { } active ? workspace.ControlNamespaces(active, ns).ToArray() : workspace.Catalog.Namespaces.GetValueOrDefault(ns, []);
            return namespaces.Select(n => ResolveModel(n + "." + name[(colon + 1)..], null, owner)).FirstOrDefault(n => n is not null);
        }
        return Model.Resolve(name, owner) ?? workspace.Sources.Model.Resolve(name, owner);
    }
    private IEnumerable<CSharpModel.Symbol> Members(string? type) => type is null ? [] : _activeDocument is { } document ? workspace.ControlMembers(document, type) : Model.Members(type).Concat(workspace.Sources.Model.Members(type)).DistinctBy(s => (s.Id.Split('.').Last(),s.IndexType));
    private string? TemplateOwner(Analysis analysis, int offset)
    {
        foreach (var context in Scopes(analysis, offset))
            if (context.Values.TryGetValue("TargetType", out var value) && ResolveModel(value, context) is { } target) return target;
        return null;
    }
    private IEnumerable<Suggestion> Properties(string? type) => Members(type).Where(s => s.Kind == "property" && s.IndexType is null).Concat(type is null?[]:Model.Members(type).Where(s=>s.Kind=="field")).DistinctBy(s=>s.Id).Select(s => new Suggestion(s.Id.Split('.').Last(), s.Type ?? "Property", 10));
    private IEnumerable<Suggestion>? PropertyValues(string? type, string property, bool css)
    {
        var canonical = property.Contains('-') ? string.Concat(property.Split('-').Select(part => part.Length == 0 ? "" : char.ToUpperInvariant(part[0]) + part[1..])) : property;
        var member = Members(type).FirstOrDefault(s => s.Kind == "property" && s.Id.Split('.').Last() == canonical);
        var valueType = member?.Type;
        if (valueType is null && workspace.Catalog.Metadata["properties"]?[property] is JsonObject metadata)
        {
            var kind = metadata["kind"]?.GetValue<string>();
            if (kind is not null) valueType = workspace.Catalog.Metadata["valueTypes"]?[kind]?["type"]?.GetValue<string>() ?? kind;
        }
        valueType = valueType?.Replace("global::", "", StringComparison.Ordinal).TrimEnd('?');
        if (valueType is "bool" or "Boolean" or "System.Boolean") return (css ? new[] { "true", "false" } : new[] { "True", "False" }).Select(v => new Suggestion(v, "Boolean"));
        var resolved = valueType is null ? null : ResolveModel(valueType, null, type);
        var enumeration = Members(resolved).Where(m => m.Kind == "enumMember").Select(m => new Suggestion(css ? Kebab(m.Id.Split('.').Last()) : m.Id.Split('.').Last(), resolved!)).ToArray();
        if (enumeration is { Length: > 0 }) return enumeration;
        return valueType is "string" or "String" or "System.String" ? [] : null;
    }
    private static string Kebab(string name) => Regex.Replace(name, "(?<=[a-z0-9])([A-Z])", "-$1", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50)).ToLowerInvariant();
    private string[] CssOwners(TextDocument document, Analysis analysis, int offset)
    {
        var brace = document.Text.LastIndexOf('{', Math.Max(0, offset - 1));
        if (brace < 0) return [];
        var previous = document.Text.LastIndexOf('}', brace);
        return analysis.Tokens.Where(token => token.Kind == "type" && token.Start > previous && token.Start < brace)
            .Select(token => ResolveModel(token.Text.Split('.')[0], null)).OfType<string>()
            .Distinct(StringComparer.Ordinal).Take(2).ToArray();
    }
    // At the closing quote the lexer still returns the preceding value token.
    private static bool IsAfterBindingOption(ElementContext? element, string text, int start, int offset)
        => element?.Name.Split(':').Last() is "Binding" or "MultiBinding" &&
            offset > start + 1 && text[offset - 1] == text[start];

    private IEnumerable<Suggestion>? SmartCompletions(TextDocument document, Analysis analysis, int offset, out int start)
    {
        var text = document.Text; start = offset;
        while (start > 0 && Analysis.NameChar(text[start - 1])) start--;
        var before = text[..offset];
        if (document.Language == "mxui-css")
        {
            var brace = before.LastIndexOf('{'); var boundary = Math.Max(brace, before.LastIndexOf(';')); var colon = before.LastIndexOf(':');
            if (brace < before.LastIndexOf('}') || colon <= boundary || before[(colon + 1)..].Contains('(')) return null;
            var property = before[(boundary + 1)..colon].Trim();
            var previous = before.LastIndexOf('}', Math.Max(0, brace));
            var owners = analysis.Tokens.Where(t => t.Kind == "type" && t.Start > previous && t.Start < brace)
                .Select(t => ResolveModel(t.Text.Split('.')[0], null)).OfType<string>().Distinct().Take(2).ToArray();
            return PropertyValues(owners.Length == 1 ? owners[0] : null, property, true);
        }
        var element = analysis.Elements.LastOrDefault(e => e.Start <= offset && offset <= e.End);
        var token = analysis.Tokens.LastOrDefault(t => t.Kind == "string" && t.Start < offset && offset <= t.Start + t.Length);
        if (token is null || element is null || IsAfterBindingOption(element, text, token.Start, offset)) return null;
        var content = text[(token.Start + 1)..offset];
        var attribute = analysis.Tokens.LastOrDefault(t => t.Start < token.Start && t.Kind is "property" or "namespace")?.Text;
        if (ConditionalExpression.Match(content) is { Success: true } conditional)
        {
            var expression = conditional.Groups[2].Value;
            var option = BindingOption.Match(expression);
            if (option.Success)
            {
                if (conditional.Groups[1].Value == "OnWidth" && option.Groups[1].Value == "Breakpoint") return [];
                var property = attribute == "Value" && element.Name.Split(':').Last() == "Setter"
                    ? element.Values.GetValueOrDefault("Property", "") : attribute ?? "";
                if (IsColorProperty(property)) return MicroSugar.Mxui.Drawing.Css.Compiler.DrawingColorLiteral.Names.Select(name => new Suggestion(name, "Mxui color", 16));
                return PropertyValues(attribute == "Value" ? TemplateOwner(analysis, offset) : ResolveModel(element.Name, element), property, false) ?? [];
            }
            var keys = conditional.Groups[1].Value switch
            {
                "OnPlatform" => new[] { "Default", "Windows", "Linux", "MacOS", "Android", "IOS", "Browser" },
                "OnIdiom" => ["Default", "Phone", "Tablet", "Desktop", "TV"],
                "OnInteraction" => ["Default", "Pointer", "Touch"],
                _ => ["Default", "Breakpoint", "Below", "AtOrAbove"]
            };
            return keys.Select(key => new Suggestion(key, "Conditional value option; Default is required", 10));
        }
        if (content.StartsWith("{TemplateBinding ", StringComparison.Ordinal)) return Properties(TemplateOwner(analysis, offset));
        if (content.StartsWith("{Binding ", StringComparison.Ordinal) || content == "{Binding")
        {
            var expression = content.Length > 9 ? content[9..] : "";
            var option = BindingOption.Match(expression);
            if (option.Success && option.Groups[1].Value == "ElementName") return analysis.Declarations.Where(d => d.Kind == "element").Select(d => new Suggestion(d.Name, "Named element", 6));
            if (option.Success && option.Groups[1].Value == "Mode") return new[] { "OneWay", "TwoWay", "OneTime", "OneWayToSource" }.Select(v => new Suggestion(v, "Binding mode"));
            if (option.Success && option.Groups[1].Value == "Converter") return Declarations("resource").Select(d => new Suggestion(d.Name, "Resource / converter", 6));
            if (option.Success && option.Groups[1].Value is not "Path") return null;
            if (!option.Success && expression.Contains(',')) return new[] { "Path", "Mode", "ElementName", "RelativeSource", "Converter", "ConverterParameter", "StringFormat", "FallbackValue", "TargetNullValue" }.Select(v => new Suggestion(v, "Binding option", 10));
            var candidates = BindingCandidates(document, analysis, offset, out var replacement);
            if (candidates is not null) { start = replacement; return candidates; }
            // Explicit build-time binding-source metadata remains useful when source code is unavailable.
            return (workspace.Catalog.Metadata["bindingSources"] as JsonObject ?? []).Select(source => new Suggestion(source.Key, "Registered binding path", 10));
        }
        if (content.StartsWith('{')) return null;
        if (attribute is "TargetType" or "DataType" || attribute?.EndsWith(":DataType", StringComparison.Ordinal) == true)
        {
            var values = new List<Suggestion>();
            foreach (var ns in element.Prefixes.Where(p => p.Value.StartsWith("using:", StringComparison.Ordinal)))
                foreach (var type in Model.Symbols.Concat(workspace.Sources.Model.Symbols).Where(s => s.Kind == "type" && s.Id.StartsWith(ns.Value[6..] + ".", StringComparison.Ordinal)))
                    if (!type.Id[(ns.Value.Length - 5)..].Contains('.')) values.Add(new((ns.Key.Length == 0 ? "" : ns.Key + ":") + type.Id.Split('.').Last(), type.Id, 7));
            return values;
        }
        if (attribute == "Property") return TemplateOwner(analysis, offset) is { } target ? Properties(target) : null;
        if (attribute is null || attribute.StartsWith("xmlns", StringComparison.Ordinal) || attribute.Contains(':')) return null;
        return PropertyValues(ResolveModel(element.Name, element), attribute, false);
    }
}
