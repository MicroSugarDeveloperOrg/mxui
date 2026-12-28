using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal interface IDrawingRichTextBlockPresentationContext : IDrawingContext
{
    bool TryPresentRichTextBlock(DrawingTextBlock block, TextLayout layout, Brush foreground);
}

/// <summary>Read-only backend-shaped text without a native control or handler.
/// The drawing session supplies exact font metrics, including a scene's pre-paint layout
/// preparation. Direct Draw callers still invalidate measure. No approximate metrics are used.</summary>
public partial class DrawingTextBlock : DrawingControl, IDrawingTextBlock, IDrawingRenderPreparation
{
    /// <summary>Resolve exact backend metrics before painting; direct Draw retains its own preparation fallback.</summary>
    public virtual bool PrepareRender(IDrawingContext context) =>
        context is ITextLayoutContext text && PrepareTextLayout(text, deferColdZeroWidth: true);

    public static readonly BindableProperty<DrawingTextBlock, string?> TextProperty =
        BindableProperty<DrawingTextBlock, string?>.Create(nameof(Text), null,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, RichTextDocument?> RichTextProperty =
        BindableProperty<DrawingTextBlock, RichTextDocument?>.Create(nameof(RichText), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, TextParagraphOptions?> ParagraphOptionsProperty =
        BindableProperty<DrawingTextBlock, TextParagraphOptions?>.Create(nameof(ParagraphOptions), null, options: BindablePropertyOptions.AffectsMeasure);
    public RichTextDocument? RichText { get => GetValue(RichTextProperty); set => SetValue(RichTextProperty, value); }
    public TextParagraphOptions? ParagraphOptions { get => GetValue(ParagraphOptionsProperty); set => SetValue(ParagraphOptionsProperty, value); }
    private readonly RichTextScaleCache _richScale = new();
    public static readonly BindableProperty<DrawingTextBlock, Brush?> ForegroundProperty =
        BindableProperty<DrawingTextBlock, Brush?>.Create(nameof(Foreground), null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBlock, FontDescriptor> TextStyleProperty =
        BindableProperty<DrawingTextBlock, FontDescriptor>.Create(nameof(TextStyle), new FontDescriptor(),
            validateValue: static (_, value) => value is not null,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, TextLayoutWrapping> WrappingProperty =
        BindableProperty<DrawingTextBlock, TextLayoutWrapping>.Create(nameof(Wrapping), TextLayoutWrapping.NoWrap,
            validateValue: static (_, value) => value is TextLayoutWrapping.NoWrap or TextLayoutWrapping.Wrap,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, TextLayoutAlignment> TextAlignmentProperty =
        BindableProperty<DrawingTextBlock, TextLayoutAlignment>.Create(nameof(TextAlignment), TextLayoutAlignment.Start,
            validateValue: static (_, value) => value is TextLayoutAlignment.Start or TextLayoutAlignment.Center or TextLayoutAlignment.End,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, TextLayoutTrimming> TrimmingProperty =
        BindableProperty<DrawingTextBlock, TextLayoutTrimming>.Create(nameof(Trimming), TextLayoutTrimming.None,
            validateValue: static (_, value) => value is TextLayoutTrimming.None or TextLayoutTrimming.CharacterEllipsis or TextLayoutTrimming.WordEllipsis,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, TextLayoutDirection> DirectionProperty =
        BindableProperty<DrawingTextBlock, TextLayoutDirection>.Create(nameof(Direction), TextLayoutDirection.Auto,
            validateValue: static (_, value) => value is TextLayoutDirection.Auto or TextLayoutDirection.LeftToRight or TextLayoutDirection.RightToLeft,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, int?> MaxLinesProperty =
        BindableProperty<DrawingTextBlock, int?>.Create(nameof(MaxLines), null,
            validateValue: static (_, value) => value is null or > 0,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, double?> LineHeightProperty =
        BindableProperty<DrawingTextBlock, double?>.Create(nameof(LineHeight), null,
            validateValue: static (_, value) => value is null || (!double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value.Value > 0),
            options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Extra logical pixels added to every line after LineHeight or the font line height.</summary>
    public static readonly BindableProperty<DrawingTextBlock, double> LineSpacingProperty =
        BindableProperty<DrawingTextBlock, double>.Create(nameof(LineSpacing), 0d,
            validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value),
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBlock, string?> LanguageProperty =
        BindableProperty<DrawingTextBlock, string?>.Create(nameof(Language), null,
            validateValue: static (_, value) => value is null || !string.IsNullOrWhiteSpace(value),
            options: BindablePropertyOptions.AffectsMeasure);

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public FontDescriptor TextStyle
    {
        get => GetValueSource(TextStyleProperty) == ValueSource.Default ? EffectiveFont : ScaleTextStyle(GetValue(TextStyleProperty));
        set => SetValue(TextStyleProperty, value);
    }
    public TextLayoutWrapping Wrapping { get => GetValue(WrappingProperty); set => SetValue(WrappingProperty, value); }
    public TextLayoutAlignment TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }
    public TextLayoutTrimming Trimming { get => GetValue(TrimmingProperty); set => SetValue(TrimmingProperty, value); }
    public TextLayoutDirection Direction { get => GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }
    public int? MaxLines { get => GetValue(MaxLinesProperty); set => SetValue(MaxLinesProperty, value); }
    public double? LineHeight { get => GetValue(LineHeightProperty); set => SetValue(LineHeightProperty, value); }
    public double LineSpacing { get => GetValue(LineSpacingProperty); set => SetValue(LineSpacingProperty, value); }
    public string? Language { get => GetValue(LanguageProperty); set => SetValue(LanguageProperty, value); }

    private TextLayoutRequest? _requested, _measuredRequest, _naturalRequest;
    private TextLayout? _layout;
    private Size _measuredSize, _naturalSize;
    private bool _metricsChanged;
    private bool _usedIntrinsicWidth;
    private bool _usesDesiredWidth;
    private bool _measuredFromNaturalSize;
    private bool _refreshNaturalLayout;
    private bool _preparedClean;
    private double _preparedWidth;
    private string? _preparedText;
    private TextLayoutRequest? _boundedRequestCache, _naturalRequestCache;

    protected virtual string DisplayText => RichText?.Text ?? Text ?? string.Empty;
    /// <summary>Allows a warm text change to reuse layout until the backend measures the replacement ink.</summary>
    /// <remarks>Override and return true if the block's desired size depends on the base text metrics
    /// and its bounded width only. Existing subclasses keep eager measurement unless they opt in.</remarks>
    protected virtual bool CanReuseBoundedTextMeasure => GetType() == typeof(DrawingTextBlock);
    /// <summary>Last measured intrinsic size from the active backend; zero until prepared.</summary>
    protected Size NaturalTextSize => _naturalSize;
    protected virtual void DrawTextDecoration(IDrawingContext context, TextLayout layout, Brush foreground) { }
    /// <summary>Document presenters can coordinate selection using current backend geometry without retaining a drawing session.</summary>
    protected virtual void OnTextLayoutPrepared(ITextLayoutContext context, TextLayout layout) { }
    protected virtual void DrawTextBackground(IDrawingContext context, TextLayout layout) { }
    private TextLayoutRequest Request(double width, bool cache = true)
    {
        // Properties/source contributors invalidate these immutable requests. Still
        // read virtual DisplayText: custom text providers may change without a
        // bindable notification. Keep only one bounded and one intrinsic request.
        var display = DisplayText;
        var natural = double.IsPositiveInfinity(width);
        var cached = natural ? _naturalRequestCache : _boundedRequestCache;
        if (cached is not null && cached.Constraint.Width == width && cached.Text == display) return cached;
        // Inherited text settings (DrawingTextElement) apply where this block has only theme/default values.
        var request = new TextLayoutRequest(display, TextStyle, new Size(width, double.PositiveInfinity),
            EffectiveWrapping, EffectiveTextAlignment, EffectiveTrimming, Direction, EffectiveMaxLines, EffectiveLineHeight, Language,
            richText: _richScale.Get(RichText, SystemTextScale), paragraphOptions: ParagraphOptions)
            { PreferSharedMeasurements = true, LineSpacing = EffectiveLineSpacing };
        if (!cache) return request;
        if (natural) _naturalRequestCache = request; else _boundedRequestCache = request;
        return request;
    }
    protected override bool IsAppearanceProperty(BindableProperty property)
        => property == ForegroundProperty || base.IsAppearanceProperty(property);
    protected override bool IsBoundsInvariantAppearanceProperty(BindableProperty property)
        => property == ForegroundProperty || base.IsBoundsInvariantAppearanceProperty(property);
    // A warm plain-text block reuses its last backend metrics until preparation.
    // Publish new ink now. Only a change in measured geometry requires parent layout.
    internal override void InvalidateMeasureForProperty(BindableProperty property, object? oldValue, object? newValue)
    {
        if (property != TextProperty || RichText is not null ||
            oldValue is not string { Length: > 0 } || newValue is not string { Length: > 0 })
        {
            base.InvalidateMeasureForProperty(property, oldValue, newValue);
            return;
        }
        if (!CanReuseBoundedTextMeasure || !IsMeasureValid || _layout is null ||
            VisualRoot is not DrawingScene { SurfaceInfo: not null } scene)
        {
            InvalidateMeasureWithLocalDamage();
            return;
        }
        MarkDeferredMeasure();
        InvalidateVisual();
        if (!scene.HasPendingDamage) scene.RequestContinuationFrame();
    }
    // A derived block can prepare content beyond the text layout, such as
    // publishing syntax colors after asynchronous tokenization.
    internal bool IsPreparedClean => _preparedClean && GetType() == typeof(DrawingTextBlock);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        if ((property.Options & (BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsArrange)) != 0 ||
            property == SelectionHandleSizeProperty || property == SelectionHandleHitTestPaddingProperty) _touchHandleGeometryCurrent = false;
        // Paint/interaction changes do not alter shaping. Request still reads
        // virtual DisplayText on use; geometry/font inputs invalidate below.
        if ((property.Options & (BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsArrange)) != 0)
        { _boundedRequestCache = _naturalRequestCache = null; _preparedClean = false; }
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == TextProperty) TextChangedOverInlines();
        // Styled inline runs copy the base font, so any font input rebuilds them.
        if (property == TextStyleProperty || property == FontFamilyProperty || property == FontSizeProperty || property == FontWeightProperty ||
            property == FontStyleProperty || property == FontStretchProperty || property == LetterSpacingProperty || property == FontFeaturesProperty)
            InlineBaseStyleChanged();
    }
    protected override void OnBindablePropertyContributorsChanged(BindableProperty property)
    {
        // Default TextStyle uses EffectiveFont, while an equal local descriptor
        // overrides it. The stored value can compare equal even though shaping changes.
        if (property == TextStyleProperty) _boundedRequestCache = _naturalRequestCache = null;
        _preparedClean = false;
        base.OnBindablePropertyContributorsChanged(property);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _measuredFromNaturalSize = false;
        MeasureInlineContainers(constraint);
        var width = Width > 0 ? Math.Min(Width, constraint.Width) : constraint.Width;
        // A presenter can narrow its measure constraint to the child's
        // previous desired width during arrange. That width depends on the text.
        if (_requested?.Constraint.Width != width)
            _usesDesiredWidth = _requested?.Constraint.Width > width && IsRemeasuringAtDesiredWidth;
        _usedIntrinsicWidth |= double.IsPositiveInfinity(width);
        _requested = Request(width);
        var needsLayout = _refreshNaturalLayout || _layout is null || _measuredRequest?.Equals(_requested) != true;
        if (needsLayout && VisualRoot is DrawingScene { TextLayoutOutsideFrame: { } text })
        {
            ResolveTextGeometry(null, text, width, true, out _, out var resolved);
            if (resolved) return _measuredSize;
        }
        // No text service yet (measured before the element joins a scene, e.g. a dialog body sized to its
        // content before it is shown): the size below is provisional. Resolve it once the scene can shape
        // text, which invalidates the whole measure path; otherwise ancestors keep the provisional size.
        else if (needsLayout && DisplayText.Length > 0) MarkDeferredMeasure();
        // A centered presenter arranges its content at DesiredSize, which can initially be zero.
        // Reuse backend-measured intrinsic metrics while a new bounded request is pending;
        // returning zero here would keep the presenter and text stuck at zero width forever.
        var unbounded = double.IsPositiveInfinity(width);
        if (!unbounded && _measuredRequest?.Equals(_requested) == true) return _measuredSize;
        if (_naturalRequest?.Equals(Request(double.PositiveInfinity)) == true)
        {
            _measuredFromNaturalSize = _usesDesiredWidth;
            return new Size(Math.Min(width, _naturalSize.Width), _naturalSize.Height);
        }

        // Text/font/constraint changes need a new backend layout in OnDraw. Keep the last
        // real metrics provisionally rather than collapsing the row for that frame. These
        // sizes are not marked current: OnDraw still replaces them and invalidates measure.
        // Empty text has no metrics to retain. Surface resource retirement keeps
        // these provisional logical sizes until preparation measures the new backend.
        if (DisplayText.Length == 0) return Size.Zero;
        if (unbounded && _naturalRequest is not null) return _naturalSize;
        if (_measuredRequest is not null)
            return new Size(Math.Min(width, _measuredSize.Width), _measuredSize.Height);
        return Size.Zero;
    }

    internal override void MeasureDeferredContent(IRenderSurfaceTextLayoutFeature text)
    {
        if (_requested is not { } previous || _preparedClean) return;
        if (ResolveTextGeometry(null, text, previous.Constraint.Width, false, out _, out var resolved))
            InvalidateMeasure();
        if (!resolved) MarkDeferredMeasure();
    }

    protected override void OnDraw(IDrawingContext context)
    {
        if (context is not ITextLayoutContext text)
            throw new NotSupportedException("DrawingTextBlock requires text layout support.");
        var snapshot = SnapshotTextLayouts.For(text);
        if (snapshot is null)
        {
            PrepareTextLayout(text);
            BeginInlineFrame();
        }
        var current = snapshot is null ? _layout : snapshot.Get(Request(DrawingWidth(), cache: false));
        if (EffectiveForeground is { } foreground && current is { } layout)
        {
            DrawTextBackground(context, layout);
            DrawRunBackgrounds(context, layout);
            if (!DrawingScene.IsPaintingSnapshot && !(IsInactiveSelectionHighlightEnabled && !IsFocused && CanSelect && Selection.Length > 0) &&
                context is IDrawingRichTextBlockPresentationContext native &&
                native.TryPresentRichTextBlock(this, layout, foreground))
            {
                EndInlineFrame();
                return;
            }
            IReadOnlyList<Rect> selection = ReferenceEquals(layout, _selectionLayout) ? _selectionBounds : Array.Empty<Rect>();
            if (snapshot is not null)
            {
                selection = Array.Empty<Rect>();
                if (ShowSelection && SelectionBuffer.Selection is { Length: > 0 } range &&
                    text is ITextRangeGeometryContext geometry && SelectionBuffer.Text == layout.Request.Text)
                    selection = geometry.GetTextRangeBounds(layout, range.Start, range.Length).ToArray();
            }
            DrawSelection(context, selection);
            DrawTextWithSelection(context, text, layout, foreground, selection);
            DrawRunDecorations(context, layout, foreground);
            DrawTextDecoration(context, layout, foreground);
            if (snapshot is null) DrawTouchHandles(context);
        }
        if (snapshot is null) EndInlineFrame();
    }

    // Measure without emitting pixels: a new page must not present its provisional,
    // zero-height text rows before the backend has shaped them.
    protected internal bool PrepareTextLayout(ITextLayoutContext text, bool deferColdZeroWidth = false)
    {
        var width = DrawingWidth();
        if (_preparedClean && IsMeasureValid && _layout is { } ready && !_refreshNaturalLayout && !_metricsChanged &&
            _preparedWidth == width && string.Equals(_preparedText, DisplayText, StringComparison.Ordinal))
        {
            PrepareSelection(text, ready);
            OnTextLayoutPrepared(text, ready);
            return false;
        }
        var changed = ResolveTextGeometry(text, null, width, deferColdZeroWidth, out var deferred, out _);
        if (changed) InvalidateMeasure();
        if (deferred) return true;
        var layout = _layout!;
        PrepareSelection(text, layout);
        OnTextLayoutPrepared(text, layout);
        return changed;
    }

    // A block that is not stretched is arranged at its content width inside a wider measure
    // slot. Backends position centered, trailing and right-to-left lines inside the layout
    // box, so shape those in the arranged box; otherwise they draw outside the block.
    // Leading-edge text draws identically in either box and keeps the measured layout.
    private double DrawingWidth()
    {
        var requested = _requested?.Constraint.Width ?? LayoutRect.Width;
        var arranged = LayoutRect.Width;
        if (arranged <= 0 || arranged >= requested || arranged < _naturalSize.Width) return requested;
        if (EffectiveTextAlignment != TextLayoutAlignment.Start || Direction == TextLayoutDirection.RightToLeft) return arranged;
        if (_layout is not { } layout) return requested;
        // Already shaped in the arranged box: its lines start at zero there, so keep it
        // rather than alternating between the two boxes on every frame.
        if (layout.Request.Constraint.Width == arranged) return arranged;
        return layout.Request.Constraint.Width == requested && HasOffsetLine(layout.Metrics) ? arranged : requested;
    }
    private static bool HasOffsetLine(TextLayoutMetrics metrics)
    {
        // An Auto paragraph that resolves to right-to-left starts its lines at the right edge.
        foreach (var line in metrics.Lines)
            if (line.Left > 0.5) return true;
        return false;
    }

    private bool ResolveTextGeometry(ITextLayoutContext? context, IRenderSurfaceTextLayoutFeature? feature,
        double width, bool deferProvisionalWidth, out bool deferred, out bool resolved)
    {
        TextLayout? Create(TextLayoutRequest value) => context is null
            ? feature!.CreateTextLayout(value) : context.CreateTextLayout(value);
        deferred = resolved = false;
        var previousBaseline = _layout?.Metrics.FirstBaseline;
        var request = Request(width);
        var naturalRequest = Request(double.PositiveInfinity);
        var naturalChanged = _refreshNaturalLayout || _naturalRequest?.Equals(naturalRequest) != true;
        var previousNaturalWidth = _naturalSize.Width;
        if (naturalChanged)
        {
            using var measurement = RenderPerformanceDiagnostics.Begin("Text.Layout.Natural", nameof(DrawingTextBlock));
            var natural = Create(naturalRequest);
            if (natural is null) return false;
            // Keep a geometry change pending across a failed bounded-layout
            // creation. The retry must still reflow the parent with new metrics.
            try
            {
                _metricsChanged |= _naturalRequest is null || !_naturalSize.Equals(natural.Metrics.Size);
                _naturalSize = natural.Metrics.Size;
                _naturalRequest = naturalRequest;
                _refreshNaturalLayout = false;
                // Intrinsically measured text (e.g. a horizontal code viewport)
                // needs this same layout for drawing. Keep it instead of shaping twice.
                if (request.Equals(naturalRequest))
                { var old = _layout; _layout = natural; natural = null; old?.Dispose(); }
            }
            finally { natural?.Dispose(); }
        }
        // Publish the intrinsic measurement before shaping at a provisional
        // zero width or the previous desired width. The parent can then arrange
        // the current text before we create its bounded layout.
        if (deferProvisionalWidth && naturalChanged)
        {
            var coldZeroWidth = _measuredRequest is null && width == 0 && _naturalSize.Width > 0;
            if (coldZeroWidth || _usesDesiredWidth && _naturalSize.Width != previousNaturalWidth)
            {
                if (coldZeroWidth) RenderPerformanceDiagnostics.Count("Text.Layout.DeferZeroWidth", nameof(DrawingTextBlock));
                deferred = true;
                return true;
            }
        }
        if (_layout is null || !_layout.Request.Equals(request))
        {
            using var measurement = RenderPerformanceDiagnostics.Begin("Text.Layout.Bounded", nameof(DrawingTextBlock));
            var next = Create(request);
            if (next is null) return false;
            var old = _layout;
            _layout = next;
            old?.Dispose();
        }
        // Backends size a bounded layout to its alignment box, usually the full constraint.
        // The desired width is the content width, which the intrinsic layout already gives:
        // the same width MeasureOverride reports before this layout exists. Otherwise a docked
        // or left-aligned label claims the whole slot once it has been shaped.
        var size = _layout.Metrics.Size;
        if (size.Width > _naturalSize.Width) size = new Size(_naturalSize.Width, size.Height);
        // Text/request changes replace the ink above. Parent layout only needs
        // another pass when the backend's actual measured dimensions change.
        // In particular, arranging a recycled label at its new intrinsic width
        // must not invalidate the same geometry again just for a different key.
        // Auto-sized containers may probe intrinsic width before measuring at
        // the arranged width. Keep reflow for text that has served such a probe.
        // A warm block measured only at bounded widths can reuse its current
        // layout while publishing new intrinsic metrics for future constraints.
        var usesBoundedMetrics = CanReuseBoundedTextMeasure && IsMeasureValid &&
            !_usedIntrinsicWidth && !_usesDesiredWidth && width > 0 && !double.IsPositiveInfinity(width) && _measuredRequest?.Constraint.Width == width;
        // Arrange may have already used the new natural metrics while the
        // bounded ink was pending. A matching result needs no second reflow.
        var measureAlreadyMatches = _measuredFromNaturalSize && IsMeasureValid && !naturalChanged &&
            _measuredRequest is not null && size.Width == Math.Min(width, _naturalSize.Width) && size.Height == _naturalSize.Height;
        var changed = (!measureAlreadyMatches &&
            ((_metricsChanged && !usesBoundedMetrics) || _measuredRequest is null || !_measuredSize.Equals(size))) ||
            (previousBaseline.HasValue && previousBaseline != _layout.Metrics.FirstBaseline);
        _measuredRequest = request;
        _measuredSize = size;
        _metricsChanged = false;
        // Exact geometry can be reused now. Only the drawing session can run
        // selection and document preparation before the scene skips this part.
        _preparedClean = context is not null && !changed;
        _preparedWidth = request.Constraint.Width;
        _preparedText = _layout.Request.Text;
        resolved = true;
        return changed;
    }

    protected override void OnReleaseDrawingResources()
    {
        ReleaseSelectionGeometry();
        var old = _layout;
        _layout = null;
        old?.Dispose();
        // Recreate backend resources even when their logical requests are equal.
        // Keeping provisional metrics avoids collapsing/rebuilding every text row
        // before preparation discovers the new density/fallback-font measurements.
        _refreshNaturalLayout = true;
        _preparedClean = false;
        _boundedRequestCache = _naturalRequestCache = null;
    }
}
