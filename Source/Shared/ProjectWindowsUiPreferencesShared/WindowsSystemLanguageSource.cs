using System.Runtime.InteropServices;
using MicroSugar.Mxui.Localization;
namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Display-language preferences, not keyboard input language or regional number settings.</summary>
public sealed class WindowsSystemLanguageSource : PlatformSystemLanguageSource
{
    private WindowsUiPreferenceWatch? _watch;
    protected override string? ReadLanguage()
    {
        uint count = 0, length = 0;
        GetUserPreferredUILanguages(8, out count, null, ref length);
        if (length == 0 || length > 32768) return null;
        var buffer = new char[length];
        return GetUserPreferredUILanguages(8, out count, buffer, ref length) ? new string(buffer).Split('\0')[0] : null;
    }
    protected override void StartCore() { _watch = new WindowsUiPreferenceWatch(Refresh); _watch.Start(); }
    protected override void StopCore() { var watch = _watch; _watch = null; watch?.Dispose(); }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUserPreferredUILanguages(uint flags, out uint count, [Out] char[]? buffer, ref uint length);
}
