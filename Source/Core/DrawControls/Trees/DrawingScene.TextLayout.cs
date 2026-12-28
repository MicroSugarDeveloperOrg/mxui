using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private IDrawingContext? _textContext;
    private DrawingContextTextProvider? _textContextProvider;
    private SurfaceText? _surfaceText;
    private IDrawingSnapshotFeature? _detachedTextBackend;
    private double _detachedTextScale = 1;
    private DetachedText? _detachedText;
    private bool _renderingToImage;

    /// <summary>Text layout on the UI thread at any time: while the scene is idle, in animation-frame callbacks, during
    /// measure and arrange, and in OnDraw. While an element is painting, the layouts belong to the current drawing context
    /// and can be drawn in it. An unmounted scene uses the backend given to <see cref="SetDetachedTextBackend"/>.</summary>
    /// <remarks>The provider is borrowed: request it for each use instead of keeping it across frames. Cache layouts only
    /// while <see cref="TextLayout.IsCurrent"/> is true.</remarks>
    /// <returns>False when no backend can shape text now, for example before the window has a surface.</returns>
    public bool TryGetTextLayoutProvider(out ITextLayoutProvider? provider)
    {
        provider = IsDisposed ? null
            : _textContext is { } context ? ContextText(context)
            : _activeSceneRenderer is { IsPainting: true } ? null
            : TextLayoutFeature is { } feature ? SurfaceProvider(feature)
            : _rendererAttached ? null : DetachedProvider();
        return provider is not null;
    }

    /// <summary>Selects the backend that lays out text while this scene is not mounted, at the given scale.
    /// <see cref="RenderToImage"/> selects the backend and scale it used. The scene keeps a reference to the backend but
    /// does not own it. A mounted scene uses its window's backend. Pass null to stop using a detached backend.</summary>
    /// <remarks>Detached layouts are for measurement and queries. The next capture or mount makes them obsolete, so
    /// <see cref="TextLayout.IsCurrent"/> becomes false and drawing code creates its layout again. A backend that cannot
    /// shape text without capturing leaves <see cref="TryGetTextLayoutProvider"/> returning false.</remarks>
    public void SetDetachedTextBackend(IDrawingSnapshotFeature? backend, double pixelScale = 1)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScene));
        if (!(pixelScale > 0) || double.IsInfinity(pixelScale)) throw new ArgumentOutOfRangeException(nameof(pixelScale));
        if (ReferenceEquals(backend, _detachedTextBackend) && pixelScale == _detachedTextScale) return;
        RetireDetachedText();
        _detachedTextBackend = backend;
        _detachedTextScale = pixelScale;
    }

    // The live surface's text service. Unlike TextLayoutOutsideFrame it also serves frame callbacks and layout.
    private IRenderSurfaceTextLayoutFeature? TextLayoutFeature => _activeSceneRenderer?.TextLayoutFeature ?? _preShowTextLayout;

    private ITextLayoutProvider? ContextText(IDrawingContext context)
        => _textContextProvider ??= context is ITextLayoutContext text ? new DrawingContextTextProvider(text) : null;

    private ITextLayoutProvider? SurfaceProvider(IRenderSurfaceTextLayoutFeature feature)
    {
        if (feature is ITextLayoutProvider provider) return provider;
        if (feature is not IDetachedLayoutSource || feature is not IRenderSurface surface) return null;
        if (_surfaceText is { } cached && ReferenceEquals(cached.Feature, feature) && cached.Scope.IsCurrent) return cached.Provider;
        var scope = new TextLayoutScope(surface.Info,
            () => ReferenceEquals(_activeSceneRenderer?.SurfaceTextFeature ?? _preShowTextLayout, feature) ? surface.Info : null);
        var created = new DetachedTextProvider(feature.CreateTextLayout, scope,
            feature as IFontCoverage ?? (feature as IFontCoverageSource)?.FontCoverage);
        _surfaceText = new(feature, scope, created);
        return created;
    }

    private ITextLayoutProvider? DetachedProvider() => DetachedTextState()?.Provider;

    // Unmounted text blocks query their glyph geometry through this service.
    internal IRenderSurfaceTextLayoutFeature? DetachedTextFeature => IsDisposed || _rendererAttached ? null : DetachedTextState();

    private DetachedText? DetachedTextState()
    {
        if (_renderingToImage) return null;
        if (_detachedText is { } current) return current;
        if (_detachedTextBackend is not IDrawingSnapshotTextSource source ||
            !source.TryGetTextLayoutProvider(_detachedTextScale, out var native) || native is null) return null;
        var scope = new TextLayoutScope(new RenderSurfaceInfo(Size.Zero, 0, 0, _detachedTextScale, 0));
        return _detachedText = new(scope, new DetachedTextProvider(native.CreateTextLayout, scope, native.GetFontCoverage()));
    }

    // Captures and mounted surfaces never accept a detached layout. Controls must shape again for them.
    private void RetireDetachedText()
    {
        if (_detachedText is not { } text) return;
        _detachedText = null;
        text.Scope.Retire();
        ReleaseSurfaceDrawingResources(densityOnly: false);
    }

    private TextContextScope EnterTextContext(IDrawingContext context)
    {
        if (ReferenceEquals(context, _textContext)) return default;
        var scope = new TextContextScope(this, _textContext, _textContextProvider);
        _textContext = context;
        _textContextProvider = null;
        return scope;
    }

    private readonly struct TextContextScope(DrawingScene scene, IDrawingContext? context, DrawingContextTextProvider? provider) : IDisposable
    {
        private readonly DrawingScene? _scene = scene;
        public void Dispose()
        {
            if (_scene is null) return;
            _scene._textContextProvider?.Close();
            _scene._textContext = context;
            _scene._textContextProvider = provider;
        }
    }

    private sealed class SurfaceText(IRenderSurfaceTextLayoutFeature feature, TextLayoutScope scope, ITextLayoutProvider provider)
    {
        internal IRenderSurfaceTextLayoutFeature Feature => feature;
        internal TextLayoutScope Scope => scope;
        internal ITextLayoutProvider Provider => provider;
    }

    private sealed class DetachedText(TextLayoutScope scope, ITextLayoutProvider provider) : IRenderSurfaceTextLayoutFeature
    {
        internal TextLayoutScope Scope => scope;
        internal ITextLayoutProvider Provider => provider;
        public TextLayout? CreateTextLayout(TextLayoutRequest request) => provider.CreateTextLayout(request);
    }
}
