using Gtk;

namespace MicroSugar.Mxui.GTK4;

/// <summary>Scroll events are surface-local; drawing hit testing needs widget-local DIP.</summary>
public static class GtkScrollInput
{
    private static readonly Lazy<bool> HasUnitApi = new(() => Gtk.Functions.GetMajorVersion() > 4 || Gtk.Functions.GetMinorVersion() >= 8);
    public static Input.PointerEventArgs Create(Widget widget, EventControllerScroll controller, double dx, double dy)
        => Create(widget, controller, dx, dy, null);

    /// <summary>Uses an optional current position supplied by the same widget's motion
    /// controller, in GTK widget units (not surface coordinates or DIP).</summary>
    public static Input.PointerEventArgs Create(Widget widget, EventControllerScroll controller, double dx, double dy,
        Point? widgetPosition)
    {
        if (widgetPosition is null && controller.GetCurrentEvent() is { } input && input.GetPosition(out var surfaceX, out var surfaceY) &&
            widget.GetNative() is { } nativeHost && nativeHost is Widget native)
        {
            nativeHost.GetSurfaceTransform(out var transformX, out var transformY);
            if (native.TranslateCoordinates(widget, surfaceX + transformX, surfaceY + transformY, out var localX, out var localY))
                widgetPosition = new Point(localX, localY);
        }
        // GTK's step deltas are not device pixels; DPI must not scale wheel steps a second time.
        var surfaceUnits = HasUnitApi.Value && controller.GetUnit() == Gdk.ScrollUnit.Surface;
        return CreateAtPosition(widgetPosition, dx, dy, surfaceUnits, Dpi.FactorOf(widget), controller.GetCurrentEventTime(),
            Gtk4KeyMap.ToModifiers(controller.GetCurrentEventState()));
    }

    internal static Input.PointerEventArgs CreateAtPosition(Point? widgetPosition, double dx, double dy,
        bool surfaceUnits, double factor, uint timestamp = 0, Input.ModifierKeys modifiers = Input.ModifierKeys.None)
    {
        var delta = Normalize(dx, dy, surfaceUnits, factor);
        return new(Input.PointerPhase.WheelChanged, Input.PointerDeviceType.Mouse)
        {
            X = widgetPosition?.X / factor, Y = widgetPosition?.Y / factor,
            DeltaX = delta.X, DeltaY = delta.Y, IsPreciseWheel = surfaceUnits,
            Timestamp = timestamp, PointerId = 0, Modifiers = modifiers
        };
    }
    internal static (double X, double Y) Normalize(double dx, double dy, bool surfaceUnits, double factor)
        => surfaceUnits ? (-dx / factor, -dy / factor) : (-dx * 120, -dy * 120);
}
