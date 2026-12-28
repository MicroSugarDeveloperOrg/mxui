using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS;

public enum HarmonyOSDeviceFormFactor
{
    Unknown,
    Phone,
    Tablet,
    TwoInOne,
    Tv,
}

/// <summary>
/// Reports HarmonyOS platform, idiom (phone / foldable / tablet / 2-in-1 / TV) and
/// primary interaction facts without performing native queries on reads.
/// </summary>
public sealed class AdaptiveEnvironmentProvider(IMxuiApplication application) : AdaptiveEnvironmentProviderBase(
    application,
    "Mxui.HarmonyOS.AdaptiveEnvironment",
    new(AdaptivePlatform.HarmonyOS, host: "HarmonyOS"))
{
    private AdaptiveEnvironmentSnapshot _observed = new(AdaptivePlatform.HarmonyOS, host: "HarmonyOS");
    private long _version;
    private bool _started;

    protected override AdaptiveEnvironmentSnapshot ReadCurrent() => _observed;

    protected override void StartCore(long version)
    {
        _version = version;
        _started = true;
        HarmonyOSContext.DeviceChanged += Observe;
        _observed = HarmonyOSContext.Device;
    }

    protected override void StopCore()
    {
        HarmonyOSContext.DeviceChanged -= Observe;
        _started = false;
        _version = 0;
        _observed = new(AdaptivePlatform.HarmonyOS, host: "HarmonyOS");
    }

    public void UpdateObservation(HarmonyOSDeviceFormFactor formFactor, double smallestWidthVp, int foldMode = 0)
        => Observe(Classify(formFactor, smallestWidthVp, foldMode));

    private void Observe(AdaptiveEnvironmentSnapshot next)
    {
        if (_observed == next) return;
        _observed = next;
        if (_started && IsCurrent(_version))
            Notify(_version);
    }

    internal static AdaptiveEnvironmentSnapshot Classify(
        HarmonyOSDeviceFormFactor formFactor,
        double smallestWidthVp,
        int foldMode, bool pointer = false)
    {
        AdaptiveIdiom idiom = formFactor switch
        {
            HarmonyOSDeviceFormFactor.TwoInOne => AdaptiveIdiom.Desktop,
            HarmonyOSDeviceFormFactor.Tv => AdaptiveIdiom.TV,
            HarmonyOSDeviceFormFactor.Tablet => AdaptiveIdiom.Tablet,
            _ when (OhosFoldDisplayMode)foldMode == OhosFoldDisplayMode.Full => AdaptiveIdiom.Tablet,
            _ when smallestWidthVp >= 600.0 => AdaptiveIdiom.Tablet,
            _ when smallestWidthVp > 0.0 || formFactor == HarmonyOSDeviceFormFactor.Phone => AdaptiveIdiom.Phone,
            _ => AdaptiveIdiom.Unknown,
        };

        AdaptiveInteraction interaction = pointer ? AdaptiveInteraction.Pointer : formFactor switch
        {
            HarmonyOSDeviceFormFactor.TwoInOne => AdaptiveInteraction.Pointer,
            HarmonyOSDeviceFormFactor.Phone or HarmonyOSDeviceFormFactor.Tablet => AdaptiveInteraction.Touch,
            _ => AdaptiveInteraction.Unknown,
        };

        return new(AdaptivePlatform.HarmonyOS, idiom, interaction, host: "HarmonyOS");
    }
}
