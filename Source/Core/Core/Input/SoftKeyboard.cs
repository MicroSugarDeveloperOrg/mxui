using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Input;

[Flags]
public enum SoftKeyboardCapabilities { None = 0, Show = 1, HideKeepingFocus = 2, RequiresUserActivation = 4 }
public enum SoftKeyboardResult { Unsupported = 0, NoFocusedEditor = 1, Rejected = 2, Submitted = 3 }

/// <summary>Optional native editor/surface capability. Submission never implies observed visibility.</summary>
public interface ISoftKeyboardController
{
    SoftKeyboardCapabilities SoftKeyboardCapabilities { get; }
    SoftKeyboardResult SetSoftKeyboardVisible(bool visible);
    void ResetSoftKeyboardPolicy();
}

/// <summary>Window-scoped entry for the currently focused native or drawing editor. UI-thread only.</summary>
public sealed class SoftKeyboard
{
    private static readonly ConditionalWeakTable<IWindow, SoftKeyboard> Instances = new();
    private readonly WeakReference<IWindow> _window;
    private SoftKeyboard(IWindow window) => _window = new(window);
    public static SoftKeyboard For(IWindow window) => Instances.GetValue(window ?? throw new ArgumentNullException(nameof(window)), static value => new(value));
    private ISoftKeyboardController? Controller => _window.TryGetTarget(out var window) && window is not MxObject { IsDisposed: true } && window.FocusedView is IVirtualView { Handler: ISoftKeyboardController controller } ? controller : null;
    public bool? IsVisible => _window.TryGetTarget(out var window) && window is not MxObject { IsDisposed: true } && window is IWindowEnvironmentHost host ? host.WindowEnvironment.Current.IsInputPaneVisible : null;
    public SoftKeyboardCapabilities Capabilities => Controller?.SoftKeyboardCapabilities ?? SoftKeyboardCapabilities.None;
    public SoftKeyboardResult Show() => Request(true);
    public SoftKeyboardResult Hide() => Request(false);
    private SoftKeyboardResult Request(bool visible)
    {
        if (!_window.TryGetTarget(out var window) || window is MxObject { IsDisposed: true } || window.FocusedView is null) return SoftKeyboardResult.NoFocusedEditor;
        var controller = Controller;
        var capability = visible ? SoftKeyboardCapabilities.Show : SoftKeyboardCapabilities.HideKeepingFocus;
        if (controller is null || (controller.SoftKeyboardCapabilities & capability) == 0) return SoftKeyboardResult.Unsupported;
        return controller.SetSoftKeyboardVisible(visible);
    }
}
