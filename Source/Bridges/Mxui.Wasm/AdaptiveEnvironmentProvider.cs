using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>Browser primary-pointer media preferences. Neither UA nor touch capability
/// establishes a Phone/Tablet idiom; browser device idiom stays Unknown.</summary>
public sealed partial class AdaptiveEnvironmentProvider(IMxuiApplication application) : AdaptiveEnvironmentProviderBase(application,
    "Mxui.Wasm.AdaptiveEnvironment", new(AdaptivePlatform.Browser, host: "Wasm"))
{
    private int _handle;
    private Action? _callback;
    protected override AdaptiveEnvironmentSnapshot ReadCurrent()
    {
        var interaction = GetInteraction(_handle);
        return new(AdaptivePlatform.Browser, interaction: interaction is >= 0 and <= 2 ? (AdaptiveInteraction)interaction : AdaptiveInteraction.Unknown, host: "Wasm");
    }
    protected override void StartCore(long version)
    {
        _callback = () => Notify(version); _handle = WatchInteraction(_callback);
        if (_handle == 0) throw new InvalidOperationException("A browser window is required to observe primary input preferences.");
    }
    protected override void StopCore()
    {
        var handle = _handle; _handle = 0;
        try { if (handle != 0) UnwatchInteraction(handle); }
        finally { _callback = null; }
    }
    [JSImport("watchAdaptiveInteraction", "mxui")]
    private static partial int WatchInteraction([JSMarshalAs<JSType.Function>] Action callback);
    [JSImport("getAdaptiveInteraction", "mxui")]
    private static partial int GetInteraction(int handle);
    [JSImport("unwatchAdaptiveInteraction", "mxui")]
    private static partial void UnwatchInteraction(int handle);
}
