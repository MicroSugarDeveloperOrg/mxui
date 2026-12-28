using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Starts one system drag. The operation owns its native objects until the system reports the end.</summary>
internal interface IOhosDragBackend
{
    /// <summary><paramref name="completed"/> runs at most once and only after a successful start.
    /// Its argument tells whether a target accepted the data.</summary>
    bool Start(nint node, int pointerId, SystemDragRequest request, ClipboardImage preview, Action<bool> completed);
}

/// <summary>
/// Recognizes a drag on one drawing surface: a long press for touch and pen, a pressed left button that moves
/// for a mouse. The surface feeds its contacts here before the scene sees them.
/// </summary>
internal sealed class OhosDragSource : IDisposable
{
    // Earlier than the 600 ms press that opens a context menu or selects text in the scene.
    internal static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);
    internal const double TouchSlop = 8, MouseSlop = 4;
    private static readonly ConditionalWeakTable<OhosArkUINode, OhosDragSource> Sources = new();

    private readonly OhosArkUINode _node;
    private readonly SystemDragSourceSession _session;
    private readonly IOhosDragBackend _backend;
    private readonly Func<Action, TimeSpan, IDisposable> _schedule;
    private (PointerDeviceType Device, int Id, Point Point, ModifierKeys Modifiers)? _press;
    private IDisposable? _timer;
    private int _contacts;
    private bool _disposed;

    /// <summary>Draws the picture that follows the pointer. Set by the drawing surface.</summary>
    internal Func<SystemDragPreview, ClipboardImage?>? RenderPreview { get; set; }
    /// <summary>The system owns the contact from now on.</summary>
    internal Action? Started { get; set; }
    internal bool IsActive => _session.IsActive;

    internal OhosDragSource(OhosArkUINode node, ISystemDragSource source, IOhosDragBackend? backend = null,
        Func<Action, TimeSpan, IDisposable>? schedule = null)
    {
        _node = node;
        _session = new(source);
        _backend = backend ?? new NativeOhosDragBackend();
        _schedule = schedule ?? ScheduleOnUiThread;
        Sources.Add(node, this);
    }

    internal static bool TryGet(OhosArkUINode node, [NotNullWhen(true)] out OhosDragSource? source) => Sources.TryGetValue(node, out source);

    internal void Pressed(PointerDeviceType device, int id, Point point, MouseButton button, ModifierKeys modifiers)
    {
        _contacts++;
        Disarm();
        // A second finger is a pinch or a scroll.
        if (_disposed || IsActive || _contacts > 1 || device == PointerDeviceType.Mouse && button != MouseButton.Left) return;
        _press = (device, id, point, modifiers);
        if (device != PointerDeviceType.Mouse) _timer = _schedule(OnLongPress, LongPress);
    }

    /// <summary>True when this movement started a drag.</summary>
    internal bool Moved(PointerDeviceType device, int id, Point point)
    {
        if (_press is not { } press || press.Device != device || press.Id != id) return false;
        double slop = device == PointerDeviceType.Mouse ? MouseSlop : TouchSlop;
        if (Math.Abs(point.X - press.Point.X) <= slop && Math.Abs(point.Y - press.Point.Y) <= slop) return false;
        Disarm();
        return device == PointerDeviceType.Mouse && Start(press.Id, press.Point, press.Modifiers);
    }

    internal void Released()
    {
        _contacts = Math.Max(0, _contacts - 1);
        Disarm();
    }

    internal void Cancelled()
    {
        _contacts = 0;
        Disarm();
    }

    private void Disarm()
    {
        _press = null;
        _timer?.Dispose();
        _timer = null;
    }

    private void OnLongPress()
    {
        // The timer can already be queued on the UI thread when the contact ends.
        if (_disposed || _press is not { } press || press.Device == PointerDeviceType.Mouse) return;
        Disarm();
        Start(press.Id, press.Point, null);
    }

    private bool Start(int pointer, Point point, ModifierKeys? modifiers)
    {
        if (_disposed || !_session.Prepare(point, modifiers) || _session.Request is not { } request) return false;
        bool started = false;
        try
        {
            if (!NativeOhosDragBackend.CanCarry(request) || RenderPreview?.Invoke(request.Preview) is not { } preview ||
                !_session.Start()) return false;
            var id = request.Id;
            started = _backend.Start(_node.NativeHandle, pointer, request, preview, accepted => Complete(id, accepted));
        }
        catch (Exception error) when (error is not OutOfMemoryException) { HarmonyOSErrors.Log(error); }
        finally { if (!started) _session.Complete(DragEffect.None, true); }
        if (started) Started?.Invoke();
        return started;
    }

    private void Complete(Guid id, bool accepted)
    {
        // A late report of an earlier drag must not end the current one.
        if (_session.Request?.Id == id) _session.Complete(accepted ? DragEffect.Copy : DragEffect.None, !accepted);
    }

    private static IDisposable ScheduleOnUiThread(Action action, TimeSpan delay)
    {
        var dispatcher = MxuiApplication.SharedApplication.Dispatcher;
        return new Timer(_ =>
        {
            try { dispatcher.InvokeAsync(action); }
            catch (InvalidOperationException) { }
        }, null, delay, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disarm();
        Sources.Remove(_node);
        // The system cannot be asked to stop; its later report is ignored.
        _session.Dispose();
    }
}
