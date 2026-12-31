using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui;

/// <summary>
/// 网格布局容器：把 <see cref="Panel.Children"/> 按行 / 列布置。
///
/// 完整功能：RowDefinitions / ColumnDefinitions（声明式，GridLength 支持
/// Auto / 像素 / Star），子视图通过 <see cref="SetRow"/>、<see cref="SetColumn"/>、
/// <see cref="SetRowSpan"/>、<see cref="SetColumnSpan"/> 附加属性定位。
///
/// <para>
/// 布局算法（<see cref="MeasureOverride"/> / <see cref="ArrangeOverride"/>）分两趟，
/// 两趟共用同一套行列结算代码（<see cref="ComputeColumnWidths"/> / <see cref="ComputeRowHeights"/>）：
/// <list type="number">
/// <item>Auto 或无约束的 Star 需要按内容定尺寸，先测量并缓存子视图的自然尺寸。</item>
/// <item>结算行列尺寸：Pixel 直接取，Auto 取缓存里该行/列子视图的最大尺寸，
///       Star 按权重瓜分"可用空间 - Pixel - Auto - Spacing"后的剩余空间。
///       约束为 ∞ 时 Star 退化为 Auto（否则会算出 ∞ 并一路传到平台）。</item>
/// <item>用真实占位（含 Span）尺寸重测子视图，再把它摆到对应单元格。</item>
/// </list>
/// </para>
///
/// <para>
/// 单元格对齐策略：子视图一律拿到<b>整个单元格</b>作为槽位，在里面占多少、往哪边靠，
/// 由它自己的 <see cref="HorizontalAlignment"/> / <see cref="VerticalAlignment"/> 决定
///（默认 <see cref="HorizontalAlignment.Stretch"/> 即填满，与 WPF / MAUI 默认值一致）。
/// 想让 100×48 的按钮保持自身尺寸，可以设 <c>Width</c> / <c>Height</c>（优先级高于对齐），
/// 或把对齐改成 Left / Center / Right。
/// 结算规则集中在 <c>View.ApplyAlignment</c>，本类不做特例处理。
/// </para>
///
/// <para>
/// 自动扩展：当子视图的 Row/Column 超过现有定义数，自动追加 RowDefinition/ColumnDefinition
///（默认 Star(1)）。这样声明和不声明都能跑。
/// </para>
///
/// <para>
/// <b>空间不够时怎么办</b>：<c>RowDefinition.MinHeight</c> / <c>ColumnDefinition.MinWidth</c>
/// （以及对称的 Max）是这里唯一的出口。没有下限时，可用空间不足会让<b>全部 Star 行 / 列归零</b>，
/// 该行 / 列的子视图会踩在同一个坐标上互相压住、尺寸被夹成 0（安静地发生，不报错）。
/// 设了下限之后该行 / 列至少占那么多，代价是网格总尺寸超出可用空间 —— 属于"内容大于盒子"，
/// 越界部分是否可见由父容器的 <see cref="IView.ClipToBounds"/> 决定。
/// </para>
/// </summary>
public class Grid : Panel, IGrid, IAttachedPropertyWatcher
{
    // —— 附加属性 ——
    // 存进子视图的 BindableObject 字典里。子视图的 Row/Column 改了，
    // 我们没法直接知道（子视图里没有 OnBindablePropertyValueChanged 触发），
    // 所以另开一个弱事件机制：Grid 在挂子视图时订阅它的 propertyChanged，
    // 看到 RowProperty/ColumnProperty 变更就 InvalidateMeasure。
    // 详见 ViewChildrenCollection.Attach 与 IAttachedPropertyWatcher。

    public static readonly BindableProperty<BindableObject, int> RowProperty =
        BindableProperty.CreateAttached<BindableObject, int>(
            "Row", 0);

    public static readonly BindableProperty<BindableObject, int> ColumnProperty =
        BindableProperty.CreateAttached<BindableObject, int>(
            "Column", 0);

    public static readonly BindableProperty<BindableObject, int> RowSpanProperty =
        BindableProperty.CreateAttached<BindableObject, int>(
            "RowSpan", 1);

    public static readonly BindableProperty<BindableObject, int> ColumnSpanProperty =
        BindableProperty.CreateAttached<BindableObject, int>(
            "ColumnSpan", 1);

    public static int GetRow(BindableObject view) => view.GetValue<int>(RowProperty);

    /// <summary>
    /// 设置子视图所在行。行号必须 ≥ 0 —— 负数会让 Arrange 默默地把这个子视图丢掉，
    /// 界面上"凭空消失"且没有任何报错。与 <see cref="SetRowSpan"/> 一样在入口处就拒绝。
    /// </summary>
    public static void SetRow(BindableObject view, int row)
    {
        if (row < 0) throw new ArgumentOutOfRangeException(nameof(row), "Row must be >= 0.");
        view.SetValue(RowProperty, row);
    }

    public static int GetColumn(BindableObject view) => view.GetValue<int>(ColumnProperty);

    /// <summary>
    /// 设置子视图所在列。列号必须 ≥ 0，理由同 <see cref="SetRow"/>。
    /// </summary>
    public static void SetColumn(BindableObject view, int column)
    {
        if (column < 0) throw new ArgumentOutOfRangeException(nameof(column), "Column must be >= 0.");
        view.SetValue(ColumnProperty, column);
    }

    public static int GetRowSpan(BindableObject view) => view.GetValue<int>(RowSpanProperty);
    public static void SetRowSpan(BindableObject view, int span)
    {
        if (span < 1) throw new ArgumentOutOfRangeException(nameof(span), "RowSpan must be >= 1.");
        view.SetValue(RowSpanProperty, span);
    }

    public static int GetColumnSpan(BindableObject view) => view.GetValue<int>(ColumnSpanProperty);
    public static void SetColumnSpan(BindableObject view, int span)
    {
        if (span < 1) throw new ArgumentOutOfRangeException(nameof(span), "ColumnSpan must be >= 1.");
        view.SetValue(ColumnSpanProperty, span);
    }

    // —— 内部 helper：从子视图（任意 IView）取 Row/Column/Span ——
    // IVirtualView 接口本身没有继承 BindableObject，但所有控件实现都通过 MxObject → BindableObject。
    // 失败兜底 0/1（未设置时的默认）。
    private static int ChildRow(IVirtualView child) =>
        child is BindableObject bo ? GetRow(bo) : 0;
    private static int ChildCol(IVirtualView child) =>
        child is BindableObject bo ? GetColumn(bo) : 0;
    private static int ChildRowSpan(IVirtualView child) =>
        child is BindableObject bo ? GetRowSpan(bo) : 1;
    private static int ChildColSpan(IVirtualView child) =>
        child is BindableObject bo ? GetColumnSpan(bo) : 1;

    // —— 行列定义集合 ——
    // 自带一个 NotifyCollection —— 行列增减 / Height/Width 变了都触发 InvalidateMeasure。

    private readonly GridDefinitionCollection<RowDefinition> _rowDefs;
    private readonly GridDefinitionCollection<ColumnDefinition> _colDefs;
    private readonly HashSet<RowDefinition> _implicitRows = new();
    private readonly HashSet<ColumnDefinition> _implicitColumns = new();

    /// <summary>
    /// 步骤 1（无约束预测量）量出来的子视图尺寸，Auto 行 / 列按它取值。
    ///
    /// 必须缓存而不能直接读 <c>DesiredSize</c>：步骤 3 会用单元格约束重测子视图并把
    /// <c>DesiredSize</c> 覆盖成"被压过"的值，Arrange 那一趟若再读它，同一条 Auto 列
    /// 在 Measure 和 Arrange 里就会得到两个不同的宽度 —— 子视图位置漂移。
    /// </summary>
    private readonly Dictionary<IVirtualView, Size> _unconstrainedSizes = new();

    /// <summary>
    /// 正在补齐行列定义（<see cref="EnsureDefinitions"/>）。
    /// 补齐动作会往集合里 Add，进而触发 InvalidateMeasure；在 Arrange 期间
    /// （measure 已标记为有效）那会变成从 Arrange 内部重入整趟布局。补齐是布局自己的
    /// 记账动作，不是用户变更，用这个标志把由此引发的失效吞掉。
    /// </summary>
    private bool _ensuringDefinitions;

    public static readonly BindableProperty<Grid, IList<RowDefinition>> RowDefinitionsProperty =
        BindableProperty<Grid, IList<RowDefinition>>.Create(nameof(RowDefinitions), null!,
            defaultValueCreator: owner => ((Grid)owner).defaultRows,
            validateValue: (_, value) => GridDefinitionObserver<RowDefinition>.IsValid(value),
            propertyChanged: (grid, _, value) => grid.ObserveRows(value));
    public static readonly BindableProperty<Grid, IList<ColumnDefinition>> ColumnDefinitionsProperty =
        BindableProperty<Grid, IList<ColumnDefinition>>.Create(nameof(ColumnDefinitions), null!,
            defaultValueCreator: owner => ((Grid)owner).defaultColumns,
            validateValue: (_, value) => GridDefinitionObserver<ColumnDefinition>.IsValid(value),
            propertyChanged: (grid, _, value) => grid.ObserveColumns(value));
    public IList<RowDefinition> RowDefinitions { get => GetValue(RowDefinitionsProperty); set => SetValue(RowDefinitionsProperty, value); }
    public IList<ColumnDefinition> ColumnDefinitions { get => GetValue(ColumnDefinitionsProperty); set => SetValue(ColumnDefinitionsProperty, value); }
    private GridDefinitionObserver<RowDefinition>? rowsObserver;
    private readonly RowDefinitionCollection defaultRows = new();
    private readonly ColumnDefinitionCollection defaultColumns = new();
    private GridDefinitionObserver<ColumnDefinition>? columnsObserver;
    private void ObserveRows(IList<RowDefinition> source)
    {
        rowsObserver?.Dispose(); rowsObserver = null;
        if (IsDisposed) return;
        if (!ReferenceEquals(source, _rowDefs))
        {
            rowsObserver = new(source, SynchronizeRows);
            SynchronizeRows();
        }
        OnDefinitionsMutated();
    }
    private void ObserveColumns(IList<ColumnDefinition> source)
    {
        columnsObserver?.Dispose(); columnsObserver = null;
        if (IsDisposed) return;
        if (!ReferenceEquals(source, _colDefs))
        {
            columnsObserver = new(source, SynchronizeColumns);
            SynchronizeColumns();
        }
        OnDefinitionsMutated();
    }
    private void SynchronizeRows()
    {
        _ensuringDefinitions = true;
        try { _rowDefs.Clear(); _implicitRows.Clear(); foreach (var item in rowsObserver!.Items) _rowDefs.Add(item); }
        finally { _ensuringDefinitions = false; }
        OnDefinitionsMutated();
    }
    private void SynchronizeColumns()
    {
        _ensuringDefinitions = true;
        try { _colDefs.Clear(); _implicitColumns.Clear(); foreach (var item in columnsObserver!.Items) _colDefs.Add(item); }
        finally { _ensuringDefinitions = false; }
        OnDefinitionsMutated();
    }
    protected override void OnDispose(bool disposing)
    {
        if (disposing)
        {
            rowsObserver?.Dispose(); columnsObserver?.Dispose();
            _rowDefs.Clear(); _colDefs.Clear();
        }
        base.OnDispose(disposing);
    }

    // —— 间距属性 ——
    public static readonly BindableProperty<Grid, double> RowSpacingProperty =
        BindableProperty<Grid, double>.Create(nameof(RowSpacing), defaultValue: 0d,
            propertyChanged: (g, _, _) => g.InvalidateMeasure());
    public double RowSpacing
    {
        get => GetValue(RowSpacingProperty);
        set => SetValue(RowSpacingProperty, value);
    }

    public static readonly BindableProperty<Grid, double> ColumnSpacingProperty =
        BindableProperty<Grid, double>.Create(nameof(ColumnSpacing), defaultValue: 0d,
            propertyChanged: (g, _, _) => g.InvalidateMeasure());
    public double ColumnSpacing
    {
        get => GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    public Grid()
    {
        _rowDefs = new GridDefinitionCollection<RowDefinition>(OnDefinitionsMutated, isRow: true);
        _colDefs = new GridDefinitionCollection<ColumnDefinition>(OnDefinitionsMutated, isRow: false);
        _rowDefs.SetOwner = o => { if (o is RowDefinition r) _implicitRows.Remove(r); };
        _rowDefs.ClearOwner = o => { if (o is RowDefinition r) _implicitRows.Remove(r); };
        _colDefs.SetOwner = o => { if (o is ColumnDefinition c) _implicitColumns.Remove(c); };
        _colDefs.ClearOwner = o => { if (o is ColumnDefinition c) _implicitColumns.Remove(c); };
        ObserveRows(RowDefinitions); ObserveColumns(ColumnDefinitions);
    }

    /// <summary>行列定义的增删改 → 重算布局；<see cref="EnsureDefinitions"/> 自己引起的除外。</summary>
    private void OnDefinitionsMutated()
    {
        if (_ensuringDefinitions || IsDisposed) return;
        InvalidateMeasure();
    }

    /// <summary>
    /// 子视图上 Row/Column/Span 改变时由 INPC 回调到这里。判断属性名以避免不必要的 InvalidateMeasure。
    /// </summary>
    private void OnChildAttachedPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // BindableProperty.Name 是去 Property 后缀的（如 "ColumnSpan"），但我们的字段名
        // 是 ColumnSpanProperty —— 用 nameof(RowProperty) 拿到 "RowProperty"，再剥掉后缀。
        var name = e.PropertyName;
        if (name == nameof(RowProperty).Replace("Property", "")
            || name == nameof(ColumnProperty).Replace("Property", "")
            || name == nameof(RowSpanProperty).Replace("Property", "")
            || name == nameof(ColumnSpanProperty).Replace("Property", ""))
        {
            InvalidateMeasure();
        }
    }

    void IAttachedPropertyWatcher.WatchChild(IVirtualView child)
    {
        if (child is BindableObject bo)
            bo.PropertyChanged += OnChildAttachedPropertyChanged;
    }

    void IAttachedPropertyWatcher.UnwatchChild(IVirtualView child)
    {
        if (child is BindableObject bo)
            bo.PropertyChanged -= OnChildAttachedPropertyChanged;
    }

    // ====================================================================
    //  布局算法
    // ====================================================================

    /// <summary>
    /// 第一趟：结算出行列尺寸，并由此得出 Grid 自身的 <c>DesiredSize</c>。
    ///
    /// 步骤：
    /// <list type="number">
    /// <item>仅当 Auto 或无约束的 Star 轨道需要自然尺寸时预先测量子视图。</item>
    /// <item>用 <see cref="ComputeColumnWidths"/> / <see cref="ComputeRowHeights"/> 结算行列尺寸。
    ///       可用空间取"显式设定的 Width/Height，否则父给的约束"，并与 Arrange 那趟严格同源。</item>
    /// <item>用子视图真实占位（含 Span）的尺寸重新测量它 —— 于是子视图内部（嵌套 Grid）能按
    ///       最终单元格尺寸布局。</item>
    /// <item>汇总行列尺寸得到自身 <c>DesiredSize</c>。</item>
    /// </list>
    /// </summary>
    protected override Size MeasureOverride(Size constraint)
    {
        EnsureDefinitions();

        int rowCount = _rowDefs.Count;
        int colCount = _colDefs.Count;
        if (rowCount == 0 || colCount == 0)
            return Size.Zero;

        // —— 步骤 1：计算行列的可用空间 ——
        // 可用空间必须三处同源（本趟的 Star 分配、本趟的 DesiredSize、Arrange 那一趟），
        // 否则"显式设了 Width"会让两趟算出不同的列宽。
        // 先按"显式尺寸或父给约束"取外层尺寸，再扣掉 Padding 得到 content 区域；
        // 行列在content 里分配（与 Arrange 同源）。显式 Width 视为外层宽，故不与已扣 Padding
        // 的 inner 再取 min（否则会被多扣一次 Padding，等于 padding 算了两次）。
        double outerW = Width > 0d ? Math.Min(Width, constraint.Width) : constraint.Width;
        double outerH = Height > 0d ? Math.Min(Height, constraint.Height) : constraint.Height;
        var inner = new Size(outerW, outerH).Deflate(Padding);
        double widthBudget = inner.Width;
        double heightBudget = inner.Height;

        // A bounded star or pixel track already has all of its sizing inputs.
        // An unbounded probe can subscribe a drawing host to natural-size updates.
        // Measure for content only when an Auto track or unbounded star uses it.
        _unconstrainedSizes.Clear();
        if (_colDefs.Any(column => column.Width.IsAuto || double.IsInfinity(widthBudget) && column.Width.IsStar) ||
            _rowDefs.Any(row => row.Height.IsAuto || double.IsInfinity(heightBudget) && row.Height.IsStar))
        {
            foreach (var child in Children)
            {
                if (child is not IView view) continue;
                view.Measure(double.PositiveInfinity, double.PositiveInfinity);
                _unconstrainedSizes[child] = new Size(Safe(view.DesiredSize.Width), Safe(view.DesiredSize.Height));
            }
        }

        // —— 步骤 2：结算行列尺寸 ——
        double[] colWidths = ComputeColumnWidths(widthBudget);
        MeasureAutoRowContent(colWidths, double.IsInfinity(heightBudget));
        double[] rowHeights = ComputeRowHeights(heightBudget);

        // —— 步骤 3：用真实占位尺寸重测子视图（此后 DesiredSize 被覆盖，Auto 走缓存）——
        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            int row = ChildRow(child);
            int col = ChildCol(child);

            view.Measure(
                SpanSize(colWidths, col, ChildColSpan(child), ColumnSpacing),
                SpanSize(rowHeights, row, ChildRowSpan(child), RowSpacing));
        }

        // —— 步骤 4：汇总 ——
        double gridW = SpanSize(colWidths, 0, colCount, ColumnSpacing);
        double gridH = SpanSize(rowHeights, 0, rowCount, RowSpacing);

        // 与 Panel / StackPanel 保持一致：显式设了尺寸就用设定的外层宽（outerW / outerH，已含 Padding）；
        // 没设则按行列汇总的 content 尺寸 + Padding 收缩（outer = content + Padding）。
        double finalW = Width > 0d ? outerW : Safe(gridW + Padding.Horizontal);
        double finalH = Height > 0d ? outerH : Safe(gridH + Padding.Vertical);

        return new Size(Safe(finalW), Safe(finalH));
    }

    /// <summary>
    /// 第二趟：把每个子视图摆到它对应单元格，RowSpan/ColumnSpan 时跨格占位。
    /// </summary>
    protected override void ArrangeOverride(Size finalSize)
    {
        EnsureDefinitions();

        int rowCount = _rowDefs.Count;
        int colCount = _colDefs.Count;
        if (rowCount == 0 || colCount == 0) return;

        // 用与 Measure 完全相同的规则重算一次行列位置。
        // 可用空间同样取"显式设定的 Width/Height，否则父给的尺寸"，两趟必须同源 ——
        // 否则设了 Width 的 Grid 会在 Measure 里按 Width 分 Star、在 Arrange 里按父给的
        // 槽位分，列宽两趟不一致。显式 Width 视为外层宽，先取外层再扣 Padding（与 Measure 同源）。
        double outerW = Width > 0d ? Math.Min(Width, finalSize.Width) : finalSize.Width;
        double outerH = Height > 0d ? Math.Min(Height, finalSize.Height) : finalSize.Height;
        var inner = new Size(outerW, outerH).Deflate(Padding);
        double widthBudget = inner.Width;
        double heightBudget = inner.Height;

        double[] colWidths = ComputeColumnWidths(widthBudget);
        double[] rowHeights = ComputeRowHeights(heightBudget);

        // 行 / 列的累计偏移
        double[] colOffsets = new double[colCount];
        for (int c = 1; c < colCount; c++)
            colOffsets[c] = colOffsets[c - 1] + colWidths[c - 1] + ColumnSpacing;

        double[] rowOffsets = new double[rowCount];
        for (int r = 1; r < rowCount; r++)
            rowOffsets[r] = rowOffsets[r - 1] + rowHeights[r - 1] + RowSpacing;

        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            int row = ChildRow(child);
            int col = ChildCol(child);

            if (row < 0 || row >= rowCount || col < 0 || col >= colCount) continue;

            double w = SpanSize(colWidths, col, ChildColSpan(child), ColumnSpacing);
            double h = SpanSize(rowHeights, row, ChildRowSpan(child), RowSpacing);

            // 传的是整个单元格（槽位），不做任何收缩 —— 子视图在里面占多少、往哪边靠，
            // 由它自己的 HorizontalAlignment / VerticalAlignment 在 Arrange 里结算。
            // 统一的优先级是"显式尺寸 > Stretch 填满 > 按期望值"，见 View.ApplyAlignment。
            // 单元格整体再平移 Padding，使内容落在容器内侧（Padding 区域留给间隙）。
            view.Arrange(new Rect(
                Padding.Left + colOffsets[col],
                Padding.Top + rowOffsets[row],
                w, h));
        }
    }

    /// <summary>
    /// 列宽结算后，把放不下自然宽度的 Auto 行内容按实际列宽重测一次高度（会换行的文字因此变高）。
    /// 与 WPF 相同：先定列宽，再按列宽量 Auto 行。只更新高度，自然宽度仍供 Auto 列使用。
    /// 宽度为 0 的列不显示内容，不参与，避免折叠的列把行撑高。
    /// </summary>
    private void MeasureAutoRowContent(double[] colWidths, bool starAsAuto)
    {
        foreach (var child in Children)
        {
            if (child is not IView view || !_unconstrainedSizes.TryGetValue(child, out var natural)) continue;
            double width = SpanSize(colWidths, ChildCol(child), ChildColSpan(child), ColumnSpacing);
            if (width <= 0d || width >= natural.Width || !SpansAutoRow(child, starAsAuto)) continue;
            view.Measure(width, double.PositiveInfinity);
            _unconstrainedSizes[child] = new Size(natural.Width, Safe(view.DesiredSize.Height));
        }
    }

    private bool SpansAutoRow(IVirtualView child, bool starAsAuto)
    {
        int start = ChildRow(child);
        for (int r = Math.Max(0, start); r < _rowDefs.Count && r < start + ChildRowSpan(child); r++)
            if (_rowDefs[r].Height.IsAuto || starAsAuto && _rowDefs[r].Height.IsStar) return true;
        return false;
    }

    // —— 行列尺寸计算（Measure / Arrange 共用，两趟同源）——
    //
    // 每一处取值都过 Clamp：行列定义的 Min/Max 是"空间不够时谁说了算"的出口 ——
    // 没有它，可用空间不足会让 Star 行整体归零、该行的子视图互相压住且尺寸被夹成 0。
    // 上限先收、下限后放（与 View.ClampAxis 同序）；下限可以让总长超出 available，
    // 那就是"内容大于盒子"，由父容器的 ClipToBounds 决定看不看得见。
    private double[] ComputeColumnWidths(double available)
    {
        int n = _colDefs.Count;
        var widths = new double[n];
        double fixedTotal = 0d;

        for (int c = 0; c < n; c++)
        {
            var col = _colDefs[c];
            if (col.Width.IsAbsolute || (!double.IsInfinity(available) && col.Width is { IsStar: true, Value: 0 }))
            {
                widths[c] = Clamp(col.Width.Value, col.MinWidth, col.MaxWidth);
                fixedTotal += widths[c];
            }
        }

        // 约束为 ∞ 时 Star 退化为 Auto。
        // 否则 perUnit = ∞ / 权重 = ∞，DesiredSize 变成 ∞ 一路传到平台 SetFrame
        // （WinForms 设 Size 会直接抛）。Grid 套 Grid 时外层给的就是 ∞ 约束，这属于常态。
        bool starAsAuto = double.IsInfinity(available);

        for (int c = 0; c < n; c++)
        {
            var col = _colDefs[c];
            if (!col.Width.IsAuto && !(starAsAuto && col.Width.IsStar)) continue;

            double maxW = 0d;
            foreach (var child in Children)
            {
                if (child is not IView view) continue;
                int childCol = ChildCol(child);
                int colSpan = ChildColSpan(child);
                if (colSpan != 1 || c != childCol) continue;
                maxW = Math.Max(maxW, UnconstrainedWidth(child, view));
            }
            widths[c] = Clamp(maxW, col.MinWidth, col.MaxWidth);
            fixedTotal += widths[c];
        }

        DistributeSpanningDeficit(widths, ColumnSpacing, starAsAuto, isColumn: true);
        fixedTotal = widths.Sum();
        if (starAsAuto) return widths;

        double usable = available - fixedTotal - ColumnSpacing * Math.Max(0, n - 1);
        if (usable < 0d) usable = 0d;

        double starWeight = 0d;
        for (int c = 0; c < n; c++)
            if (_colDefs[c].Width.IsStar) starWeight += _colDefs[c].Width.Value;

        if (starWeight > 0d)
        {
            double perUnit = usable / starWeight;
            for (int c = 0; c < n; c++)
            {
                var col = _colDefs[c];
                if (col.Width.IsStar)
                    widths[c] = Clamp(perUnit * col.Width.Value, col.MinWidth, col.MaxWidth);
            }
        }

        return widths;
    }

    private double[] ComputeRowHeights(double available)
    {
        int n = _rowDefs.Count;
        var heights = new double[n];
        double fixedTotal = 0d;

        for (int r = 0; r < n; r++)
        {
            var row = _rowDefs[r];
            if (row.Height.IsAbsolute || (!double.IsInfinity(available) && row.Height is { IsStar: true, Value: 0 }))
            {
                heights[r] = Clamp(row.Height.Value, row.MinHeight, row.MaxHeight);
                fixedTotal += heights[r];
            }
        }

        bool starAsAuto = double.IsInfinity(available);

        for (int r = 0; r < n; r++)
        {
            var row = _rowDefs[r];
            if (!row.Height.IsAuto && !(starAsAuto && row.Height.IsStar)) continue;

            double maxH = 0d;
            foreach (var child in Children)
            {
                if (child is not IView view) continue;
                int childRow = ChildRow(child);
                int rowSpan = ChildRowSpan(child);
                if (rowSpan != 1 || r != childRow) continue;
                maxH = Math.Max(maxH, UnconstrainedHeight(child, view));
            }
            heights[r] = Clamp(maxH, row.MinHeight, row.MaxHeight);
            fixedTotal += heights[r];
        }

        DistributeSpanningDeficit(heights, RowSpacing, starAsAuto, isColumn: false);
        fixedTotal = heights.Sum();
        if (starAsAuto) return heights;

        double usable = available - fixedTotal - RowSpacing * Math.Max(0, n - 1);
        if (usable < 0d) usable = 0d;

        double starWeight = 0d;
        for (int r = 0; r < n; r++)
            if (_rowDefs[r].Height.IsStar) starWeight += _rowDefs[r].Height.Value;

        if (starWeight > 0d)
        {
            double perUnit = usable / starWeight;
            for (int r = 0; r < n; r++)
            {
                var row = _rowDefs[r];
                if (row.Height.IsStar)
                    heights[r] = Clamp(perUnit * row.Height.Value, row.MinHeight, row.MaxHeight);
            }
        }

        return heights;
    }

    /// <summary>
    /// 把结算出来的行列尺寸钳进该定义的 <c>[Min, Max]</c>（任一侧为 0 表示该侧不设）。
    /// 顺序与 <c>View.ClampAxis</c> 一致：上限先收（不允许把值撑大）、下限后放（可以突破槽位）。
    /// </summary>
    private static double Clamp(double value, double minLength, double maxLength)
    {
        if (maxLength > 0d && maxLength < value) value = maxLength;
        if (minLength > 0d && minLength > value) value = minLength;
        return value;
    }

    // —— 小工具 ——

    private void DistributeSpanningDeficit(double[] sizes, double spacing, bool starAsAuto, bool isColumn)
    {
        foreach (var child in Children)
        {
            if (child is not IView view) continue;
            int start = isColumn ? ChildCol(child) : ChildRow(child);
            int span = isColumn ? ChildColSpan(child) : ChildRowSpan(child);
            if (span <= 1 || start < 0 || start >= sizes.Length) continue;

            double desired = isColumn ? UnconstrainedWidth(child, view) : UnconstrainedHeight(child, view);
            double deficit = desired - SpanSize(sizes, start, span, spacing);
            if (deficit <= 0d) continue;

            int end = Math.Min(sizes.Length, start + span);
            int eligible = 0;
            for (int i = start; i < end; i++)
            {
                var length = isColumn ? _colDefs[i].Width : _rowDefs[i].Height;
                if (length.IsAuto || (starAsAuto && length.IsStar)) eligible++;
            }
            if (eligible == 0) continue;
            double share = deficit / eligible;
            for (int i = start; i < end; i++)
            {
                // 跨格补齐也要过 Clamp —— 否则同一行 / 列在"单格结算"与"跨格补齐"两条路径上
                // 会得到两个不同尺寸（上限挡不住、下限补不上），子视图位置随之漂移。
                if (isColumn)
                {
                    var col = _colDefs[i];
                    if (col.Width.IsAuto || (starAsAuto && col.Width.IsStar))
                        sizes[i] = Clamp(sizes[i] + share, col.MinWidth, col.MaxWidth);
                }
                else
                {
                    var row = _rowDefs[i];
                    if (row.Height.IsAuto || (starAsAuto && row.Height.IsStar))
                        sizes[i] = Clamp(sizes[i] + share, row.MinHeight, row.MaxHeight);
                }
            }
        }
    }

    /// <summary>取子视图"无约束"量出来的宽 / 高（Auto 行列的输入）。没缓存就退回当前 DesiredSize。</summary>
    private double UnconstrainedWidth(IVirtualView child, IView view) =>
        _unconstrainedSizes.TryGetValue(child, out var s) ? s.Width : view.DesiredSize.Width;

    private double UnconstrainedHeight(IVirtualView child, IView view) =>
        _unconstrainedSizes.TryGetValue(child, out var s) ? s.Height : view.DesiredSize.Height;

    /// <summary>从 start 起连续 span 格的总长（含格间 Spacing）。越界部分忽略。</summary>
    private static double SpanSize(double[] sizes, int start, int span, double spacing)
    {
        if (start < 0 || span < 1) return 0d;

        double total = 0d;
        for (int i = start; i < start + span && i < sizes.Length; i++)
            total += sizes[i];
        int covered = Math.Min(span, sizes.Length - start);
        if (covered > 1) total += spacing * (covered - 1);
        return total;
    }

    /// <summary>
    /// 把 NaN / ∞ 收敛成 0。布局尺寸必须是有限数 —— 一个 ∞ 会顺着 DesiredSize
    /// 传到 Rect 再到平台 SetFrame，而平台侧的 Size 多半不接受它（WinForms 直接抛）。
    /// </summary>
    private static double Safe(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0d : v;

    /// <summary>
    /// 让行列定义集合里的项数量 ≥ 任意子视图的 Row/Column+1。
    /// 缺哪个补哪个（默认 Star(1)）。
    /// </summary>
    private void EnsureDefinitions()
    {
        // 补齐动作会往集合里 Add → InvalidateMeasure。Measure 里它是空操作（measure 已失效），
        // 但 Arrange 里 measure 是有效状态，那会变成从 Arrange 内部重入整趟布局。
        _ensuringDefinitions = true;
        try
        {
            int neededRows = 0;
            int neededCols = 0;
            foreach (var child in Children)
            {
                int row = ChildRow(child);
                int col = ChildCol(child);
                int rowSpan = ChildRowSpan(child);
                int colSpan = ChildColSpan(child);

                neededRows = Math.Max(neededRows, row + rowSpan);
                neededCols = Math.Max(neededCols, col + colSpan);
            }
            while (_rowDefs.Count > neededRows && _implicitRows.Contains(_rowDefs[_rowDefs.Count - 1]))
                _rowDefs.RemoveAt(_rowDefs.Count - 1);
            while (_colDefs.Count > neededCols && _implicitColumns.Contains(_colDefs[_colDefs.Count - 1]))
                _colDefs.RemoveAt(_colDefs.Count - 1);
            while (_rowDefs.Count < neededRows)
            {
                var definition = new RowDefinition(GridLength.Star(1d));
                _rowDefs.Add(definition);
                _implicitRows.Add(definition);
            }
            while (_colDefs.Count < neededCols)
            {
                var definition = new ColumnDefinition(GridLength.Star(1d));
                _colDefs.Add(definition);
                _implicitColumns.Add(definition);
            }
        }
        finally
        {
            _ensuringDefinitions = false;
        }
    }
}
