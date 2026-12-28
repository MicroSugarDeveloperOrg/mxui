using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Passive, themeable text selection lens in the source's drawing scene.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_MagnifierPresenter", typeof(IDrawingTextMagnifierPresenter), DrawingTemplatePartRequirement.Required)]
public class DrawingTextMagnifier : DrawingPopup, IDrawingViewportPopupPresentation
{
    public static readonly BindableProperty<DrawingTextMagnifier, double> ZoomFactorProperty =
        BindableProperty<DrawingTextMagnifier, double>.Create(nameof(ZoomFactor), 1.8d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextMagnifier, double> ContactGapProperty =
        BindableProperty<DrawingTextMagnifier, double>.Create(nameof(ContactGap), 20d,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsArrange);
    public double ZoomFactor { get => GetValue(ZoomFactorProperty); set => SetValue(ZoomFactorProperty, value); }
    public double ContactGap { get => GetValue(ContactGapProperty); set => SetValue(ContactGapProperty, value); }
    private IDrawingTextMagnifierSource? _source;
    private Point _sample, _contact;
    private DrawingPresenterAttachment? _presentation;
    bool IDrawingViewportPopupPresentation.IsModal => false;
    Brush? IDrawingViewportPopupPresentation.MaskBrush => null;
    string? IDrawingViewportPopupPresentation.StackGroup => null;
    double IDrawingViewportPopupPresentation.StackGap => 0;
    public DrawingTextMagnifier() { IsHitTestVisible = false; IsLightDismissEnabled = false; MatchTargetWidth = false; }
    public bool Show(IDrawingTextMagnifierSource source, Point samplePoint, Point contactPoint)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTextMagnifier));
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (!DrawingRangeBase.Finite(samplePoint.X) || !DrawingRangeBase.Finite(samplePoint.Y) ||
            !DrawingRangeBase.Finite(contactPoint.X) || !DrawingRangeBase.Finite(contactPoint.Y)) throw new ArgumentOutOfRangeException(nameof(samplePoint));
        if (source.IsDisposed || !source.IsVisible || !source.IsInputEnabled || DrawingTree.GetVisualRoot(source) is not IDrawingPopupHost) return false;
        var changed = !ReferenceEquals(_source, source) || !_sample.Equals(samplePoint) || !_contact.Equals(contactPoint);
        _source = source; _sample = samplePoint; _contact = contactPoint;
        PlacementTarget = source; IsOpen = true;
        if (changed) { InvalidateArrange(); InvalidateVisual(); }
        return MountedHost is not null;
    }
    Rect IDrawingViewportPopupPresentation.PlaceInViewport(Size viewport, double stackOffset)
    {
        var desired = MeasureForPlacement(viewport.Width, Math.Min(viewport.Height, MaxPopupHeight));
        var width = Math.Min(viewport.Width, desired.Width); var height = Math.Min(viewport.Height, desired.Height);
        var matrix = DrawingTransform.Identity;
        for (var node = PlacementTarget; node is not null && !ReferenceEquals(node, MountedHost); node = node.VisualParent)
            matrix = DrawingTransform.Translation(node.LayoutRect.X, node.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(node)).Concat(matrix);
        var contact = matrix.TransformPoint(_contact);
        var y = contact.Y - height - ContactGap;
        if (y < 0) y = contact.Y + ContactGap;
        return new Rect(Math.Max(0, Math.Min(contact.X - width / 2, viewport.Width - width)),
            Math.Max(0, Math.Min(y, viewport.Height - height)), width, height);
    }
    public override bool DismissFromKey(KeyEventArgs args) => false;
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<IDrawingTextMagnifierPresenter>("PART_MagnifierPresenter") is { } presenter)
        {
            var context = new Presentation(this);
            _presentation = DrawingPresenterAttachment.Attach(this, presenter, context.Dispose, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var presentation = _presentation; _presentation = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(presentation);
        cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch(); _source = null;
        cleanup.Dispose(_presentation); _presentation = null;
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
    private sealed class Presentation(DrawingTextMagnifier owner) : IDrawingTextMagnifierPresentationContext, IDisposable
    {
        private DrawingTextMagnifier? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        public bool TryDraw(IDrawingContext context, IDrawingElement presenter, Rect viewport, out Rect caretBounds)
        {
            caretBounds = Rect.Zero;
            return _owner is { IsOpen: true, IsDisposed: false, _source: { IsDisposed: false } source } current &&
                source.TryDrawMagnifiedText(context, presenter, viewport, current._sample, current.ZoomFactor, out caretBounds);
        }
        public void Dispose() => _owner = null;
    }
}
