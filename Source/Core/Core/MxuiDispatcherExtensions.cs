using MicroSugar.Mxui.Contexts;

namespace MicroSugar.Mxui;

/// <summary>Queued work and nested waits for every <see cref="IMxuiDispatcher"/>.</summary>
public static class MxuiDispatcherExtensions
{
    /// <summary>
    /// Queues <paramref name="action"/> on the UI thread and returns. Unlike <see cref="IMxuiDispatcher.Invoke"/>, it never runs
    /// the action before returning, not even on the UI thread.
    /// </summary>
    public static void Post(this IMxuiDispatcher dispatcher, Action action)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));
        var target = Resolve(dispatcher);
        if (target is MxuiDispatcherBase native) native.Enqueue(action);
        // A dispatcher of the application only promises to marshal calls from other threads, so call it from one.
        else if (target.IsInvokeRequired) target.Invoke(action);
        else _ = Task.Run(() => target.Invoke(action));
    }

    /// <summary>Whether <see cref="PushFrame"/> works on this platform. Phones, tablets and browsers cannot wait inside an event.
    /// May be asked on any thread; the wait itself belongs to the UI thread.</summary>
    public static bool SupportsNestedFrames(this IMxuiDispatcher dispatcher)
        => Resolve(dispatcher) is MxuiDispatcherBase { CanPushFrame: true };

    /// <summary>
    /// Processes messages until <see cref="DispatcherFrame.Continue"/> of <paramref name="frame"/> becomes false or the
    /// application exits. Other events of the application are handled meanwhile; prefer <c>await</c> where the caller allows it.
    /// </summary>
    /// <exception cref="NotSupportedException">The platform cannot wait inside an event; see <see cref="SupportsNestedFrames"/>.</exception>
    /// <exception cref="InvalidOperationException">The call is not on the UI thread, or a frame is being drawn.</exception>
    public static void PushFrame(this IMxuiDispatcher dispatcher, DispatcherFrame frame)
    {
        if (frame is null) throw new ArgumentNullException(nameof(frame));
        if (Resolve(dispatcher) is not MxuiDispatcherBase native)
            throw new NotSupportedException("This dispatcher cannot process messages inside an event. Use an asynchronous operation.");
        native.Push(frame);
    }

    private static IMxuiDispatcher Resolve(IMxuiDispatcher dispatcher)
    {
        if (dispatcher is null) throw new ArgumentNullException(nameof(dispatcher));
        return dispatcher is MxuiDispatcherService service ? service.NativeDispatcher : dispatcher;
    }
}
