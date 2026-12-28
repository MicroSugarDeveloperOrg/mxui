using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.SampleBoundary;

try
{
    var files = new List<string>(); var references = new List<string>(); var symbols = Array.Empty<string>(); string root;
    var generated = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    if (args.Length == 2 && args[0] == "--context")
    {
        var records = File.ReadAllLines(args[1]); root = records.Single(line => line.StartsWith("P|", StringComparison.Ordinal))[2..];
        files.AddRange(records.Where(line => line.StartsWith("S|", StringComparison.Ordinal)).Select(line => line[2..]));
        generated.UnionWith(records.Where(line => line.StartsWith("G|", StringComparison.Ordinal)).Select(line => Path.GetFullPath(line[2..])));
        references.AddRange(records.Where(line => line.StartsWith("R|", StringComparison.Ordinal)).Select(line => line[2..]));
        symbols = records.FirstOrDefault(line => line.StartsWith("D|", StringComparison.Ordinal))?[2..].Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
    }
    else if (args.Length >= 2 && args[0] == "--repository")
    {
        root = Path.GetFullPath(args[1]); files.AddRange(Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")));
        references.AddRange(((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        foreach (var directory in args.Skip(2))
        {
            if (!Directory.Exists(directory)) throw new ArgumentException("Framework reference directory does not exist; build the framework before the repository audit: " + directory);
            references.AddRange(Directory.EnumerateFiles(directory, "Mxui.*.dll", SearchOption.TopDirectoryOnly));
        }
        if (!references.Any(path => Path.GetFileName(path) == "Mxui.DrawControls.dll"))
            throw new ArgumentException("Build DrawControls before the repository audit, or provide its assembly directory.");
    }
    else throw new ArgumentException("Usage: --context <MSBuild input file> | --repository <Samples directory> [framework assembly directories...]");
    root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    var trees = files.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: symbols), path)).ToArray();
    if (trees.Length == 0) throw new ArgumentException("No sample source files were supplied.");
    var metadata = references.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).Select(path => MetadataReference.CreateFromFile(path));
    var compilation = CSharpCompilation.Create("SampleBoundaryCheck", trees, metadata, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    var findings = trees.Where(tree => !generated.Contains(Path.GetFullPath(tree.FilePath)) && Path.GetFullPath(tree.FilePath).StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        .SelectMany(tree => SampleBoundaryRules.Analyze(compilation, tree)).ToArray();
    foreach (var finding in findings)
    { var location = finding.Location.GetLineSpan(); Console.Error.WriteLine($"{location.Path}({location.StartLinePosition.Line + 1},{location.StartLinePosition.Character + 1}): error {finding.Id}: {finding.Message}"); }
    Console.WriteLine($"Sample boundary check: {findings.Length} violation(s), {trees.Length} source file(s).");
    return findings.Length == 0 ? 0 : 1;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
{ Console.Error.WriteLine("error MXUISAMPLE000: " + error.Message); return 2; }
