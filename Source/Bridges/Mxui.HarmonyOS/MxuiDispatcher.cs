using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS platform dispatcher backed by the ArkTS/libuv main event loop.
/// Coalesces concurrent cross-thread wake-ups through a single atomic flag so
/// high-frequency producer threads do not flood uv_async_send.
/// </summary>
public sealed unsafe class MxuiDispatcher : MxuiDispatcherBase
{
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly Action<Action> _scheduleWake;
    private readonly Func<bool> _isUiThread;
    private int _scheduled;
    private int _disposed;

    public MxuiDispatcher()
        : this(DefaultScheduleWake, DefaultIsUiThread)
    {
    }

    internal MxuiDispatcher(Action<Action> scheduleWake, Func<bool> isUiThread)
    {
        _scheduleWake = scheduleWake ?? throw new ArgumentNullException(nameof(scheduleWake));
        _isUiThread = isUiThread ?? throw new ArgumentNullException(nameof(isUiThread));
    }

    public override bool IsInvokeRequired => !_isUiThread();

    protected override void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Volatile.Read(ref _disposed) != 0)
            throw new InvalidOperationException("HarmonyOS MxuiDispatcher has been shut down and is no longer accepting work.");

        _queue.Enqueue(action);
        if (Interlocked.Exchange(ref _scheduled, 1) == 0)
        {
            try
            {
                _scheduleWake(Drain);
            }
            catch
            {
                Interlocked.Exchange(ref _scheduled, 0);
                throw;
            }
        }
    }

    internal void Drain()
    {
        // Work posted from here on waits for the next turn of the event loop. Background work arrives in slices and
        // relies on input and drawing getting a chance in between.
        for (int turn = _queue.Count; turn > 0 && _queue.TryDequeue(out var action); turn--)
        {
            if (Volatile.Read(ref _disposed) != 0) continue;
            // The event loop called from native code. One failure must not take the rest of the queue with it.
            try { action(); }
            catch (Exception error) { HarmonyOSErrors.Report(error, "Dispatcher"); }
        }

        Interlocked.Exchange(ref _scheduled, 0);
        if (_queue.IsEmpty || Interlocked.Exchange(ref _scheduled, 1) != 0) return;
        try { _scheduleWake(Drain); }
        catch (Exception error)
        {
            Interlocked.Exchange(ref _scheduled, 0);
            HarmonyOSErrors.Report(error, "Dispatcher");
        }
    }

    internal void Shutdown()
    {
        Volatile.Write(ref _disposed, 1);
        while (_queue.TryDequeue(out _)) { }
        Interlocked.Exchange(ref _scheduled, 0);
    }

    private static bool DefaultIsUiThread()
    {
        if (!HarmonyOSContext.HasHostApi)
            return false;
        var fn = HarmonyOSContext.HostApi.IsUiThread;
        return fn is not null && fn() != 0;
    }

    private static void DefaultScheduleWake(Action drain)
    {
        if (!HarmonyOSContext.HasHostApi)
            throw new InvalidOperationException("HarmonyOS host API is unavailable; cannot schedule UI work.");
        var post = HarmonyOSContext.HostApi.PostToUiThread;
        if (post is null)
            throw new InvalidOperationException("HarmonyOS host API PostToUiThread callback is null.");

        GCHandle handle = GCHandle.Alloc(drain, GCHandleType.Normal);
        try
        {
            post(&InvokeDrainCallback, (void*)GCHandle.ToIntPtr(handle));
        }
        catch
        {
            handle.Free();
            throw;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void InvokeDrainCallback(void* userData)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        var handle = GCHandle.FromIntPtr((nint)userData);
        try
        {
            if (handle.Target is Action drain)
                drain();
        }
        finally
        {
            handle.Free();
        }
    }
}
