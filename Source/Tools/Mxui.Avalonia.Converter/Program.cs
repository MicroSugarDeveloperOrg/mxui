using System.Xml;
using System.Xml.Linq;
using MicroSugar.Mxui.AvaloniaConverter;

// Themes: Mxui.Avalonia.Converter --map <library.json> --out <dir> [--name Arc] [--single-file] <Theme.axaml|dir>...
// Pages:  Mxui.Avalonia.Converter --pages --map <library.json> --out <dir> [--class-namespace Ns] <Page.axaml|dir>...
string? Option(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
var options = new HashSet<string> { "--map", "--out", "--inventory", "--name", "--seed", "--class-namespace" };
var flags = new HashSet<string> { "--pages", "--single-file" };
var inputs = args.Where((arg, i) => !options.Contains(arg) && !flags.Contains(arg) && (i == 0 || !options.Contains(args[i - 1]))).ToList();
var mapPath = Option("--map") ?? throw new ArgumentException("--map <library.json> is required.");
var output = Path.GetFullPath(Option("--out") ?? "converted");
var root = AppContext.BaseDirectory;
while (root is not null && !File.Exists(Path.Combine(root, "Microsugar.Mxui.slnx"))) root = Path.GetDirectoryName(root);
var data = Path.Combine(root ?? ".", "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
var inventoryPath = Option("--inventory") ?? Path.Combine(data, "mxui.inventory.json");
if (inputs.Count == 0) throw new ArgumentException("At least one .axaml file or directory is required.");

var map = LibraryMap.Load(mapPath);
var report = new ConversionReport();
// Standard enum value differences (seed "valueRewrites") apply to every library; a library map entry for the same property wins.
foreach (var (property, rewrites) in MappingSeed.Load(Option("--seed") ?? Path.Combine(data, "mapping.seed.json")).ValueRewrites)
{
    if (!map.ValueRewrites.TryGetValue(property, out var existing)) map.ValueRewrites[property] = existing = new(StringComparer.Ordinal);
    foreach (var (from, to) in rewrites) existing.TryAdd(from, to);
}
var inventory = new MxuiInventory(inventoryPath);
var files = inputs.SelectMany(input => Directory.Exists(input)
    ? Directory.EnumerateFiles(input, "*.axaml", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal)
    : (IEnumerable<string>)[input]).ToList();
Directory.CreateDirectory(output);
var name = Option("--name") ?? "Converted";
var settings = new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, NewLineChars = "\n" };
void Save(XDocument document, string file)
{
    var full = Path.Combine(output, file);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    using var writer = XmlWriter.Create(full, settings);
    document.Save(writer);
}

static string RelativeStylePath(IReadOnlyList<string> roots, string file)
{
    var full = Path.GetFullPath(file);
    foreach (var root in roots)
    {
        var fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(fullRoot)) continue;
        var rel = Path.GetRelativePath(fullRoot, full);
        if (Path.IsPathRooted(rel) || rel.StartsWith("..", StringComparison.Ordinal)) continue;
        var parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Where(p => !p.Equals("Themes", StringComparison.OrdinalIgnoreCase)).ToList();
        if (parts.Count >= 3 && parts[^1].EndsWith("Theme.axaml", StringComparison.OrdinalIgnoreCase) &&
            parts[^2].Equals(parts[^1][..^"Theme.axaml".Length], StringComparison.OrdinalIgnoreCase))
            parts.RemoveAt(parts.Count - 2);
        parts[^1] = Path.GetFileNameWithoutExtension(parts[^1]) + ".mxaml";
        return Path.Combine("Styles", Path.Combine([.. parts]));
    }
    return Path.Combine("Styles", Path.GetFileNameWithoutExtension(file) + ".mxaml");
}

if (args.Contains("--pages"))
{
    var pages = new PageConverter(map, inventory, MappingSeed.Load(Option("--seed") ?? Path.Combine(data, "mapping.seed.json")), report);
    foreach (var file in files)
    {
        // Gallery demos reuse file names per folder (Default.axaml); prefix the folder to keep pages distinct.
        var stem = Path.GetFileName(Path.GetDirectoryName(file)) + Path.GetFileNameWithoutExtension(file);
        Save(pages.Convert(file, Option("--class-namespace")), stem + ".mxaml");
    }
    File.WriteAllText(Path.Combine(output, name + "PagesReport.md"), report.Render(map.Library), new System.Text.UTF8Encoding(true));
    Console.WriteLine($"{files.Count} pages → {output}");
    return;
}

var converter = new ThemeConverter(map, inventory, report, new EnumMemberRenamer(MappingSeed.Load(Option("--seed") ?? Path.Combine(data, "mapping.seed.json")), inventory));
if (args.Contains("--single-file"))
{
    foreach (var file in files) converter.ConvertFile(file);
    Save(converter.StyleSheet(), name + "Styles.mxaml");
    Save(converter.TokenDictionary(), name + "Tokens.mxaml");
    File.WriteAllText(Path.Combine(output, name + "Report.md"), report.Render(map.Library), new System.Text.UTF8Encoding(true));
    Console.WriteLine($"{converter.Rules.Count} rules → {Path.Combine(output, name + "Styles.mxaml")}");
    return;
}

// Selector styles in Avalonia <Styles> files ('Style Selector=...') convert like page styles.
var selectorStyles = new PageConverter(map, inventory, MappingSeed.Load(Option("--seed") ?? Path.Combine(data, "mapping.seed.json")), report);
var styleFiles = new List<string>();
var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var file in files)
{
    // Control themes (theme converter) and selector styles (page converter) of the same file become separate Mxui files.
    foreach (var (sheet, suffix) in new[] { (converter.ConvertFile(file), ""), (selectorStyles.ConvertStyles(file), ".Selectors") })
    {
        if (sheet is null) continue;
        var relPath = RelativeStylePath(inputs, file);
        if (suffix.Length > 0) relPath = Path.Combine(Path.GetDirectoryName(relPath) ?? "Styles", Path.GetFileNameWithoutExtension(relPath) + suffix + ".mxaml");
        if (!usedPaths.Add(relPath))
            relPath = Path.Combine(Path.GetDirectoryName(relPath) ?? "Styles", Path.GetFileNameWithoutExtension(relPath) + "_" + usedPaths.Count + ".mxaml");
        Save(sheet, relPath);
        styleFiles.Add(relPath);
    }
}
Save(converter.StyleIndex(styleFiles), name + "Styles.mxaml");
Save(converter.TokenDictionary(), name + "Tokens.mxaml");
Save(ControlThemeCatalog.CreateResourceDictionary(), Path.Combine("Themes", "ControlThemes.mxaml"));
Save(ControlThemeCatalog.CreateResourcesIndex(name), name + "Resources.mxaml");
var themeNamespace = Option("--class-namespace") ?? $"Mxui.{name}";
File.WriteAllText(Path.Combine(output, name + "Theme.cs"), ControlThemeCatalog.CreateThemeClass(themeNamespace, name), new System.Text.UTF8Encoding(true));
File.WriteAllText(Path.Combine(output, name + "Report.md"), report.Render(map.Library), new System.Text.UTF8Encoding(true));
Console.WriteLine($"{styleFiles.Count} style files ({converter.Rules.Count} rules) + Themes/ControlThemes.mxaml → {output}");
