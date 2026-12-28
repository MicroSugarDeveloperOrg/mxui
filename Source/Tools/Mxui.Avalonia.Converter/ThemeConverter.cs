using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Converts Avalonia ControlThemes into a flat Mxui style sheet layered on the built-in Mxui templates.
/// Templates are not converted (library templates use library-only elements); their visual decisions reach Mxui
/// through setters, state styles and mapped template parts. Every dropped item is recorded in the report.
/// </summary>
internal sealed partial class ThemeConverter(LibraryMap map, MxuiInventory inventory, ConversionReport report, EnumMemberRenamer? enumMembers = null)
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private sealed record RuleEntry(string Selector, List<(string Property, object Value)> Setters, List<XElement> Animations)
    {
        public bool HasContent => Setters.Count > 0 || Animations.Count > 0;
    }
    private readonly List<RuleEntry> _rules = new();

    public IReadOnlyList<object> Rules => _rules;

    public XDocument? ConvertFile(string path)
    {
        var start = _rules.Count;
        var document = XDocument.Load(path, LoadOptions.SetLineInfo);
        var file = Path.GetFileName(path);
        foreach (var theme in document.Descendants(Avalonia + "ControlTheme"))
        {
            var xKey = ((string?)theme.Attribute(Xaml + "Key"))?.Trim();
            if (xKey is not null && !xKey.StartsWith("{x:Type ", StringComparison.Ordinal))
            { report.Drop(file, theme, $"keyed sub-part ControlTheme {xKey}"); continue; }
            var target = (string?)theme.Attribute("TargetType");
            if (target is null) { report.Drop(file, theme, "ControlTheme without TargetType"); continue; }
            var key = Key(theme, target);
            if (!map.TryResolveType(key, out var mxType, out var variantClass) || !inventory.HasType(mxType))
            { report.Drop(file, theme, $"theme for {key}: no Mxui control mapping"); continue; }
            report.Theme(file, key, string.IsNullOrEmpty(variantClass) ? mxType : $"{mxType}.{variantClass}");
            var root = map.ScopeClass.Length > 0 && !map.UnscopedTypes.Contains(mxType) ? $"{mxType}.{map.ScopeClass}" : mxType;
            if (!string.IsNullOrEmpty(variantClass)) root += "." + variantClass;
            using var fileScope = EnterFileScope(start);
            Walk(file, theme, mxType, [root]);
            // Values the library writes inside its (unconverted) template, re-expressed as states of the Mxui control.
            foreach (var (suffix, property, value) in map.ExtraRules.GetValueOrDefault(mxType) ?? [])
                if (ConvertValue(file, theme, value, property) is { } converted) { Add(root + suffix, property, converted); report.Converted(); }
        }
        var fileRules = _rules.Skip(start).Where(rule => rule.HasContent).ToList();
        return fileRules.Count == 0 ? null : StyleSheet(fileRules, $"Converted from {file} ({map.Library}) by Mxui.Avalonia.Converter.");
    }

    private int _currentFileStart;
    private IDisposable EnterFileScope(int start) { var prev = _currentFileStart; _currentFileStart = start; return new Scope(() => _currentFileStart = prev); }
    private sealed class Scope(Action dispose) : IDisposable { public void Dispose() => dispose(); }

    private string Key(XElement element, string value)
    {
        var colon = value.IndexOf(':');
        if (colon < 0) return value;
        var ns = element.GetNamespaceOfPrefix(value[..colon])?.NamespaceName;
        var prefix = ns is not null && map.Namespaces.TryGetValue(ns, out var mapped) ? mapped : value[..colon];
        return prefix + ":" + value[(colon + 1)..];
    }

    private void Walk(string file, XElement container, string mxType, IReadOnlyList<string> selectors) =>
        Walk(file, container.Elements(), mxType, selectors);

    private void Walk(string file, IEnumerable<XElement> children, string mxType, IReadOnlyList<string> selectors)
    {
        foreach (var child in children)
        {
            if (child.Name == Avalonia + "Setter") ConvertSetter(file, child, mxType, selectors, part: null);
            else if (child.Name == Avalonia + "Style")
            {
                var selector = (string?)child.Attribute("Selector") ?? "";
                var resolved = new List<(string Selector, LibraryMap.PartRule? Part)>();
                foreach (var alternative in selector.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    foreach (var parent in selectors)
                    {
                        var converted = ConvertSelector(file, child, mxType, alternative.Replace("^", parent), out var part);
                        if (converted is not null) resolved.Add((converted, part));
                    }
                if (resolved.Count == 0) continue;
                // Nested styles continue from host selectors; part-targeted styles do not nest further in practice.
                foreach (var group in resolved.GroupBy(item => item.Part))
                {
                    var targets = group.Select(item => item.Selector).ToList();
                    var targetType = group.Key?.TargetType ?? mxType;
                    foreach (var setter in child.Elements(Avalonia + "Setter"))
                        foreach (var target in targets) ConvertSetter(file, setter, targetType, [target], group.Key);
                    var animations = TransitionTranslator.FromAnimations(
                        file, child.Elements(Avalonia + "Style.Animations"), targetType, map, inventory, report, group.Key, ConvertValue);
                    foreach (var target in targets)
                        foreach (var animation in animations)
                            AddAnimation(target, new XElement(animation));
                    if (group.Key is null) Walk(file, child.Elements(Avalonia + "Style"), mxType, targets);
                    else if (child.Elements(Avalonia + "Style").Any()) report.Drop(file, child, "nested style under a template part");
                }
            }
            else if (child.Name.LocalName is "Setter.Value" or "ControlTheme.Resources") report.Drop(file, child, child.Name.LocalName);
        }
    }

    private void ConvertSetter(string file, XElement setter, string type, IReadOnlyList<string> selectors, LibraryMap.PartRule? part)
    {
        var property = (string?)setter.Attribute("Property") ?? "";
        if (map.DropProperties.Contains(property) || property.Contains('.') && !property.StartsWith(type + ".", StringComparison.Ordinal))
        { report.Dropped(file, setter, property, "by design (template/motion/adorner)"); return; }
        var value = (string?)setter.Attribute("Value");
        if (property == "CacheMode" && value is null && part is null && inventory.HasProperty(type, property))
        {
            var values = setter.Element(Avalonia + "Setter.Value")?.Elements().ToArray();
            if (values is not [var cache] || cache.Name != Avalonia + "BitmapCache")
            { report.Dropped(file, setter, property, "requires one BitmapCache object"); return; }
            foreach (var selector in selectors) Add(selector, property, CacheModeTranslator.Copy(cache));
            report.Converted(); return;
        }
        if (property == "Effect" && part is null && inventory.HasProperty(type, "Effects"))
        {
            var chain = value is not null ? EffectTranslator.FromString(value)
                : setter.Element(Avalonia + "Setter.Value")?.Elements().SingleOrDefault() is { } effect ? EffectTranslator.FromElement(effect) : null;
            if (chain is null) { report.Dropped(file, setter, property, "effect value not convertible"); return; }
            foreach (var selector in selectors) Add(selector, "Effects", chain);
            report.Converted();
            return;
        }
        if (property == "Transitions" && value is null)
        {
            var targetProperty = part is not null
                ? part.Properties.TryGetValue(property, out var mappedPartProp) ? mappedPartProp : null
                : "Transitions";
            if (targetProperty is null || !inventory.HasProperty(type, targetProperty))
            { report.Dropped(file, setter, property, "template part Transitions has no Mxui counterpart"); return; }
            if (TransitionTranslator.FromSetter(file, setter, type, map, inventory, report, part, targetProperty) is { } transitions)
            {
                foreach (var selector in selectors) Add(selector, targetProperty, new XElement(transitions));
            }
            return;
        }
        if (value is null) { report.Dropped(file, setter, property, "element value (transitions/object)"); return; }
        IEnumerable<string> targets = [property];
        if (part is not null)
        {
            if (!part.Properties.TryGetValue(property, out var mapped)) { report.Dropped(file, setter, property, "template part property has no Mxui counterpart"); return; }
            targets = [mapped];
        }
        else if (map.PropertyRenames.GetValueOrDefault(type)?.GetValueOrDefault(property) is { } renames)
        {
            if (renames.Length == 0) { report.Dropped(file, setter, property, $"intentionally not mapped on {type} (map)"); return; }
            targets = renames;
        }
        var converted = ConvertValue(file, setter, value, property);
        if (converted is null) return;
        foreach (var target in targets)
        {
            if (!inventory.HasProperty(type, target)) { report.Dropped(file, setter, property, $"no Mxui property {type}.{target}"); continue; }
            var current = converted;
            if (map.ValueRewrites.GetValueOrDefault(target)?.GetValueOrDefault(current) is { } rewrite) current = rewrite;
            else if (enumMembers?.Rename(type, target, current) is { } member) current = member;
            if (current.Length == 0) { report.Dropped(file, setter, property, $"{target}={converted} intentionally omitted (map)"); continue; }
            foreach (var selector in selectors) Add(selector, target, current);
            report.Converted();
        }
    }

    private RuleEntry GetOrAddRule(string selector)
    {
        for (var i = _currentFileStart; i < _rules.Count; i++)
            if (_rules[i].Selector == selector) return _rules[i];
        var rule = new RuleEntry(selector, new(), new());
        _rules.Add(rule);
        return rule;
    }

    private void Add(string selector, string property, object value)
    {
        var rule = GetOrAddRule(selector);
        rule.Setters.RemoveAll(s => s.Property == property);
        if (property == "Transitions")
            rule.Setters.Insert(0, (property, value));
        else
            rule.Setters.Add((property, value));
    }

    private void AddAnimation(string selector, XElement animation)
    {
        var rule = GetOrAddRule(selector);
        rule.Animations.Add(animation);
    }

    [GeneratedRegex(@"^\{\s*(?<prefix>\w+):(?<ext>\w+)\s+(?<key>[\w.]+)\s*\}$")]
    private static partial Regex TokenReference();

    private string? ConvertValue(string file, XElement setter, string value, string property)
    {
        var token = TokenReference().Match(value);
        if (token.Success && map.TokenExtensions.TryGetValue(token.Groups["ext"].Value, out var tokenPrefix))
        {
            var key = tokenPrefix + token.Groups["key"].Value;
            if (!map.Tokens.TryGetValue(key, out var resolved)) { report.Dropped(file, setter, property, $"token {key} not resolved"); return null; }
            report.Token(key, resolved);
            return resolved.IsBrush ? "{DynamicResource " + map.BrushKeyPrefix + key + "}" : resolved.Value;
        }
        if (value.StartsWith('{') && value != "{x:Null}") { report.Dropped(file, setter, property, "markup extension " + value); return null; }
        return value;
    }

    [GeneratedRegex(@"\[(?<prop>[\w.]+)=(?<value>[^\]]+)\]")]
    private static partial Regex PropertyCondition();
    [GeneratedRegex(@":(?<name>[a-z][\w-]*)(?![\w-(])")]
    private static partial Regex PseudoClass();
    [GeneratedRegex(@":not\(:(?<name>[a-z][\w-]*)\)")]
    private static partial Regex NotPseudo();
    [GeneratedRegex(@"^\s*(?:(?<prefix>\w+)\|)?(?<type>\w+)?#(?<name>\w+)(?<pseudos>(?::not\(:[a-z][\w-]*\)|:[a-z][\w-]*)*)\s*$")]
    private static partial Regex TemplatePart();

    private string? ConvertSelector(string file, XElement style, string mxType, string selector, out LibraryMap.PartRule? part)
    {
        part = null;
        var host = selector; string? template = null;
        var split = selector.IndexOf("/template/", StringComparison.Ordinal);
        if (split >= 0) { host = selector[..split].TrimEnd(); template = selector[(split + "/template/".Length)..].Trim(); }
        if (template is not null)
        {
            var match = TemplatePart().Match(template);
            if (!match.Success) { report.DroppedRule(file, style, selector, "complex template selector " + template); return null; }
            var partKey = (match.Groups["type"].Success ? match.Groups["type"].Value : "") + "#" + match.Groups["name"].Value;
            if (map.Parts.GetValueOrDefault(mxType)?.GetValueOrDefault(partKey) is not { } rule)
            { report.DroppedRule(file, style, selector, $"template part {partKey} has no Mxui mapping"); return null; }
            part = rule;
            if (match.Groups["pseudos"].Length > 0) host += match.Groups["pseudos"].Value;
        }
        foreach (Match condition in PropertyCondition().Matches(host))
        {
            var name = condition.Groups["prop"].Value; var value = condition.Groups["value"].Value;
            if (map.ClassProperties.Contains(name)) host = host.Replace(condition.Value, "." + value.ToLowerInvariant());
            else if (!inventory.HasProperty(mxType, name)) { report.DroppedRule(file, style, selector, $"property condition [{name}] has no Mxui property"); return null; }
        }
        // :not(:x) for a state Mxui never has is always true: remove the condition instead of the rule.
        host = NotPseudo().Replace(host, not =>
        {
            var n = not.Groups["name"].Value;
            if (inventory.HasPseudoClass(mxType, n)) return not.Value;
            if (map.DropPseudoClasses.Contains(n)) return "";
            if (map.TryRenamePseudo(mxType, n, out var r) && r.StartsWith(':') && !r.StartsWith(":not(", StringComparison.Ordinal)) return $":not({r})";
            return "";
        });
        foreach (Match pseudo in PseudoClass().Matches(host).Cast<Match>().Reverse())
        {
            var name = pseudo.Groups["name"].Value;
            if (name is "not") continue;
            if (inventory.HasPseudoClass(mxType, name)) continue;
            if (map.DropPseudoClasses.Contains(name)) { report.DroppedRule(file, style, selector, $":{name} (motion/library behavior)", quiet: true); return null; }
            if (map.TryRenamePseudo(mxType, name, out var rename))
            {
                if (rename.StartsWith(':') && !rename.StartsWith(":not(", StringComparison.Ordinal) && !inventory.HasPseudoClass(mxType, rename[1..]))
                { report.DroppedRule(file, style, selector, $"{rename} (from :{name}) is not a Mxui {mxType} pseudo-class", quiet: true); return null; }
                host = host[..pseudo.Index] + rename + host[(pseudo.Index + pseudo.Length)..];
                continue;
            }
            report.DroppedRule(file, style, selector, $":{name} is not a Mxui {mxType} pseudo-class"); return null;
        }
        if (part is null) return host;
        return part.Target.Length == 0 ? host : host + " " + part.Target;
    }

    public XDocument StyleSheet() =>
        StyleSheet(_rules.Where(rule => rule.HasContent),
            $"Converted from {map.Library} by Mxui.Avalonia.Converter. Generated parts (rows, cells, list items) are styled globally.");

    private static XDocument StyleSheet(IEnumerable<RuleEntry> rules, string comment)
    {
        XNamespace ns = "urn:mxui:drawing-style";
        return new XDocument(new XElement(ns + "StyleSheet",
            new XComment($" {comment} "),
            rules.Where(rule => rule.HasContent).Select(rule =>
            {
                var style = new XElement(ns + "Style", new XAttribute("Selector", rule.Selector),
                    rule.Setters.Select(setter => new XElement(ns + "Setter", new XAttribute("Property", setter.Property),
                        setter.Value is XElement element ? new XElement(ns + "Setter.Value", new XElement(element)) : new XAttribute("Value", setter.Value))));
                if (rule.Animations.Count > 0)
                    style.Add(new XElement(ns + "Style.Animations", rule.Animations.Select(a => new XElement(a))));
                return style;
            })));
    }

    public XDocument StyleIndex(IEnumerable<string> sources)
    {
        XNamespace ns = "urn:mxui:application";
        return new XDocument(new XElement(ns + "Styles",
            new XComment($" Converted from {map.Library} by Mxui.Avalonia.Converter (per-file control styles). "),
            sources.Select(source => new XElement(ns + "StyleInclude", new XAttribute("Source", source.Replace('\\', '/'))))));
    }

    public XDocument TokenDictionary()
    {
        XNamespace ns = "urn:mxui:drawing-resources"; XNamespace d = "urn:mxui:drawing";
        var combined = new Dictionary<string, LibraryMap.Token>(report.UsedTokens, StringComparer.Ordinal);
        foreach (var (key, token) in map.Tokens)
            if (token.IsBrush && key.StartsWith("arcDesign.", StringComparison.Ordinal))
                combined.TryAdd(key, token);
        var brushes = combined.Where(t => t.Value.IsBrush).OrderBy(t => t.Key, StringComparer.Ordinal).ToList();
        var root = new XElement(ns + "ResourceDictionary",
            new XAttribute(XNamespace.Xmlns + "d", d.NamespaceName), new XAttribute(XNamespace.Xmlns + "x", Xaml.NamespaceName),
            new XComment($" {map.Library} tokens (brushes only; other tokens are inlined). "),
            brushes.Select(t => new XElement(d + "Brush", new XAttribute(Xaml + "Key", map.BrushKeyPrefix + t.Key), t.Value.Value)));
        var darkBrushes = brushes.Where(t => !string.IsNullOrEmpty(t.Value.DarkBrush)).ToList();
        if (darkBrushes.Count > 0)
        {
            root.Add(new XElement(ns + "ThemeDictionary", new XAttribute("Variant", "dark"),
                darkBrushes.Select(t => new XElement(d + "Brush", new XAttribute(Xaml + "Key", map.BrushKeyPrefix + t.Key), t.Value.DarkBrush!))));
        }
        return new XDocument(root);
    }
}

/// <summary>Counts and itemized drops for the conversion report.</summary>
internal sealed class ConversionReport
{
    private readonly List<string> _themes = new();
    private readonly List<(string File, int Line, string Item, string Reason, bool Quiet)> _drops = new();
    public Dictionary<string, LibraryMap.Token> UsedTokens { get; } = new(StringComparer.Ordinal);
    private int _converted;
    public void Theme(string file, string source, string target) => _themes.Add($"{file}: `{source}` â `{target}`");
    public void Page(string file) => _themes.Add($"{file}: page");
    public void Converted() => _converted++;
    public void Token(string key, LibraryMap.Token token) => UsedTokens[key] = token;
    private static int Line(XElement element) => ((System.Xml.IXmlLineInfo)element).LineNumber;
    public void Drop(string file, XElement element, string reason) => _drops.Add((file, Line(element), element.Name.LocalName, reason, false));
    public void Dropped(string file, XElement setter, string property, string reason) => _drops.Add((file, Line(setter), "Setter " + property, reason, false));
    public void DroppedRule(string file, XElement style, string selector, string reason, bool quiet = false) => _drops.Add((file, Line(style), "Style " + selector, reason, quiet));
    private readonly List<string> _adjusted = new();
    /// <summary>A value written so the converted page keeps the behaviour it had in Avalonia (Mxui's default differs).</summary>
    public void Adjusted(string file, string item, string reason) => _adjusted.Add($"{file} {item}: {reason}");

    public string Render(string library)
    {
        var text = new StringBuilder();
        text.AppendLine($"# {library} â Mxui conversion report").AppendLine();
        text.AppendLine($"- Converted setters: {_converted}");
        text.AppendLine($"- Dropped items: {_drops.Count(d => !d.Quiet)} (+{_drops.Count(d => d.Quiet)} motion-only rules)");
        text.AppendLine($"- Tokens used: {UsedTokens.Count} ({UsedTokens.Count(t => t.Value.IsBrush)} brushes as dynamic resources, others inlined)").AppendLine();
        text.AppendLine("## Themes").AppendLine();
        foreach (var theme in _themes) text.AppendLine("- " + theme);
        text.AppendLine().AppendLine("## Dropped by reason").AppendLine();
        foreach (var group in _drops.Where(d => !d.Quiet).GroupBy(d => Regex.Replace(d.Reason, @"\{.*\}|\b[A-Z]\w+\.\w+\b|#PART_\w+|\[\w+\]|:[\w-]+|[\w.]+ not resolved", "â¦")).OrderByDescending(g => g.Count()))
            text.AppendLine($"- {group.Count()} Ã {group.Key}");
        text.AppendLine().AppendLine("## Dropped items").AppendLine();
        foreach (var drop in _drops.Where(d => !d.Quiet)) text.AppendLine($"- {drop.File}:{drop.Line} {drop.Item} â {drop.Reason}");
        if (_adjusted.Count > 0)
        {
            text.AppendLine().AppendLine("## Adjusted to keep Avalonia behaviour").AppendLine();
            foreach (var item in _adjusted) text.AppendLine("- " + item);
        }
        var notes = UsedTokens.Where(t => t.Value.Note is not null).ToList();
        if (notes.Count > 0)
        {
            text.AppendLine().AppendLine("## Token notes").AppendLine();
            foreach (var (key, token) in notes) text.AppendLine($"- `{key}` = {token.Value}: {token.Note}");
        }
        return text.ToString();
    }
}
