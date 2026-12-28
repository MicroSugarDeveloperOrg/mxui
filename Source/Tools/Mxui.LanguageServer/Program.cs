using MicroSugar.Mxui.LanguageServer;

if (args.Length == 2 && args[0] == "--export-builtin-catalog")
{
    using var catalog = MicroSugar.Mxui.Drawing.Css.Compiler.BuiltInCompilerMetadata.Merge();
    LanguageCatalogExporter.Export(catalog.RootElement, args[1]);
    return 0;
}
if (args.Length == 3 && args[0] == "--export-source-index")
{
    SourceIndexExporter.Export(args[1], args[2]);
    return 0;
}
if (args.Length == 3 && args[0] == "--export-catalog")
{
    // Explicit build-tool operation. Never executed on behalf of an editor document.
    var discovered = MicroSugar.Mxui.Drawing.Css.Compiler.MxuiTypeDiscovery.FromContext(args[1]).Discover();
    using var catalog = MicroSugar.Mxui.Drawing.Css.Compiler.BuiltInCompilerMetadata.Merge(discovered: discovered);
    LanguageCatalogExporter.Export(catalog.RootElement, args[2]);
    return 0;
}
if (args.Length != 0 && !(args.Length == 1 && args[0] == "--stdio"))
{
    Console.Error.WriteLine("Usage: Mxui.LanguageServer [--stdio] | --export-catalog <mxui-types.txt> <output.json> | --export-builtin-catalog <output.json> | --export-source-index <source-directory> <output.json>");
    return 2;
}
return await new LanguageServer().RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput());
