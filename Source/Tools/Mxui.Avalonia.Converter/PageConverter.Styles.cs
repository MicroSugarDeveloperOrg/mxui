using System.Text;
using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>Selector styles on pages (&lt;X.Styles&gt;&lt;Style Selector="..."&gt;): selectors are translated to Mxui types, states and
/// parts; setters go through the same attribute / child conversion as page elements; nested styles flatten (^ substituted);
/// Style.Animations keep their (shared) syntax with converted setters.</summary>
internal sealed partial class PageConverter
{
    /// <summary>The selector styles of an Avalonia &lt;Styles&gt; file as a Mxui &lt;Styles&gt; document, or null when it has none
    /// (control themes in the same file are converted by the theme converter).</summary>
    public XDocument? ConvertStyles(string path)
    {
        var source = XDocument.Load(path, LoadOptions.SetLineInfo).Root!;
        if (source.Name != Avalonia + "Styles" || !source.Elements().Any(e => e.Name == Avalonia + "Style")) return null;
        var file = Path.GetFileName(path);
        var styles = new XElement(Mxui + "Styles", new XAttribute(XNamespace.Xmlns + "x", Xaml.NamespaceName));
        foreach (var child in source.Elements())
            if (child.Name.LocalName == "Styles.Resources") continue; // resources and control themes: the theme converter
            else if (!TryConvertStyle(file, child, styles)) report.Drop(file, child, $"{child.Name.LocalName} in Styles");
        PreserveSourceSemantics(file, styles);
        return styles.HasElements ? new XDocument(styles) : null;
    }

    private bool TryConvertStyle(string file, XElement child, XElement target)
    {
        if (child.Name == Avalonia + "Styles")
        {
            foreach (var inner in child.Elements())
                if (!TryConvertStyle(file, inner, target)) report.Drop(file, inner, $"{inner.Name.LocalName} inside Styles");
            return true;
        }
        if (child.Name == Avalonia + "StyleInclude")
        {
            report.Drop(file, child, "StyleInclude: convert the included style file and include it from the application styles");
            return true;
        }
        if (child.Name == Avalonia + "ContainerQuery")
        {
            ConvertContainerQuery(file, child, target);
            return true;
        }
        if (child.Name != Avalonia + "Style") return false;
        ConvertStyle(file, child, target, parents: null);
        return true;
    }

    // Standard ContainerQuery: its styles apply while the (named or nearest) container satisfies Query. Mxui expresses this as
    // :container(name, feature: value) conditions on the selector; "and" chains conditions, "," makes alternatives.
    private void ConvertContainerQuery(string file, XElement query, XElement target)
    {
        var name = ((string?)query.Attribute("Name"))?.Trim();
        var alternatives = new List<string>();
        foreach (var alternative in ((string?)query.Attribute("Query") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var conditions = new StringBuilder();
            foreach (var term in alternative.Split(" and ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var colon = term.IndexOf(':');
                var feature = colon < 0 ? "" : term[..colon].Trim();
                if (feature is not ("width" or "min-width" or "max-width" or "height" or "min-height" or "max-height"))
                { report.Drop(file, query, $"container query condition '{term}' has no Mxui form"); return; }
                conditions.Append(":container(").Append(string.IsNullOrEmpty(name) ? "" : name + ", ").Append(feature).Append(": ").Append(term[(colon + 1)..].Trim()).Append(')');
            }
            alternatives.Add(conditions.ToString());
        }
        if (alternatives.Count == 0) { report.Drop(file, query, "ContainerQuery without a Query"); return; }
        foreach (var style in query.Elements().ToList())
        {
            if (style.Name != Avalonia + "Style") { report.Drop(file, style, $"{style.Name.LocalName} in ContainerQuery"); continue; }
            var selectors = SplitTopLevel((string?)style.Attribute("Selector") ?? "", ',').ToList();
            var conditioned = new XElement(style);
            conditioned.SetAttributeValue("Selector", string.Join(", ", selectors.SelectMany(selector => alternatives.Select(condition => selector + condition))));
            query.Add(conditioned); // keeps the source document's namespace prefixes
            try { ConvertStyle(file, conditioned, target, parents: null); }
            finally { conditioned.Remove(); }
        }
    }

    private void ConvertStyle(string file, XElement style, XElement target, IReadOnlyList<string>? parents)
    {
        var declared = (string?)style.Attribute("Selector") ?? "";
        var alternatives = new List<string>();
        foreach (var alternative in SplitTopLevel(declared, ','))
            if (parents is null) alternatives.Add(alternative);
            else if (alternative.Contains('^')) alternatives.AddRange(parents.Select(parent => alternative.Replace("^", parent)));
            else report.Drop(file, style, $"nested selector without ^: {alternative}");
        var translated = new List<string>();
        string? avaloniaTarget = null, mxuiTarget = null;
        foreach (var alternative in alternatives)
        {
            if (TranslateSelector(file, style, alternative, out var avTarget, out var mxTarget) is not { } selectors) continue;
            translated.AddRange(selectors);
            avaloniaTarget ??= avTarget; mxuiTarget ??= mxTarget;
        }
        if (translated.Count > 0)
        {
            var converted = new XElement(Mxui + "Style", new XAttribute("Selector", string.Join(", ", translated.Distinct())));
            var av = avaloniaTarget ?? "Control"; var mx = mxuiTarget ?? "DrawingControl";
            foreach (var setter in style.Elements(Avalonia + "Setter").ToList()) converted.Add(ConvertStyleSetters(file, style, setter, av, mx));
            if (style.Element(Avalonia + "Style.Animations") is { } animations)
                converted.Add(new XElement(Mxui + "Style.Animations", animations.Elements(Avalonia + "Animation").Select(animation =>
                    new XElement(Mxui + "Animation", animation.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None).Select(a => new XAttribute(a)),
                        animation.Elements(Avalonia + "KeyFrame").Select(frame => new XElement(Mxui + "KeyFrame",
                            frame.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None).Select(a => new XAttribute(a)),
                            frame.Elements(Avalonia + "Setter").ToList().SelectMany(setter => ConvertStyleSetters(file, style, setter, av, mx))))))));
            foreach (var other in style.Elements().Where(e => e.Name.LocalName is not ("Setter" or "Style" or "Style.Animations")))
                report.Drop(file, other, $"style {other.Name.LocalName} is not converted");
            if (converted.HasElements) { target.Add(converted); report.Converted(); }
        }
        // Nested styles continue from the full (Avalonia) selectors of this one.
        foreach (var nested in style.Elements(Avalonia + "Style")) ConvertStyle(file, nested, target, alternatives);
    }

    // A setter converts like an attribute (or property element) of an element of the style's target type, so renames, enum
    // values, attached owners and value translations are the page converter's own.
    private IEnumerable<XElement> ConvertStyleSetters(string file, XElement style, XElement setter, string avaloniaType, string mxuiType)
    {
        var property = (string?)setter.Attribute("Property");
        if (string.IsNullOrEmpty(property)) { report.Drop(file, setter, "Setter without Property"); yield break; }
        var probe = new XElement(Avalonia + avaloniaType);
        var converted = new XElement(Mxui + mxuiType);
        if ((string?)setter.Attribute("Value") is { } value) probe.SetAttributeValue(property, value);
        else if (setter.Element(Avalonia + "Setter.Value") is { } content)
            probe.Add(new XElement(Avalonia + (property.Contains('.') ? property : avaloniaType + "." + property), content.Nodes()));
        else { report.Drop(file, setter, $"Setter {property} without a value"); yield break; }
        style.Add(probe); // namespace prefixes of the source document resolve during conversion
        try
        {
            ConvertAttributes(file, probe, converted, mxuiType, avaloniaType, isLibrary: false);
            ConvertChildren(file, probe, converted);
        }
        finally { probe.Remove(); }
        AdjustValues(file, converted); // e.g. PasswordChar also sets IsPassword
        foreach (var attribute in converted.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None))
            yield return new XElement(Mxui + "Setter", new XAttribute("Property", attribute.Name.LocalName), new XAttribute("Value", attribute.Value));
        foreach (var element in converted.Elements().Where(e => e.Name.LocalName.Contains('.')))
            yield return new XElement(Mxui + "Setter", new XAttribute("Property", element.Name.LocalName[(element.Name.LocalName.IndexOf('.') + 1)..]),
                new XElement(Mxui + "Setter.Value", element.Nodes()));
    }

    /// <summary>One Avalonia selector (no top-level commas) as Mxui selector alternatives, or null when it has no Mxui form.
    /// A type selector stays exact (both frameworks match the style key); :is(T) includes derived types, so it also lists the
    /// Mxui types whose Avalonia counterparts derive from T where Mxui's hierarchy differs.</summary>
    private List<string>? TranslateSelector(string file, XElement style, string selector, out string? avaloniaTarget, out string? mxuiTarget)
    {
        avaloniaTarget = mxuiTarget = null;
        var output = new StringBuilder();
        var expansions = new List<(string Placeholder, List<string> Types)>();
        string? compoundAvalonia = null, compoundMxui = null, templateOwner = null;
        var atCompoundStart = true;
        for (var i = 0; i < selector.Length;)
        {
            var c = selector[i];
            if (char.IsWhiteSpace(c) || c == '>')
            {
                var j = i; while (j < selector.Length && (char.IsWhiteSpace(selector[j]) || selector[j] == '>')) j++;
                if (j < selector.Length && selector.AsSpan(j).StartsWith("/template/"))
                {
                    output.Append(" /template/ "); templateOwner = compoundAvalonia;
                    j += "/template/".Length; while (j < selector.Length && char.IsWhiteSpace(selector[j])) j++;
                }
                else output.Append(selector[i..j].Contains('>') ? " > " : " ");
                i = j; atCompoundStart = true; compoundAvalonia = compoundMxui = null; continue;
            }
            if (atCompoundStart && (char.IsLetter(c) || c == '_'))
            {
                // A type, optionally "prefix|Type" (or legacy "prefix:Type"; a pseudo-class after a type starts lowercase).
                var j = i; while (j < selector.Length && (char.IsLetterOrDigit(selector[j]) || selector[j] == '_' || selector[j] == '|' ||
                    selector[j] == ':' && j + 1 < selector.Length && char.IsUpper(selector[j + 1]))) j++;
                var token = selector[i..j];
                var (mapped, variantClass) = MapSelectorType(style, token);
                if (mapped is null) { report.DroppedRule(file, style, selector, $"type {token} has no Mxui mapping"); return null; }
                var nsSep = token.IndexOfAny(['|', ':']);
                compoundAvalonia = nsSep >= 0 ? token[(nsSep + 1)..] : token; compoundMxui = mapped;
                if (templateOwner is null) { avaloniaTarget = compoundAvalonia; mxuiTarget = mapped; }
                output.Append(mapped);
                if (!string.IsNullOrEmpty(variantClass)) output.Append('.').Append(variantClass);
                i = j; atCompoundStart = false; continue;
            }
            atCompoundStart = false;
            if (c == '#')
            {
                var j = i + 1; while (j < selector.Length && (char.IsLetterOrDigit(selector[j]) || selector[j] is '_' or '-')) j++;
                var name = selector[(i + 1)..j];
                if (templateOwner is not null && seed.TemplateParts.TryGetValue(templateOwner + "." + name, out var rule))
                {
                    if (rule.Kind is "owned" or "drawn") { report.DroppedRule(file, style, selector, $"{name}: {rule.Note ?? "provided by the Mxui control"}"); return null; }
                    if (rule.Kind == "rename" && rule.Into is { } into) name = into;
                }
                output.Append('#').Append(name); i = j; continue;
            }
            if (c == '[')
            {
                var close = selector.IndexOf(']', i);
                if (close < 0) { report.DroppedRule(file, style, selector, "unterminated property condition"); return null; }
                var condition = selector[(i + 1)..close];
                var eq = condition.IndexOf('=');
                var name = (eq < 0 ? condition : condition[..eq]).Trim();
                var renamed = seed.Properties.GetValueOrDefault((compoundAvalonia ?? "*") + "." + name) ?? seed.Properties.GetValueOrDefault("*." + name) ?? name;
                if (compoundMxui is not null && !inventory.HasProperty(compoundMxui, renamed, allowReadOnly: true))
                { report.DroppedRule(file, style, selector, $"property condition [{name}] has no Mxui property"); return null; }
                output.Append('[').Append(renamed).Append(eq < 0 ? "" : condition[eq..]).Append(']'); i = close + 1; continue;
            }
            if (c == ':')
            {
                var j = i + 1; while (j < selector.Length && (char.IsLetterOrDigit(selector[j]) || selector[j] == '-')) j++;
                var name = selector[(i + 1)..j];
                if (j < selector.Length && selector[j] == '(')
                {
                    var close = MatchingParenthesis(selector, j);
                    if (close < 0) { report.DroppedRule(file, style, selector, "unterminated :" + name + "()"); return null; }
                    var inner = selector[(j + 1)..close].Trim();
                    if (name == "is")
                    {
                        if (IsTypeSelector(inner) && ExpandIs(style, inner) is { Count: > 0 } types)
                        {
                            var placeholder = "\u0001" + expansions.Count + "\u0001";
                            expansions.Add((placeholder, types));
                            output.Append(placeholder);
                            var simple = inner.Contains(':') ? inner[(inner.IndexOf(':') + 1)..] : inner;
                            compoundAvalonia ??= simple; compoundMxui ??= types[0];
                            if (templateOwner is null) { avaloniaTarget ??= simple; mxuiTarget ??= types[0]; }
                        }
                        else { report.DroppedRule(file, style, selector, $":is({inner}) has no Mxui form"); return null; }
                    }
                    else if (name == "not")
                    {
                        if (TranslateSelector(file, style, inner, out _, out _) is not [var negated]) return null;
                        output.Append(":not(").Append(negated).Append(')');
                    }
                    else output.Append(selector[i..(close + 1)]); // nth-child / nth-last-child
                    i = close + 1; continue;
                }
                if (compoundMxui is not null && !inventory.HasPseudoClass(compoundMxui, name))
                {
                    var rename = seed.PseudoClassRenames.GetValueOrDefault((compoundAvalonia ?? "") + ":" + name);
                    if (rename is null || !rename.StartsWith(':'))
                    { report.DroppedRule(file, style, selector, $":{name} is not a Mxui {compoundMxui} state"); return null; }
                    output.Append(rename.Split(' ')[0]);
                }
                else output.Append(':').Append(name);
                i = j; continue;
            }
            output.Append(c); i++;
        }
        var result = new List<string> { output.ToString().Trim() };
        foreach (var (placeholder, types) in expansions)
            result = result.SelectMany(text => types.Select(type => text.Replace(placeholder, ":is(" + type + ")"))).ToList();
        return result;
    }

    private (string? Mxui, string? VariantClass) MapSelectorType(XElement style, string token)
    {
        var sep = token.IndexOfAny(['|', ':']);
        var name = sep < 0 ? Avalonia + token : (style.GetNamespaceOfPrefix(token[..sep]) ?? XNamespace.None) + token[(sep + 1)..];
        var (mxui, _, variantClass) = ResolveType(name);
        return (mxui, variantClass);
    }

    // :is(T): Mxui's derived-type match plus the Mxui types whose Avalonia counterparts derive from T but whose Mxui types do
    // not derive from T's counterpart (an abstract Avalonia base without a counterpart lists its descendants only).
    private List<string>? ExpandIs(XElement style, string type)
    {
        var mapped = MapSelectorType(style, type).Mxui;
        var sep = type.IndexOfAny(['|', ':']);
        var simple = sep >= 0 ? type[(sep + 1)..] : type;
        var result = new List<string>();
        if (mapped is not null) result.Add(mapped);
        foreach (var descendant in inventory.AvaloniaDescendants(simple))
            if (ResolveType(Avalonia + descendant).Mxui is { } mxui && !result.Contains(mxui) && (mapped is null || !inventory.Derives(mxui, mapped)))
                result.Add(mxui);
        return result.Count == 0 ? null : result;
    }

    private static bool IsTypeSelector(string text) => text.Length > 0 && text.All(c => char.IsLetterOrDigit(c) || c is '_' or ':');

    private static int MatchingParenthesis(string text, int open)
    {
        for (int i = open, depth = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')' && --depth == 0) return i;
        }
        return -1;
    }

    private static IEnumerable<string> SplitTopLevel(string text, char separator)
    {
        int depth = 0, start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '(' or '[') depth++;
            else if (text[i] is ')' or ']') depth--;
            else if (text[i] == separator && depth == 0) { if (text[start..i].Trim() is { Length: > 0 } part) yield return part; start = i + 1; }
        }
        if (text[start..].Trim() is { Length: > 0 } last) yield return last;
    }
}
