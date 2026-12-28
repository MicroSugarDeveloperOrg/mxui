namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Prepared document window and analytic free inertia. A compositor stops its clock
/// at the first unprepared boundary; it must never reveal unrealized pixels or predicted input.</summary>
public sealed class IndependentScrollAnimation
{
    public Point From { get; }
    public Point Velocity { get; }
    public Point Maximum { get; }
    public Rect Window { get; }
    public Size Viewport { get; }
    public double Friction { get; }
    private readonly double _blockedAt;
    public IndependentScrollAnimation(Point from, Point velocity, Point maximum, Rect window, Size viewport, double friction = 8)
    {
        if (!Finite(from.X) || !Finite(from.Y) || !Finite(velocity.X) || !Finite(velocity.Y) || !Finite(maximum.X) || !Finite(maximum.Y) ||
            !Finite(window.X) || !Finite(window.Y) || !Finite(window.Right) || !Finite(window.Bottom) || !Finite(viewport.Width) || !Finite(viewport.Height) ||
            !(friction > 0 && friction <= 1000) || viewport.Width <= 0 || viewport.Height <= 0 || maximum.X < 0 || maximum.Y < 0 ||
            from.X < 0 || from.Y < 0 || from.X > maximum.X || from.Y > maximum.Y || window.X < 0 || window.Y < 0 ||
            window.Width < viewport.Width || window.Height < viewport.Height || from.X < window.X || from.Y < window.Y ||
            from.X > window.Right - viewport.Width || from.Y > window.Bottom - viewport.Height)
            throw new ArgumentOutOfRangeException(nameof(window));
        From = from; Velocity = velocity; Maximum = maximum; Window = window; Viewport = viewport; Friction = friction;
        _blockedAt = Math.Min(Boundary(from.X, velocity.X, maximum.X, window.X, window.Right - viewport.Width),
            Boundary(from.Y, velocity.Y, maximum.Y, window.Y, window.Bottom - viewport.Height));
    }
    private static bool Finite(double value) => !double.IsNaN(value) && Math.Abs(value) <= 1e9;
    private double Lifetime(double velocity) => Math.Abs(velocity) < 5 ? 0 : Math.Log(Math.Abs(velocity) / 5) / Friction;
    private double Boundary(double from, double velocity, double maximum, double minimumPrepared, double maximumPrepared)
    {
        var edge = velocity >= 0 ? Math.Min(maximum, maximumPrepared) : minimumPrepared;
        if (velocity < 0 && edge == 0 || velocity >= 0 && edge == maximum || Math.Abs(velocity) < 5) return double.PositiveInfinity;
        var decay = 1 - Friction * (edge - from) / velocity;
        if (decay > 1 || decay <= 0) return double.PositiveInfinity;
        var time = -Math.Log(decay) / Friction;
        return time < Lifetime(velocity) ? time : double.PositiveInfinity;
    }
    public IndependentScrollSample Sample(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        var blocked = elapsed.TotalSeconds >= _blockedAt;
        var seconds = Math.Min(elapsed.TotalSeconds, _blockedAt);
        (double Position, double Velocity, bool Done) Axis(double from, double velocity, double maximum)
        {
            var lifetime = Lifetime(velocity); var time = Math.Min(seconds, lifetime);
            var decay = Math.Exp(-Friction * time); var next = from + velocity * (1 - decay) / Friction;
            var value = Math.Max(0, Math.Min(maximum, next)); var done = seconds >= lifetime || value != next;
            return (value, done ? 0 : velocity * decay, done);
        }
        var x = Axis(From.X, Velocity.X, Maximum.X); var y = Axis(From.Y, Velocity.Y, Maximum.Y);
        return new(new(Math.Max(Window.X, Math.Min(Window.Right - Viewport.Width, x.Position)), Math.Max(Window.Y, Math.Min(Window.Bottom - Viewport.Height, y.Position))),
            new(x.Velocity, y.Velocity), blocked, !blocked && x.Done && y.Done);
    }
}

public readonly struct IndependentScrollSample(Point offset, Point velocity, bool needsContent, bool completed)
{
    public Point Offset { get; } = offset;
    public Point Velocity { get; } = velocity;
    public bool NeedsContent { get; } = needsContent;
    public bool IsCompleted { get; } = completed;
}

public readonly struct IndependentScrollPresentation(long frame, long generation, long windowVersion, Rect window, IndependentScrollSample sample, long contentVersion = 0)
{
    public long Frame { get; } = frame;
    public long Generation { get; } = generation;
    public long WindowVersion { get; } = windowVersion;
    public Rect Window { get; } = window;
    public IndependentScrollSample Sample { get; } = sample;
    public long ContentVersion { get; } = contentVersion;
}

/// <summary>Independent free inertia with atomic prepared-window handoff. Snap springs retain
/// their existing shared driver unless the renderer separately declares that exact contract.</summary>
public interface IRenderSurfaceIndependentScrollFeature : IRenderSurfaceFeature
{
    IIndependentScrollAnimation StartScroll(IIndependentCompositionLayer layer, IndependentScrollAnimation request, IReadOnlyList<IndependentScrollVisibility>? visibility = null);
}
public sealed class IndependentScrollVisibility(IIndependentCompositionLayer layer, double opacity)
{
    public IIndependentCompositionLayer Layer { get; } = layer ?? throw new ArgumentNullException(nameof(layer));
    public double Opacity { get; } = opacity >= 0 && opacity <= 1 ? opacity : throw new ArgumentOutOfRangeException(nameof(opacity));
}
public interface IIndependentScrollAnimation : IDisposable
{
    bool IsDisposed { get; }
    bool TryGetPresentation(out IndependentScrollPresentation presentation);
    /// <summary>Prepare all pixels first, then replace pixels, origin, velocity and version
    /// in one submission. Failed preparation retains the complete old window and clock.</summary>
    void UpdateWindow(IndependentScrollAnimation request, Action<IDrawingContext> painter);
}

// One RGBA copy per layer. The backend accounts for staging, in-flight and native storage.
internal interface IIndependentScrollBudget
{
    bool FitsWindow(long windowBytes, long otherLayerBytes, bool replacing);
}
