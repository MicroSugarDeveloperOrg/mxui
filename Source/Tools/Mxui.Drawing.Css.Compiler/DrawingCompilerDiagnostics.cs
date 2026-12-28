using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Stable build-time diagnostic categories shared by the CSS and XAML frontends.</summary>
internal static class DrawingCompilerDiagnostics
{
    internal sealed class BatchLog : IDisposable
    {
        private static readonly System.Threading.AsyncLocal<BatchLog?> Current = new();
        private readonly BatchLog? previous = Current.Value;
        private readonly List<(bool Error, string Message)> entries = new();
        internal BatchLog() => Current.Value = this;
        internal static void Write(bool error, string message)
        {
            if (Current.Value is { } log) log.entries.Add((error, message));
            else (error ? Console.Error : Console.Out).WriteLine(message);
        }
        internal void Flush()
        {
            foreach (var entry in entries) Write(entry.Error, entry.Message);
        }
        public void Dispose() => Current.Value = previous;
    }

    internal const string Syntax = "MXUI1001";
    internal const string Selector = "MXUI1002";
    internal const string Property = "MXUI1003";
    internal const string Resource = "MXUI1004";
    internal const string Binding = "MXUI1005";
    internal const string Include = "MXUI1006";
    internal const string Template = "MXUI1007";
    internal const string Configuration = "MXUI1099";

    internal static void SetLocation(FormatException error, string? path, int line, int column)
    {
        if (!string.IsNullOrWhiteSpace(path))
            error.Data["Mxui.DiagnosticPath"] = Path.GetFullPath(path);
        if (line > 0) error.Data["Mxui.DiagnosticLine"] = line;
        if (column > 0) error.Data["Mxui.DiagnosticColumn"] = column;
    }

    /// <summary>A selector uses a pseudo-class the target type does not declare with [DrawingPseudoClasses].</summary>
    internal const string UndeclaredPseudoClass = "MXUI2001";
    internal const string ConditionalThemeClass = "MXUI2002";

    private sealed class WarningScope(string path) : IDisposable
    {
        internal readonly string Path = path;
        internal readonly HashSet<string> Messages = new(StringComparer.Ordinal);
        internal WarningScope? Previous;
        public void Dispose()
        {
            CurrentWarnings.Value = Previous;
            // MSBuild canonical format: the Exec task reports these lines as build warnings.
            foreach (var message in Messages.OrderBy(message => message, StringComparer.Ordinal))
                BatchLog.Write(false, $"{Path}: warning {message}");
        }
    }
    private static readonly System.Threading.AsyncLocal<WarningScope?> CurrentWarnings = new();

    /// <summary>Collects warnings for one compiled source file and prints them when disposed.</summary>
    internal static IDisposable CollectWarnings(string sourcePath)
    {
        var scope = new WarningScope(sourcePath) { Previous = CurrentWarnings.Value };
        CurrentWarnings.Value = scope;
        return scope;
    }

    /// <summary>Records a non-fatal diagnostic. Outside a driver scope (direct API use) warnings are dropped.</summary>
    internal static bool HasWarnings => CurrentWarnings.Value?.Messages.Count > 0;
    internal static void Warn(string code, string message) =>
        CurrentWarnings.Value?.Messages.Add($"{code}: {message.Replace('\r', ' ').Replace('\n', ' ')}");

    internal static string FormatForMsBuild(FormatException error)
    {
        var code = error.Data["Mxui.DiagnosticCode"] as string ?? Configuration;
        var message = error.Message;
        if (message.StartsWith(code + ": ", StringComparison.Ordinal))
            message = message[(code.Length + 2)..];
        message = message.Replace('\r', ' ').Replace('\n', ' ');
        if (error.Data["Mxui.DiagnosticPath"] is string path &&
            error.Data["Mxui.DiagnosticLine"] is int line &&
            error.Data["Mxui.DiagnosticColumn"] is int column)
            return $"{path}({line},{column}): error {code}: {message}";
        return $"error {code}: {message}";
    }

    internal static void Report(Exception error, string sourcePath)
    {
        var xml = error as System.Xml.XmlException;
        var diagnostic = WithCode(error as FormatException ?? new FormatException(error.Message, error),
            xml is null ? Configuration : Syntax);
        if (!diagnostic.Data.Contains("Mxui.DiagnosticPath"))
        {
            if (xml is not null && Uri.TryCreate(xml.SourceUri, UriKind.Absolute, out var uri) && uri.IsFile)
                sourcePath = uri.LocalPath;
            SetLocation(diagnostic, sourcePath, Math.Max(1, xml?.LineNumber ?? 0),
                Math.Max(1, xml?.LinePosition ?? 0));
        }
        BatchLog.Write(true, FormatForMsBuild(diagnostic));
    }

    internal static FormatException WithCode(FormatException error, string code)
    {
        if (error.Data.Contains("Mxui.DiagnosticCode")) return error;
        var diagnosed = new FormatException($"{code}: {error.Message}", error);
        diagnosed.Data["Mxui.DiagnosticCode"] = code;
        return diagnosed;
    }

    internal static FormatException AtCssOffset(string css, int offset, string code, FormatException error,
        string? sourcePath = null)
    {
        var line = 1;
        var column = 1;
        for (var index = 0; index < offset && index < css.Length; index++)
        {
            if (css[index] == '\n') { line++; column = 1; }
            else column++;
        }
        var file = sourcePath is null ? "" : $"'{Path.GetFullPath(sourcePath)}' ";
        var diagnosed = new FormatException(
            $"{code}: CSS error at {file}line {line}, column {column} (offset {offset}): {error.Message}", error);
        diagnosed.Data["Mxui.DiagnosticCode"] = code;
        SetLocation(diagnosed, sourcePath, line, column);
        return diagnosed;
    }
}
