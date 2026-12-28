namespace MicroSugar.Mxui;

[Flags]
public enum WindowFeatures
{
    None = 0, CustomTitleBar = 1, DragMove = 2, Resize = 4, SystemMenu = 8,
    /// <summary>Per-pixel desktop-window composition, not merely a clear view/DOM background.
    /// Intersect with the selected rendering backend and current window configuration.</summary>
    PerPixelTransparency = 16,
    ShapeRegion = 32, InputRegion = 64,
    WholeWindowInputTransparency = 128, AtomicInputRegion = 256, TouchPenInputRegion = 512,
    CaptionButtonPlacement = 1024, MultipleTransparentSurfaces = 2048, RoundedCorners = 4096, SnapLayouts = 8192,
    FullScreen = 16384, TitleBarOverlay = 32768
}

/// <summary>Native platform facts. Does not allocate a graphics device or promise driver/device acceptance.</summary>
public sealed class WindowPlatformCapabilities
{
    public string Platform { get; }
    public WindowFeatures Features { get; }
    public WindowCaptionButtons CaptionButtonVisibility { get; }
    public bool TransparencyRequiresBorderless { get; }
    public bool InputRegionRequiresGpu { get; }
    public bool InputRegionRequiresTransparency { get; }
    public string Notes { get; }
    /// <summary>Current native window is already realized without a custom title-bar host.</summary>
    public bool CustomTitleBarInstallationBlocked { get; }
    public WindowPlatformCapabilities(string platform, WindowFeatures features,
        WindowCaptionButtons captionButtonVisibility = WindowCaptionButtons.None,
        bool transparencyRequiresBorderless = false, bool inputRegionRequiresGpu = false,
        bool inputRegionRequiresTransparency = false, string notes = "", bool customTitleBarInstallationBlocked = false)
    {
        Platform = platform ?? throw new ArgumentNullException(nameof(platform)); Features = features;
        CaptionButtonVisibility = captionButtonVisibility; TransparencyRequiresBorderless = transparencyRequiresBorderless;
        InputRegionRequiresGpu = inputRegionRequiresGpu; InputRegionRequiresTransparency = inputRegionRequiresTransparency;
        Notes = notes ?? "";
        CustomTitleBarInstallationBlocked = customTitleBarInstallationBlocked;
    }
    public bool Supports(WindowFeatures feature) => (Features & feature) == feature;
}

public sealed class WindowCapabilitiesRequest : RetrievePlatformValueRequest<WindowPlatformCapabilities>
{
    public const string Command = "WindowCapabilities";
}

public static class WindowCapabilityQueries
{
    /// <summary>Query native facts. For the selected drawing backend, use RenderApplication.GetWindowCapabilities.</summary>
    public static WindowPlatformCapabilities GetWindowCapabilities(this IWindow window)
    {
        if (window is null) throw new ArgumentNullException(nameof(window));
        var request = new WindowCapabilitiesRequest(); window.Handler?.Invoke(WindowCapabilitiesRequest.Command, request);
        request.TrySetResult(new("Unavailable", WindowFeatures.None, notes: "No window capability provider is registered."));
        return request.Result;
    }
}
