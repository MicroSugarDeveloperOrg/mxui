using System.ComponentModel;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
/// <summary>Inline spacing layout over borrowed children or generated data items. No skin dependency.</summary>
/// <remarks>Markup children are layout children (Children), not the data Items of its ItemsControl base.</remarks>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Children))]
public class DrawingSpace : DrawingItemsControl, IDrawingSpace
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingSpace);
    public override Type? ChildClipStateOwner => typeof(DrawingSpace);
    static DrawingSpace() => OrientationProperty.OverrideMetadata<DrawingSpace, Orientation>(Orientation.Horizontal);
    public static readonly BindableProperty<DrawingSpace, DrawingSpacingSize> SizeProperty = BindableProperty<DrawingSpace, DrawingSpacingSize>.Create(nameof(Size), DrawingSpacingSize.Small, validateValue: static (_, value) => value >= DrawingSpacingSize.Small && value <= DrawingSpacingSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingSpacingSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public static readonly BindableProperty<DrawingSpace, double?> ColumnSpacingProperty = BindableProperty<DrawingSpace, double?>.Create(nameof(ColumnSpacing), null, validateValue: static (_, value) => value is null || value >= 0 && !double.IsInfinity(value.Value), options: BindablePropertyOptions.AffectsMeasure);
    public double? ColumnSpacing { get => GetValue(ColumnSpacingProperty); set => SetValue(ColumnSpacingProperty, value); }
    public static readonly BindableProperty<DrawingSpace, double?> RowSpacingProperty = BindableProperty<DrawingSpace, double?>.Create(nameof(RowSpacing), null, validateValue: static (_, value) => value is null || value >= 0 && !double.IsInfinity(value.Value), options: BindablePropertyOptions.AffectsMeasure);
    public double? RowSpacing { get => GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }
    public static readonly BindableProperty<DrawingSpace, bool> WrapProperty = BindableProperty<DrawingSpace, bool>.Create(nameof(Wrap), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool Wrap { get => GetValue(WrapProperty); set => SetValue(WrapProperty, value); }
    public static readonly BindableProperty<DrawingSpace, SpaceAlignment> AlignmentProperty = BindableProperty<DrawingSpace, SpaceAlignment>.Create(nameof(Alignment), SpaceAlignment.Auto, validateValue: static (_, value) => value >= SpaceAlignment.Auto && value <= SpaceAlignment.Stretch, options: BindablePropertyOptions.AffectsMeasure);
    public SpaceAlignment Alignment { get => GetValue(AlignmentProperty); set => SetValue(AlignmentProperty, value); }
    public static readonly BindableProperty<DrawingSpace, IDrawingDataTemplate?> SeparatorTemplateProperty = BindableProperty<DrawingSpace, IDrawingDataTemplate?>.Create(nameof(SeparatorTemplate), null, propertyChanged: static (control, _, _) => control.ClearSeparators(), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? SeparatorTemplate { get => GetValue(SeparatorTemplateProperty); set => SetValue(SeparatorTemplateProperty, value); }
    public static readonly BindableProperty<DrawingSpace, Func<object?, string?>?> ItemTextSelectorProperty = BindableProperty<DrawingSpace, Func<object?, string?>?>.Create(nameof(ItemTextSelector), null, propertyChanged: static (control, _, _) => control.RefreshItems(), options: BindablePropertyOptions.AffectsMeasure);
    public Func<object?, string?>? ItemTextSelector { get => GetValue(ItemTextSelectorProperty); set => SetValue(ItemTextSelectorProperty, value); }
    public static readonly BindableProperty<DrawingElement, double?> BaselineProperty = BindableProperty<DrawingElement, double?>.CreateAttached("SpaceBaseline", null,
        validateValue: static (_, value) => value is null || value >= 0 && !double.IsInfinity(value.Value), options: BindablePropertyOptions.AffectsParentMeasure);
    public static double? GetBaseline(DrawingElement child) => child.GetValue(BaselineProperty);
    public static void SetBaseline(DrawingElement child, double? value) => child.SetValue(BaselineProperty, value);
    private readonly List<Separator> _separators = new();
    private readonly HashSet<IDrawingElement> _directLogical = new();
    private bool _changingChildren, _childrenPending, _syncing;
    private IDrawingDataTemplate? _fallback;
    protected override IDrawingDataTemplate DefaultDataTemplate => _fallback ??= new DrawingDataTemplate(data => new ProjectedText(this, data));
    public DrawingSpace() => Children.ContentsChanged += ChildrenChanged;
    private void ChildrenChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        if (_changingChildren) { _childrenPending = true; return; }
        _changingChildren = true;
        try
        {
            var passes = 0;
            do
            {
                _childrenPending = false;
                foreach (var old in _directLogical.Where(child => !Children.Contains(child)).ToArray()) { _directLogical.Remove(old); LogicalOnlyChildren.Remove(old); }
                foreach (var child in DrawingElementCollection.SnapshotOf(Children))
                    if (!child.IsDisposed && ReferenceEquals(child.VisualParent, this) && child.LogicalParent is null && child.TemplatedParent is null && !ReferenceEquals(child, ItemsPanelRoot) && !_separators.Any(separator => ReferenceEquals(separator.Visual, child)))
                    { _directLogical.Add(child); LogicalOnlyChildren.Add(child); }
                if (++passes > 16 && _childrenPending) throw new InvalidOperationException("Space logical children did not settle.");
            } while (_childrenPending && !IsDisposed);
        }
        finally { _changingChildren = false; }
    }
    private IDrawingElement[] LayoutItems() => DrawingElementCollection.SnapshotOf(Children).Where(child => !child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, this) && !_separators.Any(separator => ReferenceEquals(separator.Visual, child))).ToArray();
    private static object? Data(IDrawingElement child) => child is DrawingItemContainer container ? container.Item : child;
    private sealed record Separator(IDrawingElement Before, IDrawingElement After, IDrawingElement Visual, Orientation Orientation, IDrawingDataTemplate Template, int Index);
    private void ClearSeparators()
    {
        var old = _separators.ToArray(); _separators.Clear();
        var cleanup = new DrawingNotificationBatch();
        foreach (var separator in old) cleanup.Run(() => Retire(separator.Visual));
        cleanup.ThrowIfAny();
    }
    private void Retire(IDrawingElement visual) { try { visual.Dispose(); } finally { Children.Remove(visual); LogicalOnlyChildren.Remove(visual); } }
    private void SynchronizeSeparators(IDrawingElement[] items)
    {
        if (_syncing || IsDisposed) return;
        _syncing = true; _changingChildren = true;
        try
        {
            using var update = DrawingUpdates.Begin(this); using var styles = DrawingStyles.BeginUpdate();
            var old = new List<Separator>(_separators); var next = new List<Separator>(); var template = SeparatorTemplate;
            if (template is not null && ItemsPanelRoot is null)
                for (var i = 1; i < items.Length && !IsDisposed; i++)
                {
                    var before = items[i - 1]; var after = items[i];
                    var separator = old.FirstOrDefault(value => !value.Visual.IsDisposed && ReferenceEquals(value.Before, before) && ReferenceEquals(value.After, after) && value.Orientation == Orientation && ReferenceEquals(value.Template, template) && value.Index == i - 1);
                    if (separator is null)
                    {
                        var visual = DrawingTree.CreateDataTemplate(template, new DrawingSpaceSeparatorInfo(Data(before), Data(after), i - 1, Orientation), this);
                        if (visual.IsDisposed || visual is IDrawingRoot || visual.VisualParent is not null || visual.LogicalParent is not null || visual.TemplatedParent is not null || items.Any(item => ReferenceEquals(item, visual)))
                            throw new InvalidOperationException("SeparatorTemplate must create a fresh detached visual.");
                        separator = new(before, after, visual, Orientation, template, i - 1); _separators.Add(separator);
                        if (IsDisposed || !ReferenceEquals(template, SeparatorTemplate)) { _separators.Remove(separator); visual.Dispose(); break; }
                        if (visual is DrawingElement element) element.DataContext = new DrawingSpaceSeparatorInfo(Data(before), Data(after), i - 1, Orientation);
                        LogicalOnlyChildren.Add(visual);
                        if (IsDisposed || visual.IsDisposed || !ReferenceEquals(template, SeparatorTemplate)) { _separators.Remove(separator); Retire(visual); break; }
                        Children.Add(visual);
                    }
                    old.Remove(separator); next.Add(separator);
                }
            if (!IsDisposed)
            { foreach (var separator in old) { _separators.Remove(separator); Retire(separator.Visual); } _separators.Clear(); _separators.AddRange(next); }
        }
        finally { _syncing = false; _changingChildren = false; ChildrenChanged(this, EventArgs.Empty); }
    }
    private sealed class ProjectedText : DrawingTextBlock
    {
        private readonly DrawingSpace _owner; private readonly object? _item; private readonly INotifyPropertyChanged? _changes;
        public ProjectedText(DrawingSpace owner, object? item)
        { _owner = owner; _item = item; Text = owner.ItemTextSelector?.Invoke(item) ?? item?.ToString() ?? ""; Theme = null; _changes = item as INotifyPropertyChanged; if (_changes is not null) _changes.PropertyChanged += Changed; }
        private void Changed(object? sender, PropertyChangedEventArgs e)
        { if (!IsDisposed) Text = _owner.ItemTextSelector?.Invoke(_item) ?? _item?.ToString() ?? ""; }
        protected override void OnDispose() { if (_changes is not null) _changes.PropertyChanged -= Changed; base.OnDispose(); }
    }
    private sealed class Row
    {
        public readonly List<(IDrawingElement Item, IDrawingElement? Separator, double Main, double Cross, double Baseline)> Items = new();
        public double Main, Cross, Ascent, Descent;
    }
    private static double? FindBaseline(IDrawingElement child)
    {
        if (child is DrawingElement element && GetBaseline(element) is { } explicitBaseline) return explicitBaseline;
        if (child is IDrawingBaselineProvider provider && provider.BaselineOffset is { } baseline) return baseline;
        if (child is IDrawingContainer container)
            foreach (var descendant in DrawingElementCollection.SnapshotOf(container.Children))
                if (!descendant.IsDisposed && descendant.IsVisible && FindBaseline(descendant) is { } offset)
                    return (descendant is DrawingElement visual ? visual.LayoutRect.Y : 0) + offset;
        return null;
    }
    private Size Layout(Size size, bool arrange)
    {
        var items = LayoutItems(); SynchronizeSeparators(items);
        var horizontal = Orientation == Orientation.Horizontal; var wrap = horizontal && Wrap;
        var gap = horizontal ? ColumnSpacing ?? Spacing : RowSpacing ?? Spacing; var rowGap = RowSpacing ?? Spacing;
        var alignment = Alignment == SpaceAlignment.Auto ? horizontal ? SpaceAlignment.Center : SpaceAlignment.Start : Alignment;
        var rows = new List<Row>(); var row = new Row(); rows.Add(row);
        foreach (var item in items)
        {
            if (item.IsDisposed || !ReferenceEquals(item.VisualParent, this)) continue;
            item.Measure(horizontal && !wrap ? double.PositiveInfinity : size.Width, horizontal ? size.Height : double.PositiveInfinity);
            var main = horizontal ? item.DesiredSize.Width : item.DesiredSize.Height;
            var cross = horizontal ? item.DesiredSize.Height : item.DesiredSize.Width;
            var separator = row.Items.Count == 0 ? null : _separators.FirstOrDefault(value => ReferenceEquals(value.After, item))?.Visual;
            separator?.Measure(horizontal ? double.PositiveInfinity : size.Width, horizontal ? size.Height : double.PositiveInfinity);
            var sepMain = separator is null ? 0 : horizontal ? separator.DesiredSize.Width : separator.DesiredSize.Height;
            var advance = row.Items.Count == 0 ? 0 : separator is null ? gap : 2 * gap + sepMain;
            if (wrap && row.Items.Count > 0 && row.Main + advance + main > size.Width)
            { row = new Row(); rows.Add(row); advance = 0; separator = null; }
            var baseline = horizontal && alignment == SpaceAlignment.Baseline ? Math.Min(cross, (FindBaseline(item) ?? cross) + (item is DrawingElement element ? element.Margin.Top : 0)) : cross;
            row.Items.Add((item, separator, main, cross, baseline)); row.Main += advance + main;
            row.Ascent = Math.Max(row.Ascent, baseline); row.Descent = Math.Max(row.Descent, cross - baseline);
            row.Cross = Math.Max(row.Cross, cross);
            if (separator is not null) row.Cross = Math.Max(row.Cross, horizontal ? separator.DesiredSize.Height : separator.DesiredSize.Width);
            if (horizontal && alignment == SpaceAlignment.Baseline) row.Cross = Math.Max(row.Cross, row.Ascent + row.Descent);
        }
        var mainSize = rows.Max(value => value.Main); var crossSize = rows.Sum(value => value.Cross) + Math.Max(0, rows.Count - 1) * rowGap;
        if (arrange)
        {
            var usedSeparators = new HashSet<IDrawingElement>(); double crossOffset = 0;
            foreach (var line in rows)
            {
                var lineCross = rows.Count == 1 && !wrap ? horizontal ? size.Height : size.Width : line.Cross; double offset = 0; var count = 0;
                foreach (var (item, separator, main, cross, baseline) in line.Items)
                {
                    if (count++ > 0)
                    {
                        offset += gap;
                        if (separator is not null)
                        {
                            var sm = horizontal ? separator.DesiredSize.Width : separator.DesiredSize.Height; var sc = horizontal ? separator.DesiredSize.Height : separator.DesiredSize.Width;
                            var sy = crossOffset + Math.Max(0, (lineCross - sc) / 2);
                            separator.Arrange(horizontal ? new Rect(offset, sy, sm, sc) : new Rect(sy, offset, sc, sm)); usedSeparators.Add(separator); offset += sm + gap;
                        }
                    }
                    var shift = alignment == SpaceAlignment.End ? lineCross - cross : alignment == SpaceAlignment.Center ? (lineCross - cross) / 2 : horizontal && alignment == SpaceAlignment.Baseline ? line.Ascent - baseline : 0;
                    var extent = alignment == SpaceAlignment.Stretch ? lineCross : cross;
                    item.Arrange(horizontal ? new Rect(offset, crossOffset + Math.Max(0, shift), main, extent) : new Rect(Math.Max(0, shift), offset, extent, main)); offset += main;
                }
                crossOffset += line.Cross + rowGap;
            }
            foreach (var separator in _separators) if (!usedSeparators.Contains(separator.Visual)) separator.Visual.Arrange(new Rect());
        }
        return horizontal ? new(Math.Min(size.Width, mainSize), Math.Min(size.Height, crossSize)) : new(Math.Min(size.Width, crossSize), Math.Min(size.Height, mainSize));
    }
    protected override Size MeasureOverride(Size constraint)
    { if (ItemsPanelRoot is not null) { ClearSeparators(); return base.MeasureOverride(constraint); } return Layout(constraint, false); }
    protected override void ArrangeOverride(Size size)
    { if (ItemsPanelRoot is not null) base.ArrangeOverride(size); else Layout(size, true); }
    protected override void OnDispose()
    { Children.ContentsChanged -= ChildrenChanged; try { ClearSeparators(); } finally { _directLogical.Clear(); base.OnDispose(); } }
}
