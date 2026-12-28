using System.Globalization;
using Android.OS;
using ADisplayManager = Android.Hardware.Display.DisplayManager;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的屏幕服务：把系统级的屏幕能力接给 Core 的 <see cref="Display"/> 值对象。
///
/// <para>
/// 由应用启动时注册：<c>.UseDisplays&lt;DisplayProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.Displays</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>、
/// 枚举恒为空</b>。
/// </para>
///
/// <para>
/// <b>本平台是四个"新落地"的桥里唯一能分开报增 / 删 / 改的一个</b>：
/// <c>DisplayManager.IDisplayListener</c> 的三个回调分别对应外接屏插上、拔掉、配置变化，
/// 所以这里报真实的 <see cref="DisplayChangeKind"/>，而不是一律 <c>Unknown</c>
/// （与 WinUI 同族；macOS / iOS / Wasm 都只能给一句"变了"）。
/// </para>
/// </summary>
public sealed class DisplayProvider : IDisplayProvider
{
    /// <summary>
    /// 本桥确实提供屏幕能力，恒为 <c>true</c>。
    /// 这个位由 Core 的兜底实现报 <c>false</c>，用来区分"没接上"与"机器上真没有屏"
    /// （见 <see cref="IDisplayProvider.IsSupported"/>）。
    /// </summary>
    public bool IsSupported => true;

    /// <inheritdoc />
    public event EventHandler<DisplayChangedEventArgs>? Changed;

    /// <inheritdoc />
    public IReadOnlyList<Display> GetAllDisplays() => Displays.All();

    /// <inheritdoc />
    public Display? FromPoint(double logicalX, double logicalY) => Displays.At(logicalX, logicalY);

    // 注销监听器要用**同一个** DisplayManager 实例，所以两个都要留着。
    ADisplayManager? _manager;
    Listener? _listener;

    /// <summary>
    /// 注册 <c>DisplayManager.IDisplayListener</c>。
    ///
    /// <para>
    /// <b>显式指定主线程 Looper</b>：回调要投递到某个 <c>Handler</c>。
    /// 传 <c>null</c> 的语义是"用调用线程的 Looper"，而注册可能发生在任意线程 ——
    /// 那样回调线程就不确定了。指定 <c>Looper.MainLooper</c> 让回调稳定落在主线程，
    /// 与"UI 框架的通知应当在 UI 线程"这条直觉一致（即便本契约允许任意线程）。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_listener is not null) return;

        var manager = Displays.Manager();
        if (manager is null) return;

        var listener = new Listener(this);
        try
        {
            manager.RegisterDisplayListener(listener, new Handler(Looper.MainLooper!));
        }
        catch
        {
            // 注册失败（ROM 限制 / 无 Looper）时静默降级为"不通知" ——
            // 三个查询照常工作。这与 IDisplayProvider.StartWatching 里
            // "没有变化通知能力就实现成空方法"是同一个姿态。
            return;
        }

        _manager = manager;
        _listener = listener;
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var listener = _listener;
        var manager = _manager;
        _listener = null;
        _manager = null;

        if (listener is null || manager is null) return;

        try
        {
            manager.UnregisterDisplayListener(listener);
        }
        catch
        {
            // 注销失败没有补救措施；监听器对象随本实例一起被回收。
        }

        listener.Dispose();
    }

    /// <summary>由监听器回调进来（已在主线程）。</summary>
    internal void Raise(DisplayChangeKind kind, int displayId) =>
        Changed?.Invoke(this, new DisplayChangedEventArgs(kind, displayId.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// 监听器。回调来自 Java 侧，所以本类必须是一个 Java 对象（<c>Java.Lang.Object</c>），
    /// 光实现 C# 接口是不够的 —— 那是 .NET for Android 的通用要求。
    /// </summary>
    sealed class Listener : Java.Lang.Object, ADisplayManager.IDisplayListener
    {
        readonly DisplayProvider _owner;

        public Listener(DisplayProvider owner) => _owner = owner;

        public void OnDisplayAdded(int displayId) => _owner.Raise(DisplayChangeKind.Added, displayId);

        public void OnDisplayChanged(int displayId) => _owner.Raise(DisplayChangeKind.Configuration, displayId);

        public void OnDisplayRemoved(int displayId) => _owner.Raise(DisplayChangeKind.Removed, displayId);
    }
}
