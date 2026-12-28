namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingPostLayoutHost
{
    /// <summary>Paint order of the scene's adorner layer: above content and overlay content, below the popup layer.</summary>
    internal const int AdornerLayerZIndex = int.MaxValue - 1;
    private DrawingPostLayoutHost? _postLayout;
    private DrawingAdornerLayer? _adornerLayer;
    IDisposable IDrawingPostLayoutHost.RegisterPostLayout(IDrawingElement owner, Action refresh)
        => (_postLayout ??= new(this)).Register(owner, refresh);
    private void RefreshAdorners() => _postLayout?.Refresh();
    internal DrawingAdornerLayer? ExistingAdornerLayer => _adornerLayer is { IsDisposed: false } layer ? layer : null;
    /// <summary>The scene-wide adorner layer for elements outside any DrawingAdornerDecorator; created on first use, so
    /// scenes without such adorners pay nothing.</summary>
    internal DrawingAdornerLayer? GetOrCreateAdornerLayer()
    {
        if (IsDisposed) return null;
        if (ExistingAdornerLayer is { } existing) return existing;
        var layer = new DrawingAdornerLayer { ZIndex = AdornerLayerZIndex };
        Children.Add(layer);
        _adornerLayer = layer;
        InvalidateArrange();
        return layer;
    }

    // At most one control shows keyboard focus, so the scene owns the single focus adorner instance.
    private (DrawingControl Target, IDrawingDataTemplate Template, DrawingAdornerLayer Layer, IDrawingAdorner Adorner)? _focusAdorner;
    /// <summary>Place, replace or withdraw the focus adorner after focus, focus modality or a template changed.</summary>
    internal void SyncFocusAdorner()
    {
        var target = !IsDisposed && FocusVisible && _focused is DrawingControl { IsDisposed: false } focused ? focused : null;
        // Only the control's own template creates the scene layer. DefaultFocusAdorner comes from a layer that exists
        // (a decorator's, or the scene's once created); a style setting it later re-runs this through its callback.
        var layer = target is null ? null : DrawingAdornerLayer.Resolve(target, create: target.FocusAdorner is not null);
        var template = layer is null ? null : target!.FocusAdorner ?? layer.DefaultFocusAdorner;
        if (_focusAdorner is { } current && ReferenceEquals(current.Target, target) && ReferenceEquals(current.Template, template) &&
            ReferenceEquals(current.Layer, layer) && !current.Adorner.IsDisposed) return;
        WithdrawFocusAdorner();
        if (target is null || template is null || layer is null) return;
        var adorner = DrawingAdornerLayer.PlaceOwned(target, template.Create(target.DataContext), layer);
        _focusAdorner = (target, template, layer, adorner);
    }
    private void WithdrawFocusAdorner()
    {
        if (_focusAdorner is not { } current) return;
        _focusAdorner = null;
        DrawingAdornerLayer.ReleaseOwned(current.Target, current.Adorner, current.Layer);
    }
}
