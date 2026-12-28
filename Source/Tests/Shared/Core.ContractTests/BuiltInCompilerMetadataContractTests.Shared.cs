using System.Text.Json;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;


public partial class BuiltInCompilerMetadataContractTests
{
    private static readonly object CompilerGate = new();
    internal static (int Code, string Generated, string Errors) Compile(string input, string? extensions = null, string extension = ".mxaml", string[]? metadataIndexes = null, string[]? resourceIndexes = null, string? discoveryContext = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-metadata-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "Input" + extension);
            var symbols = Path.Combine(root, "Symbols.json");
            var output = Path.Combine(root, "Generated.cs");
            File.WriteAllText(source, input);
            if (extensions is not null) File.WriteAllText(symbols, extensions);
            var arguments = new List<string> { source, extensions is null ? "-" : symbols, output, "Example", "Generated" };
            if (metadataIndexes is not null || resourceIndexes is not null || discoveryContext is not null)
                arguments.AddRange(["", string.Join(';', resourceIndexes ?? []), string.Join(';', metadataIndexes ?? [])]);
            if (discoveryContext is not null) arguments.Add(discoveryContext);
            // This test project compiles the compiler sources directly. Exercise those
            // sources rather than assuming an executable in an obsolete output directory.
            lock (CompilerGate)
            {
                using var errors = new StringWriter(); var previous = Console.Error;
                try
                {
                    Console.SetError(errors);
                    var code = DrawingCompilerDriver.Run(arguments.ToArray());
                    return (code, File.Exists(output) ? File.ReadAllText(output) : "", errors.ToString());
                }
                finally { Console.SetError(previous); }
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
