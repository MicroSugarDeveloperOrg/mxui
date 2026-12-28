namespace MicroSugar.Mxui;

[Flags]
public enum WindowCaptionButtons { None = 0, Close = 1, Minimize = 2, Maximize = 4, All = 7 }
public enum WindowCaptionButtonMode { Native, Drawing }
public enum WindowTitleBarLayoutMode { Separate, Overlay }

/// <summary>Platform-published title band geometry, in logical window coordinates.
/// TitleBarContent is arranged relative to the platform host at ContentBounds.</summary>
public readonly struct WindowTitleBarLayout : IEquatable<WindowTitleBarLayout>
{
    public double Height { get; }
    public Rect ContentBounds { get; }
    public Rect CaptionButtonsBounds { get; }
    public WindowCaptionButtons SupportedVisibility { get; }
    public bool SupportsCaptionButtonPlacement { get; }
    public WindowTitleBarLayout(double height, Rect contentBounds, Rect captionButtonsBounds,
        WindowCaptionButtons supportedVisibility = WindowCaptionButtons.All, bool supportsCaptionButtonPlacement = false)
    {
        if (!Finite(height) || height < 0 || !Valid(contentBounds) || !Valid(captionButtonsBounds))
            throw new ArgumentOutOfRangeException(nameof(height));
        Height = height; ContentBounds = contentBounds; CaptionButtonsBounds = captionButtonsBounds;
        SupportedVisibility = supportedVisibility; SupportsCaptionButtonPlacement = supportsCaptionButtonPlacement;
    }
    public bool Equals(WindowTitleBarLayout other) => Height == other.Height && ContentBounds.Equals(other.ContentBounds) && CaptionButtonsBounds.Equals(other.CaptionButtonsBounds) && SupportedVisibility == other.SupportedVisibility && SupportsCaptionButtonPlacement == other.SupportsCaptionButtonPlacement;
    public override bool Equals(object? value) => value is WindowTitleBarLayout other && Equals(other);
    public override int GetHashCode() => (Height, ContentBounds, CaptionButtonsBounds, SupportedVisibility, SupportsCaptionButtonPlacement).GetHashCode();
    public static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    public static bool Valid(Rect value) => Finite(value.X) && Finite(value.Y) && Finite(value.Right) && Finite(value.Bottom) && value.X >= 0 && value.Y >= 0 && value.Width >= 0 && value.Height >= 0;
}

/// <summary>Shared geometry/state policy. Native bridges own measurement and resources.</summary>
public static class WindowTitleBarPolicy
{
    public static WindowTitleBarVisibility Visibility(IWindow window) =>
        (window as IWindowTitleBarVisibility)?.TitleBarVisibility ?? WindowTitleBarVisibility.Default;
    public static bool IsVisible(IWindow window) => !window.IsFullScreen && Visibility(window) != WindowTitleBarVisibility.Hidden;
    /// <summary>Mobile/browser hosts need client chrome only for custom content or an explicit request.</summary>
    public static bool NeedsClientTitleBar(IWindow window) => window.TitleBarContent is not null || Visibility(window) == WindowTitleBarVisibility.Visible;
    /// <summary>GTK cannot reliably install its first CSD host after realization.</summary>
    public static bool CanInstallNativeTitleBar(bool hostExists, bool windowRealized) => hostExists || !windowRealized;
    public static void RequireNativeTitleBarInstallation(bool hostExists, bool windowRealized)
    {
        if (!CanInstallNativeTitleBar(hostExists, windowRealized))
            throw new NotSupportedException("MXUIWIN013: Configure the first custom GTK title bar before the window is shown/realized. An existing title-bar host can be reused; hide/show does not undo native realization.");
    }
    public static bool UsesDrawingButtons(IWindow window) => window.CaptionButtonMode == WindowCaptionButtonMode.Drawing && window.TitleBarContent is not null;
    public static WindowCaptionButtons NativeVisible(IWindow window) => !IsVisible(window) || UsesDrawingButtons(window) ? WindowCaptionButtons.None : Visible(window);
    public static double Height(IWindow window, double naturalHeight) => !IsVisible(window) ? 0 : Math.Max(naturalHeight, window.RequestedTitleBarHeight);
    public static double ContentInset(IWindow window, double titleHeight) => !IsVisible(window) || window.TitleBarLayoutMode == WindowTitleBarLayoutMode.Overlay ? 0 : titleHeight;
    public static WindowCaptionButtons Visible(IWindow window) => !IsVisible(window) || !window.ControlBox ? WindowCaptionButtons.None :
        window.VisibleCaptionButtons & (WindowCaptionButtons.Close | (window.MinimizeBox ? WindowCaptionButtons.Minimize : 0) | (window.MaximizeBox ? WindowCaptionButtons.Maximize : 0));
    public static WindowCaptionButtons Enabled(IWindow window)
    {
        var enabled = window.EnabledCaptionButtons & Visible(window);
        if (window.ResizeMode != ResizeMode.CanResize) enabled &= ~WindowCaptionButtons.Maximize;
        if (window.ResizeMode == ResizeMode.NoResize) enabled &= ~WindowCaptionButtons.Minimize;
        return enabled;
    }
    /// <summary>Position a native macOS button group in a requested title-band area.
    /// Buttons keep their native dimensions and spacing. Hidden groups reserve no space.</summary>
    public static Rect PlaceButtons(IWindow window, double width, double bandHeight, Size nativeSize, Rect naturalBounds)
    {
        if (NativeVisible(window) == WindowCaptionButtons.None || nativeSize.Width <= 0) return Rect.Zero;
        var margin = window.CaptionButtonsMargin;
        var area = window.CaptionButtonsArea;
        if (area is null && margin.Equals(Thickness.Zero) && window.RequestedTitleBarHeight == 0) return naturalBounds;
        var slot = area ?? new Rect(0, 0, nativeSize.Width + margin.Horizontal, bandHeight);
        var x = slot.X + margin.Left;
        var innerHeight = Math.Max(nativeSize.Height, slot.Height - margin.Vertical);
        var y = slot.Y + margin.Top + Math.Max(0, (innerHeight - nativeSize.Height) / 2);
        return new Rect(Math.Max(0, Math.Min(x, width - nativeSize.Width)), y, nativeSize.Width, nativeSize.Height);
    }
}
