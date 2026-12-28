using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-only source spans. Included/cloned XML retains its original declaration location.</summary>
internal static class DrawingSourceEmitter
{
    private sealed class Input(string path, string text)
    {
        internal readonly string Path = path, Text = text;
        internal readonly string Hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.TrimStart('\uFEFF'))));
        internal readonly int[] Lines = new[] { 0 }.Concat(text.Select((c, i) => (c, i)).Where(v => v.c == '\n').Select(v => v.i + 1)).ToArray();
        internal (int Line, int Column) Position(int offset)
        { offset = Math.Clamp(offset, 0, Text.Length); var line = Array.BinarySearch(Lines, offset); if (line < 0) line = ~line - 1; return (line, offset - Lines[line]); }
    }
    private sealed class Context(Input primary)
    {
        internal readonly Input Primary = primary;
        internal readonly Dictionary<string, Input> Files = new(StringComparer.Ordinal) { [primary.Path] = primary };
        internal Input Read(string path)
        { if (!Files.TryGetValue(path, out var input)) Files[path] = input = new(path, MxuiResourceAssets.Read(path)); return input; }
    }
    private static readonly AsyncLocal<Context?> Current = new();
    internal static IDisposable Enter(string path, string text)
    { var previous = Current.Value; Current.Value = new(new(Path.GetFullPath(path), text)); return new Lease(() => Current.Value = previous); }
    private sealed class Lease(Action restore) : IDisposable { public void Dispose() => restore(); }
    internal static string Xml(string target, XObject source, string? resourceKey = null)
        => XmlArguments(source, resourceKey is null ? "element" : "resource") is { } arguments ? Statement(target, resourceKey, arguments) : "";
    internal static string? XmlArguments(XObject source, string kind = "style")
    {
        var origin = source.Annotation<DrawingXamlIncludeExpander.SourceOrigin>();
        var context = Current.Value; if (context is null && origin is null) return null;
        var path = origin?.Path ?? context!.Primary.Path;
        string text;
        try { text = context?.Read(path).Text ?? MxuiResourceAssets.Read(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException) { return null; }
        var info = (IXmlLineInfo)source; var line = origin?.Line ?? info.LineNumber; var column = origin?.Column ?? info.LinePosition;
        if (line < 1 || column < 1) return null;
        var offset = Offset(text, line - 1, column - 1); if (offset < 0) return null;
        if (source is XElement && offset > 0 && text[offset - 1] == '<') offset--;
        var end = offset; char quote = '\0';
        for (; end < text.Length; end++)
        {
            var c = text[end];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '>') { end++; break; }
        }
        try { return Arguments(path, text, offset, end, kind); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException) { return null; }
    }
    private static int Offset(string text, int line, int column)
    {
        var offset = 0;
        while (line-- > 0) { offset = text.IndexOf('\n', offset); if (offset < 0) return -1; offset++; }
        return offset + column <= text.Length ? offset + column : -1;
    }
    internal static string Arguments(string path, string text, int start, int end, string kind)
    {
        var context = Current.Value;
        var input = context is not null && context.Files.TryGetValue(path, out var cached) && cached.Text == text ? cached : new Input(path, text);
        if (context is not null) context.Files[path] = input;
        var a = input.Position(start); var b = input.Position(end);
        var identity = Uri.TryCreate(path, UriKind.Absolute, out var uri) && !uri.IsFile ? path : Path.GetFullPath(path);
        return $"{DrawingCssCompiler.Quote(identity)}, {DrawingCssCompiler.Quote(input.Hash)}, {a.Line}, {a.Column}, {b.Line}, {b.Column}, {DrawingCssCompiler.Quote(kind)}";
    }
    private static string Statement(string target, string? key, string args) => key is null
        ? $"global::MicroSugar.Mxui.DrawControls.DrawingSourceMap.Register({target}, {args});"
        : $"global::MicroSugar.Mxui.DrawControls.DrawingSourceMap.RegisterResource({target}, {key}, {args});";
    internal static string Wrap(string expression, string? args) => args is null ? expression :
        "\n#if MXUI_SOURCE_MAPS\nglobal::MicroSugar.Mxui.DrawControls.DrawingSourceMap.Mark(" + expression + ", " + args + ")\n#else\n" + expression + "\n#endif\n";
}
