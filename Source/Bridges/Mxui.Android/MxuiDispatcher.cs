using AHandler = Android.OS.Handler;
using ALooper = Android.OS.Looper;
using ARunnable = Java.Lang.Runnable;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 平台 Dispatcher：基于主 Looper 上的 <c>Handler</c>。
/// <para>
/// UI 线程判据直接使用主 Looper 的 <c>IsCurrentThread</c>，
/// 这是 Android 自身的权威判断，与 <c>SynchronizationContext.Current</c> 无关，
/// 因此不受上下文被替换的影响。
/// </para>
/// <para>
/// 与其它平台不同，本类不要求"必须在 UI 线程上构造"：默认构造只读取
/// <c>Looper.MainLooper</c> 这个静态引用，可以在任意线程上完成。
/// </para>
/// </summary>
/// <remarks>
/// 使用 using 别名（<c>AHandler</c> / <c>ALooper</c> / <c>ARunnable</c>）而非直接写
/// <c>Android.OS.*</c>：本文件的命名空间是 <c>MicroSugar.Mxui.Android</c>，
/// 命名空间体内的标识符 <c>Android</c> 会优先解析为自身而非顶层的 <c>Android</c> 命名空间，
/// 别名可以绕开这处歧义。
/// </remarks>
public sealed class MxuiDispatcher : MxuiDispatcherBase
{
    private readonly AHandler _handler;
    private readonly ALooper _uiLooper;

    /// <summary>在主 Looper 上创建 Handler。</summary>
    public MxuiDispatcher()
    {
        _uiLooper = ALooper.MainLooper
            ?? throw new InvalidOperationException(
                "Looper.MainLooper is null. Android's MxuiDispatcher must be constructed after the Android " +
                "main looper has been prepared (inside the app/Activity startup path).");
        _handler = new AHandler(_uiLooper);
    }

    /// <summary>
    /// 使用已有的 Handler 投递。UI 线程判据仍以 <c>Looper.MainLooper</c> 为准，
    /// 因此请勿传入绑定在非主 Looper 上的 Handler。
    /// </summary>
    public MxuiDispatcher(AHandler handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));

        _uiLooper = ALooper.MainLooper
            ?? throw new InvalidOperationException(
                "Looper.MainLooper is null. Android's MxuiDispatcher must be constructed after the Android " +
                "main looper has been prepared (inside the app/Activity startup path).");
        if (!_uiLooper.Equals(_handler.Looper))
            throw new ArgumentException("The supplied Handler must be bound to the main Looper.", nameof(handler));
    }

    /// <inheritdoc />
    public override bool IsInvokeRequired => !_uiLooper.IsCurrentThread;

    /// <inheritdoc />
    /// <remarks>
    /// <c>Handler.Post</c> 在目标 Looper 正在退出时返回 false。此时静默丢弃会让等待
    /// <c>InvokeAsync</c> 的调用方永远得不到结果，故显式抛出。
    /// </remarks>
    protected override void Post(Action action)
    {
        if (!_handler.Post(new ARunnable(action)))
        {
            throw new InvalidOperationException(
                "Handler.Post failed: the target Looper is exiting and is no longer accepting work.");
        }
    }
}
