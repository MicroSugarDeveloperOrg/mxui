using Android.Graphics.Drawables;
using Android.Views;
using AColor = Android.Graphics.Color;
using AndroidDrawable = Android.Graphics.Drawables.Drawable;
using MxColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Android;

// Standard TopLevel.SystemBarColor / AutoSafeAreaPadding (IWindowSystemBars).
//  - AutoSafeAreaPadding=false: content is no longer offset/shrunk by the safe area (ContentInset* become 0) while
//    SafeArea* keep reporting the insets. Below Android 15 the decor would otherwise keep content between the bars,
//    so the window goes edge-to-edge for as long as the setting is off.
//  - SystemBarColor: below Android 15 the native status/navigation bar colours; from Android 15 the bars are always
//    transparent, so the colour is composed into the window background under the bar insets. Bar icons switch to dark
//    on light colours. Clearing the colour restores the captured platform colours.
//  - Without a colour, the icons follow what shows under the bars: the window background, which is light or dark
//    with the theme. Below Android 15 the platform paints the bars itself, and its icons stay.
public partial class AndroidWindow
{
    private AndroidDrawable? _explicitBackground;
    private MxColor? _systemBarColor;
    private int _barLeftPx, _barTopPx, _barRightPx, _barBottomPx;
    private bool _edgeToEdgeForced;
    private bool _lightTheme = true;
    private (int Status, int Navigation, int Appearance, int UiFlags)? _originalBars;

    /// <summary>Whether content keeps to the safe area (TopLevel.AutoSafeAreaPadding).</summary>
    public bool AutoSafeAreaPadding { get; private set; } = true;
    /// <summary>Content offset from the frame edges, dp: the safe area unless AutoSafeAreaPadding is off.</summary>
    internal double ContentInsetLeft => AutoSafeAreaPadding ? SafeAreaLeft : 0;
    internal double ContentInsetTop => AutoSafeAreaPadding ? SafeAreaTop : 0;
    internal double ContentInsetRight => AutoSafeAreaPadding ? SafeAreaRight : 0;
    internal double ContentInsetBottom => AutoSafeAreaPadding ? SafeAreaBottom : 0;
    internal int ContentInsetPx(int safeAreaPx) => AutoSafeAreaPadding ? safeAreaPx : 0;

    /// <summary>Applies the window's system-bar settings; returns true when the content area changed.</summary>
#pragma warning disable CA1422, CS0618 // pre-Android 15 bar colour and pre-R layout flags: used only on those versions
    internal bool SetSystemBars(MxColor? color, bool autoSafeAreaPadding)
    {
        if (_disposed || Window is not { } window) return false;
        var paddingChanged = AutoSafeAreaPadding != autoSafeAreaPadding;
        AutoSafeAreaPadding = autoSafeAreaPadding;
        if (!OperatingSystem.IsAndroidVersionAtLeast(35) && (!autoSafeAreaPadding || _edgeToEdgeForced) && _activity is not null)
        {
            _edgeToEdgeForced = !autoSafeAreaPadding;
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) window.SetDecorFitsSystemWindows(autoSafeAreaPadding);
            else if (window.DecorView is { } decor)
            {
                const int layout = 0x100 | 0x200 | 0x400; // LAYOUT_STABLE | LAYOUT_HIDE_NAVIGATION | LAYOUT_FULLSCREEN
                var flags = (int)decor.SystemUiVisibility;
                decor.SystemUiVisibility = (StatusBarVisibility)(autoSafeAreaPadding ? flags & ~layout : flags | layout);
            }
        }
        if (Nullable.Equals(_systemBarColor, color))
        {
            if (paddingChanged) ApplyBarIcons(window);
            return paddingChanged;
        }
        _originalBars ??= CaptureBars(window);
        _systemBarColor = color;
        var original = _originalBars.Value;
        var native = color is { } c ? AColor.Argb(c.A, c.R, c.G, c.B) : default;
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            window.SetStatusBarColor(color is null ? new AColor(original.Status) : native);
            window.SetNavigationBarColor(color is null ? new AColor(original.Navigation) : native);
        }
        ApplyBarIcons(window);
        ApplyWindowBackground();
        return paddingChanged;
    }

    private void ApplyBarIcons(global::Android.Views.Window window)
    {
        var explicitColor = _hasExplicitBackground && _explicitBackground is ColorDrawable { Color: var c } ? MxColor.FromArgb(c.A, c.R, c.G, c.B) : (MxColor?)null;
        var lightBars = SystemBarIcons.UseDark(_systemBarColor, OperatingSystem.IsAndroidVersionAtLeast(35) || _edgeToEdgeForced, explicitColor, _lightTheme);
        if (lightBars is null && _originalBars is null) return;
        _originalBars ??= CaptureBars(window);
        var original = _originalBars.Value;
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && window.InsetsController is { } controller)
        {
            const int mask = 8 | 16; // APPEARANCE_LIGHT_STATUS_BARS | APPEARANCE_LIGHT_NAVIGATION_BARS
            controller.SetSystemBarsAppearance(lightBars is { } on ? on ? mask : 0 : original.Appearance & mask, mask);
        }
        else if (window.DecorView is { } decor)
        {
            var mask = 0x2000 | (OperatingSystem.IsAndroidVersionAtLeast(26) ? 0x10 : 0); // LIGHT_STATUS_BAR | LIGHT_NAVIGATION_BAR
            var flags = (int)decor.SystemUiVisibility & ~mask;
            decor.SystemUiVisibility = (StatusBarVisibility)(flags | (lightBars is { } on ? on ? mask : 0 : original.UiFlags & mask));
        }
    }
    private static (int, int, int, int) CaptureBars(global::Android.Views.Window window) =>
        (OperatingSystem.IsAndroidVersionAtLeast(35) ? 0 : window.StatusBarColor, OperatingSystem.IsAndroidVersionAtLeast(35) ? 0 : window.NavigationBarColor,
         OperatingSystem.IsAndroidVersionAtLeast(30) && window.InsetsController is { } controller ? controller.SystemBarsAppearance : 0,
         window.DecorView is { } decor ? (int)decor.SystemUiVisibility : 0);
#pragma warning restore CA1422, CS0618

    /// <summary>Bar insets in px from the window-insets listener; composes the bar colour under them (Android 15+).</summary>
    internal void UpdateSystemBarInsets(int left, int top, int right, int bottom)
    {
        if (_barLeftPx == left && _barTopPx == top && _barRightPx == right && _barBottomPx == bottom) return;
        (_barLeftPx, _barTopPx, _barRightPx, _barBottomPx) = (left, top, right, bottom);
        if (_systemBarColor is not null && OperatingSystem.IsAndroidVersionAtLeast(35)) ApplyWindowBackground();
    }

    private void ApplyWindowBackground()
    {
        if (_disposed || Window is not { } window) return;
        var background = _hasExplicitBackground ? _explicitBackground : _defaultBackground;
        if (_systemBarColor is not { } color || !OperatingSystem.IsAndroidVersionAtLeast(35) || (_barLeftPx | _barTopPx | _barRightPx | _barBottomPx) == 0)
        { window.SetBackgroundDrawable(background); return; }
        var native = AColor.Argb(color.A, color.R, color.G, color.B);
        var strips = new (GravityFlags Gravity, int Width, int Height)[]
        {
            (GravityFlags.Top | GravityFlags.FillHorizontal, -1, _barTopPx), (GravityFlags.Bottom | GravityFlags.FillHorizontal, -1, _barBottomPx),
            (GravityFlags.Left | GravityFlags.FillVertical, _barLeftPx, -1), (GravityFlags.Right | GravityFlags.FillVertical, _barRightPx, -1),
        };
        var layers = new List<AndroidDrawable>(5);
        if (background is not null) layers.Add(background);
        var first = layers.Count;
        foreach (var _ in strips) layers.Add(new ColorDrawable(native));
        var composed = new LayerDrawable(layers.ToArray());
        for (var i = 0; i < strips.Length; i++)
        {
            var (gravity, width, height) = strips[i];
            composed.SetLayerGravity(first + i, gravity);
            if (width >= 0) composed.SetLayerWidth(first + i, width);
            if (height >= 0) composed.SetLayerHeight(first + i, height);
        }
        window.SetBackgroundDrawable(composed);
    }
}
