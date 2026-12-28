using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using System.Windows.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingImageView
{
    /// <summary>Application generation state, independent of network decode state.</summary>
    public static readonly BindableProperty<DrawingImageView, bool> IsGeneratingProperty = BindableProperty<DrawingImageView, bool>.Create(nameof(IsGenerating), false,
        propertyChanged: static (c, _, value) => { if (value) c.ClosePreview(); c._openPreview?.RaiseCanExecuteChanged(); }, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsGenerating { get => GetValue(IsGeneratingProperty); set => SetValue(IsGeneratingProperty, value); }
    /// <summary>Progress supplied by the application or its loader; null means unknown.</summary>
    public static readonly BindableProperty<DrawingImageView, double?> LoadingProgressProperty = BindableProperty<DrawingImageView, double?>.Create(nameof(LoadingProgress), null,
        validateValue: static (_, v) => v is null || !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) && v >= 0 && v <= 100, options: BindablePropertyOptions.AffectsRender);
    public double? LoadingProgress { get => GetValue(LoadingProgressProperty); set => SetValue(LoadingProgressProperty, value); }
    public static readonly BindableProperty<DrawingImageView, ImageSource?> FallbackSourceProperty = BindableProperty<DrawingImageView, ImageSource?>.Create(nameof(FallbackSource), null,
        propertyChanged: static (c, _, _) => c.ForgetDecodedImage(), options: BindablePropertyOptions.AffectsMeasure);
    public ImageSource? FallbackSource { get => GetValue(FallbackSourceProperty); set => SetValue(FallbackSourceProperty, value); }
    public static readonly BindableProperty<DrawingImageView, bool> IsFaultTolerantProperty = BindableProperty<DrawingImageView, bool>.Create(nameof(IsFaultTolerant), false,
        options: BindablePropertyOptions.AffectsMeasure);
    public bool IsFaultTolerant { get => GetValue(IsFaultTolerantProperty); set => SetValue(IsFaultTolerantProperty, value); }
    private ImageSource? _primaryFailedSource;
    private bool _failureWasHandled;
    private ImageSource? EffectiveSource => _primaryFailedSource == Source && Source is not null && FallbackSource != Source ? FallbackSource ?? Source : Source;
    public bool IsUsingFallback => _decoded is not null && _decodedSource != Source;
    public static readonly BindableProperty<DrawingImageView, object?> PlaceholderProperty = BindableProperty<DrawingImageView, object?>.Create(nameof(Placeholder), null,
        validateValue: static (c, v) => DrawingContentControl.CanAcceptSlot(c, v, c.Placeholder), propertyChanged: static (c, old, v) => c.ChangePlaceholder(old, v));
    public object? Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public static readonly BindableProperty<DrawingImageView, IDrawingDataTemplate?> PlaceholderTemplateProperty = BindableProperty<DrawingImageView, IDrawingDataTemplate?>.Create(nameof(PlaceholderTemplate), null,
        propertyChanged: static (c, _, _) => c._placeholderPresenter?.Synchronize());
    public IDrawingDataTemplate? PlaceholderTemplate { get => GetValue(PlaceholderTemplateProperty); set => SetValue(PlaceholderTemplateProperty, value); }
    private IDrawingImagePlaceholderPresenter? _placeholderPresenter;
    private DrawingPresenterAttachment? _placeholderAttachment;
    private void ChangePlaceholder(object? old, object? value)
    {
        _placeholderPresenter?.Clear();
        if (old is IDrawingElement before) { before.Disposed -= PlaceholderDisposed; LogicalOnlyChildren.Remove(before); }
        if (!IsDisposed && ReferenceEquals(Placeholder, value) && value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += PlaceholderDisposed; }
        _placeholderPresenter?.Synchronize();
    }
    private void PlaceholderDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Placeholder, sender)) Placeholder = null; }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<IDrawingImagePlaceholderPresenter>("PART_PlaceholderPresenter") is { } presenter)
        {
            var context = new PlaceholderContext(this); _placeholderPresenter = presenter;
            _placeholderAttachment = DrawingPresenterAttachment.Attach(this, presenter, () => { context.Dispose(); _placeholderPresenter = null; }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        ClosePreview(); _placeholderAttachment?.Dispose(); _placeholderAttachment = null;
        base.OnTemplateRemoving(e);
    }
    private sealed class PlaceholderContext(DrawingImageView owner) : IDrawingImagePlaceholderContext, IDisposable
    {
        private DrawingImageView? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        public object? Content => IsActive ? _owner!.Placeholder : null;
        public IDrawingDataTemplate? ContentTemplate => IsActive ? _owner!.PlaceholderTemplate : null;
        public void Dispose() => _owner = null;
    }
}

public interface IDrawingImagePlaceholderContext
{ bool IsActive { get; } object? Content { get; } IDrawingDataTemplate? ContentTemplate { get; } }
public interface IDrawingImagePlaceholderPresenter : IDrawingElement
{ IDisposable Attach(IDrawingImagePlaceholderContext context); void Clear(); void Synchronize(); }

public class DrawingImagePlaceholderPresenter : DrawingContentPresenter, IDrawingImagePlaceholderPresenter
{
    private IDrawingImagePlaceholderContext? _context;
    protected override object? PresentationContent => _context?.IsActive == true ? _context.Content : null;
    protected override IDrawingDataTemplate? PresentationTemplate => _context?.IsActive == true ? _context.ContentTemplate : null;
    public IDisposable Attach(IDrawingImagePlaceholderContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingImagePlaceholderPresenter));
        Clear(); _context = context;
        try { Synchronize(); return new Lease(this, context); } catch { _context = null; Clear(); throw; }
    }
    private sealed class Lease(DrawingImagePlaceholderPresenter owner, IDrawingImagePlaceholderContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) { owner._context = null; owner.Clear(); } } }
    public void Clear() => Present(null);
    public void Synchronize() { if (!IsDisposed && _context?.IsActive == true) RefreshPresentation(); }
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}
