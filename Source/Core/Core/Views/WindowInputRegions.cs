using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui;

/// <summary>Framework contributions are normalized to the content client, independently of rendering.</summary>
public static class WindowInputRegions
{
    private sealed class State { internal readonly Dictionary<object, WindowInputRegion> Sources = new(); internal WindowInputRegion? Snapshot; }
    private static readonly ConditionalWeakTable<IWindow, State> States = new();
    public static WindowInputRegion? GetEffective(IWindow window)
    {
        if (window.InputRegion is not null || !window.AutoInputRegion) return window.InputRegion;
        var state = States.GetOrCreateValue(window);
        return state.Snapshot ??= new WindowInputRegion(state.Sources.Values.SelectMany(s => s.Primitives).ToArray());
    }
    /// <summary>Windows custom chrome occupies native client pixels. Keep that band interactive.</summary>
    public static WindowInputRegion? InNativeClient(IWindow window)
    {
        var region = GetEffective(window);
        var band = window.TitleBarLayout.Height;
        if (region is null || band <= 0 || window.ClientHeight <= 0) return region;
        var inset = WindowTitleBarPolicy.ContentInset(window, band);
        var height = window.ClientHeight + inset;
        var body = Project(region, new Rect(0, inset / height, 1, window.ClientHeight / height));
        return new(body.Primitives.Concat(new[] { new WindowShapeRectangle(new Rect(0, 0, 1, Math.Min(band, height) / height)) }).ToArray());
    }
    public static void SetContribution(IWindow window, object source, WindowInputRegion? region)
    {
        var state = States.GetOrCreateValue(window);
        if (region is null) { if (!state.Sources.Remove(source)) return; }
        else { if (state.Sources.TryGetValue(source, out var old) && ReferenceEquals(old, region)) return; state.Sources[source] = region; }
        state.Snapshot = null;
        if (window.AutoInputRegion && window.InputRegion is null) window.Handler?.UpdateValue(nameof(IWindow.InputRegion));
    }
    /// <summary>Affine projection into a normalized destination rectangle. No pixels are read.</summary>
    public static WindowInputRegion Project(WindowInputRegion source, Rect destination)
    {
        Point Map(Point point) => new(destination.X + point.X * destination.Width, destination.Y + point.Y * destination.Height);
        return new(source.Primitives.Select(p => p switch
        {
            WindowShapeRectangle r => (WindowShapePrimitive)new WindowShapeRectangle(new Rect(destination.X + r.Bounds.X * destination.Width,
                destination.Y + r.Bounds.Y * destination.Height, r.Bounds.Width * destination.Width, r.Bounds.Height * destination.Height)),
            WindowShapeEllipse e => new WindowShapeEllipse(Map(e.Center), e.RadiusX * destination.Width, e.RadiusY * destination.Height),
            WindowShapePolygon p2 => new WindowShapePolygon(p2.Points.Select(Map).ToArray()),
            _ => throw new ArgumentException("Unsupported input primitive.", nameof(source))
        }).ToArray());
    }
}
