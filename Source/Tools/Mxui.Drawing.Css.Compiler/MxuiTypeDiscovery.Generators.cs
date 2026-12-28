using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

public sealed partial class MxuiTypeDiscovery
{
    // The normal C# compiler runs after MXAML. Run the project's own generators
    // for discovery too, instead of guessing names/types from vendor attributes
    // or depending on stale generated files from a previous successful build.
    // These only implement partial members or add internal helpers. Markup cannot see any of it.
    private static readonly HashSet<string> ImplementationGenerators = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.CodeAnalysis.NetAnalyzers", "Microsoft.CodeAnalysis.CSharp.NetAnalyzers", "Microsoft.Interop.ComInterfaceGenerator",
        "Microsoft.Interop.JavaScript.JSImportGenerator", "Microsoft.Interop.LibraryImportGenerator", "Microsoft.Interop.SourceGeneration",
        "System.Text.RegularExpressions.Generator", "System.Windows.Forms.Analyzers", "System.Windows.Forms.Analyzers.CSharp",
        "System.Windows.Forms.Analyzers.CodeFixes.CSharp", "WinRT.SourceGenerator"
    };
    // What these add to the visible API follows from declarations and attributes, which the declaration stamp contains.
    // Any other generator may look into method bodies, so the stamp includes its output.
    private static readonly HashSet<string> DeclarationGenerators = new(StringComparer.OrdinalIgnoreCase)
    {
        "System.Text.Json.SourceGeneration", "CommunityToolkit.Mvvm.SourceGenerators", "CommunityToolkit.Mvvm.CodeFixers",
        "Mxui.DataGrid.Generator", "Mxui.CSharpMarkup.Generator"
    };
    private static bool DependsOnDeclarationsOnly(string path) => DeclarationGenerators.Contains(Path.GetFileNameWithoutExtension(path));

    private static CSharpCompilation GenerateDiscoverySources(CSharpCompilation input, CSharpParseOptions options,
        IEnumerable<string> analyzers, IEnumerable<string> additionalFiles, IEnumerable<string> analyzerConfigs)
    {
        var paths = analyzers.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(path => !ImplementationGenerators.Contains(Path.GetFileNameWithoutExtension(path))).ToArray();
        if (paths.Length == 0) return input;
        var loader = new DiscoveryGeneratorLoader();
        try
        {
            foreach (var path in paths) loader.AddDependencyLocation(path);
            var generators = ImmutableArray.CreateBuilder<ISourceGenerator>();
            foreach (var path in paths)
            {
                var reference = new AnalyzerFileReference(path, loader);
                reference.AnalyzerLoadFailed += (_, failure) => throw new FormatException(
                    "Cannot load XAML discovery generator '" + path + "': " + failure.Message);
                generators.AddRange(reference.GetGenerators(LanguageNames.CSharp));
            }
            if (generators.Count == 0) return input;
            GeneratorDriver driver = CSharpGeneratorDriver.Create(generators.ToImmutable(),
                additionalFiles.Select(path => (AdditionalText)new DiscoveryAdditionalText(path)).ToImmutableArray(), options,
                new DiscoveryConfigProvider(analyzerConfigs));
            driver = driver.RunGeneratorsAndUpdateCompilation(input, out var updated, out var diagnostics);
            var errors = diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
            var failures = driver.GetRunResult().Results.Where(result => result.Exception is not null).ToArray();
            if (errors.Length != 0 || failures.Length != 0)
                throw new FormatException("XAML discovery source generation failed: " + string.Join("; ",
                    errors.Select(diagnostic => diagnostic.ToString()).Concat(failures.Select(result => result.Exception!.Message))));
            return (CSharpCompilation)updated;
        }
        finally { loader.Unload(); }
    }
    private sealed class DiscoveryConfigProvider : AnalyzerConfigOptionsProvider
    {
        private readonly AnalyzerConfigSet _configs;
        internal DiscoveryConfigProvider(IEnumerable<string> paths)
        {
            _configs = AnalyzerConfigSet.Create(paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => AnalyzerConfig.Parse(File.ReadAllText(path), path)).ToImmutableArray());
            GlobalOptions = new DiscoveryConfigOptions(_configs.GlobalConfigOptions.AnalyzerOptions);
        }
        public override AnalyzerConfigOptions GlobalOptions { get; }
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new DiscoveryConfigOptions(_configs.GetOptionsForSourcePath(tree.FilePath).AnalyzerOptions);
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new DiscoveryConfigOptions(_configs.GetOptionsForSourcePath(textFile.Path).AnalyzerOptions);
    }
    private sealed class DiscoveryConfigOptions(ImmutableDictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override IEnumerable<string> Keys => values.Keys;
        public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
    }
    private sealed class DiscoveryAdditionalText(string path) : AdditionalText
    {
        public override string Path { get; } = System.IO.Path.GetFullPath(path);
        public override SourceText GetText(System.Threading.CancellationToken cancellationToken = default)
            => SourceText.From(File.ReadAllText(Path));
    }
    private sealed class DiscoveryGeneratorLoader : AssemblyLoadContext, IAnalyzerAssemblyLoader
    {
        private readonly Dictionary<string, string> _assemblies = new(StringComparer.OrdinalIgnoreCase);
        internal DiscoveryGeneratorLoader() : base(isCollectible: true) { }
        public void AddDependencyLocation(string fullPath)
        {
            // Analyzer dependencies are resolved beside the declared analyzer,
            // while SDK Roslyn and framework types keep their original identity.
            foreach (var path in Directory.EnumerateFiles(System.IO.Path.GetDirectoryName(fullPath)!, "*.dll"))
                _assemblies.TryAdd(System.IO.Path.GetFileNameWithoutExtension(path), path);
        }
        public Assembly LoadFromPath(string fullPath) => LoadFromAssemblyPath(System.IO.Path.GetFullPath(fullPath));
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(Compilation).Assembly.GetName().Name) return typeof(Compilation).Assembly;
            if (name.Name == typeof(CSharpCompilation).Assembly.GetName().Name) return typeof(CSharpCompilation).Assembly;
            return name.Name is { } key && _assemblies.TryGetValue(key, out var path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}
