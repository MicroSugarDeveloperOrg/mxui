using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「内容固有尺寸通道」（<see cref="View.GetNaturalSize"/>）的契约回归护栏。
///
/// <para>
/// 这个通道是文本阶段的开场：叶子控件没显式设宽高时，父容器（Stack 求和、
/// Grid 的 Auto 行列、ScrollViewer 的 ∞ 预测量）的布局输入第一次可以来自
/// "平台量出来的内容尺寸"，而不是恒 0。本文件钉住五组命题：
/// <list type="bullet">
/// <item><b>零破坏</b>：没注册 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c> 时，一切回到文本阶段之前 ——
/// 缺省尺寸按 0；非文本控件（如 Button）即使服务在也<b>不参与</b>测量。</item>
/// <item><b>显式尺寸优先</b>：Width/Height 都设了时必须走叶子默认语义，
/// 且<b>一次测量都不许发</b>（平台测量不是免费的同义词）。</item>
/// <item><b>自然尺寸进入三条布局路径</b>：直接 Measure、Stack、Grid 的 Auto 列。</item>
/// <item><b>下限仍然赢</b>：Min*/Max* 的 ClampAxis 在自然尺寸之后照常工作。</item>
/// <item><b>测量约束语义</b>：NoWrap 给 ∞（自然宽）、Wrap 给约束宽、显式 Width 压过两者；
/// 缓存按请求键相等性去重，文字变了必须重测。</item>
/// </list>
/// </para>
///
/// <para>
/// 测的全是 <b>Core 布局数学 + Core 对测量服务的调用时序</b>，
/// 平台侧量得准不准（GDI/Pango/TextView…）不在本文件的射程内。
/// </para>
/// </summary>
[TestClass]
public class NaturalSizeContractTests
{
    /// <summary>
    /// 假测量服务：表格驱动（请求 → 尺寸），记录调用次数与最后一次请求。
    /// 键是 <see cref="TextLayoutRequest"/> 本身 —— 它实现 IEquatable，正是生产路径的缓存键。
    /// </summary>
    sealed class FakeTextMeasurer : IMeasureCapability<TextLayoutRequest>
    {
        public Dictionary<TextLayoutRequest, Size> Table { get; } = new();
        public int CallCount { get; private set; }
        public TextLayoutRequest? LastRequest { get; private set; }
        public Size Default { get; set; } = new Size(123d, 45d);

        public bool IsSupported => true;

        public Size Measure(TextLayoutRequest request)
        {
            CallCount++;
            LastRequest = request;
            return Table.TryGetValue(request, out var size) ? size : Default;
        }
    }

    /// <summary>
    /// 把假测量服务挂上应用，<c>Dispose</c> 时摘掉还原兜底。
    /// 测量服务是进程级单例上的状态，<c>using</c> 保证失败路径也还原。
    /// </summary>
    sealed class MeasurerScope : IDisposable
    {
        public MeasurerScope(FakeTextMeasurer measurer)
            => TestAppContext.InstallTextMeasurer(measurer);

        public void Dispose()
            => TestAppContext.InstallTextMeasurer(null);
    }

    // —— 1. 零破坏 ——

    [TestMethod]
    public void 没注册测量服务时缺省尺寸仍按_0_处理()
    {
        // 刻意先不 Attach —— 本测试自己先跑一遍 EnsureInitialized 保证上下文在，
        // 但测量服务保持兜底状态（若同进程其它测试没摘干净，这里会提示还原）。
        TestAppContext.EnsureInitialized();
        Assert.IsFalse(MxuiApplication.SharedApplication.Capabilities.Get<IMeasureCapability<TextLayoutRequest>>().IsSupported,
            "测量服务是进程级状态，前一个测试的 MeasurerScope 必须 Dispose 摘干净。");

        var text = new TextBlock { Text = "你好" };
        text.Measure(200d, 200d);

        Assert.AreEqual(0d, text.DesiredSize.Width, 1e-9,
            "没注册测量服务 ⇒ 固有尺寸按 0，行为与文本阶段之前逐位相同。");
        Assert.AreEqual(0d, text.DesiredSize.Height, 1e-9);
    }

    [TestMethod]
    public void 非文本控件不参与自然尺寸测量()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var b = new Button { Content = "b" };
        b.Measure(200d, 200d);

        Assert.AreEqual(0d, b.DesiredSize.Width, 1e-9,
            "Button 没覆写 GetNaturalSize —— 文本阶段开启不得改变它的行为。");
        Assert.AreEqual(0, measurer.CallCount,
            "叶子默认实现根本不该碰测量服务。");
    }

    // —— 2. 显式尺寸优先 ——

    [TestMethod]
    public void 显式宽高优先于自然尺寸且不发起测量()
    {
        // 刻意先构造后挂测量服务：构造期设属性会触发 InvalidateMeasure →
        // 根视图立即 PerformLayout（"失效即算"），若先挂服务，那几次失效
        // 也会真的发起测量 —— 测的是"显式尺寸都在的 Measure 不发测量"这一条。
        var text = new TextBlock { Text = "你好", Width = 80d, Height = 24d };

        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        text.Measure(200d, 200d);

        Assert.AreEqual(80d, text.DesiredSize.Width, 1e-9);
        Assert.AreEqual(24d, text.DesiredSize.Height, 1e-9);
        Assert.AreEqual(0, measurer.CallCount,
            "显式尺寸都在时不需要平台测量 —— 平台测量不是免费的。");
    }

    // —— 3. 自然尺寸进入三条布局路径 ——

    [TestMethod]
    public void 未设尺寸时直接上报平台测量的自然尺寸()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var text = new TextBlock { Text = "你好" };
        text.Measure(200d, 200d);

        Assert.AreEqual(123d, text.DesiredSize.Width, 1e-9);
        Assert.AreEqual(45d, text.DesiredSize.Height, 1e-9);
        Assert.AreEqual(1, measurer.CallCount);
    }

    [TestMethod]
    public void Stack的子视图吃到自然尺寸()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var stack = new StackPanel();
        var text = new TextBlock { Text = "你好" };
        stack.Children.Add(text);

        stack.Measure(200d, 100d);
        stack.Arrange(new Rect(0d, 0d, 200d, 100d));

        // Stack 的约定：尊重子视图的 DesiredSize，不撑满交叉轴 ——
        // 正是文本阶段之前"塌 0 看不见"的那条路径。
        Assert.AreEqual(new Rect(0d, 0d, 123d, 45d), text.LayoutRect,
            "Stack 里的 TextBlock 必须按自然尺寸落位，而不是塌成 0。");
    }

    [TestMethod]
    public void Grid的Auto列宽吃到自然尺寸()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1d) });

        var text = new TextBlock { Text = "你好" };
        Grid.SetColumn(text, 0);
        grid.Children.Add(text);

        grid.Measure(200d, 100d);
        grid.Arrange(new Rect(0d, 0d, 200d, 100d));

        Assert.AreEqual(123d, text.LayoutRect.Width, 1e-9,
            "Auto 列的结算输入就是子视图的无约束预测量 —— 自然尺寸必须流到这里。");
    }

    // —— 4. Min/Max 仍然赢 ——

    [TestMethod]
    public void 下限仍然赢过自然尺寸()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var text = new TextBlock { Text = "你好", MinWidth = 150d, MinHeight = 60d };
        text.Measure(200d, 200d);

        Assert.AreEqual(150d, text.DesiredSize.Width, 1e-9,
            "下限的意义正是'上报得比内容还大'——与 MinMaxSizeContractTests 同一条规则。");
        Assert.AreEqual(60d, text.DesiredSize.Height, 1e-9);
    }

    // —— 5. 测量约束语义与缓存 ——

    [TestMethod]
    public void NoWrap测量请求的约束宽必须是无穷()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var text = new TextBlock { Text = "你好" };
        text.Measure(200d, 100d);

        Assert.AreEqual(double.PositiveInfinity, measurer.LastRequest!.Constraint.Width,
            "NoWrap 的自然宽 = 一整行排开的宽度，必须用无约束测量。");
    }

    [TestMethod]
    public void Wrap测量请求的约束宽取父容器约束()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var text = new TextBlock { Text = "你好", Wrapping = TextLayoutWrapping.Wrap };
        text.Measure(200d, 100d);

        Assert.AreEqual(200d, measurer.LastRequest!.Constraint.Width,
            "Wrap 的换行点由可用宽度决定，约束必须如实传下去。");
        Assert.AreEqual(double.PositiveInfinity, measurer.LastRequest.Constraint.Height,
            "高度必须是测出来的，不该被父容器的高度约束截住。");
    }

    [TestMethod]
    public void 显式Width时换行按显式宽走()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var text = new TextBlock { Text = "你好", Width = 80d, Wrapping = TextLayoutWrapping.Wrap };
        text.Measure(200d, 100d);

        Assert.AreEqual(80d, measurer.LastRequest!.Constraint.Width,
            "显式 Width 是用户给定的换行边界，压过父容器的约束宽。");
    }

    [TestMethod]
    public void 排版属性必须如实进测量请求()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var style = new FontDescriptor(fontSize: 20d, weight: FontWeight.Bold);
        var text = new TextBlock
        {
            Text = "abc",
            TextStyle = style,
            Wrapping = TextLayoutWrapping.Wrap,
            TextAlignment = TextLayoutAlignment.Center,
            Trimming = TextLayoutTrimming.CharacterEllipsis,
            Direction = TextLayoutDirection.RightToLeft,
            MaxLines = 3,
            LineHeight = 28d,
            Language = "zh-Hans",
        };
        text.Measure(200d, 100d);

        var request = measurer.LastRequest!;
        Assert.AreEqual("abc", request.Text);
        Assert.AreSame(style, request.Style, "样式实例必须原样转交 —— 平台测量与 handler 消费的是同一份语义。");
        Assert.AreEqual(TextLayoutWrapping.Wrap, request.Wrapping);
        Assert.AreEqual(TextLayoutAlignment.Center, request.Alignment);
        Assert.AreEqual(TextLayoutTrimming.CharacterEllipsis, request.Trimming);
        Assert.AreEqual(TextLayoutDirection.RightToLeft, request.Direction);
        Assert.AreEqual(3, request.MaxLines);
        Assert.AreEqual(28d, request.LineHeight!.Value);
        Assert.AreEqual("zh-Hans", request.Language);
    }

    [TestMethod]
    public void 相同请求不重复测量_文字变了必须重测()
    {
        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        var text = new TextBlock { Text = "你好" };
        text.Measure(200d, 100d);
        text.Measure(200d, 100d);
        Assert.AreEqual(1, measurer.CallCount, "请求键没变就必须吃缓存 —— 无约束预测量/重排都走同一条。");

        text.Text = "再测一次";
        text.Measure(200d, 100d);
        Assert.AreEqual(2, measurer.CallCount, "文字变了产生新请求键，必须重测。");

        // NoWrap 的约束宽恒为 ∞（见上面的约束语义用例），所以父容器约束的变化
        // 不改变请求键 —— 一次不该重测的重排（如窗口拉宽）不发测量调用。
        // （Wrap 的请求键含约束宽，约束变化必然重测 —— 那是换行点真的变了。）
        text.Measure(300d, 100d);
        Assert.AreEqual(2, measurer.CallCount);
    }
}
