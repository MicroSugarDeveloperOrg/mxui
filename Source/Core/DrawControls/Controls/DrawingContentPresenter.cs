namespace MicroSugar.Mxui.DrawControls;

/// <summary>Projects borrowed content or owns factory-created text/data content inside a template.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Content))]
[DrawingPseudoClasses("empty")]
public partial class DrawingContentPresenter : DrawingControl, IDrawingContentPresenter, IDrawingContainer
{
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (Content is null) yield return "empty"; } // :empty
    protected override bool IsPseudoClassSource(MicroSugar.Mxui.Data.BindableProperty property) => property == ContentProperty || base.IsPseudoClassSource(property);
    public override Type? ChildClipStateOwner => typeof(DrawingContentPresenter);
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, bool> RecognizesAccessKeyProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, bool>.Create(nameof(RecognizesAccessKey), false,
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsMeasure);
    public bool RecognizesAccessKey { get => GetValue(RecognizesAccessKeyProperty); set => SetValue(RecognizesAccessKeyProperty, value); }
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, object?> ContentProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, object?>.Create(nameof(Content), null,
            validateValue: static (presenter, value) => presenter.CanPresent(value),
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsMeasure);
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, IDrawingDataTemplate?> ContentTemplateProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, IDrawingDataTemplate?>.Create(nameof(ContentTemplate), null,
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsMeasure);
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, MicroSugar.Mxui.Media.Brush?> ForegroundProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, MicroSugar.Mxui.Media.Brush?>.Create(nameof(Foreground), null,
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsRender);
    public object? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }
    public IDrawingDataTemplate? ContentTemplate { get => GetValue(ContentTemplateProperty); set => SetValue(ContentTemplateProperty, value); }
    public MicroSugar.Mxui.Media.Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    // Candidate templates must not steal visual content from the active template.
    internal bool IsPresentationDeferred { get; set; }
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, HorizontalAlignment> HorizontalContentAlignmentProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, HorizontalAlignment>.Create(nameof(HorizontalContentAlignment), HorizontalAlignment.Stretch,
            validateValue: static (_, value) => value is HorizontalAlignment.Left or HorizontalAlignment.Center or HorizontalAlignment.Right or HorizontalAlignment.Stretch,
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsArrange);
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, VerticalAlignment> VerticalContentAlignmentProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, VerticalAlignment>.Create(nameof(VerticalContentAlignment), VerticalAlignment.Stretch,
            validateValue: static (_, value) => value is VerticalAlignment.Top or VerticalAlignment.Center or VerticalAlignment.Bottom or VerticalAlignment.Stretch,
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsArrange);
    public HorizontalAlignment HorizontalContentAlignment { get => GetValue(HorizontalContentAlignmentProperty); set => SetValue(HorizontalContentAlignmentProperty, value); }
    public VerticalAlignment VerticalContentAlignment { get => GetValue(VerticalContentAlignmentProperty); set => SetValue(VerticalContentAlignmentProperty, value); }
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, bool> OwnsProjectedTextMeasureProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, bool>.Create(nameof(OwnsProjectedTextMeasure), false);
    /// <summary>Declare that the containing control template sizes the owner's projected text sources through this presentation.</summary>
    public bool OwnsProjectedTextMeasure
    {
        get => GetValue(OwnsProjectedTextMeasureProperty);
        set => SetValue(OwnsProjectedTextMeasureProperty, value);
    }
    protected virtual bool UsesDirectText => false;
    internal bool MeasuresPresentedContent => OwnsProjectedTextMeasure && !UsesDirectText && PresentedContent is { IsDisposed: false };
    protected virtual bool UsesContentProperties => true;
    protected virtual bool TreatContentAsData => false;
    /// <summary>Atomic presentation input for specialized, template-scoped slot presenters.</summary>
    protected virtual object? PresentationContent => Owner is null ? Content : Owner.PresentationContent;
    protected virtual IDrawingDataTemplate? PresentationTemplate => Owner is null ? ContentTemplate : Owner.PresentationTemplate;
    protected void RefreshPresentation() => RefreshContent();
    private IDrawingElement? _generated;
    private IDrawingElement? _logicalContent;
    private readonly DrawingDataTemplateObserver? _templates;
    private object? _presentedData;
    private IDrawingDataTemplate? _selectedTemplate;
    private bool _hasPresentation, _presentedBorrowed, _presentedRecognizesAccessKey, _refreshing, _refreshPending;
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, Thickness> PaddingProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, Thickness>.Create(
            nameof(Padding), Thickness.Zero,
            validateValue: static (_, value) => Valid(value.Left) && Valid(value.Top) &&
                Valid(value.Right) && Valid(value.Bottom),
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsMeasure);

    private static bool Valid(double value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value);
    private static double SafeSum(double left, double right)
        => left > double.MaxValue - right ? double.MaxValue : left + right;
    private static double HorizontalInset(Thickness padding, Thickness border) => SafeSum(SafeSum(padding.Left, padding.Right),
        SafeSum(border.Left, border.Right));
    private static double VerticalInset(Thickness padding, Thickness border) => SafeSum(SafeSum(padding.Top, padding.Bottom),
        SafeSum(border.Top, border.Bottom));
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, bool> BorderAffectsLayoutProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingContentPresenter, bool>.Create(nameof(BorderAffectsLayout), true,
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsMeasure);
    /// <summary>Whether the painted border also reserves space for the presented content.</summary>
    public bool BorderAffectsLayout { get => GetValue(BorderAffectsLayoutProperty); set => SetValue(BorderAffectsLayoutProperty, value); }
    protected Thickness LayoutBorderThickness => BorderAffectsLayout ? BorderThickness : Thickness.Zero;
    public Thickness Padding { get => UsedBox(PaddingProperty); set => SetValue(PaddingProperty, value); }
    private protected virtual Thickness GetLayoutPadding(double availableWidth) => Padding;
    public DrawingElementCollection Children { get; }
    IDrawingElementCollection IDrawingContainer.Children => Children;
    public IDrawingElement? PresentedContent => Children.Count == 0 ? null : Children[0];
    internal DrawingContentControl? Owner { get; set; }

    public DrawingContentPresenter() : this(true) { }
    // Structural decorators lay out Child directly and never select a data template.
    protected DrawingContentPresenter(bool observeTemplates)
    {
        Children = new DrawingElementCollection(this, DrawingChildRelationship.Visual);
        if (observeTemplates) _templates = new DrawingDataTemplateObserver(this, RefreshContent);
    }

    /// <summary>Transfers the active projection to a retiring template layer without recreating its tree.</summary>
    internal DrawingRetainedPresentation? TakePresentation()
    {
        if (PresentedContent is not { IsDisposed: false } content) return null;
        var retained = new DrawingRetainedPresentation(content, ReferenceEquals(_generated, content), content.LayoutRect,
            (content as DrawingElement)?.DataContext);
        _generated = null; _logicalContent = null; _hasPresentation = false; _presentedData = null; _selectedTemplate = null;
        try { Children.Remove(content); LogicalOnlyChildren.Remove(content); return retained; }
        catch { retained.Dispose(); throw; }
    }

    /// <summary>Set the visual child of a structural presenter. Derived layout controls may
    /// insert an owned visual panel while retaining their logical child's bindings.</summary>
    protected internal void Present(IDrawingElement? content)
    {
        _hasPresentation = false;
        if (ReferenceEquals(PresentedContent, content)) return;
        Owner?.PresentationChanging();
        if (_generated is { } generated)
        {
            // Only factory-generated content belongs to this presenter. Retire it
            // before its live ancestry is withdrawn; otherwise resource/binding
            // fallback can rebuild a tree that is about to die. Borrowed content
            // below is still detached without being disposed.
            _generated = null;
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => DisposeGenerated(generated));
            cleanup.Run(() => Children.Remove(generated));
            cleanup.Run(() => LogicalOnlyChildren.Remove(generated));
            cleanup.ThrowIfAny();
        }
        if (PresentedContent is { } old) Children.Remove(old);
        if (_logicalContent is { } logical)
        { _logicalContent = null; LogicalOnlyChildren.Remove(logical); }
        if (content is not null) Children.Add(content);
    }

    internal static void DisposeGenerated(IDrawingElement element)
    {
        // Factory-created trees belong to the presentation; user Content never does.
        // Capture before owners clear their collections. Owners cancel template
        // subscriptions before descendants die; each generated part is disposed
        // exactly once even when an owner already tears down its own template.
        var nodes = DrawingTemplatedControl.EnumerateGeneratedTree(element).ToArray();
        var cleanup = new DrawingNotificationBatch();
        foreach (var node in nodes) if (!node.IsDisposed) cleanup.Run(node.Dispose);
        cleanup.ThrowIfAny();
    }

    private int _contentRefreshDeferrals;
    // Consumers that publish a content/template pair must not construct the
    // new template against the previous data between its two notifications.
    internal IDisposable DeferContentRefresh(bool rebindGeneratedDataContext = false)
    { _contentRefreshDeferrals++; return new ContentRefreshDeferral(this, rebindGeneratedDataContext); }
    private sealed class ContentRefreshDeferral(DrawingContentPresenter owner, bool rebindGeneratedDataContext) : IDisposable
    {
        private DrawingContentPresenter? _owner = owner;
        public void Dispose()
        {
            var current = _owner; _owner = null;
            if (current is null || --current._contentRefreshDeferrals != 0 || current.IsDisposed || !current._refreshPending) return;
            current.RefreshContent(rebindGeneratedDataContext);
        }
    }
    internal void RefreshContent() => RefreshContent(false);

    private void RefreshContent(bool rebindGeneratedDataContext)
    {
        if (_contentRefreshDeferrals > 0) { _refreshPending = true; return; }
        if (_refreshing) { _refreshPending = true; return; }
        // Factory construction, inherited binding and visual publication form one
        // framework transaction. Avoid styling transient detached declarations.
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        _refreshing = true;
        try
        {
            var passes = 0;
            do
            {
                _refreshPending = false;
                RefreshContentCore(rebindGeneratedDataContext);
                rebindGeneratedDataContext = false;
                if (++passes > 16 && _refreshPending)
                    throw new InvalidOperationException("Content templates did not settle after 16 updates.");
            } while (_refreshPending && !IsDisposed);
        }
        finally { _refreshing = false; }
    }

    private void RefreshContentCore(bool rebindGeneratedDataContext)
    {
        if (IsPresentationDeferred || IsDisposed || !UsesContentProperties) return;
        var owner = Owner;
        var data = PresentationContent;
        var primary = PresentationTemplate;
        var template = data is null && primary is null ? null : DrawingTree.FindDataTemplate(this, data, primary);
        if (IsDisposed) return;
        var borrowedData = TreatContentAsData || owner?.IsPresentationBorrowedData == true;
        if (_hasPresentation && ReferenceEquals(_presentedData, data) && ReferenceEquals(_selectedTemplate, template) &&
            _presentedBorrowed == borrowedData && _presentedRecognizesAccessKey == RecognizesAccessKey &&
            (PresentedContent is null || !PresentedContent.IsDisposed)) return;
        if (rebindGeneratedDataContext && _hasPresentation && ReferenceEquals(_selectedTemplate, template) &&
            _presentedBorrowed == borrowedData && _presentedRecognizesAccessKey == RecognizesAccessKey &&
            template is DrawingDataTemplate { CanRebindDataContext: true } compiled && compiled.Match(data) &&
            _generated is DrawingElement { IsDisposed: false } generatedRoot && ReferenceEquals(PresentedContent, generatedRoot) &&
            !ReferenceEquals(data, generatedRoot))
        {
            _presentedData = data;
            generatedRoot.DataContext = data;
            if (!IsDisposed) RefreshAppearance();
            return;
        }
        // Scalar updates (progress text, counters, headers) keep the generated text node and
        // its backend metrics. Replacing it would render a zero-sized centered label for one
        // frame and repeatedly detach/attach a complete style/resource observer chain.
        if (_hasPresentation && template is null && _selectedTemplate is null &&
            _presentedBorrowed == borrowedData && _presentedRecognizesAccessKey == RecognizesAccessKey &&
            (borrowedData || data is not null and not IDrawingElement) &&
            _generated is DrawingTextBlock { IsDisposed: false } retained && ReferenceEquals(PresentedContent, retained) &&
            (retained is DrawingAccessText) == (data is string && RecognizesAccessKey) &&
            (!UsesDirectText || data is string && RecognizesAccessKey))
        {
            var value = data?.ToString() ?? "";
            _presentedData = data;
            retained.DataContext = data;
            if (!retained.IsDisposed && ReferenceEquals(PresentedContent, retained)) retained.Text = value;
            if (!IsDisposed) RefreshAppearance();
            return;
        }
        IDrawingElement? next = borrowedData ? null : data as IDrawingElement;
        var generated = false;
        if (next is null && (data is not null || borrowedData || template is not null))
        {
            if (template is not null) next = DrawingTree.CreateDataTemplate(template, data, this);
            else if (data is string text && RecognizesAccessKey) next = new DrawingAccessText { Text = text, Theme = null };
            else if (data is string textValue && !UsesDirectText) next = new DrawingTextBlock { Text = textValue, Theme = null };
            else if (borrowedData || !UsesDirectText) next = new DrawingTextBlock { Text = data?.ToString() ?? "", Theme = null };
            generated = next is not null;
            if (next is not null && (next.IsDisposed || next is IDrawingRoot || next.VisualParent is not null ||
                next.LogicalParent is not null || next.TemplatedParent is not null || ReferenceEquals(next, owner) ||
                (borrowedData && ReferenceEquals(next, data))))
                throw new InvalidOperationException("A content template must create a fresh, detached non-root element.");
        }
        if (IsDisposed)
        { if (generated && next is not null) DisposeGenerated(next); return; }
        Present(next);
        if (!generated && next is not null && next.LogicalParent is null && next.TemplatedParent is null)
        { _logicalContent = next; LogicalOnlyChildren.Add(next); }
        if (generated && next is not null)
        {
            _generated = next;
            LogicalOnlyChildren.Add(next);
            if (next is DrawingElement element) element.DataContext = data;
        }
        _presentedData = data;
        _selectedTemplate = template;
        _presentedBorrowed = borrowedData;
        _presentedRecognizesAccessKey = RecognizesAccessKey;
        _hasPresentation = true;
        RefreshAppearance();
    }
    private bool CanPresent(object? value)
    {
        if (value is not IDrawingElement element) return true;
        if (element.IsDisposed || element is IDrawingRoot || ReferenceEquals(element, this)) return false;
        for (IDrawingElement? ancestor = this; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ReferenceEquals(ancestor, element)) return false;
        return element.VisualParent is null || ReferenceEquals(element.VisualParent, this) ||
            IsPresentationDeferred && (ReferenceEquals(element.LogicalParent, DrawingTree.GetTemplateOwner(this)) ||
                element.VisualParent is { } previous && (ReferenceEquals(element.LogicalParent, previous) ||
                    previous is DrawingContentPresenter oldPresenter && oldPresenter.IsBorrowed(element)) &&
                ReferenceEquals(DrawingTree.GetTemplateOwner(previous), DrawingTree.GetTemplateOwner(this)));
    }

    internal void RefreshAppearance()
    {
        if (_generated is DrawingTextBlock text && _selectedTemplate is null)
        {
            var foreground = Owner is null ? Foreground : Owner.Foreground;
            if (foreground is not null)
                text.Foreground = foreground;
            else
                text.ClearValue(DrawingTextBlock.ForegroundProperty);
            ApplyTextSettings(text);
        }
        InvalidateVisual();
    }

    internal virtual bool IsBorrowed(IDrawingElement element) => ReferenceEquals(PresentedContent, element);

    protected override Size MeasureOverride(Size constraint)
    {
        var padding = GetLayoutPadding(constraint.Width);
        var border = LayoutBorderThickness;
        var horizontal = HorizontalInset(padding, border);
        var vertical = VerticalInset(padding, border);
        if (PresentedContent is not { } content)
            return new(Math.Min(horizontal, constraint.Width), Math.Min(vertical, constraint.Height));
        content.Measure(Math.Max(0, constraint.Width - horizontal), Math.Max(0, constraint.Height - vertical));
        return new(Math.Min(constraint.Width, SafeSum(content.DesiredSize.Width, horizontal)),
            Math.Min(constraint.Height, SafeSum(content.DesiredSize.Height, vertical)));
    }

    protected override void ArrangeOverride(Size size)
    {
        if (PresentedContent is not { } content) return;
        var inset = GetLayoutPadding(size.Width);
        var border = LayoutBorderThickness;
        var availableWidth = Math.Max(0, size.Width - HorizontalInset(inset, border));
        var availableHeight = Math.Max(0, size.Height - VerticalInset(inset, border));
        var width = HorizontalContentAlignment == HorizontalAlignment.Stretch ? availableWidth : Math.Min(availableWidth, content.DesiredSize.Width);
        var height = VerticalContentAlignment == VerticalAlignment.Stretch ? availableHeight : Math.Min(availableHeight, content.DesiredSize.Height);
        var x = HorizontalContentAlignment == HorizontalAlignment.Right ? availableWidth - width : HorizontalContentAlignment == HorizontalAlignment.Center ? (availableWidth - width) / 2 : 0;
        var y = VerticalContentAlignment == VerticalAlignment.Bottom ? availableHeight - height : VerticalContentAlignment == VerticalAlignment.Center ? (availableHeight - height) / 2 : 0;
        content.Arrange(new Rect(SafeSum(border.Left, inset.Left) + x, SafeSum(border.Top, inset.Top) + y, width, height));
    }

    protected override void OnBindablePropertyValueChanged(
        MicroSugar.Mxui.Data.BindableProperty property, object? oldValue, object? newValue)
    {
        if (property == AreEffectsEnabledProperty && !AreEffectsEnabled) _boxShadowCache = null;
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == BorderThicknessProperty && BorderAffectsLayout) InvalidateMeasure();
        if (property == ContentProperty || property == ContentTemplateProperty || property == RecognizesAccessKeyProperty) RefreshContent();
        if (property == ForegroundProperty) RefreshAppearance();
    }

    protected override void OnDispose()
    {
        _templates?.Dispose();
        _presentedData = null;
        _selectedTemplate = null;
        Owner?.DetachPresenter(this);
        Present(null);
        base.OnDispose();
    }
}
