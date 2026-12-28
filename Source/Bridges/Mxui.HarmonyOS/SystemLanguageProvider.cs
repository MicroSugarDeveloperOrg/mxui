using System.Runtime.InteropServices;
using MicroSugar.Mxui.Localization;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS system language source reading BCP-47 locale tags via the host API.
/// </summary>
public sealed unsafe class SystemLanguageProvider : PlatformSystemLanguageSource
{
    private readonly Func<string?> _readLanguage;

    public SystemLanguageProvider()
        : this(ReadFromHostApi)
    {
    }

    internal SystemLanguageProvider(Func<string?> readLanguage)
    {
        _readLanguage = readLanguage ?? throw new ArgumentNullException(nameof(readLanguage));
    }

    protected override string? ReadLanguage() => _readLanguage();
    protected override void StartCore() => HarmonyOSContext.ActiveLanguageProvider = new WeakReference<SystemLanguageProvider>(this);
    protected override void StopCore() => HarmonyOSContext.ActiveLanguageProvider = null;

    public void NotifyLanguageChanged() => Refresh();

    private static string? ReadFromHostApi()
    {
        if (!HarmonyOSContext.HasHostApi)
            return null;
        var getConfig = HarmonyOSContext.HostApi.GetSystemConfig;
        if (getConfig is null)
            return null;

        int colorMode = -1;
        float fontScale = 1.0f;
        byte* buffer = stackalloc byte[128];
        if (getConfig(&colorMode, &fontScale, buffer, 128) != 0)
            return null;
        return Marshal.PtrToStringUTF8((nint)buffer);
    }
}
