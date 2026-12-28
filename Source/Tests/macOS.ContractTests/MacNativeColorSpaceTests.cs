using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace macOS.ContractTests;

/// <summary>
/// Mxui colours are sRGB. AppKit's calibrated constructors interpret the same components as Generic RGB (device ones as the display's space),
/// so native controls drifted from the software renderer (<c>#005C8B</c> showed as <c>#00709D</c>). The macOS bridges must
/// build every colour through <c>MacColors.ToNSColor</c> or an explicit sRGB constructor; the shared Apple render
/// code uses <c>CGColor.CreateSrgb</c>. This guard runs without an Apple runtime; the pixel behaviour is covered by <c>macOS.Render.Tests</c> on a Mac.
/// </summary>
[TestClass]
public sealed class MacNativeColorSpaceTests
{
    private static readonly Regex GenericRgb = new(
        @"\bNSColor\s*\.\s*(FromCalibratedRgba|FromCalibratedRgb|FromCalibratedWhite|FromCalibratedHsba|FromDeviceRgba|FromDeviceRgb|FromDeviceWhite|FromDeviceHsba)\s*\(" +
        @"|\bnew\s+CGColor\s*\([^;]*,[^;]*,[^;]*,|\bCGColor\s*\.\s*CreateGeneric" +
        // Target-typed form: CGColor NativeColor(Color c) => new(r, g, b, a);
        @"|\bCGColor\b[^;{]*?(=>|=)\s*new\s*\([^;]*,[^;]*,[^;]*,",
        RegexOptions.CultureInvariant);

    private static string SourceRoot([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", ".."));

    private static IEnumerable<string> AppleProjects() =>
        Directory.EnumerateDirectories(Path.Combine(SourceRoot(), "Bridges"), "Mxui.macOS*")
            .Concat(Directory.EnumerateDirectories(Path.Combine(SourceRoot(), "Shared"), "ProjectApple*"));

    [TestMethod]
    public void MacOSBridgesBuildNativeColoursInSrgb()
    {
        var offenders = new List<string>();
        var scanned = 0;
        foreach (var project in AppleProjects())
            foreach (var file in Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                    file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                    continue;
                scanned++;
                // Strip line comments, then match the whole file: constructor arguments often wrap onto the next line.
                var lines = File.ReadAllLines(file);
                var code = string.Join("\n", lines.Select(line =>
                    line.IndexOf("//", StringComparison.Ordinal) is var comment and >= 0 ? line[..comment] : line));
                foreach (Match match in GenericRgb.Matches(code))
                {
                    var line = code.AsSpan(0, match.Index).Count('\n');
                    offenders.Add($"{Path.GetRelativePath(SourceRoot(), file)}:{line + 1}: {lines[line].Trim()}");
                }
            }
        Assert.IsTrue(scanned > 40, $"Only {scanned} macOS bridge source files were found under {SourceRoot()}.");
        Assert.AreEqual(0, offenders.Count,
            "Use MacColors.ToNSColor (or NSColor.FromSrgb / CGColor.CreateSrgb) instead of a Generic RGB constructor:\n" +
            string.Join("\n", offenders));
    }
}
