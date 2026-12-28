namespace MicroSugar.Mxui.Rendering.Hosting;

public enum WindowFeatureAvailability { Unsupported, RequiresConfiguration, Available }

public sealed class WindowCapabilityIssue
{
    public string Code { get; }
    public string Message { get; }
    public WindowCapabilityIssue(string code, string message) { Code = code; Message = message; }
    public override string ToString() => $"{Code}: {Message}";
}

/// <summary>Immutable query of one window and its selected application backend. No fallback or GPU probing.</summary>
public sealed class WindowPresentationCapabilities
{
    public WindowPlatformCapabilities Platform { get; }
    public RenderDrawingMode Mode { get; }
    public string Backend { get; }
    public WindowFeatures Features { get; }
    public IReadOnlyList<WindowCapabilityIssue> Issues { get; }
    public WindowCaptionButtons CaptionButtonVisibility { get; }
    private readonly bool _borderless, _transparent, _resizable, _menu, _maximize;
    internal WindowPresentationCapabilities(IWindow window, WindowPlatformCapabilities platform, RenderBackendRegistration backend)
    {
        Platform = platform; Mode = backend.Mode; Backend = backend.Key;
        CaptionButtonVisibility = WindowTitleBarPolicy.UsesDrawingButtons(window) ? WindowCaptionButtons.All : platform.CaptionButtonVisibility;
        _borderless = window.WindowStyle == WindowStyle.None || window.TitleBarContent is not null;
        _transparent = window.Backdrop == WindowBackdropKind.Transparent;
        _resizable = !window.IsFullScreen && window.ResizeMode == ResizeMode.CanResize && window.WindowState == WindowState.Normal;
        _menu = window.ControlBox;
        _maximize = !window.IsFullScreen && (WindowTitleBarPolicy.Enabled(window) & WindowCaptionButtons.Maximize) != 0;
        var features = platform.Features;
        if (!backend.SupportsTransparentWindows) features &= ~(WindowFeatures.PerPixelTransparency | WindowFeatures.MultipleTransparentSurfaces);
        if (!backend.SupportsMultipleTransparentSurfaces) features &= ~WindowFeatures.MultipleTransparentSurfaces;
        if (platform.InputRegionRequiresGpu && backend.Mode is not (RenderDrawingMode.NativeGpu or RenderDrawingMode.SkiaGpu))
            features &= ~(WindowFeatures.InputRegion | WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion);
        Features = features;
        var issues = new List<WindowCapabilityIssue>();
        void Require(bool requested, WindowFeatures feature, string code, string remedy)
        {
            if (!requested || GetAvailability(feature) == WindowFeatureAvailability.Available) return;
            issues.Add(new(code, $"Platform '{platform.Platform}', backend '{backend.Key}' ({backend.Mode}): {remedy}"));
        }
        if (window.TitleBarContent is not null && platform.CustomTitleBarInstallationBlocked)
            issues.Add(new("MXUIWIN013", "Install the first custom GTK title bar before the window is shown/realized. Hide/show does not undo realization."));
        else Require(window.TitleBarContent is not null, WindowFeatures.CustomTitleBar, "MXUIWIN001", "Custom title bars are unavailable on this platform.");
        Require(window.IsFullScreen, WindowFeatures.FullScreen, "MXUIWIN010", "Native full-screen presentation is unavailable on this platform.");
        Require(window.TitleBarContent is not null && window.TitleBarLayoutMode == WindowTitleBarLayoutMode.Overlay && !platform.CustomTitleBarInstallationBlocked,
            WindowFeatures.TitleBarOverlay, "MXUIWIN011", "Extending content beneath the title band is unavailable on this platform.");
        Require(_transparent, WindowFeatures.PerPixelTransparency, "MXUIWIN002", "Per-pixel transparency requires a compatible presenter/compositor and, where required, WindowStyle=None or a custom title bar. No CPU readback or rendering-mode fallback is performed.");
        Require(_transparent && window.TitleBarContent is not null, WindowFeatures.MultipleTransparentSurfaces, "MXUIWIN003", "The selected bridge must explicitly support separate transparent title/body surfaces.");
        Require(!window.IsInputTransparent && (window.InputRegion is not null || window.AutoInputRegion), WindowFeatures.InputRegion, "MXUIWIN004", "Independent input regions require the platform input bridge, the required transparent window configuration and a compatible rendering mode. Disable AutoInputRegion/clear InputRegion or select an explicitly supported mode.");
        Require(window.IsInputTransparent, WindowFeatures.WholeWindowInputTransparency, "MXUIWIN005", "Desktop whole-window input transparency is unavailable.");
        Require(window.Shape is not null, WindowFeatures.ShapeRegion, "MXUIWIN006", "Native shape regions are unavailable. Use an explicitly supported transparent drawing window for arbitrary alpha geometry.");
        Require(window.Shape is null && window.CornerRadius > 0, WindowFeatures.RoundedCorners, "MXUIWIN009", "Native rounded window corners are unavailable. Use an explicitly supported transparent drawing window and drawing-level rounded clipping instead.");
        Require(window.TitleBarContent is not null && !WindowTitleBarPolicy.UsesDrawingButtons(window) && (window.CaptionButtonsArea is not null || !window.CaptionButtonsMargin.Equals(Thickness.Zero)),
            WindowFeatures.CaptionButtonPlacement, "MXUIWIN007", "Custom native caption-button placement is unavailable. Clear CaptionButtonsArea and CaptionButtonsMargin.");
        if (window.TitleBarContent is not null && window.ControlBox &&
            ((WindowCaptionButtons.All & ~window.VisibleCaptionButtons) & ~CaptionButtonVisibility) != 0)
            issues.Add(new("MXUIWIN008", $"Platform '{platform.Platform}' cannot independently hide the requested caption buttons; supported mask: {platform.CaptionButtonVisibility}."));
        Issues = Array.AsReadOnly(issues.ToArray());
    }
    public WindowFeatureAvailability GetAvailability(WindowFeatures feature)
    {
        if ((Features & feature) != feature) return WindowFeatureAvailability.Unsupported;
        if (Platform.CustomTitleBarInstallationBlocked && (feature & (WindowFeatures.CustomTitleBar | WindowFeatures.TitleBarOverlay)) != 0)
            return WindowFeatureAvailability.RequiresConfiguration;
        if (!_resizable && (feature & WindowFeatures.Resize) != 0 || !_menu && (feature & WindowFeatures.SystemMenu) != 0)
            return WindowFeatureAvailability.RequiresConfiguration;
        if (!_maximize && (feature & WindowFeatures.SnapLayouts) != 0) return WindowFeatureAvailability.RequiresConfiguration;
        if (Platform.TransparencyRequiresBorderless && !_borderless &&
            (feature & (WindowFeatures.PerPixelTransparency | WindowFeatures.MultipleTransparentSurfaces)) != 0)
            return WindowFeatureAvailability.RequiresConfiguration;
        if (Platform.InputRegionRequiresTransparency && !_transparent &&
            (feature & (WindowFeatures.InputRegion | WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion)) != 0)
            return WindowFeatureAvailability.RequiresConfiguration;
        return WindowFeatureAvailability.Available;
    }
    public void ThrowIfUnsupported()
    {
        if (Issues.Count != 0) throw new NotSupportedException(string.Join(Environment.NewLine, Issues.Select(issue => issue.ToString())));
    }
}
