using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Tests.NativeAotLlvm;

// Built with the ordinary browser class-library SDK, exactly as Mxui's bridges are.
public static partial class LibraryInterop
{
    public static int ReadAnswer() => Add(20, 22);
    [JSImport("add", "mxui-llvm-interop")] private static partial int Add(int left, int right);
}
