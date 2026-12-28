using System.Diagnostics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

internal sealed class ClockScrollFeature(RenderSurfaceInfo info, IndependentCompositionCapabilities capabilities,
    IRenderSurfaceIndependentCompositionActivationFeature? activation)
    : IRenderSurfaceIndependentScrollFeature
{
    internal static ClockScrollFeature? For(DrawingScene scene)
    {
        if (scene.SurfaceInfo is not { } info ||
            scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is not IIndependentCompositionCapabilitiesProvider provider ||
            provider.IndependentCapabilities.Execution == IndependentCompositionExecution.UiThread ||
            (provider.IndependentCapabilities.AnimationFeatures & IndependentCompositionAnimationFeatures.KeyFrames) == 0)
            return null;
        return new(info, provider.IndependentCapabilities, scene.GetRenderFeature<IRenderSurfaceIndependentCompositionActivationFeature>());
    }

    private IndependentCompositionAnimationGroup Group(IndependentScrollAnimation request)
    {
        var x = MotionTracks.Scroll(request, true, info.ScaleX);
        var y = MotionTracks.Scroll(request, false, info.ScaleY);
        if (x == null || y == null || !capabilities.SupportsExact(x) || !capabilities.SupportsExact(y))
            throw new NotSupportedException("The prepared viewport cannot be played within the clock's key frame budget.");
        return new(new[] { x, y }, new[] { new IndependentCompositionBaseline(x.Property, x.From), new IndependentCompositionBaseline(y.Property, y.From) });
    }

    public IIndependentScrollAnimation StartScroll(IIndependentCompositionLayer layer, IndependentScrollAnimation request,
        IReadOnlyList<IndependentScrollVisibility>? visibility = null)
    {
        var group = Group(request);
        if (layer is not IIndependentCompositionGroupLayer target || layer is not IIndependentCompositionPresentationLayer source)
            throw new NotSupportedException("A synchronized layer with presentation feedback is required.");
        if (activation is not null && visibility is { Count: > 0 })
        {
            var values = visibility.Select(value => new IndependentCompositionInitialValue(value.Layer,
                CompositionVisual.OpacityProperty, value.Opacity)).ToArray();
            return new Session(this, target, source, request, activation.StartAnimationGroup(layer, group, values));
        }
        if (visibility != null)
            foreach (var value in visibility) value.Layer.SetValue(CompositionVisual.OpacityProperty, value.Opacity);
        return new Session(this, target, source, request, target.StartAnimationGroup(group));
    }

    private sealed class Session(ClockScrollFeature owner, IIndependentCompositionGroupLayer layer,
        IIndependentCompositionPresentationLayer source, IndependentScrollAnimation request,
        IIndependentCompositionAnimation handle) : IIndependentScrollAnimation
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _version;
        public bool IsDisposed { get; private set; }
        public bool TryGetPresentation(out IndependentScrollPresentation presentation)
        {
            presentation = default;
            if (IsDisposed || !source.TryGetPresentation(out var shown)) return false;
            presentation = new(shown.Frame, shown.Generation, _version, request.Window, request.Sample(_clock.Elapsed), shown.ContentVersion);
            return true;
        }

        public void UpdateWindow(IndependentScrollAnimation next, Action<IDrawingContext> painter)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Session));
            var group = owner.Group(next);
            // The old window at its first offset must not appear between two commits.
            layer.InOneCommit(() =>
            {
                handle.Dispose();
                layer.Update(new Rect(0, 0, next.Window.Width, next.Window.Height), painter);
                handle = layer.StartAnimationGroup(group);
            });
            request = next;
            _version++;
            _clock.Restart();
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            handle.Dispose();
        }
    }
}
