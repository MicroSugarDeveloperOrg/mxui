using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Which grid lines the presenter draws between cells.</summary>
public enum DrawingDataGridGridLinesVisibility { None, Horizontal, Vertical, All }

/// <summary>Which headers are shown. The grid has column headers only; <see cref="Row"/> is accepted for converted
/// markup and has no effect.</summary>
[Flags]
public enum DrawingDataGridHeadersVisibility { None = 0, Column = 1, Row = 2, All = Column | Row }

/// <summary>
/// Appearance settings. Themes for generated parts resolve from the most specific source: column
/// (<see cref="DrawingDataGridColumn.CellTheme"/>), then this grid (<see cref="CellTheme"/>, <see cref="RowTheme"/>,
/// <see cref="ColumnHeaderTheme"/>, <see cref="RowGroupTheme"/>), then the implicit theme of the part type.
/// Grid lines and the row background are painted by the presenter, once per realized row, so they stay continuous
/// across the frozen boundary and are interrupted only inside merged cells.
/// </summary>
public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, DrawingControlTheme?> CellThemeProperty = BindableProperty<DrawingDataGrid, DrawingControlTheme?>.Create(nameof(CellTheme), null,
        propertyChanged: static (g, _, _) => g._part?.Refresh(true));
    public static readonly BindableProperty<DrawingDataGrid, DrawingControlTheme?> RowThemeProperty = BindableProperty<DrawingDataGrid, DrawingControlTheme?>.Create(nameof(RowTheme), null,
        propertyChanged: static (g, _, _) => g._part?.Refresh(true));
    public static readonly BindableProperty<DrawingDataGrid, DrawingControlTheme?> ColumnHeaderThemeProperty = BindableProperty<DrawingDataGrid, DrawingControlTheme?>.Create(nameof(ColumnHeaderTheme), null,
        propertyChanged: static (g, _, _) => g._part?.InvalidateColumns());
    public static readonly BindableProperty<DrawingDataGrid, DrawingControlTheme?> RowGroupThemeProperty = BindableProperty<DrawingDataGrid, DrawingControlTheme?>.Create(nameof(RowGroupTheme), null,
        propertyChanged: static (g, _, _) => g._part?.Refresh(true));
    public static readonly BindableProperty<DrawingDataGrid, DrawingDataGridGridLinesVisibility> GridLinesVisibilityProperty = BindableProperty<DrawingDataGrid, DrawingDataGridGridLinesVisibility>.Create(nameof(GridLinesVisibility), DrawingDataGridGridLinesVisibility.None,
        validateValue: static (_, v) => v is >= DrawingDataGridGridLinesVisibility.None and <= DrawingDataGridGridLinesVisibility.All,
        propertyChanged: static (g, _, _) => { g._part?.Refresh(true); g.Presenter?.InvalidateDecorations(force: true); }); // cells publish :grid-lines
    public static readonly BindableProperty<DrawingDataGrid, Brush?> HorizontalGridLinesBrushProperty = BindableProperty<DrawingDataGrid, Brush?>.Create(nameof(HorizontalGridLinesBrush), null,
        propertyChanged: static (g, _, _) => g.Presenter?.InvalidateDecorations(force: true));
    public static readonly BindableProperty<DrawingDataGrid, Brush?> VerticalGridLinesBrushProperty = BindableProperty<DrawingDataGrid, Brush?>.Create(nameof(VerticalGridLinesBrush), null,
        propertyChanged: static (g, _, _) => g.Presenter?.InvalidateDecorations(force: true));
    public static readonly BindableProperty<DrawingDataGrid, Brush?> RowBackgroundProperty = BindableProperty<DrawingDataGrid, Brush?>.Create(nameof(RowBackground), null,
        propertyChanged: static (g, _, _) => g.Presenter?.InvalidateDecorations(force: true));
    public static readonly BindableProperty<DrawingDataGrid, DrawingDataGridHeadersVisibility> HeadersVisibilityProperty = BindableProperty<DrawingDataGrid, DrawingDataGridHeadersVisibility>.Create(nameof(HeadersVisibility), DrawingDataGridHeadersVisibility.Column,
        validateValue: static (_, v) => ((int)v & ~3) == 0,
        propertyChanged: static (g, _, _) => { g._part?.InvalidateColumns(); g.InvalidateMeasure(); }, options: BindablePropertyOptions.AffectsMeasure);

    /// <summary>Theme of every cell, unless its column sets <see cref="DrawingDataGridColumn.CellTheme"/>.</summary>
    public DrawingControlTheme? CellTheme { get => GetValue(CellThemeProperty); set => SetValue(CellThemeProperty, value); }
    /// <summary>Theme of every data row. Rows publish <c>:odd</c>/<c>:even</c> (1-based, as <c>:nth-child(odd)</c>) for striping.</summary>
    public DrawingControlTheme? RowTheme { get => GetValue(RowThemeProperty); set => SetValue(RowThemeProperty, value); }
    /// <summary>Theme of the column headers (including header-group headers).</summary>
    public DrawingControlTheme? ColumnHeaderTheme { get => GetValue(ColumnHeaderThemeProperty); set => SetValue(ColumnHeaderThemeProperty, value); }
    /// <summary>Theme of the group header rows (<see cref="DrawingDataGridRowGroupHeader"/>).</summary>
    public DrawingControlTheme? RowGroupTheme { get => GetValue(RowGroupThemeProperty); set => SetValue(RowGroupThemeProperty, value); }
    public DrawingDataGridGridLinesVisibility GridLinesVisibility { get => GetValue(GridLinesVisibilityProperty); set => SetValue(GridLinesVisibilityProperty, value); }
    public Brush? HorizontalGridLinesBrush { get => GetValue(HorizontalGridLinesBrushProperty); set => SetValue(HorizontalGridLinesBrushProperty, value); }
    public Brush? VerticalGridLinesBrush { get => GetValue(VerticalGridLinesBrushProperty); set => SetValue(VerticalGridLinesBrushProperty, value); }
    /// <summary>Painted beneath each realized row; row states (<c>:selected</c>, <c>:pointerover</c>, <c>:odd</c>) draw above it.</summary>
    public Brush? RowBackground { get => GetValue(RowBackgroundProperty); set => SetValue(RowBackgroundProperty, value); }
    public DrawingDataGridHeadersVisibility HeadersVisibility { get => GetValue(HeadersVisibilityProperty); set => SetValue(HeadersVisibilityProperty, value); }
    internal bool ShowsColumnHeaders => (HeadersVisibility & DrawingDataGridHeadersVisibility.Column) != 0;
}

public partial class DrawingDataGrid
{
    /// <summary>A released touch pan keeps scrolling with friction (standard IsScrollInertiaEnabled, default true).</summary>
    public static readonly BindableProperty<DrawingDataGrid, bool> IsScrollInertiaEnabledProperty =
        BindableProperty<DrawingDataGrid, bool>.Create(nameof(IsScrollInertiaEnabled), true,
            propertyChanged: static (grid, _, value) => { if (!value && grid._part is DrawingDataGridPresenter presenter) presenter.StopTouchInertia(); });
    public bool IsScrollInertiaEnabled { get => GetValue(IsScrollInertiaEnabledProperty); set => SetValue(IsScrollInertiaEnabledProperty, value); }
}

public partial class DrawingDataGrid
{
    /// <summary>Width of the row header strip (standard RowHeaderWidth); NaN uses <see cref="DefaultRowHeaderWidth"/>.
    /// Row headers show when <see cref="HeadersVisibility"/> includes Row.</summary>
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingDataGrid, double> RowHeaderWidthProperty =
        BindableProperty<DrawingDataGrid, double>.Create(nameof(RowHeaderWidth), double.NaN,
            validateValue: static (_, v) => double.IsNaN(v) || v >= 0 && !double.IsInfinity(v),
            propertyChanged: static (g, _, _) => { g._part?.InvalidateColumns(); g.InvalidateMeasure(); }, options: BindablePropertyOptions.AffectsMeasure);
    public double RowHeaderWidth { get => GetValue(RowHeaderWidthProperty); set => SetValue(RowHeaderWidthProperty, value); }
    public const double DefaultRowHeaderWidth = 32;
    internal bool ShowsRowHeaders => (HeadersVisibility & DrawingDataGridHeadersVisibility.Row) != 0;
    internal double EffectiveRowHeaderWidth => double.IsNaN(RowHeaderWidth) ? DefaultRowHeaderWidth : RowHeaderWidth;
}

public partial class DrawingDataGrid
{
    /// <summary>Row details stay in the viewport while columns scroll horizontally (standard AreRowDetailsFrozen).
    /// Default true keeps Mxui's existing behavior; false makes details span the columns and scroll with them.</summary>
    public static readonly BindableProperty<DrawingDataGrid, bool> AreRowDetailsFrozenProperty =
        BindableProperty<DrawingDataGrid, bool>.Create(nameof(AreRowDetailsFrozen), true, propertyChanged: static (g, _, _) => g._part?.InvalidateColumns());
    /// <summary>Group header rows stay in the viewport while columns scroll horizontally (standard AreRowGroupHeadersFrozen, default true).</summary>
    public static readonly BindableProperty<DrawingDataGrid, bool> AreRowGroupHeadersFrozenProperty =
        BindableProperty<DrawingDataGrid, bool>.Create(nameof(AreRowGroupHeadersFrozen), true, propertyChanged: static (g, _, _) => g._part?.InvalidateColumns());
    public bool AreRowDetailsFrozen { get => GetValue(AreRowDetailsFrozenProperty); set => SetValue(AreRowDetailsFrozenProperty, value); }
    public bool AreRowGroupHeadersFrozen { get => GetValue(AreRowGroupHeadersFrozenProperty); set => SetValue(AreRowGroupHeadersFrozenProperty, value); }
}
