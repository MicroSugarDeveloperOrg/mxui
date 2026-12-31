using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free grid with Auto, Pixel and Star tracks. Unspecified tracks are 1*.
/// Star acts as Auto on an unbounded axis. Children are borrowed, as in DrawingPanel.</summary>
public partial class DrawingGrid : DrawingPanel, IDrawingGrid
{
    static DrawingGrid() => ClipToBoundsProperty.OverrideMetadata<DrawingGrid, bool>(false);
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingGrid);
    public override Type? ChildClipStateOwner => typeof(DrawingGrid);
    private const int MaxTracks = 4096;
    public static readonly BindableProperty<DrawingElement, int> RowProperty =
        BindableProperty<DrawingElement, int>.CreateAttached("Row", 0,
            validateValue: static (_, value) => value is >= 0 and < MaxTracks,
            options: BindablePropertyOptions.AffectsParentMeasure);
    public static readonly BindableProperty<DrawingElement, int> ColumnProperty =
        BindableProperty<DrawingElement, int>.CreateAttached("Column", 0,
            validateValue: static (_, value) => value is >= 0 and < MaxTracks,
            options: BindablePropertyOptions.AffectsParentMeasure);
    public static readonly BindableProperty<DrawingElement, int> RowSpanProperty =
        BindableProperty<DrawingElement, int>.CreateAttached("RowSpan", 1,
            validateValue: static (_, value) => value is >= 1 and <= MaxTracks,
            options: BindablePropertyOptions.AffectsParentMeasure);
    public static readonly BindableProperty<DrawingElement, int> ColumnSpanProperty =
        BindableProperty<DrawingElement, int>.CreateAttached("ColumnSpan", 1,
            validateValue: static (_, value) => value is >= 1 and <= MaxTracks,
            options: BindablePropertyOptions.AffectsParentMeasure);
    public static int GetRow(DrawingElement child) => child.GetValue(RowProperty);
    public static int GetColumn(DrawingElement child) => child.GetValue(ColumnProperty);
    public static int GetRowSpan(DrawingElement child) => child.GetValue(RowSpanProperty);
    public static int GetColumnSpan(DrawingElement child) => child.GetValue(ColumnSpanProperty);
    public static void SetRow(DrawingElement child, int value)
    { CheckIndex(value); child.SetValue(RowProperty, value); }
    public static void SetColumn(DrawingElement child, int value)
    { CheckIndex(value); child.SetValue(ColumnProperty, value); }
    public static void SetRowSpan(DrawingElement child, int value)
    { CheckSpan(value); child.SetValue(RowSpanProperty, value); }
    public static void SetColumnSpan(DrawingElement child, int value)
    { CheckSpan(value); child.SetValue(ColumnSpanProperty, value); }
    private static void CheckIndex(int value)
    { if (value < 0 || value >= MaxTracks) throw new ArgumentOutOfRangeException(nameof(value)); }
    private static void CheckSpan(int value)
    { if (value < 1 || value > MaxTracks) throw new ArgumentOutOfRangeException(nameof(value)); }

    public static readonly BindableProperty<DrawingGrid, double> RowSpacingProperty =
        BindableProperty<DrawingGrid, double>.Create(nameof(RowSpacing), 0d,
            validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingGrid, double> ColumnSpacingProperty =
        BindableProperty<DrawingGrid, double>.Create(nameof(ColumnSpacing), 0d,
            validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0,
            options: BindablePropertyOptions.AffectsMeasure);
    public double RowSpacing { get => GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }
    public double ColumnSpacing { get => GetValue(ColumnSpacingProperty); set => SetValue(ColumnSpacingProperty, value); }
    public static readonly BindableProperty<DrawingGrid, IList<RowDefinition>> RowDefinitionsProperty =
        BindableProperty<DrawingGrid, IList<RowDefinition>>.Create(nameof(RowDefinitions), null!,
            defaultValueCreator: owner => ((DrawingGrid)owner).defaultRows, validateValue: (_, value) => GridDefinitionObserver<RowDefinition>.IsValid(value),
            propertyChanged: (grid, _, value) => grid.ObserveRows(value));
    public static readonly BindableProperty<DrawingGrid, IList<ColumnDefinition>> ColumnDefinitionsProperty =
        BindableProperty<DrawingGrid, IList<ColumnDefinition>>.Create(nameof(ColumnDefinitions), null!,
            defaultValueCreator: owner => ((DrawingGrid)owner).defaultColumns, validateValue: (_, value) => GridDefinitionObserver<ColumnDefinition>.IsValid(value),
            propertyChanged: (grid, _, value) => grid.ObserveColumns(value));
    public IList<RowDefinition> RowDefinitions { get => GetValue(RowDefinitionsProperty); set => SetValue(RowDefinitionsProperty, value); }
    public IList<ColumnDefinition> ColumnDefinitions { get => GetValue(ColumnDefinitionsProperty); set => SetValue(ColumnDefinitionsProperty, value); }
    private GridDefinitionObserver<RowDefinition>? rowsObserver;
    private readonly RowDefinitionCollection defaultRows = new();
    private readonly ColumnDefinitionCollection defaultColumns = new();
    private GridDefinitionObserver<ColumnDefinition>? columnsObserver;
    private void ObserveRows(IList<RowDefinition> value)
    { rowsObserver?.Dispose(); rowsObserver = IsDisposed ? null : new(value, DefinitionsChanged); DefinitionsChanged(); }
    private void ObserveColumns(IList<ColumnDefinition> value)
    { columnsObserver?.Dispose(); columnsObserver = IsDisposed ? null : new(value, DefinitionsChanged); DefinitionsChanged(); }
    private readonly List<(BindableObject Definition, BindingBase Binding)> definitionBindings = new();
    private bool ContainsDefinition(BindableObject definition) => definition is RowDefinition row ? RowDefinitions.Contains(row) :
        definition is ColumnDefinition column && ColumnDefinitions.Contains(column);
    private void DefinitionsChanged()
    {
        if (IsDisposed) return;
        foreach (var item in definitionBindings.ToArray())
            if (!ContainsDefinition(item.Definition)) { definitionBindings.Remove(item); item.Binding.Dispose(); }
        InvalidateMeasure();
    }
    public void BindDefinition(BindableObject definition, BindableProperty property,
        DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingGrid));
        if (!ContainsDefinition(definition)) throw new ArgumentException("The definition must belong to this grid.");
        var binding = new DrawingGridDefinitionBinding(this, options, segments);
        definition.SetBinding(property, binding);
        definitionBindings.Add((definition, binding));
    }
    public void BindDefinitionResource(BindableObject definition, BindableProperty property, object key)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingGrid));
        if (!ContainsDefinition(definition)) throw new ArgumentException("The definition must belong to this grid.");
        var binding = new DynamicResourceBinding(this, key, null);
        definition.SetBinding(property, binding);
        definitionBindings.Add((definition, binding));
    }

    public DrawingGrid()
    {
        ObserveRows(RowDefinitions);
        ObserveColumns(ColumnDefinitions);
    }

    private static int Row(IDrawingElement child) => child is DrawingElement element ? GetRow(element) : 0;
    private static int Column(IDrawingElement child) => child is DrawingElement element ? GetColumn(element) : 0;
    private static int RowSpan(IDrawingElement child) => child is DrawingElement element ? GetRowSpan(element) : 1;
    private static int ColumnSpan(IDrawingElement child) => child is DrawingElement element ? GetColumnSpan(element) : 1;

    private IDrawingElement[] VisibleChildren() => Children.Where(child =>
        !child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, this)).ToArray();

    protected override Size MeasureOverride(Size constraint)
    {
        var budget = new Size(IsExplicitLayoutLength(Width) ? Math.Min(Width, constraint.Width) : constraint.Width,
            IsExplicitLayoutLength(Height) ? Math.Min(Height, constraint.Height) : constraint.Height);
        var layout = Compute(budget);
        return new Size(Math.Min(constraint.Width, IsExplicitLayoutLength(Width) ? Width : layout.Width),
            Math.Min(constraint.Height, IsExplicitLayoutLength(Height) ? Height : layout.Height));
    }

    protected override void ArrangeOverride(Size size)
    {
        var budget = new Size(IsExplicitLayoutLength(Width) ? Math.Min(Width, size.Width) : size.Width,
            IsExplicitLayoutLength(Height) ? Math.Min(Height, size.Height) : size.Height);
        var layout = Compute(budget);
        var x = Offsets(layout.Columns, ColumnSpacing);
        var y = Offsets(layout.Rows, RowSpacing);
        foreach (var child in VisibleChildren())
            child.Arrange(new Rect(x[Column(child)], y[Row(child)],
                SpanSize(layout.Columns, Column(child), ColumnSpan(child), ColumnSpacing),
                SpanSize(layout.Rows, Row(child), RowSpan(child), RowSpacing)));
        _arrangedTracks = (layout.Columns, layout.Rows, ColumnSpacing, RowSpacing, budget, DrawingFlowLayout.IsRightToLeft(this));
    }

    private (double[] Columns, double[] Rows, double ColumnSpacing, double RowSpacing, Size Size, bool RightToLeft)? _arrangedTracks;
    /// <summary>Read-only snapshot of the last successfully arranged tracks, in grid-local DIP.
    /// Includes implicit tracks and excludes spacing gaps. Does not measure or arrange the grid.</summary>
    public IReadOnlyList<Rect> GetArrangedTracks(Orientation axis)
    {
        if (axis is not (Orientation.Horizontal or Orientation.Vertical)) throw new ArgumentOutOfRangeException(nameof(axis));
        if (_arrangedTracks is not { } layout) return Array.Empty<Rect>();
        var horizontal = axis == Orientation.Horizontal; var sizes = horizontal ? layout.Columns : layout.Rows;
        var spacing = horizontal ? layout.ColumnSpacing : layout.RowSpacing; var result = new Rect[sizes.Length]; var offset = 0d;
        for (var index = 0; index < sizes.Length; index++) {
            result[index] = horizontal ? new Rect(layout.RightToLeft ? layout.Size.Width - offset - sizes[index] : offset, 0, sizes[index], layout.Size.Height) : new Rect(0, offset, layout.Size.Width, sizes[index]);
            offset += sizes[index] + spacing;
        }
        return Array.AsReadOnly(result);
    }

    private (double Width, double Height, double[] Columns, double[] Rows)? _computed;
    private Size _computedBudget;
    private uint _computedRevision;
    private (double Width, double Height, double[] Columns, double[] Rows) Compute(Size budget)
    {
        if (_computed is { } cached && _computedRevision == MeasureRevision && _computedBudget.Equals(budget)) return cached;
        var revision = MeasureRevision;
        var layout = ComputeTracks(budget);
        if (revision == MeasureRevision)
        { _computed = layout; _computedBudget = budget; _computedRevision = revision; }
        return layout;
    }
    private (double Width, double Height, double[] Columns, double[] Rows) ComputeTracks(Size budget)
    {
        var scope = BeginSharedSize();
        var children = VisibleChildren();
        var columns = ColumnDefinitions.Count;
        var rows = RowDefinitions.Count;
        foreach (var child in children)
        {
            columns = Math.Max(columns, checked(Column(child) + ColumnSpan(child)));
            rows = Math.Max(rows, checked(Row(child) + RowSpan(child)));
        }
        columns = Math.Max(1, columns); rows = Math.Max(1, rows);
        if (columns > MaxTracks || rows > MaxTracks)
            throw new InvalidOperationException("DrawingGrid exceeds the maximum track count.");

        GridLength ColumnLength(int i) => i < ColumnDefinitions.Count ? ColumnDefinitions[i].Width : GridLength.Star(1);
        GridLength RowLength(int i) => i < RowDefinitions.Count ? RowDefinitions[i].Height : GridLength.Star(1);
        double ColumnMin(int i) => i < ColumnDefinitions.Count ? ColumnDefinitions[i].MinWidth : 0;
        double RowMin(int i) => i < RowDefinitions.Count ? RowDefinitions[i].MinHeight : 0;
        double ColumnMax(int i) => i < ColumnDefinitions.Count ? ColumnDefinitions[i].MaxWidth : 0;
        double RowMax(int i) => i < RowDefinitions.Count ? RowDefinitions[i].MaxHeight : 0;
        string? ColumnGroup(int i) => scope is not null && i < ColumnDefinitions.Count ? ColumnDefinitions[i].SharedSizeGroup : null;
        string? RowGroup(int i) => scope is not null && i < RowDefinitions.Count ? RowDefinitions[i].SharedSizeGroup : null;

        // Auto tracks need natural content; finite star/fixed tracks must not probe a
        // spatial viewport at infinity. In particular nested document/list viewports
        // require a finite constraint even during the grid's first measurement pass.
        double Probe(IDrawingElement child, bool horizontal)
        {
            var first = horizontal ? Column(child) : Row(child);
            var span = horizontal ? ColumnSpan(child) : RowSpan(child);
            var pixels = (span - 1) * (horizontal ? ColumnSpacing : RowSpacing);
            var star = false;
            var auto = false;
            for (var index = first; index < first + span; index++)
            {
                var track = horizontal ? ColumnLength(index) : RowLength(index);
                var grouped = (horizontal ? ColumnGroup(index) : RowGroup(index)) is not null;
                if (track.IsAbsolute) pixels += track.Value;
                else if (track.IsAuto || grouped) auto = true;
                else star = true;
            }
            var available = horizontal ? budget.Width : budget.Height;
            if (star) return available;
            return auto ? double.PositiveInfinity : pixels;
        }

        bool NeedsIntrinsic(IDrawingElement child, bool horizontal)
        {
            var first = horizontal ? Column(child) : Row(child);
            var span = horizontal ? ColumnSpan(child) : RowSpan(child);
            var unbounded = double.IsPositiveInfinity(horizontal ? budget.Width : budget.Height);
            var needed = false;
            for (var index = first; index < first + span; index++)
            {
                var track = horizontal ? ColumnLength(index) : RowLength(index);
                var grouped = (horizontal ? ColumnGroup(index) : RowGroup(index)) is not null;
                if (track.IsStar && !grouped && !unbounded) return false;
                needed |= !track.IsAbsolute;
            }
            return needed;
        }
        var natural = new Dictionary<IDrawingElement, Size>(DrawingElementIdentityComparer.Instance);
        foreach (var child in children)
        {
            var intrinsic = NeedsIntrinsic(child, horizontal: true);
            if (intrinsic) child.Measure(Probe(child, true), Probe(child, false));
            natural.Add(child, intrinsic ? child.DesiredSize : Size.Zero);
        }
        var widths = Resolve(columns, budget.Width, ColumnSpacing, ColumnLength, ColumnMin, ColumnMax,
            children, Column, ColumnSpan, child => natural[child].Width, ColumnGroup, (i, g, n) => SharedMinimum(true, i, g, n));

        var widthConstrained = new Dictionary<IDrawingElement, Size>(DrawingElementIdentityComparer.Instance);
        foreach (var child in children)
        {
            var intrinsic = NeedsIntrinsic(child, horizontal: false);
            if (intrinsic) child.Measure(SpanSize(widths, Column(child), ColumnSpan(child), ColumnSpacing), Probe(child, false));
            widthConstrained.Add(child, intrinsic ? child.DesiredSize : Size.Zero);
        }
        var heights = Resolve(rows, budget.Height, RowSpacing, RowLength, RowMin, RowMax,
            children, Row, RowSpan, child => widthConstrained[child].Height, RowGroup, (i, g, n) => SharedMinimum(false, i, g, n));
        foreach (var child in children)
            child.Measure(SpanSize(widths, Column(child), ColumnSpan(child), ColumnSpacing),
                SpanSize(heights, Row(child), RowSpan(child), RowSpacing));

        var desiredWidth = ContentSize(budget.Width, ColumnSpacing, widths, ColumnLength, ColumnMin, ColumnMax,
            children, Column, ColumnSpan, static child => child.DesiredSize.Width, ColumnGroup);
        var desiredHeight = ContentSize(budget.Height, RowSpacing, heights, RowLength, RowMin, RowMax,
            children, Row, RowSpan, static child => child.DesiredSize.Height, RowGroup);
        EndSharedSize();
        return (desiredWidth, desiredHeight, widths, heights);
    }

    private static double[] Resolve(int count, double available, double spacing,
        Func<int, GridLength> length, Func<int, double> min, Func<int, double> max,
        IDrawingElement[] children, Func<IDrawingElement, int> start,
        Func<IDrawingElement, int> span, Func<IDrawingElement, double> desired,
        Func<int, string?> group, Func<int, string, double, double> shared)
    {
        var sizes = new double[count];
        var starAsAuto = double.IsPositiveInfinity(available);
        bool IsFlexibleStar(int i) => !starAsAuto && length(i).IsStar && group(i) is null;
        double weight = 0;
        for (var i = 0; i < count; i++)
        {
            var track = length(i);
            Validate(track, min(i), max(i));
            if (track.IsAbsolute) sizes[i] = Clamp(track.Value, min(i), max(i));
            // Zero stars still participate in star span rules. Reserve their minima
            // before distributing the remaining space among positive stars.
            else if (IsFlexibleStar(i) && track.Value > 0) weight += track.Value;
            else sizes[i] = min(i);
        }
        foreach (var child in children)
        {
            var i = start(child);
            if (span(child) == 1 && !length(i).IsAbsolute && !IsFlexibleStar(i))
                sizes[i] = Clamp(Math.Max(sizes[i], desired(child)), min(i), max(i));
        }
        // In intrinsic spans, grouped stars act as Auto. A finite, ungrouped star
        // takes the spanning demand later, without growing adjacent Auto tracks.
        ApplySpans(sizes, spacing, children, start, span, desired, min, max,
            (first, count) =>
            {
                for (var i = first; i < first + count; i++)
                    if (IsFlexibleStar(i)) return false;
                return true;
            }, i => length(i).IsAbsolute ? 0 : 1);

        Dictionary<string, double>? localGroups = null;
        for (var i = 0; i < count; i++)
        {
            if (group(i) is not { } name) continue;
            localGroups ??= new();
            localGroups.TryGetValue(name, out var localMax);
            localGroups[name] = Math.Max(localMax, Math.Max(sizes[i], shared(i, name, sizes[i])));
        }
        if (localGroups is not null)
            for (var i = 0; i < count; i++)
                if (group(i) is { } name) sizes[i] = localGroups[name];
        if (weight > 0)
        {
            var remaining = Math.Max(0, available - Total(sizes, spacing));
            for (var i = 0; i < count; i++)
                if (IsFlexibleStar(i) && length(i).Value > 0)
                    sizes[i] = Clamp(remaining * length(i).Value / weight, min(i), max(i));
        }
        if (sizes.Any(value => double.IsNaN(value) || double.IsInfinity(value)) ||
            double.IsNaN(Total(sizes, spacing)) || double.IsInfinity(Total(sizes, spacing)))
            throw new InvalidOperationException("DrawingGrid requires finite track extents.");
        return sizes;
    }

    private static double ContentSize(double available, double spacing, double[] sizes,
        Func<int, GridLength> length, Func<int, double> min, Func<int, double> max,
        IDrawingElement[] children, Func<IDrawingElement, int> start,
        Func<IDrawingElement, int> span, Func<IDrawingElement, double> desired, Func<int, string?> group)
    {
        if (double.IsPositiveInfinity(available)) return Total(sizes, spacing);
        bool IsFlexibleStar(int i) => length(i).IsStar && group(i) is null;
        double[]? content = null;
        for (var i = 0; i < sizes.Length; i++)
        {
            if (!IsFlexibleStar(i)) continue;
            content ??= (double[])sizes.Clone();
            content[i] = min(i);
        }
        if (content is null) return Total(sizes, spacing);
        foreach (var child in children)
        {
            var i = start(child);
            if (span(child) == 1 && IsFlexibleStar(i))
                content[i] = Clamp(Math.Max(content[i], desired(child)), min(i), max(i));
        }
        ApplySpans(content, spacing, children, start, span, desired, min, max,
            include: null, i => IsFlexibleStar(i) ? length(i).Value : 0);
        return Total(content, spacing);
    }

    private static void ApplySpans(double[] sizes, double spacing,
        IDrawingElement[] children, Func<IDrawingElement, int> start, Func<IDrawingElement, int> span,
        Func<IDrawingElement, double> desired, Func<int, double> min, Func<int, double> max,
        Func<int, int, bool>? include, Func<int, double> weight)
    {
        Dictionary<(int Start, int Span), double>? demands = null;
        foreach (var child in children)
        {
            var count = span(child);
            if (count <= 1) continue;
            var first = start(child);
            if (include?.Invoke(first, count) == false) continue;
            var extent = desired(child);
            if (extent <= SpanSize(sizes, first, count, spacing)) continue;
            demands ??= new();
            var key = (first, count);
            demands.TryGetValue(key, out var previous);
            demands[key] = Math.Max(previous, extent);
        }
        if (demands is null) return;
        // Settle narrower spans before overlapping wider spans. A repeated child
        // range contributes its largest desired extent rather than their sum.
        foreach (var demand in demands.OrderBy(entry => entry.Key.Span).ThenBy(entry => entry.Key.Start))
        {
            var (first, count) = demand.Key;
            var deficit = demand.Value - SpanSize(sizes, first, count, spacing);
            GrowSpan(sizes, first, count, deficit, min, max, weight);
        }
    }

    private static void GrowSpan(double[] sizes, int first, int count, double deficit,
        Func<int, double> min, Func<int, double> max, Func<int, double> weight)
    {
        double Capacity(int i) => max(i) > 0 ? Math.Max(0, Math.Max(min(i), max(i)) - sizes[i]) : double.PositiveInfinity;

        while (deficit > 0)
        {
            var totalWeight = 0d;
            for (var i = first; i < first + count; i++)
                if (Capacity(i) > 0) totalWeight += weight(i);
            if (totalWeight <= 0) return;
            var remaining = 0d;
            for (var i = first; i < first + count; i++)
            {
                var capacity = Capacity(i);
                if (capacity <= 0) continue;
                var share = deficit * (weight(i) / totalWeight);
                var increase = Math.Min(share, capacity);
                sizes[i] += increase;
                remaining += share - increase;
            }
            if (remaining >= deficit) return;
            deficit = remaining;
        }
    }

    private static void Validate(GridLength length, double min, double max)
    {
        if (length.GridUnitType is not (GridUnitType.Auto or GridUnitType.Pixel or GridUnitType.Star) ||
            double.IsNaN(length.Value) || double.IsInfinity(length.Value) ||
            (length.IsStar && length.Value < 0) || (length.IsAbsolute && length.Value < 0) ||
            double.IsNaN(min) || double.IsInfinity(min) || min < 0 ||
            double.IsNaN(max) || double.IsInfinity(max) || max < 0)
            throw new InvalidOperationException("DrawingGrid has an invalid track definition.");
    }
    private static double Clamp(double value, double min, double max) => Math.Max(min, max > 0 ? Math.Min(max, value) : value);
    private static double Total(double[] sizes, double spacing) => sizes.Sum() + spacing * Math.Max(0, sizes.Length - 1);
    private static double SpanSize(double[] sizes, int start, int span, double spacing)
    {
        double result = spacing * (span - 1);
        for (var i = start; i < start + span; i++) result += sizes[i];
        return result;
    }
    private static double[] Offsets(double[] sizes, double spacing)
    {
        var offsets = new double[sizes.Length];
        for (var i = 1; i < sizes.Length; i++) offsets[i] = offsets[i - 1] + sizes[i - 1] + spacing;
        return offsets;
    }

    protected override void OnDispose()
    {
        _arrangedTracks = null;
        LeaveSharedScope();
        // Definitions are caller-owned and may outlive the grid. Drop our change listeners.
        rowsObserver?.Dispose(); columnsObserver?.Dispose();
        List<Exception>? failures = null;
        foreach (var item in definitionBindings.ToArray())
            try { item.Binding.Dispose(); }
            catch (Exception error) { (failures ??= new()).Add(error); }
        definitionBindings.Clear();
        try { base.OnDispose(); }
        catch (Exception error) { (failures ??= new()).Add(error); }
        if (failures is not null) throw new AggregateException(failures);
    }

}
