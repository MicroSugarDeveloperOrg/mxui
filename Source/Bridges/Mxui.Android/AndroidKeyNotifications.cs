using global::Android.Views;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Window key forwarding for hosts that cannot inherit <see cref="MxuiActivity"/>.
/// Call before base.DispatchKeyEvent; true means Mxui handled the event.
/// System theme monitoring does not require Activity forwarding.
/// </summary>
public static class AndroidKeyNotifications
{
    /// <summary>
    /// 由当前窗口的 <c>WindowHandler</c> 在装配时登记、拆装时撤销。
    ///
    /// <para>
    /// 之所以只有一个槽位而不是一张表：Android 是<b>单顶层窗口</b>平台
    ///（本仓为此提供了 <c>UseSingleWindow()</c>，框架里也有对应的说明）——
    /// 同一时刻只有一个 Activity 在收按键。Dialog 子窗口的按键走它自己的
    /// <c>Dialog.DispatchKeyEvent</c>，本版本未接（如需转发，宿主可以调同一个入口）。
    /// </para>
    /// </summary>
    private static Func<KeyEvent?, bool>? _dispatcher;
    private static bool _backDownHandled;
    internal static Func<KeyEvent?, bool>? Dispatcher
    {
        get => _dispatcher;
        set { _dispatcher = value; _backDownHandled = false; }
    }
    internal static Func<bool>? BackDispatcher { get; set; }

    /// <summary>
    /// 在宿主重写 <c>Activity.DispatchKeyEvent(KeyEvent)</c> 时调用。
    /// </summary>
    /// <returns>
    /// <c>true</c> = Core 拦下了这次按键（宿主应当直接 return true，不再交给基类）。
    /// 没有窗口登记（框架还没装配好 / 已拆除）时恒 <c>false</c>。
    /// </returns>
    public static bool OnDispatchKeyEvent(KeyEvent? e)
    {
        if (e is null) return false;
        if (e.KeyCode != Keycode.Back) return Dispatcher?.Invoke(e) ?? false;
        if (e.Action == KeyEventActions.Down)
        {
            if (e.RepeatCount == 0) _backDownHandled = OnBackRequested();
            return _backDownHandled;
        }
        if (e.Action != KeyEventActions.Up) return false;
        var handled = _backDownHandled; _backDownHandled = false; return handled;
    }

    /// <summary>Offer system Back to the current window's cancellation route. A false
    /// result requires the host to preserve its normal system/navigation behavior.</summary>
    public static bool OnBackRequested() => BackDispatcher?.Invoke() ?? false;
}
