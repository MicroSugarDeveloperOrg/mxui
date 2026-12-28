using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.Drawing.Syntax;

// Shared source parser used by tooling only. Generated applications contain typed timelines.
internal static class CssMotionSyntax
{
    internal sealed class Frame
    {
        internal string Position;
        internal IReadOnlyDictionary<string, string> Values;
        internal Frame(string position, IReadOnlyDictionary<string, string> values) { Position = position; Values = values; }
    }
    internal sealed class Definition
    {
        internal string Name; internal int Start, End;
        internal IReadOnlyList<Frame> Frames;
        internal Definition(string name, int start, int end, IReadOnlyList<Frame> frames) { Name = name; Start = start; End = end; Frames = frames; }
    }
    internal sealed class Binding
    {
        internal string Name = "", Duration = "0s", Delay = "0s", Count = "1", Easing = "ease", Direction = "normal", Fill = "none", State = "running";
    }
    internal static bool IsOption(string name) => name == "animation" || new[] { "name", "duration", "delay", "iteration-count", "direction", "timing-function", "fill-mode", "play-state" }.Any(s => name == "animation-" + s);
    internal static IReadOnlyList<string> Split(string text, char separator)
    {
        var result = new List<string>(); int start = 0, depth = 0; char quote = '\0';
        for (int i = 0; i < text.Length; i++) {
            var c = text[i]; if (quote != '\0') { if (c == '\\') i++; else if (c == quote) quote = '\0'; continue; }
            if (c == '\'' || c == '"') { quote = c; continue; }
            if (c == '(' || c == '[') depth++; else if (c == ')' || c == ']') depth--;
            if (depth < 0) throw new FormatException("Unbalanced animation value.");
            if (depth == 0 && (separator == ' ' ? char.IsWhiteSpace(c) : c == separator)) { if (i > start) result.Add(text.Substring(start, i - start).Trim()); else if (separator != ' ' && separator != ';') throw new FormatException("Empty animation list item."); start = i + 1; }
        }
        if (depth != 0 || quote != '\0') throw new FormatException("Unbalanced animation value.");
        if (start < text.Length) result.Add(text.Substring(start).Trim());
        else if (separator != ' ' && text.Length > 0) throw new FormatException("Empty animation list item.");
        return result;
    }
    internal static IReadOnlyList<Definition> Extract(ref string source)
    {
        var result = new List<Definition>(); var chars = source.ToCharArray(); int offset = 0, depth = 0; char quote = '\0';
        while (offset < source.Length) {
            var c = source[offset];
            if (c == '/' && offset + 1 < source.Length && source[offset + 1] == '*') { var close = source.IndexOf("*/", offset + 2, StringComparison.Ordinal); if (close < 0) throw new FormatException("Unclosed CSS comment."); offset = close + 2; continue; }
            if (quote != '\0') { if (c == '\\') offset++; else if (c == quote) quote = '\0'; offset++; continue; }
            if (c == '\'' || c == '"') { quote = c; offset++; continue; }
            if (c == '{') depth++; else if (c == '}') depth--;
            if (depth != 0 || source.IndexOf("@keyframes", offset, StringComparison.Ordinal) != offset) { offset++; continue; }
            var start = offset; var open = source.IndexOf('{', offset); if (open < 0) throw new FormatException("Keyframes need a block.");
            var name = source.Substring(offset + 10, open - offset - 10).Trim(); ValidateName(name);
            if (result.Count >= 256) throw new FormatException("Excessive keyframes names.");
            var end = Closing(source, open); var cursor = open + 1; var frames = new SortedDictionary<double, Frame>();
            while (cursor < end) {
                Trivia(source, ref cursor); if (cursor >= end) break;
                var body = source.IndexOf('{', cursor); if (body < 0 || body > end) throw new FormatException("Keyframe needs declarations.");
                var close = Closing(source, body); if (close > end) throw new FormatException("Invalid keyframe block.");
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                var content = Regex.Replace(source.Substring(body + 1, close - body - 1), @"/\*[\s\S]*?\*/", " ").Trim().TrimEnd(';');
                foreach (var declaration in Split(content, ';')) {
                    var colon = declaration.IndexOf(':'); if (colon < 1) throw new FormatException("Invalid keyframe declaration.");
                    var property = declaration.Substring(0, colon).Trim(); var value = declaration.Substring(colon + 1).Trim();
                    if (value.Length == 0) throw new FormatException("Invalid keyframe value.");
                    if (!value.Contains("!important")) values[property] = value;
                }
                foreach (var cue in source.Substring(cursor, body - cursor).Split(',')) {
                    var token = cue.Trim(); token = token == "from" ? "0%" : token == "to" ? "100%" : token;
                    double n; if (!token.EndsWith("%", StringComparison.Ordinal) || !double.TryParse(token.Substring(0, token.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out n) || double.IsNaN(n) || n < 0 || n > 100 || frames.Count >= 256) throw new FormatException("Invalid keyframe cue.");
                    var merged = frames.TryGetValue(n, out var previous) ? previous.Values.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal) : new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var pair in values) merged[pair.Key] = pair.Value;
                    frames[n] = new Frame(n.ToString("R", CultureInfo.InvariantCulture) + "%", merged);
                }
                cursor = close + 1;
            }
            result.Add(new Definition(name, start, end, frames.Values.ToArray()));
            for (var i = start; i <= end; i++) if (chars[i] != '\r' && chars[i] != '\n') chars[i] = ' ';
            offset = end + 1;
        }
        source = new string(chars); return result;
    }
    private static void Trivia(string source, ref int cursor)
    {
        while (cursor < source.Length) { if (char.IsWhiteSpace(source[cursor])) { cursor++; continue; } if (source[cursor] == '/' && cursor + 1 < source.Length && source[cursor + 1] == '*') { var end = source.IndexOf("*/", cursor + 2, StringComparison.Ordinal); if (end < 0) throw new FormatException("Unclosed comment."); cursor = end + 2; continue; } break; }
    }
    private static int Closing(string source, int open)
    {
        int depth = 1; char quote = '\0';
        for (var i = open + 1; i < source.Length; i++) {
            var c = source[i]; if (quote != '\0') { if (c == '\\') i++; else if (c == quote) quote = '\0'; continue; }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*') { var end = source.IndexOf("*/", i + 2, StringComparison.Ordinal); if (end < 0) throw new FormatException("Unclosed comment."); i = end + 1; continue; }
            if (c == '\'' || c == '"') { quote = c; continue; } if (c == '{') depth++; else if (c == '}' && --depth == 0) return i;
        }
        throw new FormatException("Unterminated keyframes.");
    }
    /// <summary>Easing keywords accepted in transition/animation shorthands: CSS keywords, Mxui enum
    /// names and the standard XAML easing class names. Functions use '('.</summary>
    internal static bool IsEasingKeyword(string token) =>
        token is "linear" or "ease" or "ease-in" or "ease-out" or "ease-in-out" or "step-start" or "step-end" or
            "Linear" or "EaseIn" or "EaseOut" or "EaseInOut" or "LinearEasing" ||
        Regex.IsMatch(token, "^(Back|Bounce|Circular|Cubic|Elastic|Exponential|Quadratic|Quartic|Quintic|Sine)Ease(In|Out|InOut)$", RegexOptions.CultureInvariant);
    internal static void ValidateName(string name) { if (!Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_-]*$", RegexOptions.CultureInvariant) || new[] { "none", "initial", "inherit", "unset", "running", "paused", "normal", "reverse", "alternate", "both", "linear", "ease", "infinite" }.Contains(name) || IsEasingKeyword(name)) throw new FormatException("Use a non-reserved CSS animation identifier."); }
    internal static IReadOnlyList<Binding> Bindings(IReadOnlyDictionary<string, string> options)
    {
        var result = new List<Binding>();
        if (options.TryGetValue("animation", out var shorthand)) {
            if (options.Count != 1) throw new FormatException("Use shorthand or longhands, not both in a rule.");
            foreach (var item in Split(shorthand, ',')) {
                var binding = new Binding(); int times = 0; var seen = new HashSet<string>();
                foreach (var token in Split(item, ' ')) {
                    string part;
                    if (Regex.IsMatch(token, @"^[+\-0-9.eE]+(?:ms|s)$", RegexOptions.CultureInvariant)) { part = times++ == 0 ? "duration" : "delay"; if (times > 2) throw new FormatException("Too many animation times."); if (part == "duration") binding.Duration = token; else binding.Delay = token; }
                    else if (token is "normal" or "reverse" or "alternate" or "alternate-reverse") { part = "direction"; binding.Direction = token; }
                    else if (token is "none" or "forwards" or "backwards" or "both") { part = "fill"; binding.Fill = token; }
                    else if (token is "paused" or "running") { part = "state"; binding.State = token; }
                    else if (token == "infinite" || double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) { part = "count"; binding.Count = token; }
                    else if (IsEasingKeyword(token) || token.Contains('(')) { part = "easing"; binding.Easing = token; }
                    else { part = "name"; binding.Name = token; }
                    if (!seen.Add(part)) throw new FormatException("Duplicate animation option: " + part);
                }
                if (binding.Name.Length == 0) binding.Name = "none"; result.Add(binding);
            }
        } else {
            string Option(string key, int i, string fallback) { if (!options.TryGetValue("animation-" + key, out var value)) return fallback; var list = Split(value, ','); return list.Count == 0 ? fallback : list[i % list.Count]; }
            if (!options.TryGetValue("animation-name", out var names)) throw new FormatException("animation-name is required.");
            var list = Split(names, ',');
            for (int i = 0; i < list.Count; i++) if (list[i] != "none") result.Add(new Binding { Name = list[i], Duration = Option("duration", i, "0s"), Delay = Option("delay", i, "0s"), Count = Option("iteration-count", i, "1"), Easing = Option("timing-function", i, "ease"), Direction = Option("direction", i, "normal"), Fill = Option("fill-mode", i, "none"), State = Option("play-state", i, "running") });
        }
        if (result.Count > 256) throw new FormatException("Too many animation references.");
        foreach (var b in result) { if (b.Name != "none") ValidateName(b.Name); if (b.Direction is not ("normal" or "reverse" or "alternate" or "alternate-reverse") || b.Fill is not ("none" or "forwards" or "backwards" or "both") || b.State is not ("running" or "paused")) throw new FormatException("Invalid playback option."); }
        return result;
    }
}
