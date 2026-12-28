using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Tests.NativeAotLlvm;

/// <summary>Checks the existing upstream JS locale ABI without changing CoreLib.
/// A pass here does not mean CultureInfo's still-InternalCall declaration is fixed.</summary>
internal static partial class GlobalizationAbiProbe
{
    internal static unsafe string Read(string displayCulture, string locale)
    {
        Span<char> result = stackalloc char[80];
        fixed (char* display = displayCulture)
        fixed (char* name = locale)
        fixed (char* buffer = result)
        {
            var error = GetLocaleInfo(display, displayCulture.Length, name, locale.Length, buffer, result.Length, out var length);
            if (error != 0)
            {
                try { throw new InvalidOperationException(Marshal.PtrToStringUni(error)); }
                finally { Marshal.FreeHGlobal(error); }
            }
            if (length < 0 || length > result.Length) throw new InvalidOperationException("Invalid locale ABI result length.");
            return new string(result[..length]);
        }
    }

    [LibraryImport("System.Runtime.InteropServices.JavaScript", EntryPoint = "SystemJS_GetLocaleInfo")]
    private static unsafe partial nint GetLocaleInfo(char* displayCulture, int displayCultureLength,
        char* locale, int localeLength, char* buffer, int bufferLength, out int resultLength);
}
