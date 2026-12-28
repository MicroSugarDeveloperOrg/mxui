using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample.Views.Windows;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.RenderSample.ViewModels;

public sealed class TitleBarLauncherModel : INotifyPropertyChanged
{
    // Title options are window-scoped business state and survive page navigation.
    private static readonly ConditionalWeakTable<Window, TitleBarLauncherModel> WindowModels = new();
    private static Window? CurrentWindow()
    {
        var app = MxuiApplication.SharedApplication;
        return (app?.Windows.Active ?? app?.Windows.All.FirstOrDefault()) as Window;
    }

    public static TitleBarLauncherModel ForCurrentWindow() =>
        CurrentWindow() is { } window ? ForWindow(window) : new TitleBarLauncherModel(null);

    internal static TitleBarLauncherModel ForWindow(Window window) =>
        WindowModels.GetValue(window, static owner => new TitleBarLauncherModel(owner));

    private readonly Window? _owner;
    private readonly IVirtualView? _originalTitle;
    private IVirtualView? _mainHeader;
    private bool _mainCustom;
    private int _headerClicks;
    public bool CanConfigureMain => _owner is not null;
    public bool MainTitleVisible
    {
        get
        {
            if (_owner is not { } window || !WindowTitleBarPolicy.IsVisible(window)) return false;
            if (window.TitleBarLayout.Height > 0) return true;

            // Native desktop decorations do not always publish client title-bar geometry.
            return (Adaptive.Resolve(window).Platform is AdaptivePlatform.Windows or AdaptivePlatform.Linux or AdaptivePlatform.MacOS) &&
                (window.WindowStyle != WindowStyle.None || window.TitleBarVisibility == WindowTitleBarVisibility.Visible);
        }
        set
        {
            if (_owner is not null)
                _owner.TitleBarVisibility = value ? WindowTitleBarVisibility.Visible : WindowTitleBarVisibility.Hidden;
        }
    }
    public bool MainOverlay
    {
        get => _owner?.TitleBarLayoutMode == WindowTitleBarLayoutMode.Overlay;
        set { if (_owner is null) return; _owner.TitleBarLayoutMode = value ? WindowTitleBarLayoutMode.Overlay : WindowTitleBarLayoutMode.Separate; PropertyChanged?.Invoke(this, new(nameof(MainOverlay))); }
    }
    public string MainHeaderStatus => $"主窗口标题栏业务按钮点击 {_headerClicks} 次。隐藏并恢复标题栏后可继续操作。";
    public bool MainCustomTitle
    {
        get => _mainCustom;
        set
        {
            if (_owner is null || _mainCustom == value) return;
            _mainCustom = value;
            if (value)
            {
                _mainHeader ??= new DrawingContentView(new MicroSugar.Mxui.DrawControls.DrawingScene
                {
                    Content = new MicroSugar.Mxui.DrawControls.DrawingButton
                    {
                        Content = "Mxui · 自定义应用标题栏 · 点击",
                        Height = double.NaN, // Auto/stretch fills the title band rather than the theme's 32-DIP button height.
                        Background = MicroSugar.Mxui.Media.Brushes.Transparent,
                        Command = new Command(() => { _headerClicks++; PropertyChanged?.Invoke(this, new(nameof(MainHeaderStatus))); })
                    }
                });
            }
            _owner.TitleBarContent = value ? _mainHeader : _originalTitle;
            PropertyChanged?.Invoke(this, new(nameof(MainCustomTitle)));
        }
    }
    public ICommand RestoreMainCommand { get; }
    public WindowRecoveryModel? Recovery { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool CanOpen { get; }
    public string Availability { get; }
    public ICommand OpenCommand { get; }

    public TitleBarLauncherModel() : this(CurrentWindow()) { }

    private TitleBarLauncherModel(Window? owner)
    {
        var app = MxuiApplication.SharedApplication;
        _owner = owner; _originalTitle = owner?.TitleBarContent;
        if (_owner is not null) _owner.PropertyChanged += OnOwnerPropertyChanged;
        RestoreMainCommand = new Command(() =>
        {
            MainCustomTitle = false;
            if (_owner is not null) { _owner.TitleBarVisibility = WindowTitleBarVisibility.Default; _owner.TitleBarLayoutMode = WindowTitleBarLayoutMode.Separate; }
            PropertyChanged?.Invoke(this, new(nameof(MainOverlay)));
        });
        var capabilities = owner?.GetWindowCapabilities();
        CanOpen = app?.Windows.IsMultiWindowSupported == true && capabilities?.Supports(WindowFeatures.CustomTitleBar) == true;
        Availability = CanOpen ? "当前平台支持独立窗口和自定义标题栏。" +
            (capabilities?.CustomTitleBarInstallationBlocked == true ? " 当前主窗口已显示且未预装标题栏（MXUIWIN013）；下面的新窗口在显示前完成配置，不受该限制。" : "") :
            "当前承载不支持独立演示窗口；可在本页切换主窗口的标题栏，移动端与 Web 也可验证。";
        OpenCommand = new Command(() =>
        {
            var window = new TitleBarSampleWindow(owner); Recovery = window.Model.Recovery;
            PropertyChanged?.Invoke(this, new(nameof(Recovery))); window.Show();
        }, () => CanOpen);
    }

    private void OnOwnerPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(Window.TitleBarLayout) or nameof(Window.TitleBarVisibility) or
            nameof(Window.IsFullScreen) or nameof(Window.WindowStyle))
            PropertyChanged?.Invoke(this, new(nameof(MainTitleVisible)));
    }
}

/// <summary>Only window configuration and business commands; rendering follows the application's registration.</summary>
public sealed class TitleBarViewModel : INotifyPropertyChanged
{
    private readonly Window _window;
    private readonly IVirtualView _titleContent;
    private string _caption = "Mxui · 统一标题栏", _search = "", _status = "点击标题栏内的按钮，验证业务交互与系统按钮互不影响。";
    private bool _custom = true, _placement, _customCaptionStyle;
    private double _x = 8, _y, _width = 96, _height = 48;
    private double _left = 8, _top, _right = 8, _bottom;
    private int _clicks;
    public WindowRecoveryModel Recovery { get; }

    public TitleBarViewModel(Window window, IVirtualView titleContent)
    {
        _window = window; _titleContent = titleContent;
        Recovery = new(window);
        _window.RequestedTitleBarHeight = 48;
        HeaderCommand = new Command(() => { _status = $"标题栏按钮点击：{++_clicks}；搜索内容：{SearchText}"; Changed(nameof(Status)); });
        CloseCommand = new Command(window.Close);
        ResetCommand = new Command(Reset);
        ThemeCommand = new Command(() =>
        {
            var app = MxuiApplication.SharedApplication;
            app.RequestedThemeVariant = Equals(app.ActualThemeVariant, ThemeVariant.Dark) ? ThemeVariant.Light : ThemeVariant.Dark;
        });
        _window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Window.IsFullScreen)) Changed(nameof(FullScreen));
            if (e.PropertyName == nameof(Window.FullScreenStatus)) Changed(nameof(FullScreenSummary));
            if (e.PropertyName == nameof(Window.TitleBarLayoutMode)) Changed(nameof(OverlayTitleBar));
            if (e.PropertyName is nameof(Window.Backdrop) or nameof(Window.WindowStyle) or nameof(Window.TitleBarContent) or
                nameof(Window.InputRegion) or nameof(Window.AutoInputRegion) or nameof(Window.CaptionButtonsArea) or
                nameof(Window.CaptionButtonsMargin) or nameof(Window.VisibleCaptionButtons) or nameof(Window.CaptionButtonMode))
            { Changed(nameof(Capabilities)); Changed(nameof(CanBeTransparent)); Changed(nameof(CanUseInputRegion)); }
            if (e.PropertyName is nameof(Window.TitleBarLayout) or nameof(Window.TitleBarHeight) or nameof(Window.ClientWidth) or nameof(Window.ClientHeight))
            {
                Changed(nameof(LayoutSummary)); Changed(nameof(Capabilities));
                Changed(nameof(CanHideClose)); Changed(nameof(CanPlaceButtons));
            }
        };
    }

    public string Caption { get => _caption; set => Set(ref _caption, value); }
    public bool CustomCaptionStyle { get => _customCaptionStyle; set => Set(ref _customCaptionStyle, value); }
    public bool FullScreen { get => _window.IsFullScreen; set { _window.IsFullScreen = value; Changed(); } }
    public string FullScreenSummary
    {
        get
        {
            var status = _window.FullScreenStatus;
            return $"全屏状态：{status.Phase}；请求：{status.Requested}；原生确认：{status.Actual}" +
                (status.ErrorCode is null ? "" : $"\n{status.ErrorCode}: {status.ErrorMessage}");
        }
    }
    public bool OverlayTitleBar { get => _window.TitleBarLayoutMode == WindowTitleBarLayoutMode.Overlay; set { _window.TitleBarLayoutMode = value ? WindowTitleBarLayoutMode.Overlay : WindowTitleBarLayoutMode.Separate; Changed(); } }
    public bool DrawingButtons
    {
        get => _window.CaptionButtonMode == WindowCaptionButtonMode.Drawing;
        set { _window.CaptionButtonMode = value ? WindowCaptionButtonMode.Drawing : WindowCaptionButtonMode.Native; Changed(); Changed(nameof(CanHideClose)); Changed(nameof(CanPlaceButtons)); }
    }
    public string SearchText { get => _search; set => Set(ref _search, value); }
    public string Status => _status;
    public ICommand HeaderCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand ThemeCommand { get; }
    public bool CustomContent
    {
        get => _custom;
        set { if (Set(ref _custom, value)) _window.TitleBarContent = value ? _titleContent : null; }
    }
    public bool TitleBarVisible
    {
        get => _window.TitleBarVisibility != WindowTitleBarVisibility.Hidden;
        set { _window.TitleBarVisibility = value ? WindowTitleBarVisibility.Visible : WindowTitleBarVisibility.Hidden; Changed(); }
    }
    private WindowPresentationCapabilities Presentation => RenderApplication.For(MxuiApplication.SharedApplication).GetWindowCapabilities(_window);
    public bool CanBeTransparent => Presentation.GetAvailability(WindowFeatures.PerPixelTransparency) == WindowFeatureAvailability.Available;
    public bool CanUseInputRegion => Presentation.GetAvailability(WindowFeatures.InputRegion) == WindowFeatureAvailability.Available;
    public bool Transparent
    {
        get => _window.Backdrop == WindowBackdropKind.Transparent;
        set { _window.Backdrop = value ? WindowBackdropKind.Transparent : WindowBackdropKind.None; Changed(); Changed(nameof(CanUseInputRegion)); }
    }
    public bool AutoInputRegion
    {
        get => _window.AutoInputRegion;
        set { _window.AutoInputRegion = value; Changed(); }
    }
    public double RequestedHeight
    {
        get => _window.RequestedTitleBarHeight;
        set { if (RequestedHeight == value) return; _window.RequestedTitleBarHeight = value; Changed(); Changed(nameof(PlacementSummary)); }
    }
    public bool ControlBox
    {
        get => _window.ControlBox;
        set { if (ControlBox == value) return; _window.ControlBox = value; Changed(); }
    }
    public bool ShowClose { get => Visible(WindowCaptionButtons.Close); set => Show(WindowCaptionButtons.Close, value); }
    public bool ShowMinimize { get => Visible(WindowCaptionButtons.Minimize); set => Show(WindowCaptionButtons.Minimize, value); }
    public bool ShowMaximize { get => Visible(WindowCaptionButtons.Maximize); set => Show(WindowCaptionButtons.Maximize, value); }
    public bool EnableClose { get => Enabled(WindowCaptionButtons.Close); set => Enable(WindowCaptionButtons.Close, value); }
    public bool EnableMinimize { get => Enabled(WindowCaptionButtons.Minimize); set => Enable(WindowCaptionButtons.Minimize, value); }
    public bool EnableMaximize { get => Enabled(WindowCaptionButtons.Maximize); set => Enable(WindowCaptionButtons.Maximize, value); }
    public bool CanHideClose => (_window.TitleBarLayout.SupportedVisibility & WindowCaptionButtons.Close) != 0;
    public bool CanPlaceButtons => !DrawingButtons && _window.TitleBarLayout.SupportsCaptionButtonPlacement;
    public string Capabilities
    {
        get
        {
            var report = Presentation;
            return $"{report.Platform.Platform} / {report.Backend} / {report.Mode}\n透明：{report.GetAvailability(WindowFeatures.PerPixelTransparency)}；多表面：{report.GetAvailability(WindowFeatures.MultipleTransparentSurfaces)}；输入区域：{report.GetAvailability(WindowFeatures.InputRegion)}\n原子输入区域：{report.GetAvailability(WindowFeatures.AtomicInputRegion)}；触摸／笔区域：{report.GetAvailability(WindowFeatures.TouchPenInputRegion)}\n独立隐藏按钮：{report.CaptionButtonVisibility}；红绿灯占位：{CanPlaceButtons}；Snap：{report.GetAvailability(WindowFeatures.SnapLayouts)}\n{report.Platform.Notes}\n{string.Join("\n", report.Issues)}";
        }
    }
    public string LayoutSummary
    {
        get
        {
            var layout = _window.TitleBarLayout;
            static string Bounds(Rect r) => $"({r.X:0.#}, {r.Y:0.#}, {r.Width:0.#}, {r.Height:0.#})";
            return $"实际标题高度：{layout.Height:0.#} DIP\n内容区域：{Bounds(layout.ContentBounds)}\n按钮区域：{Bounds(layout.CaptionButtonsBounds)}\n客户区：{_window.ClientWidth:0.#} × {_window.ClientHeight:0.#} DIP";
        }
    }
    public bool CustomPlacement { get => _placement; set { if (Set(ref _placement, value)) ApplyPlacement(); } }
    public double SlotX { get => _x; set { if (Set(ref _x, value)) ApplyPlacement(); } }
    public double SlotY { get => _y; set { if (Set(ref _y, value)) ApplyPlacement(); } }
    public double SlotWidth { get => _width; set { if (Set(ref _width, value)) ApplyPlacement(); } }
    public double SlotHeight { get => _height; set { if (Set(ref _height, value)) ApplyPlacement(); } }
    public double MarginLeft { get => _left; set { if (Set(ref _left, value)) ApplyPlacement(); } }
    public double MarginTop { get => _top; set { if (Set(ref _top, value)) ApplyPlacement(); } }
    public double MarginRight { get => _right; set { if (Set(ref _right, value)) ApplyPlacement(); } }
    public double MarginBottom { get => _bottom; set { if (Set(ref _bottom, value)) ApplyPlacement(); } }
    public string PlacementSummary => $"请求高度：{RequestedHeight:0}（0 = 原生自然高度）\n占位 x / y / width / height：{SlotX:0} / {SlotY:0} / {SlotWidth:0} / {SlotHeight:0}\n边距 left / top / right / bottom：{MarginLeft:0} / {MarginTop:0} / {MarginRight:0} / {MarginBottom:0}";
    private void ApplyPlacement()
    {
        _window.CaptionButtonsArea = CustomPlacement ? new Rect(SlotX, SlotY, SlotWidth, SlotHeight) : null;
        _window.CaptionButtonsMargin = CustomPlacement ? new Thickness(MarginLeft, MarginTop, MarginRight, MarginBottom) : Thickness.Zero;
        Changed(nameof(PlacementSummary));
    }
    private bool Visible(WindowCaptionButtons flag) => (_window.VisibleCaptionButtons & flag) != 0;
    private bool Enabled(WindowCaptionButtons flag) => (_window.EnabledCaptionButtons & flag) != 0;
    private void Show(WindowCaptionButtons flag, bool value, [CallerMemberName] string? name = null)
    { _window.VisibleCaptionButtons = value ? _window.VisibleCaptionButtons | flag : _window.VisibleCaptionButtons & ~flag; Changed(name); }
    private void Enable(WindowCaptionButtons flag, bool value, [CallerMemberName] string? name = null)
    { _window.EnabledCaptionButtons = value ? _window.EnabledCaptionButtons | flag : _window.EnabledCaptionButtons & ~flag; Changed(name); }
    private void Reset()
    {
        FullScreen = false; OverlayTitleBar = false; TitleBarVisible = true;
        CustomContent = true; RequestedHeight = 48; ControlBox = true; DrawingButtons = false; CustomCaptionStyle = false;
        AutoInputRegion = false; Transparent = false;
        ShowClose = ShowMinimize = ShowMaximize = EnableClose = EnableMinimize = EnableMaximize = true;
        CustomPlacement = false;
        SlotX = 8; SlotY = 0; SlotWidth = 96; SlotHeight = 48;
        MarginLeft = MarginRight = 8; MarginTop = MarginBottom = 0;
        Caption = "Mxui · 统一标题栏";
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Changed(name); return true; }
}
