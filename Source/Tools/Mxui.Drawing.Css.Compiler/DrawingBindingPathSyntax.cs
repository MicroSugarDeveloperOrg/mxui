using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time property/indexer grammar. No source text is emitted as a C# expression.</summary>
internal static class DrawingBindingPathSyntax
{
    internal sealed record Step(string Name, string? Index = null)
    {
        internal bool IsIndexer => Index is not null;
        internal string IndexLiteral => Literal(Index!);
    }

    internal static IReadOnlyList<Step> Parse(string path)
    {
        var steps = new List<Step>(); var index = 0;
        while (index < path.Length)
        {
            if (path[index] == '[')
            {
                var start = ++index; char quote = '\0';
                while (index < path.Length)
                {
                    var ch = path[index];
                    if (quote != '\0') { if (ch == '\\') index++; else if (ch == quote) quote = '\0'; }
                    else if (ch is '\'' or '"') quote = ch;
                    else if (ch == ']') break;
                    index++;
                }
                if (index >= path.Length || quote != '\0') throw new FormatException("Unclosed Binding indexer.");
                var token = path[start..index++].Trim(); _ = Literal(token);
                steps.Add(new("Item", token));
            }
            else
            {
                var start = index;
                while (index < path.Length && path[index] is not ('.' or '[')) index++;
                var name = path[start..index];
                if (!DrawingCssCompiler.IsValidIdentifier(name)) throw new FormatException($"Invalid Binding Path member: '{name}'.");
                steps.Add(new(name));
            }
            if (steps.Count > 64) throw new FormatException("Binding paths support at most 64 steps.");
            if (index == path.Length) break;
            if (path[index] == '[') continue;
            if (path[index++] != '.' || index == path.Length || path[index] == '[')
                throw new FormatException($"Invalid Binding Path: '{path}'.");
        }
        if (steps.Count == 0) throw new FormatException("Invalid Binding Path: the path cannot be empty.");
        return steps;
    }

    internal static string Literal(string token)
    {
        if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return number.ToString(CultureInfo.InvariantCulture);
        if (token.Length < 2 || token[0] is not ('\'' or '"') || token[^1] != token[0])
            throw new FormatException("Binding indexers require a nonnegative Int32 or quoted string key.");
        var value = new StringBuilder();
        for (var index = 1; index < token.Length - 1; index++)
        {
            var ch = token[index];
            if (ch == token[0]) throw new FormatException("Escape quotes inside a Binding indexer key.");
            if (ch == '\\')
            {
                if (++index >= token.Length - 1) throw new FormatException("Incomplete Binding indexer escape.");
                ch = token[index] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '\\' => '\\', '\'' => '\'', '"' => '"', _ => throw new FormatException("Unsupported Binding indexer escape.") };
            }
            value.Append(ch);
        }
        return DrawingCssCompiler.Quote(value.ToString());
    }

    internal static bool ValidType(string type)
        => Regex.IsMatch(type, @"^[A-Za-z_][A-Za-z0-9_:.,<>?\[\] ]*$", RegexOptions.CultureInvariant) &&
            !SyntaxFactory.ParseTypeName(type).ContainsDiagnostics;

    internal static string Access(DrawingXamlBindingPathSegmentSymbol segment, string source)
        => segment.IndexerArgument is { } index ? source + "[" + Literal(index) + "]" : source + "." + segment.PropertyName;

    internal static bool Valid(DrawingXamlBindingPathSegmentSymbol segment)
    {
        if (!ValidType(segment.TypeName) || !DrawingCssCompiler.IsValidIdentifier(segment.PropertyName)) return false;
        if (segment.IndexerArgument is { } index) _ = Literal(index);
        return true;
    }
    internal static string Notification(DrawingXamlBindingPathSegmentSymbol segment) => segment.IndexerArgument is null ? segment.PropertyName : "Item[]";
}
