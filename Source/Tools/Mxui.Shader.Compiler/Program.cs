using MicroSugar.Mxui.Tools.Shaders;

try
{
    if (args.Length is < 2 or > 3 || args[0] is not ("--verify" or "--compile") || args[0] == "--compile" && args.Length != 3 || args[0] == "--verify" && args.Length != 2)
        throw new ArgumentException("Usage: Mxui.Shader.Compiler --verify <manifest> | --compile <manifest> <fxc.exe>");
    var rebuilt = ShaderPackageCompiler.Process(args[1], args[0] == "--compile" ? args[2] : null);
    Console.WriteLine(rebuilt ? "Offline shader package compiled and verified." : "Offline shader package verified; no compilation needed.");
    return 0;
}
catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
