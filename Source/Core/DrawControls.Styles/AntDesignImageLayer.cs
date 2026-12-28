using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Non-intrusive placeholder/error/hover layers over the existing image painter.</summary>
public sealed class AntDesignImageLayer : DrawingPanel
{
    private DrawingImageView? _owner;
    private readonly object _appearance = new();
    private bool _unloaded;
    private readonly List<IDisposable> _input = new();
    public AntDesignImageLayer()
    { Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); }; }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingImageView;
        if (!ReferenceEquals(owner, _owner))
        {
            Disconnect(); _owner = owner;
            if (owner is not null)
            {
                owner.PropertyChanged += Changed; owner.StyleChanged += StateChanged;
                foreach (var routed in new[] { DrawingInputRoutedEvents.PointerEntered, DrawingInputRoutedEvents.PointerExited, DrawingInputRoutedEvents.PointerMoved })
                    _input.Add(DrawingTree.AddHandler(owner, routed, (_, _) => Update(), handledEventsToo: true));
            }
        }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(DrawingImageView.LoadState) or nameof(DrawingImageView.Source) or nameof(DrawingImageView.IsGenerating) or "ImageShowProgress" or nameof(DrawingImageView.IsPreviewEnabled) or nameof(DrawingImageView.Placeholder) or nameof(DrawingImageView.PlaceholderTemplate)) Update(); }
    private void StateChanged(object? sender, EventArgs e) => Update();
    private void Update()
    {
        if (IsDisposed || _owner is not { IsDisposed: false } owner || Children.Count != 5) return;
        var loading = owner.IsGenerating || owner.Source is not null && owner.LoadState is DrawingImageLoadState.Loading or DrawingImageLoadState.Empty;
        var progress = loading && ImageAssist.GetShowProgress(owner);
        var custom = owner.Placeholder is not null || owner.PlaceholderTemplate is not null;
        Set((DrawingElement)Children[0], IsVisibleProperty, loading && !custom && !progress);
        Set((DrawingElement)Children[1], IsVisibleProperty, loading && custom);
        Set((DrawingElement)Children[2], IsVisibleProperty, !owner.IsGenerating && owner.Source is not null && owner.LoadState == DrawingImageLoadState.Failed);
        Set((DrawingElement)Children[3], IsVisibleProperty, !owner.IsGenerating && owner.IsPreviewEnabled && owner.LoadState == DrawingImageLoadState.Ready);
        Set((DrawingElement)Children[4], IsVisibleProperty, progress);
        Set((DrawingElement)Children[3], OpacityProperty, (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true || owner.IsFocused ? 1d : 0d);
    }
    private void Set<T>(DrawingElement target, BindableProperty property, T value)
    { if (!target.IsDisposed && !Equals(target.GetValue(property), value)) target.SetValueFromProvider(property, value, BindableValuePriority.StyleTrigger, _appearance); }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); foreach (var child in Children) if (child.IsVisible) child.Measure(constraint.Width, constraint.Height);
        return _owner is { } owner && (owner.IsGenerating || owner.Source is not null && owner.LoadState != DrawingImageLoadState.Ready)
            ? new Size(Math.Min(constraint.Width, Math.Max(96, Children.Count > 1 ? Children[1].DesiredSize.Width : 0)), Math.Min(constraint.Height, Math.Max(96, Children.Count > 1 ? Children[1].DesiredSize.Height : 0))) : Size.Zero;
    }
    protected override void ArrangeOverride(Size size)
    {
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i]; if (!child.IsVisible) continue;
            if (i >= 2 || child is DrawingImagePlaceholderPresenter) child.Arrange(new Rect(0, 0, size.Width, size.Height));
            else { child.Measure(size.Width, size.Height); var d = child.DesiredSize; child.Arrange(new Rect((size.Width - d.Width) / 2, (size.Height - d.Height) / 2, d.Width, d.Height)); }
        }
    }
    private void Disconnect()
    {
        if (_owner is not null) { _owner.PropertyChanged -= Changed; _owner.StyleChanged -= StateChanged; }
        _owner = null;
        foreach (var lease in _input) lease.Dispose(); _input.Clear();
        foreach (var child in Children.OfType<DrawingElement>()) if (!child.IsDisposed) { child.ClearValueFromProvider(IsVisibleProperty, _appearance); child.ClearValueFromProvider(OpacityProperty, _appearance); }
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}

public sealed class AntDesignImageErrorGlyph : DrawingControl
{
    public static readonly BindableProperty<AntDesignImageErrorGlyph, Brush?> ForegroundProperty = BindableProperty<AntDesignImageErrorGlyph, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        if (Foreground is not SolidColorBrush brush) return; var w = LayoutRect.Width; var h = LayoutRect.Height;
        context.StrokePath(DrawingRoundedRectangle.GetPath(new Rect(w * .1, h * .1, w * .8, h * .8), new CornerRadius(2)), brush.Color, 1.5);
        context.FillEllipse(new Rect(w * .23, h * .23, w * .15, h * .15), brush.Color);
        context.DrawLine(new Point(w * .18, h * .77), new Point(w * .44, h * .48), brush.Color, 1.5);
        context.DrawLine(new Point(w * .44, h * .48), new Point(w * .6, h * .64), brush.Color, 1.5);
        context.DrawLine(new Point(w * .6, h * .64), new Point(w * .8, h * .4), brush.Color, 1.5);
    }
}
