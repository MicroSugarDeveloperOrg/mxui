using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How a <see cref="DrawingConnectedAnimation"/> moves.</summary>
public sealed class DrawingConnectedAnimationOptions
{
    /// <summary>300 ms by default.</summary>
    public TimeSpan Duration { get; init; } = TimeSpan.FromMilliseconds(300);
    /// <summary>Fast at first and slow at the end by default.</summary>
    public IAnimationEasing? Easing { get; init; }
    /// <summary>Elements that belong to the target, such as its title. They come along and appear on the way.</summary>
    public IReadOnlyList<DrawingElement>? CoordinatedElements { get; init; }
}

/// <summary>
/// Moves an element from one page to its counterpart on the next, for example the picture of a list to the details page,
/// like the connected animations of WinUI.
/// <code>
/// DrawingConnectedAnimation.Prepare("photo", listPicture);   // before leaving the page
/// // show the other page
/// DrawingConnectedAnimation.TryStart("photo", detailsPicture);
/// </code>
/// The picture of the source is kept, so its page can be gone. While the animation runs, the target is drawn above everything
/// else and is not clipped by its containers. Input and accessibility use its place in the layout throughout.
/// Call it on the UI thread. Native views inside the elements do not move.
/// </summary>
public static class DrawingConnectedAnimation
{
    private sealed class Prepared(DrawingScene scene, DrawingImage? image, Rect bounds, long time)
    {
        internal readonly WeakReference<DrawingScene> Scene = new(scene);
        internal readonly DrawingImage? Image = image;
        internal readonly Rect Bounds = bounds;
        internal readonly long Time = time;
    }

    // A page that never starts its animation must not keep the picture.
    private static readonly double Lifetime = 3 * System.Diagnostics.Stopwatch.Frequency;
    private static readonly IAnimationEasing DefaultEasing = new CubicBezierEasing(.1, .9, .2, 1);
    [ThreadStatic] private static Dictionary<string, Prepared>? _prepared;

    /// <summary>Keeps the picture and the place of an element that is on the screen. It is good for three seconds.
    /// Preparing the same key again replaces it.</summary>
    public static void Prepare(string key, DrawingElement source)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (source is null) throw new ArgumentNullException(nameof(source));
        var prepared = _prepared ??= new(StringComparer.Ordinal);
        prepared.Remove(key); Purge(prepared);
        if (source.VisualRoot is DrawingScene scene && scene.CaptureConnected(source) is { } picture)
            prepared[key] = new(scene, picture.Image, picture.Bounds, MxuiApplication.Timestamp());
    }

    /// <summary>Starts the animation to an element in the same window. Returns false when nothing was prepared under this key,
    /// when the target is not shown yet (what was prepared stays, try again when it is loaded), or when animations are off.</summary>
    public static bool TryStart(string key, DrawingElement target, DrawingConnectedAnimationOptions? options = null)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (target is null) throw new ArgumentNullException(nameof(target));
        options ??= new();
        if (options.Duration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "The duration must not be negative.");
        if (options.CoordinatedElements?.Any(element => element is null) == true) throw new ArgumentException("A coordinated element is null.", nameof(options));
        if (_prepared is not { } prepared) return false;
        Purge(prepared);
        if (!prepared.TryGetValue(key, out var from) || target.VisualRoot is not DrawingScene scene ||
            !from.Scene.TryGetTarget(out var origin) || !ReferenceEquals(origin, scene)) return false;
        if (!scene.IsMotionEnabled || options.Duration == TimeSpan.Zero) { prepared.Remove(key); return false; }
        // The page may have been changed in this same call.
        scene.UpdateLayout();
        if (!scene.TryStartConnected(key, from.Image, from.Bounds, target, options.Duration, options.Easing ?? DefaultEasing, options.CoordinatedElements)) return false;
        prepared.Remove(key);
        return true;
    }

    /// <summary>Forgets what was prepared under this key and ends its running animations: the targets are at their places.</summary>
    public static void Cancel(string key)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        _prepared?.Remove(key);
        DrawingConnectedFlight.End(key);
    }

    private static void Purge(Dictionary<string, Prepared> prepared)
    {
        if (prepared.Count == 0) return;
        var now = MxuiApplication.Timestamp();
        foreach (var key in prepared.Where(entry => now - entry.Value.Time > Lifetime || !entry.Value.Scene.TryGetTarget(out var scene) || scene.IsDisposed)
            .Select(entry => entry.Key).ToArray()) prepared.Remove(key);
    }
}

/// <summary>The moving picture. It covers only the area it draws, so a frame repaints no more than that.</summary>
internal sealed class DrawingConnectedFlight : DrawingElement
{
    [ThreadStatic] private static List<DrawingConnectedFlight>? _running;
    private readonly DrawingScene _scene;
    private readonly string _key;
    // Null where the host cannot take pictures, as in tests without a display: then only the target moves.
    private readonly DrawingImage? _image;
    private readonly Rect _from;
    private readonly DrawingElement _target;
    private readonly DrawingElement[] _others;
    private readonly double _duration;
    private readonly IAnimationEasing _easing;
    private IDisposable? _frames;
    private double _elapsed;
    private bool _ended;

    static DrawingConnectedFlight() => ZIndexProperty.OverrideMetadata<DrawingConnectedFlight, int>(int.MaxValue);

    internal DrawingConnectedFlight(DrawingScene scene, string key, DrawingImage? image, Rect from, DrawingElement target,
        TimeSpan duration, IAnimationEasing easing, DrawingElement[] others)
    {
        (_scene, _key, _image, _from, _target, _duration, _easing, _others) = (scene, key, image, from, target, duration.TotalSeconds, easing, others);
        IsHitTestVisible = false; Focusable = false;
    }

    internal bool Hides(IDrawingElement element) => !_ended && (ReferenceEquals(element, _target) || Array.IndexOf(_others, element) >= 0);

    internal static void End(string key)
    {
        foreach (var flight in _running?.Where(flight => flight._key == key).ToArray() ?? []) flight.End();
    }

    internal void Start()
    {
        foreach (var flight in _running?.Where(flight => ReferenceEquals(flight._scene, _scene) && (flight._key == _key || flight.Hides(_target))).ToArray() ?? [])
            flight.End();
        (_running ??= []).Add(this);
        _scene.Children.Add(this);
        _scene.ConnectedFlights.Add(this);
        Refresh();
        Place();
        _frames = _scene.SubscribeFrames(this, Advance, End, DrawingFrameOptions.CancelWhenHidden);
    }

    private bool Advance(TimeSpan delta)
    {
        if (_ended) return false;
        if (delta > TimeSpan.Zero) _elapsed += delta.TotalSeconds;
        if (_elapsed >= _duration || !_scene.IsMotionEnabled || !_scene.IsConnectedTarget(_target)) { End(); return false; }
        Place();
        return true;
    }

    private void End()
    {
        if (_ended) return;
        _ended = true;
        _running?.Remove(this);
        _scene.ConnectedFlights.Remove(this);
        var frames = _frames; _frames = null; frames?.Dispose();
        try { if (!_scene.IsDisposed) _scene.Children.Remove(this); }
        finally { Refresh(); Dispose(); }
    }

    private void Refresh()
    {
        if (!_target.IsDisposed) _target.InvalidateVisual();
        foreach (var other in _others) if (!other.IsDisposed) other.InvalidateVisual();
    }

    protected override void OnDispose() { End(); base.OnDispose(); }

    private double Progress => _duration <= 0 ? 1 : Math.Min(1, _elapsed / _duration);

    private static Rect Between(Rect a, Rect b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t,
        Math.Max(0, a.Width + (b.Width - a.Width) * t), Math.Max(0, a.Height + (b.Height - a.Height) * t));

    // The target can scroll or change its size on the way.
    private (Rect Picture, Point Shift) Now()
    {
        var to = _scene.ConnectedBounds(_target); var t = _easing.Ease(Progress);
        return (Between(_from, to, t), new Point((_from.X - to.X) * (1 - t), (_from.Y - to.Y) * (1 - t)));
    }

    private void Place()
    {
        var (area, shift) = Now();
        foreach (var other in _others)
            if (_scene.IsConnectedTarget(other)) area = Union(area, _scene.ConnectedBounds(other).Offset(shift.X, shift.Y));
        // Whole units with a margin keep antialiased edges inside.
        var left = Math.Floor(area.X) - 1; var top = Math.Floor(area.Y) - 1;
        Arrange(new Rect(left, top, Math.Ceiling(area.Right) + 1 - left, Math.Ceiling(area.Bottom) + 1 - top));
        InvalidateVisual();
    }

    private static Rect Union(Rect a, Rect b)
    {
        var x = Math.Min(a.X, b.X); var y = Math.Min(a.Y, b.Y);
        return new(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
    }

    protected override void OnDraw(IDrawingContext context)
    {
        if (_ended) return;
        var (picture, shift) = Now(); var progress = Progress;
        picture = picture.Offset(-LayoutRect.X, -LayoutRect.Y);
        if (picture.Width <= 0 || picture.Height <= 0) return;
        // Together they never let the background through: one is complete before the other starts to fade.
        var images = _image is null ? null : context as IImageDrawingContext;
        PaintLive(context, _target, picture, images is null ? 1 : Math.Min(1, progress * 2));
        var left = Math.Min(1, (1 - progress) * 2);
        if (left > 0 && images is not null)
            using (Fade(context, left, picture)) images.DrawImage(_image!, new Rect(0, 0, _image!.PixelWidth, _image.PixelHeight), picture);
        foreach (var other in _others)
            if (_scene.IsConnectedTarget(other))
                PaintLive(context, other, _scene.ConnectedBounds(other).Offset(shift.X - LayoutRect.X, shift.Y - LayoutRect.Y), progress);
    }

    private void PaintLive(IDrawingContext context, DrawingElement element, Rect to, double opacity)
    {
        var size = element.LayoutRect;
        if (opacity <= 0 || size.Width <= 0 || size.Height <= 0 || to.Width <= 0 || to.Height <= 0) return;
        using var fade = Fade(context, opacity, to);
        using var state = context.Save();
        context.ConcatTransform(new DrawingTransform(to.Width / size.Width, 0, 0, to.Height / size.Height, to.X, to.Y));
        _scene.PaintConnected(context, element);
    }

    private static IDrawingState? Fade(IDrawingContext context, double opacity, Rect bounds) => opacity >= 1 ? null :
        context is IBoundedOpacityLayerDrawingContext bounded ? bounded.PushOpacity(opacity, bounds) :
        (context as IOpacityLayerDrawingContext)?.PushOpacity(opacity);
}
