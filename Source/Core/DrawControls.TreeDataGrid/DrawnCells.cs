using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Stateless renderer. The template's cells presenter owns bounded layout resources and all appearance values.</summary>
public sealed class DrawingTreeDataGridTextCellRenderer : DrawingTreeDataGridCellRenderer
{
    internal static readonly DrawingTreeDataGridTextCellRenderer Instance = new();
    public override Size MeasureContent(DrawingControl owner, object? value, Size constraint) => owner is DrawingTreeDataGridCellsPresenter presenter ? presenter.CurrentDrawnLayout?.Metrics.Size ?? default : default;
    public override void RenderContent(DrawingControl owner, IDrawingContext context, object? value, Rect bounds, bool selected)
    {
        if (owner is not DrawingTreeDataGridCellsPresenter presenter || context is not ITextLayoutContext text)
            return;
        var layout = presenter.PrepareCurrentDrawn(text, bounds.Width);
        if (layout is null)
            return;
        var padding = presenter.CellPadding;
        var brush = selected ? presenter.SelectedForeground ?? presenter.Foreground : presenter.Foreground;
        if (brush is null)
            return;
        var y = bounds.Y + padding.Top + Math.Max(0, (bounds.Height - padding.Top - padding.Bottom - layout.Metrics.Size.Height) / 2);
        DrawingTextRendering.Draw(text, layout, new Point(bounds.X + padding.Left, y), brush, presenter);
    }

    public override DrawingControl CreateEditControl(object? value) => new DrawingTextBox
    {
        Text = Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty
    };
    public override void CommitEdit(DrawingControl editor)
    {
        if (editor is not IDrawingTextEditorPart)
            throw new ArgumentException("Expected a text editor.", nameof(editor));
    }
}

public partial class DrawingTreeDataGridCellsPresenter : IDrawingRenderPreparation, IDrawingHitTestElement
{
    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?> ForegroundProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?> SelectedForegroundProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?>.Create(nameof(SelectedForeground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? SelectedForeground { get => GetValue(SelectedForegroundProperty); set => SetValue(SelectedForegroundProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, Thickness> CellPaddingProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, Thickness>.Create(nameof(CellPadding), Thickness.Zero, validateValue: static (_, value) => value.Left >= 0 && value.Top >= 0 && value.Right >= 0 && value.Bottom >= 0 && !double.IsInfinity(value.Left + value.Top + value.Right + value.Bottom) && !double.IsNaN(value.Left + value.Top + value.Right + value.Bottom), options: BindablePropertyOptions.AffectsMeasure);
    public Thickness CellPadding { get => GetValue(CellPaddingProperty); set => SetValue(CellPaddingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?> SelectedBackgroundProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?>.Create(nameof(SelectedBackground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? SelectedBackground { get => GetValue(SelectedBackgroundProperty); set => SetValue(SelectedBackgroundProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?> LineBrushProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, Brush?>.Create(nameof(LineBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, double> LineThicknessProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, double>.Create(nameof(LineThickness), 0d, validateValue: static (_, value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsRender);
    public double LineThickness { get => GetValue(LineThicknessProperty); set => SetValue(LineThicknessProperty, value); }

    private sealed class DrawnEntry(DrawingTreeDataGridColumn column, IDrawingTreeDataGridRowModel row, object? value) : IDisposable
    {
        internal readonly DrawingTreeDataGridColumn Column = column;
        internal readonly IDrawingTreeDataGridRowModel Row = row;
        internal readonly DrawingTreeDataGridBinding? Binding = column.ValueBinding;
        internal object? Value = value;
        internal TextLayout? Layout;
        internal IDisposable? Observation;
        public void Dispose()
        {
            Observation?.Dispose();
            Observation = null;
            Layout?.Dispose();
            Layout = null;
            Value = null;
        }
    }

    private readonly Dictionary<int, DrawnEntry> _drawn = new();
    private readonly HashSet<int> _materialized = new();
    private readonly Dictionary<int, Rect> _drawnGeometry = new();
    private double _drawnFrozenWidth;
    private int _drawnFrozenCount;
    private int _drawingColumn = -1;
    private double _measuredControlHeight;
    internal TextLayout? CurrentDrawnLayout => _drawn.TryGetValue(_drawingColumn, out var entry) ? entry.Layout : null;

    private static bool NativeCellElements(DrawingTreeDataGrid owner) =>
        DrawingTree.GetVisualTreeRoot(owner) is DrawingScene scene &&
        scene.GetRenderFeature<IDrawingNativeTablePresentationFeature>()?.RequiresRealizedCellElements == true;
    private bool DrawColumn(DrawingTreeDataGrid owner, DrawingTreeDataGridColumn column, int index) =>
        !NativeCellElements(owner) && !owner.PreferCellTemplates && column.CellRenderer is not null && !_materialized.Contains(index);
    private bool SynchronizeDrawn(HashSet<int> desired, DrawingTreeDataGrid owner, IDrawingTreeDataGridRowModel row, Func<bool> current)
    {
        _materialized.IntersectWith(desired);
        foreach (var index in _drawn.Keys.Where(index => !desired.Contains(index) || index >= owner.Columns.Count || !DrawColumn(owner, owner.Columns[index], index) || !ReferenceEquals(_drawn[index].Column, owner.Columns[index]) || !ReferenceEquals(_drawn[index].Binding, owner.Columns[index].ValueBinding) || _drawn[index].Row.ModelIndexPath != row.ModelIndexPath || !ReferenceEquals(_drawn[index].Row.Model, row.Model)).ToArray())
        {
            _drawn[index].Dispose();
            _drawn.Remove(index);
            InvalidateVisual();
        }

        foreach (var index in desired)
        {
            if (!current())
                return false;
            var column = owner.Columns[index];
            var drawn = DrawColumn(owner, column, index);
            if (!current())
                return false;
            if (!drawn || _drawn.ContainsKey(index))
                continue;
            var value = column.Read(row.Model);
            if (!current())
                return false;
            var entry = new DrawnEntry(column, row, value);
            _drawn.Add(index, entry);
            InvalidateVisual();
            if (column.ValueBinding is { } binding)
            {
                var weak = new WeakReference<DrawingTreeDataGridCellsPresenter>(this);
                entry.Observation = binding.Observe(row.Model, () =>
                {
                    if (weak.TryGetTarget(out var presenter) && presenter._drawn.TryGetValue(index, out var live) && ReferenceEquals(live, entry))
                    {
                        entry.Value = column.Read(row.Model);
                        entry.Layout?.Dispose();
                        entry.Layout = null;
                        presenter.InvalidateMeasure();
                        presenter.InvalidateVisual();
                    }
                });
            }
        }

        UpdateDrawnGeometry(owner, LayoutRect.Size);
        return current();
    }

    private void UpdateDrawnGeometry(DrawingTreeDataGrid owner, Size size)
    {
        var changed = _drawn.Count > 0 && (_drawnFrozenWidth != owner.ColumnLayout.FrozenWidth || _drawnFrozenCount != owner.EffectiveFrozenColumnCount);
        _drawnFrozenWidth = owner.ColumnLayout.FrozenWidth;
        _drawnFrozenCount = owner.EffectiveFrozenColumnCount;
        var viewport = owner.RowsPresenter?.Viewport ?? default;
        foreach (var index in _drawnGeometry.Keys.Where(index => !_drawn.ContainsKey(index)).ToArray())
        {
            _drawnGeometry.Remove(index);
            changed = true;
        }

        foreach (var index in _drawn.Keys)
        {
            if (index >= owner.ColumnLayout.Widths.Length)
                continue;
            var width = owner.ColumnLayout.Widths[index];
            var x = owner.ColumnLayout.X(index, viewport, owner.EffectiveFrozenColumnCount);
            if (FlowDirection == DrawingFlowDirection.RightToLeft)
                x = size.Width - x - width;
            var bounds = new Rect(x, 0, width, size.Height);
            if (!_drawnGeometry.TryGetValue(index, out var previous) || previous != bounds)
            {
                _drawnGeometry[index] = bounds;
                changed = true;
            }
        }

        if (changed)
            InvalidateVisual();
    }

    internal TextLayout? PrepareCurrentDrawn(ITextLayoutContext text, double width) =>
        PrepareCurrentDrawn(text, width, out _);

    private TextLayout? PrepareCurrentDrawn(ITextLayoutContext text, double width, out bool measureChanged)
    {
        measureChanged = false;
        if (!_drawn.TryGetValue(_drawingColumn, out var entry))
            return null;
        var column = entry.Column.ValueColumn as DrawingTreeDataGridTextColumn;
        var padding = CellPadding;
        var value = column?.StringFormat is { } format ? string.Format(column.Culture, format, entry.Value) : Convert.ToString(entry.Value, column?.Culture ?? CultureInfo.CurrentCulture) ?? string.Empty;
        var request = new TextLayoutRequest(value, EffectiveFont, new Size(Math.Max(0, width - padding.Left - padding.Right), double.PositiveInfinity), column?.TextWrapping ?? TextLayoutWrapping.NoWrap, column?.TextAlignment ?? TextLayoutAlignment.Start, column?.TextTrimming ?? TextLayoutTrimming.None, FlowDirection == DrawingFlowDirection.RightToLeft ? TextLayoutDirection.RightToLeft : TextLayoutDirection.Auto);
        if (DrawingSnapshotText.TryGetLayout(text, request, out var snapshot)) return snapshot;
        if (entry.Layout?.Request.Equals(request) == true && !entry.Layout.IsDisposed)
            return entry.Layout;
        var previousHeight = entry.Layout?.Metrics.Size.Height ?? 0;
        var layout = text.CreateTextLayout(request);
        entry.Layout?.Dispose();
        entry.Layout = layout;
        var verticalPadding = padding.Top + padding.Bottom;
        measureChanged = Math.Max(_measuredControlHeight, previousHeight + verticalPadding) !=
            Math.Max(_measuredControlHeight, layout.Metrics.Size.Height + verticalPadding);
        if (entry.Column.Width.IsAuto && _row?.Owner is { } owner)
        {
            using var natural = text.CreateTextLayout(new TextLayoutRequest(value, EffectiveFont));
            measureChanged |= owner.ColumnLayout.Report(entry.Column,
                Math.Max(natural.Metrics.Size.Width, layout.Metrics.Size.Width) + padding.Left + padding.Right);
        }

        // Replacing the glyphs alone does not require a second scene layout pass.
        if (measureChanged) InvalidateMeasure();

        return layout;
    }

    public bool PrepareRender(IDrawingContext context)
    {
        if (context is not ITextLayoutContext text || _row?.Owner is not { } owner)
            return false;
        // A surface can attach after the first layout. Change presentation in
        // framework preparation, never by mutating an application's preference.
        if (_drawn.Count != 0 && NativeCellElements(owner)) { Synchronize(false); return true; }
        var changed = false;
        foreach (var pair in _drawn.ToArray())
        {
            _drawingColumn = pair.Key;
            if (pair.Value.Column.CellRenderer is not DrawingTreeDataGridTextCellRenderer)
                continue;
            PrepareCurrentDrawn(text, owner.ColumnLayout.Widths[pair.Key], out var measureChanged);
            changed |= measureChanged;
        }

        _drawingColumn = -1;
        return changed;
    }

    private double MeasureDrawn(Size constraint)
    {
        var height = 0d;
        foreach (var pair in _drawn)
        {
            _drawingColumn = pair.Key;
            var measured = pair.Value.Column.CellRenderer!.MeasureContent(this, pair.Value.Value, new Size(pair.Value.Column.ActualWidth, constraint.Height));
            height = Math.Max(height, measured.Height + CellPadding.Top + CellPadding.Bottom);
        }

        _drawingColumn = -1;
        return height;
    }

    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (_row?.Owner is not { } owner)
            return;
        var viewport = owner.RowsPresenter?.Viewport ?? default;
        foreach (var pair in _drawn.OrderByDescending(pair => pair.Key).ToArray())
        {
            _drawingColumn = pair.Key;
            if (pair.Key >= owner.ColumnLayout.Widths.Length || !_drawn.TryGetValue(pair.Key, out var live) || !ReferenceEquals(live, pair.Value))
                break;
            var x = owner.ColumnLayout.X(pair.Key, viewport, owner.EffectiveFrozenColumnCount);
            var width = owner.ColumnLayout.Widths[pair.Key];
            if (FlowDirection == DrawingFlowDirection.RightToLeft)
                x = LayoutRect.Width - x - width;
            var bounds = new Rect(x, 0, width, LayoutRect.Height);
            using var saved = context.Save();
            var left = pair.Key < owner.EffectiveFrozenColumnCount ? 0 : owner.ColumnLayout.FrozenWidth;
            if (FlowDirection == DrawingFlowDirection.RightToLeft)
            {
                var right = pair.Key < owner.EffectiveFrozenColumnCount ? LayoutRect.Width : LayoutRect.Width - owner.ColumnLayout.FrozenWidth;
                context.ClipRectangle(new Rect(Math.Max(0, bounds.X), 0, Math.Max(0, Math.Min(right, bounds.Right) - Math.Max(0, bounds.X)), bounds.Height));
            }
            else
                context.ClipRectangle(new Rect(Math.Max(left, bounds.X), 0, Math.Max(0, bounds.Right - Math.Max(left, bounds.X)), bounds.Height));
            var selected = owner.Selection?.CellSelected(pair.Key, _row.RowModel!.ModelIndexPath) == true;
            if (selected && SelectedBackground is { } background)
                DrawingPaint.FillRectangle(context, bounds, background);
            pair.Value.Column.CellRenderer!.RenderContent(this, context, pair.Value.Value, bounds, selected);
            if (LineBrush is { } lineBrush && LineThickness > 0)
            {
                var line = Math.Min(LineThickness, Math.Min(bounds.Width, bounds.Height));
                if ((GridLinesVisibility & DrawingTreeDataGridGridLinesVisibility.Horizontal) != 0)
                    DrawingPaint.FillRectangle(context, new Rect(bounds.X, bounds.Bottom - line, bounds.Width, line), lineBrush);
                if ((GridLinesVisibility & DrawingTreeDataGridGridLinesVisibility.Vertical) != 0)
                    DrawingPaint.FillRectangle(context, new Rect(FlowDirection == DrawingFlowDirection.RightToLeft ? bounds.X : bounds.Right - line, bounds.Y, line, bounds.Height), lineBrush);
            }
        }

        _drawingColumn = -1;
    }

    private void ClearDrawn()
    {
        foreach (var entry in _drawn.Values)
            entry.Dispose();
        _drawn.Clear();
        _drawnGeometry.Clear();
        _materialized.Clear();
        _drawingColumn = -1;
    }

    public override void ReleaseDrawingResources()
    {
        foreach (var entry in _drawn.Values)
        {
            entry.Layout?.Dispose();
            entry.Layout = null;
        }

        base.ReleaseDrawingResources();
    }

    public override DrawingControl? BringIntoView(int index, Rect? rect = null)
    {
        if (_row?.Owner is not { } owner || index < 0 || index >= owner.Columns.Count)
            return null;
        _materialized.Add(index);
        Synchronize();
        UpdateLayout();
        return TryGetElement(index);
    }

    public bool ContainsPoint(Point point)
    {
        if (point.Y < 0 || point.Y >= LayoutRect.Height || _row?.Owner is not { } owner)
            return false;
        var viewport = owner.RowsPresenter?.Viewport ?? default;
        foreach (var index in _drawn.Keys)
        {
            if (index >= owner.ColumnLayout.Widths.Length)
                continue;
            var width = owner.ColumnLayout.Widths[index];
            var x = owner.ColumnLayout.X(index, viewport, owner.EffectiveFrozenColumnCount);
            if (FlowDirection == DrawingFlowDirection.RightToLeft)
                x = LayoutRect.Width - x - width;
            if (point.X < x || point.X >= x + width)
                continue;
            if (index >= owner.EffectiveFrozenColumnCount && (FlowDirection == DrawingFlowDirection.RightToLeft ? point.X > LayoutRect.Width - owner.ColumnLayout.FrozenWidth : point.X < owner.ColumnLayout.FrozenWidth))
                continue;
            return true;
        }

        return false;
    }

    private void InitializeDrawnInput()
    {
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (args.Handled || !IsInputEnabled || _row?.Owner is not { } owner || _row.RowModel is not { } row || args.GetPosition(this)is not Point point)
                return;
            foreach (var pair in _drawn)
            {
                var index = pair.Key;
                var x = owner.ColumnLayout.X(index, owner.RowsPresenter?.Viewport ?? default, owner.EffectiveFrozenColumnCount);
                if (FlowDirection == DrawingFlowDirection.RightToLeft)
                    x = LayoutRect.Width - x - owner.ColumnLayout.Widths[index];
                if (point.X < x || point.X >= x + owner.ColumnLayout.Widths[index] || index >= owner.EffectiveFrozenColumnCount && (FlowDirection == DrawingFlowDirection.RightToLeft ? point.X > LayoutRect.Width - owner.ColumnLayout.FrozenWidth : point.X < owner.ColumnLayout.FrozenWidth))
                    continue;
                var selected = owner.Selection?.CellSelected(index, row.ModelIndexPath) == true;
                if (owner.Selection is IDrawingTreeDataGridSelectionInteraction interaction)
                    interaction.OnPointerPressed(owner, args);
                owner.Focus();
                owner.DrawnCellPressed(index, _row.RowIndex, row.ModelIndexPath, args.Pointer, selected);
                args.Handled = true;
                return;
            }
        });
    }
}
