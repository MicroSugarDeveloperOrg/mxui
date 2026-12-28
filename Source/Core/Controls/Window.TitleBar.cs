using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public partial class Window : IWindowTitleBarVisibility
{
    public static readonly BindableProperty<Window, WindowTitleBarVisibility> TitleBarVisibilityProperty =
        BindableProperty<Window, WindowTitleBarVisibility>.Create(nameof(TitleBarVisibility), WindowTitleBarVisibility.Default,
            validateValue: (_, value) => value is WindowTitleBarVisibility.Default or WindowTitleBarVisibility.Visible or WindowTitleBarVisibility.Hidden,
            options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Application title-band visibility. Does not hide the mobile status bar or browser chrome.</summary>
    public WindowTitleBarVisibility TitleBarVisibility { get => GetValue(TitleBarVisibilityProperty); set => SetValue(TitleBarVisibilityProperty, value); }
    public static readonly BindableProperty<Window, bool> IsFullScreenProperty =
        BindableProperty<Window, bool>.Create(nameof(IsFullScreen), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsFullScreen { get => GetValue(IsFullScreenProperty); set => SetValue(IsFullScreenProperty, value); }
    private static readonly BindablePropertyKey<Window, WindowFullScreenStatus> FullScreenStatusKey =
        BindableProperty<Window, WindowFullScreenStatus>.CreateReadOnly(nameof(FullScreenStatus), new(false, false, WindowFullScreenPhase.Windowed));
    public static readonly BindableProperty<Window, WindowFullScreenStatus> FullScreenStatusProperty = FullScreenStatusKey.BindableProperty;
    public WindowFullScreenStatus FullScreenStatus => GetValue(FullScreenStatusProperty);
    public event EventHandler? FullScreenStatusChanged;
    public void OnFullScreenStatusChanged(WindowFullScreenStatus status)
    {
        if (status is null) throw new ArgumentNullException(nameof(status));
        var old = FullScreenStatus;
        if (old.Phase == status.Phase && old.Requested == status.Requested && old.Actual == status.Actual && old.ErrorCode == status.ErrorCode && old.ErrorMessage == status.ErrorMessage) return;
        SetValue(FullScreenStatusKey, status);
        if (status.Phase is WindowFullScreenPhase.Windowed or WindowFullScreenPhase.FullScreen or WindowFullScreenPhase.Failed)
            Handler?.UpdateValue(nameof(IWindow.TitleBarLayoutMode));
        FullScreenStatusChanged?.Invoke(this, EventArgs.Empty);
    }
    public static readonly BindableProperty<Window, WindowTitleBarLayoutMode> TitleBarLayoutModeProperty =
        BindableProperty<Window, WindowTitleBarLayoutMode>.Create(nameof(TitleBarLayoutMode), WindowTitleBarLayoutMode.Separate,
            validateValue: (_, value) => value is WindowTitleBarLayoutMode.Separate or WindowTitleBarLayoutMode.Overlay, options: BindablePropertyOptions.AffectsMeasure);
    public WindowTitleBarLayoutMode TitleBarLayoutMode { get => GetValue(TitleBarLayoutModeProperty); set => SetValue(TitleBarLayoutModeProperty, value); }
    public static readonly BindableProperty<Window, WindowCaptionButtonMode> CaptionButtonModeProperty =
        BindableProperty<Window, WindowCaptionButtonMode>.Create(nameof(CaptionButtonMode), WindowCaptionButtonMode.Native,
            validateValue: (_, value) => value is WindowCaptionButtonMode.Native or WindowCaptionButtonMode.Drawing);
    public WindowCaptionButtonMode CaptionButtonMode { get => GetValue(CaptionButtonModeProperty); set => SetValue(CaptionButtonModeProperty, value); }
    public static readonly BindableProperty<Window, bool> AutoInputRegionProperty =
        BindableProperty<Window, bool>.Create(nameof(AutoInputRegion), false,
            propertyChanged: (window, _, _) => window.Handler?.UpdateValue(nameof(IWindow.InputRegion)));
    public bool AutoInputRegion { get => GetValue(AutoInputRegionProperty); set => SetValue(AutoInputRegionProperty, value); }
    public static readonly BindableProperty<Window, double> RequestedTitleBarHeightProperty =
        BindableProperty<Window, double>.Create(nameof(RequestedTitleBarHeight), 0d,
            validateValue: (_, value) => WindowTitleBarLayout.Finite(value) && value >= 0);
    /// <summary>Requested custom title-band height in logical units; zero uses the native minimum.</summary>
    public double RequestedTitleBarHeight { get => GetValue(RequestedTitleBarHeightProperty); set => SetValue(RequestedTitleBarHeightProperty, value); }
    public static readonly BindableProperty<Window, WindowTitleBarLayout> TitleBarLayoutProperty =
        BindableProperty<Window, WindowTitleBarLayout>.Create(nameof(TitleBarLayout), default);
    /// <summary>Platform output; application code reads this snapshot, rather than assigning it.</summary>
    public WindowTitleBarLayout TitleBarLayout { get => GetValue(TitleBarLayoutProperty); set => SetValue(TitleBarLayoutProperty, value); }
    public static readonly BindableProperty<Window, Rect?> CaptionButtonsAreaProperty =
        BindableProperty<Window, Rect?>.Create(nameof(CaptionButtonsArea), null,
            validateValue: (_, value) => value is null || WindowTitleBarLayout.Valid(value.Value));
    /// <summary>Optional macOS native-button slot in title-band coordinates. Null preserves native placement.</summary>
    public Rect? CaptionButtonsArea { get => GetValue(CaptionButtonsAreaProperty); set => SetValue(CaptionButtonsAreaProperty, value); }
    public static readonly BindableProperty<Window, Thickness> CaptionButtonsMarginProperty =
        BindableProperty<Window, Thickness>.Create(nameof(CaptionButtonsMargin), Thickness.Zero,
            validateValue: (_, v) => WindowTitleBarLayout.Finite(v.Left) && WindowTitleBarLayout.Finite(v.Top) && WindowTitleBarLayout.Finite(v.Right) && WindowTitleBarLayout.Finite(v.Bottom) && v.Left >= 0 && v.Top >= 0 && v.Right >= 0 && v.Bottom >= 0);
    public Thickness CaptionButtonsMargin { get => GetValue(CaptionButtonsMarginProperty); set => SetValue(CaptionButtonsMarginProperty, value); }
    public static readonly BindableProperty<Window, WindowCaptionButtons> VisibleCaptionButtonsProperty =
        BindableProperty<Window, WindowCaptionButtons>.Create(nameof(VisibleCaptionButtons), WindowCaptionButtons.All,
            validateValue: (_, value) => (value & ~WindowCaptionButtons.All) == 0);
    public WindowCaptionButtons VisibleCaptionButtons { get => GetValue(VisibleCaptionButtonsProperty); set => SetValue(VisibleCaptionButtonsProperty, value); }
    public static readonly BindableProperty<Window, WindowCaptionButtons> EnabledCaptionButtonsProperty =
        BindableProperty<Window, WindowCaptionButtons>.Create(nameof(EnabledCaptionButtons), WindowCaptionButtons.All,
            validateValue: (_, value) => (value & ~WindowCaptionButtons.All) == 0);
    public WindowCaptionButtons EnabledCaptionButtons { get => GetValue(EnabledCaptionButtonsProperty); set => SetValue(EnabledCaptionButtonsProperty, value); }
}
