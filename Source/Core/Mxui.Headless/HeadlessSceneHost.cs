using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Headless;

/// <summary>Mounts a caller-owned scene on the calling thread with deterministic frame times.</summary>
/// <remarks>Construction calls OnLoaded and OnGotFocus on the scene. Host focus alone does
/// not select a text input. Focus the intended editor before calling <see cref="KeyTextInput"/>.
/// Disposal sends focus loss. The caller retains ownership of the scene.</remarks>
public sealed partial class HeadlessSceneHost : IDisposable
{
    private readonly SceneSurface _surface;
    private readonly IRenderSurfaceRenderer _renderer;
    private readonly Func<long> _timestamp;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private long _number;
    private bool _disposed;
    private static readonly TimeSpan Step = TimeSpan.FromTicks((TimeSpan.TicksPerSecond + 30) / 60);

    public DrawingScene Scene { get; }
    public TimeSpan Time { get; private set; }
    public bool HasPendingFrame { get; private set; }
    public Rect? LastDamage => _surface.Damage;
    public Size Size { get => _surface.Info.LogicalSize; set => Resize(value, Scale); }
    public double Scale { get => _surface.Info.ScaleX; set => Resize(Size, value); }

    public HeadlessSceneHost(DrawingScene scene, Size size, double scale = 1)
    {
        Scene = scene ?? throw new ArgumentNullException(nameof(scene));
        if (scene.IsDisposed) throw new ObjectDisposedException(nameof(scene));
        if (scene.IsPresentationLoaded) throw new InvalidOperationException("Unload the scene before mounting it.");
        _surface = new SceneSurface(new DrawingSnapshotOptions(size, scale, scale).SurfaceInfo);
        _renderer = scene.CreateRenderer();
        // Reserve timestamp zero for gesture and tooltip state that has never started.
        _timestamp = () => Stopwatch.Frequency + (long)(Time.TotalSeconds * Stopwatch.Frequency);
        using var clock = Enter();
        _renderer.Attach(_surface);
        if (scene.CompositionDispatcher is null)
        {
            // Animations complete in the frame that ends them, on the mounting thread. The scene would post completions to
            // its application or to the context of this thread, and a test runner's context may run them on a worker.
            scene.Animations.CompletionDispatcher = null;
            if (scene.Compositor is { } compositor) compositor.CompletionDispatcher = null;
        }
        try
        {
            scene.Invalidated += Request;
            scene.OnLoaded();
            scene.OnGotFocus(EventArgs.Empty);
            Resize(size, scale);
        }
        catch { Dispose(); throw; }
    }

    private MxuiApplication.ClockScope Enter()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(HeadlessSceneHost));
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use the mounting thread.");
        return new MxuiApplication.ClockScope(_timestamp);
    }

    private void Request(object? sender, EventArgs args) => HasPendingFrame = true;

    private void Resize(Size size, double scale)
    {
        using var clock = Enter();
        _surface.Info = new DrawingSnapshotOptions(size, scale, scale).SurfaceInfo;
        _renderer.Resize(_surface.Info);
        foreach (var root in Scene.Children.ToArray())
        {
            root.Measure(size.Width, size.Height);
            root.Arrange(new Rect(size));
        }
        Scene.InvalidateVisual();
        Render(TimeSpan.Zero);
    }

    private void Render(TimeSpan delta)
    {
        HasPendingFrame = false;
        Time += delta;
        _surface.Damage = default(Rect);
        var damage = Scene.HasPendingDamage ? Scene.PendingDamage : default(Rect);
        _renderer.Render(new RenderFrame(++_number, Time, delta, damage) { AllowsSkippingPaint = true });
    }

    public void RunFrame() => Advance(Step);

    public void Advance(TimeSpan duration)
    {
        using var clock = Enter();
        if (duration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        var end = Time + duration;
        while (Time < end) Render(end - Time < Step ? end - Time : Step);
    }

    public DrawingImage CaptureFrame(IDrawingSnapshotFeature backend)
    {
        using var clock = Enter();
        if (backend is null) throw new ArgumentNullException(nameof(backend));
        if (Scene.HasPendingDamage) Render(TimeSpan.Zero);
        return Scene.CaptureToImage(backend, new Rect(Size), Scale, Scale);
    }

    public void Dispose()
    {
        if (_disposed) return;
        using var clock = Enter();
        _disposed = true;
        Scene.Invalidated -= Request;
        try { Scene.OnLostFocus(EventArgs.Empty); }
        finally
        {
            try { _renderer.Detach(); }
            finally { Scene.OnUnloaded(); }
        }
    }
}
