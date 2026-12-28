using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless window actions. The native mount supplies its window; templates own every visual and input part.</summary>
[DrawingPseudoClasses("inactive", "maximized")]
public class DrawingWindowCaptionButtons : DrawingTemplatedControl
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingWindowCaptionButtons);
    private DrawingScene? _scene;
    private readonly Command _minimize, _maximize, _close;
    public ICommand MinimizeCommand => _minimize;
    public ICommand MaximizeRestoreCommand => _maximize;
    public ICommand CloseCommand => _close;
    private static readonly BindablePropertyKey<DrawingWindowCaptionButtons, bool> IsAvailableKey =
        BindableProperty<DrawingWindowCaptionButtons, bool>.CreateReadOnly(nameof(IsAvailable), false);
    public static readonly BindableProperty<DrawingWindowCaptionButtons, bool> IsAvailableProperty = IsAvailableKey.BindableProperty;
    public bool IsAvailable => GetValue(IsAvailableProperty);
    private static readonly BindablePropertyKey<DrawingWindowCaptionButtons, bool> IsMaximizedKey =
        BindableProperty<DrawingWindowCaptionButtons, bool>.CreateReadOnly(nameof(IsMaximized), false);
    public static readonly BindableProperty<DrawingWindowCaptionButtons, bool> IsMaximizedProperty = IsMaximizedKey.BindableProperty;
    public bool IsMaximized => GetValue(IsMaximizedProperty);
    private static readonly BindablePropertyKey<DrawingWindowCaptionButtons, bool> IsWindowActiveKey =
        BindableProperty<DrawingWindowCaptionButtons, bool>.CreateReadOnly(nameof(IsWindowActive), false);
    public static readonly BindableProperty<DrawingWindowCaptionButtons, bool> IsWindowActiveProperty = IsWindowActiveKey.BindableProperty;
    public bool IsWindowActive => GetValue(IsWindowActiveProperty);
    private static readonly BindablePropertyKey<DrawingWindowCaptionButtons, bool> IsMinimizeVisibleKey =
        BindableProperty<DrawingWindowCaptionButtons, bool>.CreateReadOnly(nameof(IsMinimizeVisible), false);
    public static readonly BindableProperty<DrawingWindowCaptionButtons, bool> IsMinimizeVisibleProperty = IsMinimizeVisibleKey.BindableProperty;
    public bool IsMinimizeVisible => GetValue(IsMinimizeVisibleProperty);
    private static readonly BindablePropertyKey<DrawingWindowCaptionButtons, bool> IsMaximizeVisibleKey =
        BindableProperty<DrawingWindowCaptionButtons, bool>.CreateReadOnly(nameof(IsMaximizeVisible), false);
    public static readonly BindableProperty<DrawingWindowCaptionButtons, bool> IsMaximizeVisibleProperty = IsMaximizeVisibleKey.BindableProperty;
    public bool IsMaximizeVisible => GetValue(IsMaximizeVisibleProperty);
    private static readonly BindablePropertyKey<DrawingWindowCaptionButtons, bool> IsCloseVisibleKey =
        BindableProperty<DrawingWindowCaptionButtons, bool>.CreateReadOnly(nameof(IsCloseVisible), false);
    public static readonly BindableProperty<DrawingWindowCaptionButtons, bool> IsCloseVisibleProperty = IsCloseVisibleKey.BindableProperty;
    public bool IsCloseVisible => GetValue(IsCloseVisibleProperty);
    public static readonly BindableProperty<DrawingWindowCaptionButtons, string> MinimizeTextProperty =
        BindableProperty<DrawingWindowCaptionButtons, string>.Create(nameof(MinimizeText), "Minimize", propertyChanged: (control, _, _) => control.RefreshName());
    public string MinimizeText { get => GetValue(MinimizeTextProperty); set => SetValue(MinimizeTextProperty, value); }
    public static readonly BindableProperty<DrawingWindowCaptionButtons, string> MaximizeTextProperty =
        BindableProperty<DrawingWindowCaptionButtons, string>.Create(nameof(MaximizeText), "Maximize", propertyChanged: (control, _, _) => control.RefreshName());
    public string MaximizeText { get => GetValue(MaximizeTextProperty); set => SetValue(MaximizeTextProperty, value); }
    public static readonly BindableProperty<DrawingWindowCaptionButtons, string> RestoreTextProperty =
        BindableProperty<DrawingWindowCaptionButtons, string>.Create(nameof(RestoreText), "Restore", propertyChanged: (control, _, _) => control.RefreshName());
    public string RestoreText { get => GetValue(RestoreTextProperty); set => SetValue(RestoreTextProperty, value); }
    public static readonly BindableProperty<DrawingWindowCaptionButtons, string> CloseTextProperty =
        BindableProperty<DrawingWindowCaptionButtons, string>.Create(nameof(CloseText), "Close", propertyChanged: (control, _, _) => control.RefreshName());
    public string CloseText { get => GetValue(CloseTextProperty); set => SetValue(CloseTextProperty, value); }
    private static readonly BindablePropertyKey<DrawingWindowCaptionButtons, string> MaximizeAutomationNameKey =
        BindableProperty<DrawingWindowCaptionButtons, string>.CreateReadOnly(nameof(MaximizeAutomationName), "Maximize");
    public static readonly BindableProperty<DrawingWindowCaptionButtons, string> MaximizeAutomationNameProperty = MaximizeAutomationNameKey.BindableProperty;
    public string MaximizeAutomationName => GetValue(MaximizeAutomationNameProperty);
    public DrawingWindowCaptionButtons()
    {
        _minimize = new(() => Execute(WindowCaptionButtons.Minimize), () => CanExecute(WindowCaptionButtons.Minimize));
        _maximize = new(() => Execute(WindowCaptionButtons.Maximize), () => CanExecute(WindowCaptionButtons.Maximize));
        _close = new(() => Execute(WindowCaptionButtons.Close), () => CanExecute(WindowCaptionButtons.Close));
        RegisterControlText(MinimizeTextProperty, "Window.Minimize");
        RegisterControlText(MaximizeTextProperty, "Window.Maximize");
        RegisterControlText(RestoreTextProperty, "Window.Restore");
        RegisterControlText(CloseTextProperty, "Common.Close");
    }
    private bool CanExecute(WindowCaptionButtons role) => IsAvailable && _scene?.Window is { IsInputTransparent: false } window && window is not MxObject { IsDisposed: true } &&
        (WindowTitleBarPolicy.Enabled(window) & role) != 0;
    private void Execute(WindowCaptionButtons role)
    {
        if (!CanExecute(role) || _scene?.Window is not { } window) return;
        if (role == WindowCaptionButtons.Close) window.Close();
        else window.WindowState = role == WindowCaptionButtons.Minimize ? WindowState.Minimized :
            window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        base.OnVisualRootChanged(e);
        if (_scene is not null) _scene.WindowChanged -= WindowChanged;
        _scene = VisualRoot as DrawingScene;
        if (_scene is not null) _scene.WindowChanged += WindowChanged;
        Refresh();
    }
    private void WindowChanged(object? sender, EventArgs e) => Refresh();
    private void Refresh()
    {
        var window = _scene?.Window;
        var available = window is not null && !window.IsFullScreen && window is not MxObject { IsDisposed: true } && WindowTitleBarPolicy.UsesDrawingButtons(window);
        var visible = available ? WindowTitleBarPolicy.Visible(window!) : WindowCaptionButtons.None;
        SetValue(IsAvailableKey, available);
        SetValue(IsMaximizedKey, window?.WindowState == WindowState.Maximized);
        SetValue(IsWindowActiveKey, _scene?.IsWindowActive == true);
        SetValue(IsMinimizeVisibleKey, (visible & WindowCaptionButtons.Minimize) != 0);
        SetValue(IsMaximizeVisibleKey, (visible & WindowCaptionButtons.Maximize) != 0);
        SetValue(IsCloseVisibleKey, (visible & WindowCaptionButtons.Close) != 0);
        RefreshName();
        _minimize.RaiseCanExecuteChanged(); _maximize.RaiseCanExecuteChanged(); _close.RaiseCanExecuteChanged();
    }
    private void RefreshName() => SetValue(MaximizeAutomationNameKey, IsMaximized ? RestoreText : MaximizeText);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsMaximized) yield return "maximized";
        if (!IsWindowActive) yield return "inactive";
    }
    protected override void OnDispose()
    {
        if (_scene is not null) _scene.WindowChanged -= WindowChanged;
        _scene = null;
        base.OnDispose();
    }
}
