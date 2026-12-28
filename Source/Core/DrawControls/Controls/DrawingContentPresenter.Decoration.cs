using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard ContentPresenter / Border BoxShadow and BackgroundSizing. DrawingBorder (via DrawingDecorator) inherits this
// single implementation, so a template can decorate content without an extra Border.
public partial class DrawingContentPresenter
{
    public static readonly BindableProperty<DrawingContentPresenter, DrawingBoxShadowCollection> BoxShadowProperty =
        BindableProperty<DrawingContentPresenter, DrawingBoxShadowCollection>.Create(nameof(BoxShadow), DrawingBoxShadowCollection.Empty,
            validateValue: static (_, value) => value is not null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingContentPresenter, BackgroundSizing> BackgroundSizingProperty =
        BindableProperty<DrawingContentPresenter, BackgroundSizing>.Create(nameof(BackgroundSizing), BackgroundSizing.OuterBorderEdge,
            validateValue: static (_, value) => value is BackgroundSizing.InnerBorderEdge or BackgroundSizing.OuterBorderEdge or BackgroundSizing.CenterBorder,
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Box decoration independent of child alpha. Outer shadows obey ancestor/self clipping;
    /// use ClipToBounds=false to allow outward ink. Inset shadows paint inside the padding edge,
    /// above the background and below the border and content.</summary>
    public DrawingBoxShadowCollection BoxShadow { get => AreEffectsEnabled ? GetValue(BoxShadowProperty) : DrawingBoxShadowCollection.Empty; set => SetValue(BoxShadowProperty, value); }
    /// <summary>How far the background extends under the border (default OuterBorderEdge, as before).</summary>
    public BackgroundSizing BackgroundSizing { get => GetValue(BackgroundSizingProperty); set => SetValue(BackgroundSizingProperty, value); }
    private protected override Thickness BackgroundInset => BackgroundSizing switch
    {
        BackgroundSizing.InnerBorderEdge => BorderThickness,
        BackgroundSizing.CenterBorder => BorderThickness.Scale(0.5),
        _ => Thickness.Zero,
    };
    private DrawingBoxShadowRasterCache? _boxShadowCache;
    private double ShadowScale => Math.Max((VisualRoot as DrawingScene)?.SurfaceInfo?.ScaleX ?? 1, (VisualRoot as DrawingScene)?.SurfaceInfo?.ScaleY ?? 1);
    /// <summary>Whether this painter declares its box-shadow extent as its own ink bounds.</summary>
    private protected virtual bool DeclaresShadowInk => BoxShadow.Count != 0;
    protected override Rect? DefaultLocalInkBounds => DeclaresShadowInk
        ? DrawingBoxShadowRasterCache.GetInkBounds(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), BoxShadow, ShadowScale)
        : base.DefaultLocalInkBounds;
    protected override void DrawBackground(IDrawingContext context)
    {
        if (BoxShadow.Count == 0) { base.DrawBackground(context); return; }
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        if (bounds.IsEmpty) return;
        var scene = VisualRoot as DrawingScene;
        var scale = ShadowScale;
        var color = Foreground is { } ink ? DrawingTextBrush.SolidColor(ink) : Colors.Black;
        var cache = _boxShadowCache ??= new DrawingBoxShadowRasterCache();
        var budget = scene?.LayerBudgetBytes ?? 64L * 1024 * 1024;
        cache.Draw(context, bounds, EffectiveChromeCornerRadius, BorderThickness, BoxShadow, color, scale, budget, inset: false, scene?.BoxShadowCache);
        DrawBackgroundFill(context);
        cache.Draw(context, bounds, EffectiveChromeCornerRadius, BorderThickness, BoxShadow, color, scale, budget, inset: true, scene?.BoxShadowCache);
        DrawBorder(context);
    }
    protected override void OnReleaseDrawingResources() { _boxShadowCache = null; base.OnReleaseDrawingResources(); }
}
