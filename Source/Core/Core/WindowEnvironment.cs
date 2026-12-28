namespace MicroSugar.Mxui;

/// <summary>Window-local observations in logical pixels; null means unknown, not zero.</summary>
public readonly partial struct WindowEnvironmentSnapshot : IEquatable<WindowEnvironmentSnapshot>
{
    /// <summary>Native client surface, excluding desktop frame/chrome. Not the monitor work area.</summary>
    public Rect? WindowBounds { get; }
    /// <summary>Existing content host in WindowBounds coordinates, AFTER native safe-area/chrome layout.</summary>
    public Rect? ContentBounds { get; }
    public Thickness? SafeAreaInsets { get; }
    /// <summary>Visible viewport in the same coordinates. Browser zoom/pan is not proof of a keyboard.</summary>
    public Rect? VisibleBounds { get; }
    /// <summary>Observed input-pane overlap in window coordinates; zero = known no overlap.</summary>
    public Rect? InputPaneOcclusion { get; }
    private readonly IReadOnlyList<Rect>? _inputPaneOcclusions;
    /// <summary>Number of observed nonempty rectangles. The legacy rectangle remains their enclosing bounds.</summary>
    public int InputPaneOcclusionCount => _inputPaneOcclusions?.Count ?? (InputPaneOcclusion is { IsEmpty: false } ? 1 : 0);
    public Rect GetInputPaneOcclusion(int index)
    {
        if ((uint)index >= (uint)InputPaneOcclusionCount) throw new ArgumentOutOfRangeException(nameof(index));
        return _inputPaneOcclusions is { } regions ? regions[index] : InputPaneOcclusion!.Value;
    }
    /// <summary>Actual platform keyboard visibility; null when no reliable observation exists.</summary>
    public bool? IsInputPaneVisible { get; }
    /// <summary>Physical divisions, folds and occlusions. Null means unavailable; an empty list means observed none.
    /// Keyboard occlusion and safe-area insets are observed independently.</summary>
    public IReadOnlyList<WindowLayoutFeature>? LayoutFeatures { get; }

    public static WindowEnvironmentSnapshot Unknown => default;

    public WindowEnvironmentSnapshot(Rect? windowBounds = null, Rect? contentBounds = null,
        Thickness? safeAreaInsets = null, Rect? visibleBounds = null,
        Rect? inputPaneOcclusion = null, bool? isInputPaneVisible = null)
    {
        Validate(windowBounds, nameof(windowBounds)); Validate(contentBounds, nameof(contentBounds));
        Validate(visibleBounds, nameof(visibleBounds)); Validate(inputPaneOcclusion, nameof(inputPaneOcclusion));
        if (safeAreaInsets is { } i && (!Finite(i.Left) || !Finite(i.Top) || !Finite(i.Right) || !Finite(i.Bottom)
            || i.Left < 0 || i.Top < 0 || i.Right < 0 || i.Bottom < 0))
            throw new ArgumentOutOfRangeException(nameof(safeAreaInsets));
        WindowBounds = windowBounds; ContentBounds = contentBounds; SafeAreaInsets = safeAreaInsets;
        VisibleBounds = visibleBounds; InputPaneOcclusion = inputPaneOcclusion; IsInputPaneVisible = isInputPaneVisible;
        _inputPaneOcclusions = null; LayoutFeatures = null;
    }
    /// <summary>Copy platform-observed regions, preserving gaps. An empty list means known no overlap.
    /// Does not infer split-keyboard geometry or change the observed visibility.</summary>
    public WindowEnvironmentSnapshot WithInputPaneOcclusions(IReadOnlyList<Rect> regions)
    {
        if (regions is null) throw new ArgumentNullException(nameof(regions));
        var copy = new List<Rect>(regions.Count);
        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i]; Validate(region, nameof(regions));
            if (!region.IsEmpty) copy.Add(region);
        }
        return new(this, copy.AsReadOnly());
    }
    private WindowEnvironmentSnapshot(WindowEnvironmentSnapshot source, IReadOnlyList<Rect> regions)
    {
        WindowBounds = source.WindowBounds; ContentBounds = source.ContentBounds; SafeAreaInsets = source.SafeAreaInsets;
        VisibleBounds = source.VisibleBounds; IsInputPaneVisible = source.IsInputPaneVisible; _inputPaneOcclusions = regions; LayoutFeatures = source.LayoutFeatures;
        var bounds = Rect.Zero;
        foreach (var r in regions)
            bounds = bounds.IsEmpty ? r : new Rect(Math.Min(bounds.Left, r.Left), Math.Min(bounds.Top, r.Top),
                Math.Max(bounds.Right, r.Right) - Math.Min(bounds.Left, r.Left), Math.Max(bounds.Bottom, r.Bottom) - Math.Min(bounds.Top, r.Top));
        Validate(bounds, nameof(regions)); InputPaneOcclusion = bounds;
    }
    /// <summary>Apply native content/chrome layout without losing observed occlusion regions.</summary>
    public WindowEnvironmentSnapshot WithContentBounds(Rect? contentBounds)
        => new(this, contentBounds);
    private WindowEnvironmentSnapshot(WindowEnvironmentSnapshot source, Rect? contentBounds)
    {
        Validate(contentBounds, nameof(contentBounds));
        WindowBounds = source.WindowBounds; ContentBounds = contentBounds; SafeAreaInsets = source.SafeAreaInsets;
        VisibleBounds = source.VisibleBounds; IsInputPaneVisible = source.IsInputPaneVisible;
        InputPaneOcclusion = source.InputPaneOcclusion; _inputPaneOcclusions = source._inputPaneOcclusions; LayoutFeatures = source.LayoutFeatures;
    }
    static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    static void Validate(Rect? value, string name)
    {
        if (value is { } r && (!Finite(r.X) || !Finite(r.Y) || !Finite(r.Width) || !Finite(r.Height)
            || !Finite(r.Right) || !Finite(r.Bottom) || r.Width < 0 || r.Height < 0))
            throw new ArgumentOutOfRangeException(name);
    }
    public static Rect Intersect(Rect bounds, Rect other)
    {
        Validate(bounds, nameof(bounds)); Validate(other, nameof(other));
        var left = Math.Max(bounds.Left, other.Left); var top = Math.Max(bounds.Top, other.Top);
        var right = Math.Min(bounds.Right, other.Right); var bottom = Math.Min(bounds.Bottom, other.Bottom);
        return right <= left || bottom <= top ? Rect.Zero : new Rect(left, top, right - left, bottom - top);
    }
    /// <summary>Occlusion in existing content-local coordinates. Never subtract safe-area insets twice.</summary>
    public Rect? GetContentOcclusion() => ContentBounds is { } content && InputPaneOcclusion is { } pane
        ? ToContent(content, pane) : null;
    /// <summary>One observed region in existing content-local coordinates, without filling gaps.</summary>
    public Rect? GetContentOcclusion(int index)
    {
        var pane = GetInputPaneOcclusion(index);
        return ContentBounds is { } content ? ToContent(content, pane) : null;
    }
    public Rect? GetVisibleContentBounds() => ContentBounds is { } content && VisibleBounds is { } visible
        ? ToContent(content, visible) : null;
    static Rect ToContent(Rect content, Rect bounds)
    {
        var intersection = Intersect(content, bounds);
        return intersection.IsEmpty ? Rect.Zero : intersection.Offset(-content.X, -content.Y);
    }
    public bool Equals(WindowEnvironmentSnapshot other) => WindowBounds == other.WindowBounds &&
        ContentBounds == other.ContentBounds && SafeAreaInsets == other.SafeAreaInsets &&
        VisibleBounds == other.VisibleBounds && InputPaneOcclusion == other.InputPaneOcclusion &&
        IsInputPaneVisible == other.IsInputPaneVisible && SameRegions(other) && HasSameLayoutFeatures(other);
    private bool SameRegions(WindowEnvironmentSnapshot other)
    {
        if (InputPaneOcclusionCount != other.InputPaneOcclusionCount) return false;
        for (var i = 0; i < InputPaneOcclusionCount; i++)
            if (GetInputPaneOcclusion(i) != other.GetInputPaneOcclusion(i)) return false;
        return true;
    }
    public override bool Equals(object? obj) => obj is WindowEnvironmentSnapshot other && Equals(other);
    public override int GetHashCode()
    {
        var hash = (WindowBounds, ContentBounds, SafeAreaInsets, VisibleBounds, InputPaneOcclusion, IsInputPaneVisible).GetHashCode();
        for (var i = 0; i < InputPaneOcclusionCount; i++) unchecked { hash = hash * 397 ^ GetInputPaneOcclusion(i).GetHashCode(); }
        return LayoutFeatures is { } features ? HashFeatures(hash, features) : hash;
    }
    public static bool operator ==(WindowEnvironmentSnapshot a, WindowEnvironmentSnapshot b) => a.Equals(b);
    public static bool operator !=(WindowEnvironmentSnapshot a, WindowEnvironmentSnapshot b) => !a.Equals(b);
}

public sealed class WindowEnvironmentChangedEventArgs(WindowEnvironmentSnapshot previous, WindowEnvironmentSnapshot current) : EventArgs
{
    public WindowEnvironmentSnapshot Previous { get; } = previous;
    public WindowEnvironmentSnapshot Current { get; } = current;
}

/// <summary>Optional per-window service, UI-thread only. Observation does not resize or scroll any view.</summary>
public interface IWindowEnvironment
{
    WindowEnvironmentSnapshot Current { get; }
    WindowEnvironmentSnapshot Refresh();
    event EventHandler<WindowEnvironmentChangedEventArgs>? Changed;
}
public interface IWindowEnvironmentHost { IWindowEnvironment WindowEnvironment { get; } }
/// <summary>Bridge invalidation only; existing size/insets paths should notify after publishing the whole update.</summary>
public interface IWindowEnvironmentSink { void OnWindowEnvironmentInvalidated(); }
public static class WindowEnvironmentExtensions
{
    public static IWindowEnvironment GetWindowEnvironment(this IWindow window)
    {
        if (window is null) throw new ArgumentNullException(nameof(window));
        return (window as IWindowEnvironmentHost)?.WindowEnvironment ?? Unsupported.Instance;
    }
    public static void InvalidateWindowEnvironment(this IWindow window)
        => (window as IWindowEnvironmentSink)?.OnWindowEnvironmentInvalidated();
    sealed class Unsupported : IWindowEnvironment
    {
        internal static readonly Unsupported Instance = new();
        public WindowEnvironmentSnapshot Current => WindowEnvironmentSnapshot.Unknown;
        public WindowEnvironmentSnapshot Refresh() => Current;
        public event EventHandler<WindowEnvironmentChangedEventArgs>? Changed { add { } remove { } }
    }
}

/// <summary>Existing WindowHandler command channel. Transfer an optional observer lease before any operation that can fail.</summary>
public sealed class WindowEnvironmentRequest(Action? invalidated = null) : RetrievePlatformValueRequest<WindowEnvironmentSnapshot>
{
    public const string Command = "GetWindowEnvironment";
    /// <summary>Non-null only when establishing a new handler lease; later queries do not add observers.</summary>
    public Action? Invalidated { get; } = invalidated;
    public IDisposable? Observation { get; set; }
    /// <summary>Desktop content coordinates already exclude chrome; do not invent keyboard or safe-area facts.</summary>
    public static void MapContent(IWindow window, object? args)
    {
        if (args is WindowEnvironmentRequest request)
            request.SetResult(new(contentBounds: new Rect(0, 0, Math.Max(0, window.ClientWidth), Math.Max(0, window.ClientHeight))));
    }
}
