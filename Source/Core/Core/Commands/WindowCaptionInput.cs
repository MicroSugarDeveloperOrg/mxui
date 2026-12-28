using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>One retained maximize/restore target. Coordinates are native client DIPs, including the title band.
/// Native callbacks are synchronous on the window UI thread; no pixels or native input events are retained.</summary>
public sealed class WindowCaptionTarget(Func<Point, bool> contains, Action<PointerPhase, Point> pointer, Func<nint>? inputWindow = null)
{
    public nint InputWindow => inputWindow?.Invoke() ?? 0;
    public bool Contains(Point point) => contains(point);
    public void Pointer(PointerPhase phase, Point point) => pointer(phase, point);
}

public static class WindowCaptionInput
{
    private sealed class Sources { internal readonly Dictionary<object, WindowCaptionTarget> Values = new(); }
    private static readonly ConditionalWeakTable<IWindow, Sources> Windows = new();
    public static void SetSource(IWindow window, object source, WindowCaptionTarget? target)
    {
        var values = Windows.GetOrCreateValue(window).Values;
        if (target is null) values.Remove(source); else values[source] = target;
    }
    public static WindowCaptionTarget? HitTest(IWindow window, Point point)
    {
        if (window is MxObject { IsDisposed: true } || window.IsInputTransparent || (WindowTitleBarPolicy.Enabled(window) & WindowCaptionButtons.Maximize) == 0) return null;
        if (!Windows.TryGetValue(window, out var sources)) return null;
        foreach (var target in sources.Values.Values.Reverse()) if (target.Contains(point)) return target;
        return null;
    }
}
