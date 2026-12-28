namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「空间不够时谁说了算」这一组属性的护栏 —— <see cref="IView.MinWidth"/> 那一族，
/// 以及 <c>RowDefinition.MinHeight</c> / <c>ColumnDefinition.MinWidth</c> 那一族。
///
/// <para>
/// <b>它们存在的理由只有一条</b>：本框架的布局一律把父容器给的槽位当<b>上限</b>
/// （<c>View.ResolveAxis</c> 里那句 <c>Math.Min</c>，<c>Grid</c> 里 <c>usable &lt; 0 → 0</c>），
/// 于是一旦空间不够，视图会被安静地压扁 —— 显式设了 <c>Height = 48</c> 也得到 0，
/// 而这一行的子视图会踩在同一个 y 上互相压住。<b>不报错、不警告、日志里什么都没有。</b>
/// 下限是这件事唯一的出口，上限是它的对称物。
/// </para>
///
/// <para>
/// <b>本文件同时钉住三条容易被人"顺手统一掉"的语义</b>：
/// ① 默认值 <c>0</c> = 不设（不是"下限恰为 0"），因此默认行为与加这组属性之前逐位相同；
/// ② <b>上限收在槽位内、下限可以突破槽位</b>（顺序不能反，冲突时下限赢）；
/// ③ <c>IWindow</c> <b>不得</b>再重复声明这四个成员 —— 那是 2026-09-18 合并掉的重复，
/// 加回去就等于让 <c>Window</c> 上长出两套存储。
/// </para>
///
/// <para>
/// 测的是 <b>Core 的布局数学</b>，与任何平台无关：布局 100% 在 Core 完成，
/// 这组属性<b>不进任何平台的 mapper</b>（唯一的例外是窗口侧的 <c>MapMinSize</c>，
/// 那是"用户拖不小"这条平台能力，与本文件的语义无关）。
/// </para>
/// </summary>
[TestClass]
public class MinMaxSizeContractTests
{
    /// <summary>显式喂约束跑一趟完整布局 —— 与 <c>ScrollViewerContractTests.Layout</c> 同形。</summary>
    static void Layout(IView view, double width, double height)
    {
        view.Measure(width, height);
        view.Arrange(new Rect(0d, 0d, width, height));
    }

    // —— 1. 默认值：必须是"不设"，而不是"下限恰为 0" ——

    [TestMethod]
    public void 四个属性默认必须全是_0_代表不设()
    {
        TestAppContext.EnsureInitialized();

        var b = new Button { Content = "b" };

        Assert.AreEqual(0d, b.MinWidth, "0 = 不设。与 IWindow 上同名成员的既有约定一致。");
        Assert.AreEqual(0d, b.MinHeight);
        Assert.AreEqual(0d, b.MaxWidth, "0 = 不设上限（不是 double.PositiveInfinity —— 与本框架 IWindow 的口径统一）。");
        Assert.AreEqual(0d, b.MaxHeight);
    }

    /// <summary>
    /// 锁"默认值 = 零行为变化"：没设下限时，显式尺寸照样被槽位夹住。
    /// 这条是加这组属性时最该守住的东西 —— 它保证既有布局逐位不变。
    /// </summary>
    [TestMethod]
    public void 没设下限时显式尺寸仍被槽位夹成_0()
    {
        TestAppContext.EnsureInitialized();

        var b = new Button { Content = "b", Height = 48d };
        Layout(b, 100d, 0d);

        Assert.AreEqual(0d, b.LayoutRect.Height, 1e-9,
            "槽位是 0 ⇒ min(显式 48, 0) = 0。这就是被压扁的机制，默认行为必须保持原样。");
    }

    // —— 2. 下限：唯一能突破槽位的规则 ——

    [TestMethod]
    public void 下限能突破槽位()
    {
        TestAppContext.EnsureInitialized();

        var b = new Button { Content = "b", Height = 48d, MinHeight = 48d };
        Layout(b, 100d, 20d);

        Assert.AreEqual(48d, b.LayoutRect.Height, 1e-9,
            "下限的语义就是'别把我压得比这更小'——它必须能突破槽位，否则与显式尺寸没有区别。");
    }

    [TestMethod]
    public void 没有显式尺寸时下限照样生效()
    {
        TestAppContext.EnsureInitialized();

        // 刻意用非 Stretch 的对齐：Stretch 时槽位本来就填满，下限只有当它**超过**槽位才看得见
        // （那条由"下限能突破槽位"覆盖）。这里测的是另一条路径 ——
        // 没设 Width/Height、走"取期望值"分支时，下限也必须把 0 抬起来。
        var b = new Button
        {
            Content = "b",
            MinWidth = 120d,
            MinHeight = 40d,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        Layout(b, 300d, 200d);

        Assert.AreEqual(120d, b.LayoutRect.Width, 1e-9);
        Assert.AreEqual(40d, b.LayoutRect.Height, 1e-9);
    }

    /// <summary>
    /// 下限必须<b>同时</b>作用在上报的期望尺寸上。只改 Arrange 的话，
    /// <c>Stack</c> 的求和、<c>Grid</c> 的 Auto 行拿到的仍是 0，"我至少 48"这句话在父容器结算时不存在。
    /// </summary>
    [TestMethod]
    public void 下限必须上报进_DesiredSize()
    {
        TestAppContext.EnsureInitialized();

        var b = new Button { Content = "b", MinHeight = 48d };
        b.Measure(200d, 0d);      // 槽位高度是 0

        Assert.AreEqual(48d, b.DesiredSize.Height, 1e-9,
            "父容器（Stack / Grid 的 Auto 行）拿的是 DesiredSize —— 只改 Arrange 等于没告诉它。");
    }

    // —— 3. 上限：只会把视图变小，永远收在槽位内 ——

    [TestMethod]
    public void 上限能把视图收小()
    {
        TestAppContext.EnsureInitialized();

        var b = new Button { Content = "b", MaxWidth = 120d };
        Layout(b, 400d, 50d);

        Assert.AreEqual(120d, b.LayoutRect.Width, 1e-9, "Stretch 填满了 400，上限把它收回到 120。");
    }

    [TestMethod]
    public void 上限不会把视图撑大()
    {
        TestAppContext.EnsureInitialized();

        var b = new Button { Content = "b", MaxWidth = 800d, MaxHeight = 800d };
        Layout(b, 100d, 50d);

        Assert.AreEqual(100d, b.LayoutRect.Width, 1e-9,
            "上限的方向是'收'。槽位比上限小的时候以槽位为准 —— 越界只有'空间不够'这一个正当理由。");
        Assert.AreEqual(50d, b.LayoutRect.Height, 1e-9);
    }

    [TestMethod]
    public void 下限与上限冲突时下限赢()
    {
        TestAppContext.EnsureInitialized();

        var b = new Button { Content = "b", MinWidth = 200d, MaxWidth = 100d };
        Layout(b, 400d, 50d);

        Assert.AreEqual(200d, b.LayoutRect.Width, 1e-9,
            "与 WPF 的 Max(min, Min(max, value)) 同侧：两个都非法时下限说话。");
    }

    [TestMethod]
    public void 下限优先于显式尺寸()
    {
        TestAppContext.EnsureInitialized();

        // MinWidth > Width 是"用户自己写矛盾了"，两个框架的答案都是下限赢。
        var b = new Button { Content = "b", Width = 50d, MinWidth = 200d };
        Layout(b, 400d, 50d);

        Assert.AreEqual(200d, b.LayoutRect.Width, 1e-9);
    }

    // —— 4. Grid：行列下限是"行被归零"的唯一出口 ——

    /// <summary>
    /// 先复现缺陷本身：可用高度不够时 Star 行归零，该行的子视图拿到 0 高的槽位、
    /// 显式 <c>Height = 48</c> 被夹成 0。<b>这一条不是"期望的行为"，是缺陷的现状快照</b> ——
    /// 它保证下面的修复测试真的在测修复。
    /// </summary>
    [TestMethod]
    public void Grid_的_Star_行没有下限时会归零并把子视图夹成_0()
    {
        TestAppContext.EnsureInitialized();

        var grid = BuildTwoRowGrid(rowMinHeight: 0d, out var top, out var bottom);
        Layout(grid, 200d, 48d);       // 只给 48：刚好够 Auto 行，Star 行分不到

        Assert.AreEqual(48d, top.LayoutRect.Height, 1e-9, "Auto 行按内容拿到 48。");
        Assert.AreEqual(0d, bottom.LayoutRect.Height, 1e-9,
            "Star 行分到 0 —— 这就是「按钮被截断但文字还在」那一类现象的机制（实测 Wasm 上 DOM 是 height: 0px）。");
    }

    [TestMethod]
    public void Grid_行下限阻止_Star_行归零()
    {
        TestAppContext.EnsureInitialized();

        var grid = BuildTwoRowGrid(rowMinHeight: 48d, out _, out var bottom);
        Layout(grid, 200d, 48d);

        Assert.AreEqual(48d, bottom.LayoutRect.Height, 1e-9,
            "行有下限之后 Star 行不再归零，子视图的显式 48 才有地方落。");
        Assert.AreEqual(48d, bottom.LayoutRect.Y, 1e-9,
            "而且它落在 Auto 行下面 —— 归零时两行的 y 都是 0，子视图会互相压住。");
    }

    [TestMethod]
    public void Grid_列下限同理()
    {
        TestAppContext.EnsureInitialized();

        var grid = new Grid { ColumnSpacing = 0d, RowSpacing = 0d };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)) { MinWidth = 150d });
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)));

        var left = new Button { Content = "l", Width = 400d, Height = 40d };
        // right 刻意不设 Width：显式尺寸会压过 Stretch（min(100, 150) = 100），
        // 那样测到的是"子视图的显式尺寸"，不是"列被下限撑到 150"。
        var right = new Button { Content = "r", Height = 40d };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);

        Layout(grid, 400d, 40d);       // 宽 400：Auto 列要 400，Star 列分不到

        Assert.AreEqual(150d, right.LayoutRect.Width, 1e-9,
            "列下限把 Star 列撑到 150 —— 没有它这一列会是 0 宽，里面的东西宽度被夹成 0。");
    }

    /// <summary>
    /// 像素行同样吃上限 —— 上限不是"只对 Star 有意义"的补充品。
    /// </summary>
    [TestMethod]
    public void Grid_像素行吃上限()
    {
        TestAppContext.EnsureInitialized();

        var grid = new Grid { RowSpacing = 0d };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Pixels(200d)) { MaxHeight = 120d });
        // 行列定义缺一不可：MeasureOverride 的早退判据是 rowCount == 0 || colCount == 0。
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        grid.Measure(300d, 1000d);

        Assert.AreEqual(120d, grid.DesiredSize.Height, 1e-9);
    }

    /// <summary>
    /// 锁一条<b>刻意的限制</b>：子视图的下限不会让 <c>Grid</c> 的 Star 行让位
    /// （Star 只看可用空间与权重，与 WPF 同侧）。所以"给控件设下限"用在 Star 行里
    /// 只会让控件越出行的槽位、与下一行重叠 —— 要给行保底必须用 <c>RowDefinition.MinHeight</c>。
    ///
    /// <para>
    /// 谁哪天想把子视图下限接进 Star 分配（听起来很自然），会先在这里红掉；
    /// 届时请先想清楚"那一行的另外几个子视图要不要一起变大"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 子视图的下限不会让_Grid_的_Star_行让位()
    {
        TestAppContext.EnsureInitialized();

        var grid = new Grid { ColumnSpacing = 0d, RowSpacing = 0d };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)));   // 没有下限
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var starCell = new Button { Content = "s", Height = 48d, MinHeight = 48d };
        var autoCell = new Button { Content = "a", Height = 48d };
        Grid.SetRow(starCell, 0);
        Grid.SetRow(autoCell, 1);
        grid.Children.Add(starCell);
        grid.Children.Add(autoCell);

        Layout(grid, 200d, 48d);

        Assert.AreEqual(48d, starCell.LayoutRect.Height, 1e-9, "子视图下限仍然生效（它突破了 0 高的槽位）。");
        Assert.AreEqual(0d, starCell.LayoutRect.Y, 1e-9);
        Assert.AreEqual(0d, autoCell.LayoutRect.Y, 1e-9,
            "但 Star 行还是 0 高 ⇒ 两行的 y 都在 0 ⇒ 两个按钮叠在一起。这是已知且刻意的取舍。");
    }

    /// <summary>两行（Auto + Star）的 Grid，两行各一个显式 48 高的按钮。</summary>
    static Grid BuildTwoRowGrid(double rowMinHeight, out Button top, out Button bottom)
    {
        var grid = new Grid { ColumnSpacing = 0d, RowSpacing = 0d };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)) { MinHeight = rowMinHeight });

        top = new Button { Content = "t", Height = 48d };
        bottom = new Button { Content = "b", Height = 48d };
        Grid.SetRow(top, 0);
        Grid.SetRow(bottom, 1);
        grid.Children.Add(top);
        grid.Children.Add(bottom);
        return grid;
    }

    // —— 5. 合并的回归护栏：IWindow 不得再重复声明这四个成员 ——

    /// <summary>
    /// 2026-09-18 之前 <c>IWindow</c> 自己声明了 Min/Max 四个成员、<c>Window</c> 自己也有一套
    /// <c>BindableProperty</c>；而 <c>Window : View</c>，一旦 <see cref="IView"/> 也有同名成员，
    /// <c>Window</c> 上就会出现<b>两套存储</b> —— 用户设了 A 生效的可能是 B，
    /// C# 只会给一个 hiding 警告，运行期完全看不出来。
    ///
    /// <para>
    /// 合并后一个属性兼任两件事：布局下限（Core，八平台一致）+ 平台窗口下限
    /// （各桥 <c>MapMinSize</c>，只有四个桥真的落地）。谁把声明加回 <c>IWindow</c> 就是红。
    /// </para>
    /// </summary>
    [TestMethod]
    public void IWindow_不得再重复声明_Min_Max()
    {
        const System.Reflection.BindingFlags Declared =
            System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.DeclaredOnly;

        var declaredOnWindow = typeof(IWindow)
            .GetMembers(Declared)
            .Select(m => m.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in new[] { "MinWidth", "MinHeight", "MaxWidth", "MaxHeight" })
        {
            Assert.IsNotNull(typeof(IView).GetProperty(name), $"{name} 属于 IView。");
            Assert.IsFalse(declaredOnWindow.Contains(name),
                $"IWindow 不得再声明 {name} —— 它与 IView 上那个是同一个属性（见本测试的说明）。");
        }
    }

    /// <summary>
    /// 属性名就是各桥 <c>WindowMapper</c> 的键（<c>nameof(IWindow.MinWidth)</c> 解析成 "MinWidth"）。
    /// 改名会让窗口侧的最小尺寸<b>静默失效</b>（键找不到就是"没注册"，不抛异常），
    /// 所以名字本身值得钉一条。
    /// </summary>
    [TestMethod]
    public void Min_Max_的属性名就是各桥的映射键()
    {
        Assert.AreEqual("MinWidth", View.MinWidthProperty.Name);
        Assert.AreEqual("MinHeight", View.MinHeightProperty.Name);
        Assert.AreEqual("MaxWidth", View.MaxWidthProperty.Name);
        Assert.AreEqual("MaxHeight", View.MaxHeightProperty.Name);
    }

    [TestMethod]
    public void 窗口上的_Min_Max_与_View_是同一份存储()
    {
        TestAppContext.EnsureInitialized();

        var window = new Window();
        IView asView = window;

        asView.MinWidth = 111d;
        asView.MaxHeight = 222d;

        Assert.AreEqual(111d, window.MinWidth, 1e-9, "两条引用必须是同一个属性 —— 不是两个同名属性碰巧同值。");
        Assert.AreEqual(222d, window.MaxHeight, 1e-9);
    }
}
