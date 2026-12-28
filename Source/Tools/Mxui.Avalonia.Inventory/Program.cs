using System.Text.Json;
using MicroSugar.Mxui.AvaloniaInventory;

// Usage:
//   dotnet run --project Source/Tools/Mxui.Avalonia.Inventory -- [--version 12.1.4] [--data Source/Tools/Mxui.Avalonia.Converter/Data] [--out .vs/avalonia/report]
// Fetches the pinned Avalonia packages into .vs/avalonia/<version>/, extracts both inventories,
// and writes them with gap-<version>.json beside the converter, which reads all of them (--data), and gap-report.md under --out.

var version = Option("--version") ?? "12.1.4";
var root = FindRepositoryRoot();
var data = Path.GetFullPath(Option("--data") ?? Path.Combine(root, "Source", "Tools", "Mxui.Avalonia.Converter", "Data"));
var output = Path.GetFullPath(Option("--out") ?? Path.Combine(root, ".vs", "avalonia", "report"));
Directory.CreateDirectory(data);
Directory.CreateDirectory(output);

var seedPath = Path.Combine(data, "mapping.seed.json");
var seed = File.Exists(seedPath)
    ? JsonSerializer.Deserialize(File.ReadAllText(seedPath), InventoryJson.Default.MappingSeed) ?? new MappingSeed()
    : new MappingSeed();
if (seed.AvaloniaVersion.Length > 0 && seed.AvaloniaVersion != version)
    Console.WriteLine($"warning: seed targets Avalonia {seed.AvaloniaVersion}, inventory uses {version}");

var lib = await AvaloniaFetcher.FetchAsync(version, Path.Combine(root, ".vs", "avalonia", version));
var avalonia = new AvaloniaExtractor(lib).Extract(version);
var mxui = new MxuiExtractor(Path.Combine(root, "Source", "Core")).Extract();
var gap = new InventoryDiff(avalonia, mxui, seed).Compute();

Write(Path.Combine(data, $"avalonia-{version}.inventory.json"), JsonSerializer.Serialize(avalonia, InventoryJson.Default.InventoryDocument));
Write(Path.Combine(data, "mxui.inventory.json"), JsonSerializer.Serialize(mxui, InventoryJson.Default.InventoryDocument));
Write(Path.Combine(data, $"gap-{version}.json"), JsonSerializer.Serialize(gap, InventoryJson.Default.GapDocument));
Write(Path.Combine(output, "gap-report.md"), GapReport.Render(gap, avalonia, mxui));

foreach (var pair in gap.Summary) Console.WriteLine($"{pair.Key,-26} {pair.Value}");
Console.WriteLine($"warnings: avalonia {avalonia.Warnings.Count}, mxui {mxui.Warnings.Count}");
return 0;

static void Write(string path, string content)
{
    File.WriteAllText(path, content.ReplaceLineEndings("\n"));
    Console.WriteLine("wrote " + path);
}

static string FindRepositoryRoot()
{
    for (var directory = new DirectoryInfo(Environment.CurrentDirectory); directory != null; directory = directory.Parent)
        if (File.Exists(Path.Combine(directory.FullName, "Microsugar.Mxui.slnx"))) return directory.FullName;
    for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        if (File.Exists(Path.Combine(directory.FullName, "Microsugar.Mxui.slnx"))) return directory.FullName;
    throw new InvalidOperationException("Run from inside the Mxui repository (Microsugar.Mxui.slnx not found).");
}

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
