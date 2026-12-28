using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Win32 查询而非读取未文档化的注册表倍率；失败保留未知。</summary>
internal static class WindowsUiPreferenceReader
{
    [StructLayout(LayoutKind.Sequential)]
    struct HighContrast { public uint Size, Flags; public nint DefaultScheme; }
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetHighContrast(uint action, uint size, ref HighContrast value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetBoolean(uint action, uint size, out int value, uint flags);
    internal static SystemUiPreferencesSnapshot Read()
    {
        var contrast = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>() };
        bool? highContrast = GetHighContrast(0x0042, contrast.Size, ref contrast, 0) ? (contrast.Flags & 1) != 0 : null;
        bool? reducedMotion = GetBoolean(0x1042, 0, out var animations, 0) ? animations == 0 : null;
        return new(highContrast.HasValue ? highContrast.Value ? SystemContrastPreference.More : SystemContrastPreference.NoPreference : SystemContrastPreference.Unknown,
            reducedMotion, forcedColors: highContrast);
    }
}
