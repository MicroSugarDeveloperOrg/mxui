using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS display service backed by libnative_display_manager.so (API 12+).
/// Always queries the platform on demand (never caches display lists).
/// Mobile/tablet forms report the single default display; errors degrade to empty list.
/// </summary>
public sealed unsafe class DisplayProvider : IDisplayProvider
{
    private readonly Func<Display?> _readDefaultDisplay;
    private readonly Action<Action>? _subscribeNative;
    private readonly Action? _unsubscribeNative;
    private bool _watching;

    public DisplayProvider()
        : this(ReadDefaultDisplayFromNdk, null, null)
    {
    }

    internal DisplayProvider(
        Func<Display?> readDefaultDisplay,
        Action<Action>? subscribeNative = null,
        Action? unsubscribeNative = null)
    {
        _readDefaultDisplay = readDefaultDisplay ?? throw new ArgumentNullException(nameof(readDefaultDisplay));
        _subscribeNative = subscribeNative;
        _unsubscribeNative = unsubscribeNative;
    }

    public bool IsSupported => true;
    public event EventHandler<DisplayChangedEventArgs>? Changed;

    public IReadOnlyList<Display> GetAllDisplays()
    {
        try
        {
            var display = _readDefaultDisplay();
            return display is null ? Array.Empty<Display>() : [display];
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return Array.Empty<Display>();
        }
    }

    public Display? FromPoint(double logicalX, double logicalY)
    {
        if (double.IsNaN(logicalX) || double.IsInfinity(logicalX) ||
            double.IsNaN(logicalY) || double.IsInfinity(logicalY))
            return null;

        foreach (var display in GetAllDisplays())
        {
            var b = display.Bounds;
            if (logicalX >= b.X && logicalX < b.X + b.Width &&
                logicalY >= b.Y && logicalY < b.Y + b.Height)
                return display;
        }
        return null;
    }

    public void StartWatching()
    {
        if (_watching) return;
        _watching = true;
        _subscribeNative?.Invoke(RaiseChanged);
    }

    public void StopWatching()
    {
        if (!_watching) return;
        _watching = false;
        _unsubscribeNative?.Invoke();
    }

    internal void RaiseChanged()
        => Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Unknown));

    private static Display? ReadDefaultDisplayFromNdk()
    {
        if (!HarmonyOSContext.HasHostApi)
            return null;

        int widthPx = 0, heightPx = 0;
        float density = 1.0f;
        if (Abi.OH_NativeDisplayManager_GetDefaultDisplayWidth((nint)(&widthPx)) != 0 ||
            Abi.OH_NativeDisplayManager_GetDefaultDisplayHeight((nint)(&heightPx)) != 0)
            return null;

        _ = Abi.OH_NativeDisplayManager_GetDefaultDisplayDensityPixels((nint)(&density));
        if (float.IsNaN(density) || density <= 0f)
            density = 1.0f;

        var logicalBounds = new Rect(0, 0, widthPx / density, heightPx / density);
        return new Display("ohos-default", isPrimary: true, logicalBounds, workArea: logicalBounds, density, name: "Default Display");
    }
}
