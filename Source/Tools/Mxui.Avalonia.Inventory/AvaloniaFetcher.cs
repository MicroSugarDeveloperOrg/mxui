using System.IO.Compression;

namespace MicroSugar.Mxui.AvaloniaInventory;

/// <summary>Downloads the pinned Avalonia packages and extracts only their managed lib assemblies.
/// Build assets (MSBuild tasks, analyzers, telemetry) are never extracted or executed.</summary>
internal static class AvaloniaFetcher
{
    /// <summary>Exact package set for the inventory baseline. DataGrid ships on its own release line.</summary>
    public static IReadOnlyList<(string Id, string Version)> Packages(string avaloniaVersion) =>
    [
        ("Avalonia", avaloniaVersion),
        ("Avalonia.Remote.Protocol", avaloniaVersion),
        ("MicroCom.Runtime", "0.11.6"),
        ("Avalonia.Controls.ColorPicker", avaloniaVersion),
        ("Avalonia.Controls.DataGrid", "12.1.2"),
        ("Avalonia.Controls.TreeDataGrid", "12.3.2"),
    ];

    static readonly string[] PreferredFrameworks = ["net10.0", "net9.0", "net8.0", "netstandard2.1", "netstandard2.0"];

    public static async Task<string> FetchAsync(string avaloniaVersion, string directory)
    {
        var lib = Path.Combine(directory, "lib");
        var marker = Path.Combine(directory, ".complete");
        var expected=string.Join(Environment.NewLine,Packages(avaloniaVersion).Select(package=>package.Id+" "+package.Version));
        if (File.Exists(marker)&&File.ReadAllText(marker)==expected) return lib;
        Directory.CreateDirectory(lib);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mxui.Avalonia.Inventory/1.0");
        foreach (var (id, version) in Packages(avaloniaVersion))
        {
            var lower = id.ToLowerInvariant();
            var url = $"https://api.nuget.org/v3-flatcontainer/{lower}/{version}/{lower}.{version}.nupkg";
            Console.WriteLine($"fetch {id} {version}");
            var bytes = await http.GetByteArrayAsync(url);
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            var framework = PreferredFrameworks.FirstOrDefault(tfm =>
                archive.Entries.Any(entry => entry.FullName.StartsWith($"lib/{tfm}/", StringComparison.OrdinalIgnoreCase)))
                ?? throw new InvalidOperationException($"{id} {version} has no supported lib folder.");
            foreach (var entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith($"lib/{framework}/", StringComparison.OrdinalIgnoreCase)) continue;
                if (!entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                    !entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                // Entry names are reduced to a file name, so archive paths cannot escape the target directory.
                entry.ExtractToFile(Path.Combine(lib, Path.GetFileName(entry.Name)), overwrite: true);
            }
        }
        await File.WriteAllTextAsync(marker, string.Join(Environment.NewLine,
            Packages(avaloniaVersion).Select(package => package.Id + " " + package.Version)));
        return lib;
    }
}
