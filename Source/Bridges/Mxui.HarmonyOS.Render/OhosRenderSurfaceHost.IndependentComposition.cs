using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

// Software drawing only, as on the other platforms. Anything missing here leaves the shared UI-thread path in use.
public sealed partial class OhosRenderSurfaceHost : IDeferredCompositionSurface
{
    private bool _independentEnabled;
    private OhosCompositionLayer? _independentLayer;
    private GpuIndependentCompositionFeature? _independent, _independentStopping;
    private IRenderSurfaceIndependentCompositionFeature? _independentDiagnostics;
    private long _independentFailed = -1;

    internal Func<nint, IGpuCompositionPresenter> CreateIndependentPresenter { get; set; } =
        static window => new OpenGlesCompositionPresenter(new OhosCompositionLayer.Lease(window));
    internal Action<Action>? PostIndependent { get; set; }
    internal OhosCompositionLayer? IndependentLayer => _independentLayer;

    /// <summary>The first request creates the layer, and the system opens its window later. An animation that asks in the
    /// meantime waits for <see cref="StateChanged"/> instead of being refused.</summary>
    internal bool IsIndependentPending => !_disposed && _independentLayer is not null &&
        _independentFailed != Info.Generation && _independent is null or { IsReady: false, RenderError: null };
    bool IDeferredCompositionSurface.IsCompositionPending => IsIndependentPending;

    private static bool IsIndependentFeature<TFeature>() =>
        typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) ||
        typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionDiagnosticsFeature) ||
        typeof(TFeature) == typeof(IRenderSurfaceIndependentSpringFeature) ||
        typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionTreeFeature) ||
        typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionContentFeature) ||
        typeof(TFeature) == typeof(IRenderSurfacePresentationObserverFeature) ||
        typeof(TFeature) == typeof(IRenderSurfaceIndependentScrollFeature) ||
        typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionActivationFeature) ||
        typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature);

    private TFeature? GetIndependentFeature<TFeature>() where TFeature : class
    {
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature))
            return _disposed ? null : PresentedTextInputFeature.ForHost(this) as TFeature;
        var feature = GetIndependent();
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionDiagnosticsFeature))
            return (feature ?? _independentDiagnostics) as TFeature;
        return feature is { IsReady: true } ? feature as TFeature : null;
    }

    private GpuIndependentCompositionFeature? GetIndependent()
    {
        if (_disposed || _software is not { } software || _root is not { } root || !IsAvailable || !IsVisible) return null;
        if (_independent is { RenderError: not null })
        {
            StopIndependent();
            _independentFailed = Info.Generation;
        }
        if (_independent is not null) return _independent;
        if (_independentFailed == Info.Generation) return null;
        _independentLayer ??= new OhosCompositionLayer(root, IndependentWindowChanged);
        // A window accepts one EGL surface at a time.
        if (_independentLayer.Window is 0 || _independentStopping is { IsWorkerStopped: false }) return null;
        _independentStopping = null;
        nint window = _independentLayer.Window;
        try
        {
            _independentDiagnostics = _independent = new(this, "HarmonyOS EGL/GLES / dedicated GPU thread",
                () => CreateIndependentPresenter(window), software.Paint, PostIndependent ?? _dispatcher.Invoke, () => StateChanged?.Invoke(this, EventArgs.Empty));
        }
        // The surface is larger than the feature's budget.
        catch (InvalidOperationException) { _independentFailed = Info.Generation; }
        return _independent;
    }

    private void IndependentWindowChanged()
    {
        if (_disposed) return;
        StopIndependent();
        _independentFailed = -1;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void StopIndependent()
    {
        if (_independent is not { } feature) return;
        _independent = null;
        _independentStopping = feature;
        feature.Dispose();
    }

    private void ReleaseIndependent()
    {
        StopIndependent();
        _independentStopping = null;
        _independentDiagnostics = null;
        _independentLayer?.Dispose();
        _independentLayer = null;
    }
}
