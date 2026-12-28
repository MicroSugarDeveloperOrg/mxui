using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 平台 Dispatcher：基于 <see cref="DispatcherQueue"/>。
/// <para>
/// <c>DispatcherQueue.HasThreadAccess</c> 直接反映"当前线程是否拥有该队列"，
/// 是平台自身的权威判断，不依赖 <c>SynchronizationContext.Current</c>，
/// 因此不受上下文被替换的影响。
/// </para>
/// <para>
/// <b>必须在 UI 线程上构造</b>：<c>DispatcherQueue.GetForCurrentThread()</c> 在非 UI 线程上返回 null。
/// WinUI 的入口点（Program.cs 的 Application.Start 或 App.OnLaunched）已经运行在 UI 线程上，
/// 在其中调用 Build() 即可满足该约束。
/// </para>
/// </summary>
public sealed class MxuiDispatcher : MxuiDispatcherBase
{
    private readonly DispatcherQueue _queue;

    /// <summary>
    /// 取当前线程的 <see cref="DispatcherQueue"/>。仅在 UI 线程上可用。
    /// </summary>
    public MxuiDispatcher()
    {
        _queue = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException(
                "DispatcherQueue.GetForCurrentThread() returned null. " +
                "WinUI's MxuiDispatcher must be constructed on the UI thread (for example inside App.OnLaunched, " +
                "before calling ApplicationBuilder.Build()).");
    }

    /// <summary>
    /// 使用指定的队列（例如某个窗口的 <c>DispatcherQueue</c>）。
    /// </summary>
    public MxuiDispatcher(DispatcherQueue queue)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
    }

    /// <inheritdoc />
    public override bool IsInvokeRequired => !_queue.HasThreadAccess;

    /// <inheritdoc />
    /// <remarks>
    /// <c>DispatcherQueue.TryEnqueue</c> 在队列即将关闭
    /// （例如主窗口已 Closed、应用正在退出）时返回 false。
    /// 此时若静默丢弃该操作，等待 <c>InvokeAsync</c> 的调用方将永远得不到结果。
    /// 这里选择显式抛出而不是静默丢弃，把不可恢复的状态立刻暴露给调用方。
    /// </remarks>
    protected override void Post(Action action) => Enqueue(DispatcherQueuePriority.Normal, action);

    protected internal override bool CanPushFrame => true;

    private uint _thread;

    /// <summary>
    /// A Win32 message loop like that of a WPF dispatcher frame. DispatcherQueue.RunEventLoop is not used: leaving it either
    /// ends the application's own loop as well, or swallows a request to exit that arrives meanwhile.
    /// </summary>
    protected override unsafe void RunFrame(DispatcherFrame frame)
    {
        _thread = GetCurrentThreadId();
        Msg message;
        while (frame.Continue)
        {
            var result = GetMessageW(&message, 0, 0, 0);
            if (result == -1) throw new System.ComponentModel.Win32Exception();
            if (result == 0)
            {
                PostQuitMessage((int)message.WParam); // WM_QUIT belongs to the loops around this one
                return;
            }
            // Keyboard navigation and accelerators of XAML content, as in the loop of the Windows App SDK.
            if (ContentPreTranslateMessage(&message)) continue;
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }
    }

    // A thread message, because a queue that is running one of its own items need not deliver the next one.
    // Window dragging runs a loop of Windows that drops thread messages, so the queue is used as well.
    protected override void WakeFrame()
    {
        if (_thread != 0) PostThreadMessageW(_thread, 0, 0, 0);
        _queue.TryEnqueue(static () => { });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg { public nint Window; public uint Id; public nuint WParam; public nint LParam; public uint Time; public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)] private static extern unsafe int GetMessageW(Msg* message, nint window, uint first, uint last);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern unsafe bool TranslateMessage(Msg* message);
    [DllImport("user32.dll")] private static extern unsafe nint DispatchMessageW(Msg* message);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int exitCode);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool PostThreadMessageW(uint thread, uint id, nuint wParam, nint lParam);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    // Exported by the Windows App SDK for applications with their own message loop.
    [DllImport("Microsoft.UI.Windowing.Core.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern unsafe bool ContentPreTranslateMessage(Msg* message);

    internal override void PostBackground(Action action) => Enqueue(DispatcherQueuePriority.Low, action);

    private void Enqueue(DispatcherQueuePriority priority, Action action)
    {
        if (!_queue.TryEnqueue(priority, () => action()))
        {
            throw new InvalidOperationException(
                "DispatcherQueue.TryEnqueue failed: the WinUI dispatcher queue is not accepting work " +
                "(the queue is shutting down, or the owning thread has exited).");
        }
    }
}
