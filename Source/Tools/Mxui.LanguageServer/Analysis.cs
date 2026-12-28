using System.Text.RegularExpressions;
using System.Xml;

namespace MicroSugar.Mxui.LanguageServer;

public sealed record LanguageControlProperties(IReadOnlySet<string> Names, bool IsComplete);
public sealed record Token(int Start, int Length, string Kind, string Text);
public sealed record Issue(int Start, int Length, string Code, string Message, int Severity = 1);
public sealed record Declaration(string Kind, string Name, int Start, int Length);
public sealed record Reference(string Kind, string Name, int Start, int Length);
public sealed record ElementContext(int Start, int End, string Name, IReadOnlyDictionary<string, string> Prefixes, string[] Attributes, IReadOnlyDictionary<string, string> Values)
{ public int ScopeEnd { get; set; } }
public sealed class Analysis
{
    public List<Token> Tokens { get; } = [];
    public List<Issue> Issues { get; } = [];
    public List<Declaration> Declarations { get; } = [];
    public List<Reference> References { get; } = [];
    public List<(int Start, int End)> Folds { get; } = [];
    public List<ElementContext> Elements { get; } = [];
    public static readonly string[] TokenTypes = ["type", "property", "string", "comment", "number", "keyword", "variable", "operator", "namespace"];
    public static Analysis Parse(TextDocument document, LanguageCatalog catalog, Func<string, IReadOnlyDictionary<string, string>, LanguageControlProperties?>? controlProperties = null)
    {
        var result = new Analysis();
        if (document.Language == "mxui-css") result.Css(document.Text, catalog, controlProperties); else result.Xaml(document, catalog, controlProperties);
        result.Tokens.Sort((a, b) => a.Start.CompareTo(b.Start));
        return result;
    }
    private void Add(int start, int end, string kind, string source)
    { if (end > start && Tokens.Count < 100000) Tokens.Add(new(start, end - start, kind, source[start..end])); }
    private void Error(int start, int length, string code, string message, int severity = 1)
    { if (Issues.Count < 100) Issues.Add(new(start, length, code, message, severity)); }
    public static bool NameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or ':' or '.';
    private static bool Match(string s, int i, string value) => s.AsSpan(i).StartsWith(value, StringComparison.Ordinal);
    private static readonly Regex MarkupReference = new(@"\{(?:DynamicResource|StaticResource|ElementName)\s+([^\s,}]+)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex ElementReference = new(@"\bElementName\s*=\s*([^\s,}]+)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private void Xaml(TextDocument document, LanguageCatalog catalog, Func<string, IReadOnlyDictionary<string, string>, LanguageControlProperties?>? controlProperties)
    {
        var s = document.Text; var stack = new Stack<(string Name, int Start, Dictionary<string, string> Prefixes, int Index)>();
        for (var i = 0; i < s.Length;)
        {
            if (s[i] != '<') { i++; continue; }
            var start = i;
            if (Match(s, i, "<!--") || Match(s, i, "<![CDATA[") || Match(s, i, "<?"))
            {
                var comment = Match(s, i, "<!--"); var cdata = Match(s, i, "<![CDATA[");
                var finish = comment ? "-->" : cdata ? "]]>" : "?>";
                var end = s.IndexOf(finish, i + 2, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + finish.Length;
                Add(start, i, comment ? "comment" : "string", s); Folds.Add((start, i)); continue;
            }
            if (Match(s, i, "<!")) { i = s.IndexOf('>', i) is var e && e >= 0 ? e + 1 : s.Length; continue; }
            i++; var closing = i < s.Length && s[i] == '/'; if (closing) i++;
            Add(start, i, "operator", s);
            var n = i; while (i < s.Length && NameChar(s[i])) i++;
            if (n == i) { i++; continue; }
            var name = s[n..i]; Add(n, i, "type", s);
            var attributes = new List<(string Name, string Value, int Start, int Length, int ValueStart)>();
            var self = false;
            while (i < s.Length && s[i] != '>')
            {
                if (char.IsWhiteSpace(s[i])) { i++; continue; }
                if (s[i] == '/') { self = true; Add(i, i + 1, "operator", s); i++; continue; }
                var a = i; while (i < s.Length && NameChar(s[i])) i++;
                if (a == i) { i++; continue; }
                var attr = s[a..i]; Add(a, i, attr.StartsWith("xmlns", StringComparison.Ordinal) ? "namespace" : "property", s);
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i >= s.Length || s[i] != '=') continue;
                Add(i, i + 1, "operator", s); i++; while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i >= s.Length || s[i] is not ('\'' or '"')) continue;
                var quote = s[i++]; var valueStart = i;
                while (i < s.Length && s[i] != quote) i++;
                var value = s[valueStart..i]; Add(valueStart - 1, i < s.Length ? i + 1 : i, "string", s);
                attributes.Add((attr, value, a, attr.Length, valueStart)); if (i < s.Length) i++;
            }
            if (i < s.Length) { Add(i, i + 1, "operator", s); i++; }
            if (closing)
            {
                if (stack.TryPop(out var opened)) { Folds.Add((opened.Start, i)); Elements[opened.Index].ScopeEnd = i; }
                continue;
            }
            var prefixes = stack.TryPeek(out var parent) ? new Dictionary<string, string>(parent.Prefixes, StringComparer.Ordinal) : new(StringComparer.Ordinal);
            foreach (var a in attributes)
                if (a.Name == "xmlns") prefixes[""] = a.Value;
                else if (a.Name.StartsWith("xmlns:", StringComparison.Ordinal)) prefixes[a.Name[6..]] = a.Value;
            var contextIndex = Elements.Count;
            Elements.Add(new(start, i, name, prefixes, attributes.Select(a => a.Name).ToArray(), attributes.GroupBy(a => a.Name).ToDictionary(g => g.Key, g => g.Last().Value)) { ScopeEnd = self ? i : s.Length });
            var type = catalog.Resolve(name, prefixes);
            foreach (var a in attributes)
            {
                var decoded=StyleClassNavigation.Decode(a.Value);
                Reference Ref(string kind,Group group)=>new(kind,group.Value,a.ValueStart+(decoded.Map?[group.Index]??group.Index),(decoded.Map?[group.Index+group.Length]??group.Index+group.Length)-(decoded.Map?[group.Index]??group.Index));
                if (IsXamlAttribute(a.Name, "Key", prefixes)) Declarations.Add(new("resource", decoded.Text, a.ValueStart, a.Value.Length));
                if (IsXamlAttribute(a.Name, "Name", prefixes) || a.Name == "Name") Declarations.Add(new("element", decoded.Text, a.ValueStart, a.Value.Length));
                foreach (Match match in MarkupReference.Matches(decoded.Text))
                {
                    var g = match.Groups[1]; var kind = match.Value.StartsWith("{ElementName", StringComparison.Ordinal) ? "element" : "resource";
                    References.Add(Ref(kind,g));
                }
                foreach (Match match in ElementReference.Matches(decoded.Text))
                { var g = match.Groups[1]; References.Add(Ref("element",g)); }
                foreach (Match match in Regex.Matches(decoded.Text,@"\{Binding\s+(?:Path\s*=\s*)?!?#([A-Za-z_][A-Za-z0-9_]*)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)))
                {var g=match.Groups[1];References.Add(Ref("element",g));}
                if (a.Name == "Classes" && type?.CollectionMembers?.GetValueOrDefault(a.Name) == "StyleClasses")
                    foreach (var item in StyleClassNavigation.Values(a.Value, a.ValueStart))
                        References.Add(new("style-class", item.Name, item.Start, item.Length));
                if (a.Name == "Selector" && name.Split(':').Last() == "Style")
                    foreach (var item in StyleClassNavigation.Selector(a.Value, 0, a.Value.Length, a.ValueStart, xml: true))
                        Declarations.Add(new("style-class", item.Name, item.Start, item.Length));
            }
            var detectedProperties = controlProperties?.Invoke(name, prefixes);
            var knownProperties = detectedProperties?.Names ?? type?.Properties;
            if (knownProperties is { Count: > 0 } && detectedProperties?.IsComplete != false)
                foreach (var a in attributes)
                    if (!a.Name.Contains(':') && !a.Name.Contains('.') && a.Name != "xmlns" &&
                        a.Name is not ("Name" or "Classes" or "Class" or "StyleId" or "Resources") && !knownProperties.Contains(a.Name))
                        Error(a.Start, a.Length, "MXUIL1003", $"'{name}' has no known public property '{a.Name}' in the current project and reference context.", 2);
            if (!self) stack.Push((name, start, prefixes, contextIndex));
        }
        // Use the platform XML parser for well-formedness; disable external entities and DTDs.
        try
        {
            using var reader = XmlReader.Create(new StringReader(s), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = TextDocument.MaximumLength });
            while (reader.Read()) { }
        }
        catch (XmlException error)
        {
            int offset;
            try { offset = document.Offset(new(Math.Max(0, error.LineNumber - 1), Math.Max(0, error.LinePosition - 1))); }
            catch (ArgumentException) { offset = s.Length; }
            Error(offset, Math.Min(1, s.Length - offset), "MXUIL1001", error.Message);
        }
    }
    private static bool IsXamlAttribute(string name, string local, IReadOnlyDictionary<string, string> prefixes)
    {
        var colon = name.IndexOf(':');
        return colon > 0 && name[(colon + 1)..] == local && prefixes.GetValueOrDefault(name[..colon]) == "http://schemas.microsoft.com/winfx/2006/xaml";
    }
    private void Css(string s, LanguageCatalog catalog, Func<string, IReadOnlyDictionary<string, string>, LanguageControlProperties?>? controlProperties)
    {
        var braces = new Stack<int>(); var parens = new Stack<int>(); var declaration = false; var selectorStart = 0;
        var projectProperties = new Dictionary<int, HashSet<string>>();
        var prefixes = new Dictionary<string, string>();
        bool IsProjectProperty(string name)
        {
            if (controlProperties is null || !braces.TryPeek(out var opened)) return false;
            if (!projectProperties.TryGetValue(opened, out var properties))
            {
                properties = new(StringComparer.Ordinal); projectProperties.Add(opened, properties);
                var previous = s.LastIndexOf('}', opened);
                foreach (var type in Tokens.Where(token => token.Kind == "type" && token.Start > previous && token.Start < opened))
                    if (controlProperties(type.Text.Split('.')[0], prefixes) is { } contract)
                        foreach (var property in contract.Names)
                        {
                            properties.Add(property);
                            properties.Add(LanguageCatalog.PropertyAlias(property));
                        }
            }
            return properties.Contains(name);
        }
        for (var i = 0; i < s.Length;)
        {
            if (char.IsWhiteSpace(s[i])) { i++; continue; }
            var start = i;
            if (Match(s, i, "/*"))
            {
                var end = s.IndexOf("*/", i + 2, StringComparison.Ordinal); i = end < 0 ? s.Length : end + 2;
                Add(start, i, "comment", s); Folds.Add((start, i));
                if (end < 0) Error(start, 2, "MXUIL1001", "Unterminated CSS comment."); continue;
            }
            if (s[i] is '\'' or '"')
            {
                var quote = s[i++]; var closed = false;
                while (i < s.Length) { var c = s[i++]; if (c == '\\' && i < s.Length) i++; else if (c == quote) { closed = true; break; } }
                Add(start, i, "string", s); if (!closed) Error(start, 1, "MXUIL1001", "Unterminated CSS string."); continue;
            }
            if (NameChar(s[i]) && s[i] != ':')
            {
                i++; while (i < s.Length && NameChar(s[i]) && s[i] != ':') i++;
                var word = s[start..i]; var next = i; while (next < s.Length && char.IsWhiteSpace(s[next])) next++;
                var property = braces.Count > 0 && !declaration && next < s.Length && s[next] == ':';
                var variable = word.StartsWith("--", StringComparison.Ordinal);
                var kind = variable ? "variable" : property ? "property" : char.IsDigit(word[0]) ? "number" : declaration ? "keyword" : "type";
                Add(start, i, kind, s);
                if (property)
                {
                    declaration = true;
                    if (variable) Declarations.Add(new("variable", word, start, word.Length));
                    else if (!catalog.Properties.ContainsKey(word) && !word.StartsWith("animation", StringComparison.Ordinal) && !IsProjectProperty(word))
                        Error(start, word.Length, "MXUIL1003", "Unknown Mxui CSS property '" + word + "' in the current project and reference context.", 2);
                }
                else if (variable) References.Add(new("variable", word, start, word.Length));
                else if (word == "resource" && next < s.Length && s[next] == '(')
                {
                    var keyStart = next + 1; while (keyStart < s.Length && char.IsWhiteSpace(s[keyStart])) keyStart++;
                    if (keyStart < s.Length && s[keyStart] is '\'' or '"') keyStart++;
                    var keyEnd = keyStart; while (keyEnd < s.Length && NameChar(s[keyEnd])) keyEnd++;
                    if (keyEnd > keyStart) References.Add(new("resource", s[keyStart..keyEnd], keyStart, keyEnd - keyStart));
                }
                else if (!declaration && next < s.Length && s[next] == '{') Declarations.Add(new("rule", word, start, word.Length));
                continue;
            }
            var punctuation = s[i++]; Add(start, i, "operator", s);
            switch (punctuation)
            {
                case '{':
                    foreach (var item in StyleClassNavigation.Selector(s, selectorStart, start - selectorStart))
                        Declarations.Add(new("style-class", item.Name, item.Start, item.Length));
                    braces.Push(start); declaration = false; selectorStart = i; break;
                case '}': if (braces.TryPop(out var opened)) Folds.Add((opened, i)); else Error(start, 1, "MXUIL1001", "Unexpected closing brace."); declaration = false; selectorStart = i; break;
                case '(': parens.Push(start); break;
                case ')': if (!parens.TryPop(out _)) Error(start, 1, "MXUIL1001", "Unexpected closing parenthesis."); break;
                case ';': if (parens.Count == 0) { declaration = false; selectorStart = i; } break;
            }
        }
        foreach (var start in braces) Error(start, 1, "MXUIL1001", "Missing closing brace.");
        foreach (var start in parens) Error(start, 1, "MXUIL1001", "Missing closing parenthesis.");
    }
}
