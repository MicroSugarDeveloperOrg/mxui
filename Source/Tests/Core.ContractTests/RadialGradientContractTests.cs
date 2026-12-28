using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="RadialGradientBrush"/> 与 <see cref="RadialGradientProjection"/> 的
/// <b>值语义与几何契约</b>回归护栏。
///
/// <para>
/// 锁的核心命题有两条，都是"八个平台必须画出同一个结果"这条第一优先的具体分解：
/// <list type="number">
/// <item><b>构造期收口</b> —— 色标数量、半径合法性、排序稳定性都在构造函数里定死。
/// 各平台 handler 拿到的 Brush 已经是"唯一真相"，不需要（也不允许）各自再做一遍校验，
/// 否则同一个输入在八个平台上会得到八种降级行为。</item>
/// <item><b>退化输入不抛</b> —— 径向渐变比线性渐变更容易踩到退化：
/// 半径为 0 时 CSS 会重新推导 <c>closest-side</c>、Android 会抛、GDI+ 会画成一块纯色。
/// 所以 <see cref="RadialGradientProjection.Project"/> 必须遵守
/// <see cref="IBackgroundSetter"/> 的"绝不抛"契约，把判断责任交给渲染端。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么这些测试不需要加载平台程序集</b>：上面两条都是 Core 层的语义。
/// 各平台是否真的把椭圆半径、焦点偏移画对了，靠像素探针与实机验证保证 ——
/// 那是另一层的事，不是这些测试能触及的（详见本文件末尾的区域注释）。
/// </para>
///
/// <para>
/// <b>为什么这里不给 <see cref="LinearGradientBrush"/> 也补一份镜像测试</b>：
/// 那是既有代码，本轮只新增径向渐变。给旧代码补测试会引入一条"顺手改到别处"的路径，
/// 与"一次只做一件事、每步可验证"的节奏冲突。要做另开一轮。
/// </para>
/// </summary>
[TestClass]
public class RadialGradientContractTests
{
    // —— 1. 默认值与构造 ——

    /// <summary>
    /// 两色构造必须落成"以元素中心为圆心、两个方向都内切于包围盒的椭圆"。
    ///
    /// <para>
    /// 这三个默认值不是随手定的：它们与 CSS <c>radial-gradient(closest-side, …)</c>
    /// 在正方形元素上的结果一致，也是"高光 / 发光 / 圆形按钮"这类效果想要的形状。
    /// 一旦被改动，所有依赖默认几何的示例都会静默变形。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 两色构造的默认几何必须是中心内切椭圆()
    {
        var brush = new RadialGradientBrush(Colors.Red, Colors.Blue);

        Assert.AreEqual(0.5d, brush.Center.X, 1e-9, "默认圆心应在元素正中（X）");
        Assert.AreEqual(0.5d, brush.Center.Y, 1e-9, "默认圆心应在元素正中（Y）");
        Assert.AreEqual(0.5d, brush.RadiusX, 1e-9, "默认 X 半径应内切于宽度");
        Assert.AreEqual(0.5d, brush.RadiusY, 1e-9, "默认 Y 半径应内切于高度");

        Assert.IsTrue(brush.Origin.Equals(brush.Center), "默认焦点必须与圆心重合（这是跨平台一致的唯一情形）");
        Assert.AreEqual(2, brush.GradientStops.Count, "两色构造应产生两个色标");
        Assert.AreEqual(0d, brush.GradientStops[0].Offset, 1e-9);
        Assert.AreEqual(1d, brush.GradientStops[1].Offset, 1e-9);
    }

    /// <summary>
    /// 焦点的默认值必须<b>跟着圆心走</b>，而不是固定成 <c>(0.5,0.5)</c>。
    ///
    /// <para>
    /// 这是"焦点是可选项"这条设计的具体体现：用户只挪圆心、不动焦点时，
    /// 应当仍然拿到"焦点 = 圆心"这个所有平台都能精确渲染的情形；
    /// 若默认焦点被写死成元素正中，则任何非中心圆心都会意外触发
    /// iOS / macOS 画不出来的偏心路径。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 只给几何时焦点必须自动跟随圆心()
    {
        var center = new Point(0.25d, 0.75d);
        var brush = new RadialGradientBrush(center, 0.3d, 0.4d, new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));

        Assert.IsTrue(brush.Origin.Equals(center), "未显式给焦点时，焦点应等于圆心（而非默认的 0.5,0.5）");
        Assert.IsTrue(brush.Center.Equals(center), "圆心应原样保留");
    }

    /// <summary>
    /// 色标必须按偏移量升序稳定排序 —— 调用方传乱的顺序也要被纠正。
    /// </summary>
    [TestMethod]
    public void 色标必须按偏移量升序稳定排序()
    {
        var brush = new RadialGradientBrush(
            new GradientStop(0.8d, Colors.Red),
            new GradientStop(0.1d, Colors.Green),
            new GradientStop(0.45d, Colors.Blue));

        Assert.AreEqual(3, brush.GradientStops.Count);
        Assert.AreEqual(0.1d, brush.GradientStops[0].Offset, 1e-9, "最小偏移量应排在最前");
        Assert.AreEqual(0.45d, brush.GradientStops[1].Offset, 1e-9);
        Assert.AreEqual(0.8d, brush.GradientStops[2].Offset, 1e-9);
        Assert.AreEqual(Colors.Green, brush.GradientStops[0].Color, "排序必须带颜色一起搬，不能只排偏移量");
    }

    /// <summary>
    /// 偏移量相同的两个色标，其<b>相对先后</b>必须原样保留。
    ///
    /// <para>
    /// 这是"稳定"二字唯一的可观测后果：同偏移量的前后决定了硬边（hard stop）
    /// 画在哪一侧。用不稳定的排序（如 <c>Array.Sort</c>）会让同一份 Brush
    /// 每次构造出不同的硬边方向 —— 症状是"同一段代码，画面一半时间对、一半时间反"，
    /// 极难定位。线性渐变那边有同款约定，这里从另一侧再兜一次。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 同偏移量的色标必须保持传入先后()
    {
        var brush = new RadialGradientBrush(
            new GradientStop(0.5d, Colors.Red),
            new GradientStop(0.5d, Colors.Blue),
            new GradientStop(0.5d, Colors.Green));

        Assert.AreEqual(3, brush.GradientStops.Count);
        Assert.AreEqual(Colors.Red, brush.GradientStops[0].Color, "同偏移量应保持传入顺序（第 1 个）");
        Assert.AreEqual(Colors.Blue, brush.GradientStops[1].Color, "同偏移量应保持传入顺序（第 2 个）");
        Assert.AreEqual(Colors.Green, brush.GradientStops[2].Color, "同偏移量应保持传入顺序（第 3 个）");
    }

    /// <summary>
    /// 越界偏移量必须由 <see cref="GradientStop"/> 钳到 <c>[0,1]</c>，且排序按<b>钳位后</b>的值算。
    ///
    /// <para>
    /// 顺序很关键：先钳位再排序，才能让 <c>-1</c> 与 <c>0</c> 这两个"视觉上等价"的
    /// 输入落到同一个位置。若先排序再钳位，两者会停在数组的不同下标上，
    /// 平台侧按顺序取端色时可能取到不同的色标。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 越界偏移量必须钳位后再排序()
    {
        var brush = new RadialGradientBrush(
            new GradientStop(0.5d, Colors.Blue),
            new GradientStop(-3d, Colors.Red),
            new GradientStop(9d, Colors.Green));

        Assert.AreEqual(0d, brush.GradientStops[0].Offset, 1e-9, "负偏移量应钳到 0");
        Assert.AreEqual(Colors.Red, brush.GradientStops[0].Color, "钳到 0 的那个应排在最前");
        Assert.AreEqual(0.5d, brush.GradientStops[1].Offset, 1e-9);
        Assert.AreEqual(1d, brush.GradientStops[2].Offset, 1e-9, "超过 1 的偏移量应钳到 1");
    }

    // —— 2. 构造期校验 ——

    /// <summary>
    /// 少于 2 个色标必须直接在构造时抛，不能"到了平台上再说"。
    ///
    /// <para>
    /// 一个色标的"渐变"没有意义，而八个平台对它的处理并不一致
    /// （有的画成纯色、有的抛、有的画成透明）。在入口拒绝是唯一能保证
    /// "八个平台同一个结果"的做法 —— 因为根本不会有这种 Brush 流到平台上。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 少于两个色标必须抛参数异常()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(new GradientStop(0.5d, Colors.Red)),
            "单个色标必须被拒绝");

        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(Array.Empty<GradientStop>()),
            "零个色标必须被拒绝（params 收空数组也不该通过）");

        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(null!),
            "null 色标数组必须被拒绝（而不是在排序时抛 NullReferenceException）");
    }

    /// <summary>
    /// 半径为 0 / 负数 / 非有限值必须在构造时拒绝，两个方向都要管。
    ///
    /// <para>
    /// 之所以比其他参数严格，是因为"半径为 0 的径向渐变"在各平台上是彻底分裂的：
    /// CSS 会把它当成非法值并回退到 <c>closest-side</c>（也就是<b>悄悄换了一个半径</b>），
    /// Android 的 <c>RadialGradient</c> 构造直接抛异常，GDI+ 的
    /// <c>PathGradientBrush</c> 会画成一块纯色。同一个输入三种结果，
    /// 与其在八个平台各写一遍兜底，不如在入口拒绝。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 非法半径必须抛参数异常()
    {
        var stops = new[] { new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue) };
        var center = new Point(0.5d, 0.5d);

        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, 0d, 0.5d, stops), "X 半径为 0 必须被拒绝");
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, -0.2d, 0.5d, stops), "X 半径为负必须被拒绝");
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, double.NaN, 0.5d, stops), "X 半径 NaN 必须被拒绝");
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, double.PositiveInfinity, 0.5d, stops), "X 半径无穷必须被拒绝");

        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, 0.5d, 0d, stops), "Y 半径为 0 必须被拒绝");
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, 0.5d, -1d, stops), "Y 半径为负必须被拒绝");
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, 0.5d, double.NaN, stops), "Y 半径 NaN 必须被拒绝");
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(center, 0.5d, double.PositiveInfinity, stops), "Y 半径无穷必须被拒绝");
    }

    [TestMethod]
    public void 非有限圆心或焦点必须在构造时被拒绝()
    {
        var stops = new[] { new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue) };

        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(new Point(double.NaN, 0), 0.5d, 0.5d, stops));
        Assert.ThrowsExactly<ArgumentException>(
            () => new RadialGradientBrush(new Point(0.5, 0.5), 0.5d, 0.5d,
                new Point(0, double.PositiveInfinity), stops));
    }

    /// <summary>
    /// 允许的半径要连边界值一起放行 —— 别把校验写成过严。
    ///
    /// <para>
    /// 特别值得盯的是<b>极小但合法</b>的半径（如 <c>1e-6</c>）与<b>远大于 1</b> 的半径
    /// （如 <c>4</c>，表示"圆心在元素内、但椭圆大到元素只截取到中心一小块"）。
    /// 这两种都是真实用法：前者是"几乎纯色的一颗亮点"，后者是"大面积柔光"。
    /// 校验若用 <c>&gt;= 1</c> 或 <c>range</c> 之类的写法就会误伤。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 合法边界半径必须被接受()
    {
        var stops = new[] { new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue) };
        var center = new Point(0.5d, 0.5d);

        var tiny = new RadialGradientBrush(center, 1e-6d, 1e-6d, stops);
        Assert.AreEqual(1e-6d, tiny.RadiusX, 1e-12, "极小但大于 0 的半径必须放行");

        var huge = new RadialGradientBrush(center, 4d, 4d, stops);
        Assert.AreEqual(4d, huge.RadiusX, 1e-9d, "大于 1 的半径必须放行（大范围柔光）");

        // 允许 X / Y 不相等 —— 这正是"椭圆"的表达方式，不是输入错误。
        var ellipse = new RadialGradientBrush(center, 0.5d, 0.2d, stops);
        Assert.AreEqual(0.5d, ellipse.RadiusX, 1e-9d);
        Assert.AreEqual(0.2d, ellipse.RadiusY, 1e-9d);
    }

    /// <summary>
    /// 圆心与焦点允许越界（与 <see cref="LinearGradientBrush"/> 的起止点同一态度）。
    ///
    /// <para>
    /// "圆心在元素之外"是合法且有意义的：元素只截取到渐变的一部分，
    /// 于是得到"边缘处的一抹光"这类效果。若在这里加越界校验，
    /// 就把这个能力从框架里删掉了。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 圆心与焦点允许越界()
    {
        var brush = new RadialGradientBrush(
            new Point(-0.5d, 1.5d), 0.4d, 0.4d, new Point(2d, -1d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));

        Assert.AreEqual(-0.5d, brush.Center.X, 1e-9d, "越界圆心必须原样保留");
        Assert.AreEqual(1.5d, brush.Center.Y, 1e-9d);
        Assert.AreEqual(2d, brush.Origin.X, 1e-9d, "越界焦点必须原样保留");
        Assert.AreEqual(-1d, brush.Origin.Y, 1e-9d);
    }

    // —— 3. 值语义 ——

    /// <summary>
    /// 逐字段相同的两份 Brush 必须相等、且哈希一致（同一次运行内）。
    ///
    /// <para>
    /// <see cref="Brush"/> 注释里写明了这条为什么是硬要求：平台映射普遍拿
    /// "新值是否等于旧值"做短路，不重写就会退化成引用比较，
    /// 于是每次 <c>new</c> 一个同色 Brush 都会被当成"变了"而触发无谓的原生属性写入。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 字段相同的两份径向渐变必须相等()
    {
        var a = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));
        var b = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));

        Assert.IsTrue(a.Equals(b), "逐字段相同必须相等");
        Assert.IsTrue(b.Equals(a), "相等必须是对称的");
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode(), "相等对象的哈希必须一致（否则放进字典会找不到）");
    }

    /// <summary>
    /// <see cref="Brush.Equals(Brush)"/> 必须对<b>每一个</b>几何字段敏感 ——
    /// 这是"漏比较字段"这类 bug 的护栏。
    ///
    /// <para>
    /// <b>为什么单列一条而不是分散成好几条</b>：这几件事的失败模式完全相同
    /// （少比一个字段 → 改了几何却没有重绘），合并成一条更省脚手架，
    /// 读起来也正好是"挨个字段点一遍"的清单。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 任一几何字段不同都必须判定为不相等()
    {
        var baseline = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));

        var diffCenter = new RadialGradientBrush(
            new Point(0.3d, 0.41d), 0.5d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));
        Assert.IsFalse(baseline.Equals(diffCenter), "圆心不同必须判定为不相等");

        var diffRadiusX = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.51d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));
        Assert.IsFalse(baseline.Equals(diffRadiusX), "X 半径不同必须判定为不相等");

        var diffRadiusY = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.26d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));
        Assert.IsFalse(baseline.Equals(diffRadiusY), "Y 半径不同必须判定为不相等");

        var diffOrigin = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.25d, new Point(0.32d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));
        Assert.IsFalse(baseline.Equals(diffOrigin), "焦点不同必须判定为不相等");

        var diffCount = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(0.5d, Colors.Green), new GradientStop(1d, Colors.Blue));
        Assert.IsFalse(baseline.Equals(diffCount), "色标数量不同必须判定为不相等");

        var diffStopColor = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Green));
        Assert.IsFalse(baseline.Equals(diffStopColor), "色标颜色不同必须判定为不相等");

        var diffStopOffset = new RadialGradientBrush(
            new Point(0.3d, 0.4d), 0.5d, 0.25d, new Point(0.31d, 0.4d),
            new GradientStop(0.1d, Colors.Red), new GradientStop(1d, Colors.Blue));
        Assert.IsFalse(baseline.Equals(diffStopOffset), "色标偏移量不同必须判定为不相等");
    }

    /// <summary>
    /// 跨形态比较必须返回 <c>false</c>，且不能抛。
    ///
    /// <para>
    /// 这条兜的是"<c>other is not RadialGradientBrush</c> 之后忘了 return"这类笔误。
    /// 同样重要的是 <c>null</c> 与另一形态的 Brush 都要安全 ——
    /// <c>Background</c> 在"不干预"时就是 <c>null</c>，映射路径上会真的比到它。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 与空值或其它形态比较必须返回假且不抛()
    {
        var radial = new RadialGradientBrush(Colors.Red, Colors.Blue);
        var linear = new LinearGradientBrush(Colors.Red, Colors.Blue);
        var solid = new SolidColorBrush(Colors.Red);

        Assert.IsFalse(radial.Equals(null), "与 null 比较必须返回 false");
        Assert.IsFalse(radial.Equals(linear), "线性与径向即使色标相同也必须不相等（几何语义不同）");
        Assert.IsFalse(radial.Equals(solid), "纯色与径向必须不相等");

        // 反向也要成立：线性那边的 Equals 不能误认径向。
        Assert.IsFalse(linear.Equals(radial), "反向比较也必须返回 false");
    }

    /// <summary>
    /// 色标序列必须对外不可变 —— 内部数组不能被外面转回去改写。
    ///
    /// <para>
    /// <b>为什么这条不是形式主义</b>：属性类型是 <see cref="IReadOnlyList{T}"/>，
    /// 但把数组直接赋给它<b>并不构成保护</b> —— 调用方一句
    /// <c>(GradientStop[])brush.GradientStops</c> 就把它转回来了。
    /// 而 Brush 是值对象、要能安全地当缓存键用（见 <see cref="Brush"/> 的说明），
    /// 内部元素被改掉之后 <see cref="object.GetHashCode"/> 会变，
    /// 用作字典键的那份就再也找不回来 —— 症状是"画面偶发变色且无法复现"。
    /// 所以必须真的包一层 <c>ReadOnlyCollection</c>，这条测试就是锁它。
    /// </para>
    ///
    /// <para>
    /// 验证方式是"先取哈希 → 试图改写 → 再取哈希"：只要元素真的被换掉了，
    /// 哈希必然跟着变，比逐个字段比对更不容易漏。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 色标序列必须对外不可变()
    {
        var brush = new RadialGradientBrush(
            new GradientStop(0d, Colors.Red),
            new GradientStop(1d, Colors.Blue));

        int before = brush.GetHashCode();

        // 关键断言：不能是裸数组（否则下面的强制转换就能拿到可写视图）。
        Assert.IsFalse(brush.GradientStops is GradientStop[],
            "底层不能是裸数组 —— 调用方能把 IReadOnlyList 转回数组并改写，值对象就破了");

        // 反向确认：即便真用了强制转换，拿到的也不能是可写的。
        if (brush.GradientStops is GradientStop[] leaked)
        {
            Assert.Fail($"色标被裸数组泄漏（长度 {leaked.Length}）");
        }

        if (brush.GradientStops is IList<GradientStop> mutable)
        {
            Assert.ThrowsExactly<NotSupportedException>(
                () => mutable[0] = new GradientStop(0.5d, Colors.Green),
                "对外暴露的列表必须拒绝写入");
        }

        Assert.AreEqual(before, brush.GetHashCode(), "外部无法改到内部状态（哈希不变）");
        Assert.AreEqual(0d, brush.GradientStops[0].Offset, 1e-9d);
        Assert.AreEqual(Colors.Red, brush.GradientStops[0].Color);
    }

    // —— 4. 像素投影 ——

    /// <summary>
    /// 椭圆的两个半径必须<b>各自</b>按自己的边长缩放 —— 这就是"椭圆"在相对坐标下的定义。
    ///
    /// <para>
    /// 这是径向渐变与线性渐变最大的换算差别：线性只有一条轴、一个缩放；
    /// 径向有两个半径、两个独立的缩放系数。若这里被写成"两个方向都乘宽度"
    /// （或都乘某个平均值），在非正方形元素上就会得到一个被压扁或拉长的椭圆，
    /// 而在正方形元素上<b>完全看不出来</b> —— 所以这条测试刻意用 400×100 的盒子。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 椭圆半径必须各自按自己的边长缩放()
    {
        var brush = new RadialGradientBrush(
            RadialGradientBrush.DefaultCenter, 0.25d, 0.4d,
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));

        var p = RadialGradientProjection.Project(brush, new Size(400d, 100d));

        Assert.AreEqual(100d, p.RadiusXPx, 1e-9d, "X 半径 = 0.25 × 400");
        Assert.AreEqual(40d, p.RadiusYPx, 1e-9d, "Y 半径 = 0.4 × 100");
        Assert.AreEqual(200d, p.CenterPx.X, 1e-9d, "圆心 X = 0.5 × 400");
        Assert.AreEqual(50d, p.CenterPx.Y, 1e-9d, "圆心 Y = 0.5 × 100");
    }

    /// <summary>
    /// 圆心的像素换算必须直接乘宽 / 乘高（与相对坐标模型一致）。
    ///
    /// <para>
    /// 这里故意用"圆心不等于焦点"的输入，同时验两件事：<see cref="RadialGradientProjection.CenterPx"/>
    /// 与 <see cref="RadialGradientProjection.OriginPx"/> 是<b>两个独立的点</b>、
    /// 且各自按自己的相对坐标换算。若某处把 <c>OriginPx</c> 直接赋成了 <c>CenterPx</c>，
    /// 下面第二条断言会失败。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 圆心与焦点必须是两个独立的像素点()
    {
        var brush = new RadialGradientBrush(
            new Point(0.2d, 0.3d), 0.5d, 0.5d, new Point(0.6d, 0.8d),
            new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue));

        var p = RadialGradientProjection.Project(brush, new Size(200d, 300d));

        Assert.AreEqual(40d, p.CenterPx.X, 1e-9d, "圆心 X = 0.2 × 200");
        Assert.AreEqual(90d, p.CenterPx.Y, 1e-9d, "圆心 Y = 0.3 × 300");
        Assert.AreEqual(120d, p.OriginPx.X, 1e-9d, "焦点 X = 0.6 × 200");
        Assert.AreEqual(240d, p.OriginPx.Y, 1e-9d, "焦点 Y = 0.8 × 300");
        Assert.IsFalse(p.IsOriginCentered, "焦点与圆心不重合时 IsOriginCentered 必须为假");
    }

    /// <summary>
    /// <see cref="RadialGradientProjection.IsOriginCentered"/> 必须在默认（焦点 = 圆心）时为真。
    ///
    /// <para>
    /// 绘制管线拿它决定"要不要走偏心近似那套复杂路径"：为真时可以用最简单、
    /// 最精确的标准径向渐变，为假时才需要 GDI+ 的 <c>FocusScales</c> 之类近似。
    /// 判错的后果是"明明可以精确却画了个近似"，视觉上就是发光点悄悄偏了。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认几何的焦点必须判定为与圆心重合()
    {
        var brush = new RadialGradientBrush(Colors.Red, Colors.Blue);
        var p = RadialGradientProjection.Project(brush, new Size(120d, 80d));

        Assert.IsTrue(p.IsOriginCentered, "默认焦点的像素点必须与圆心逐字节相等");
        Assert.AreEqual(p.CenterPx.X, p.OriginPx.X, 1e-9d);
        Assert.AreEqual(p.CenterPx.Y, p.OriginPx.Y, 1e-9d);
    }

    /// <summary>
    /// 投影必须<b>原样保留</b>色标的偏移量与颜色，不做重采样。
    ///
    /// <para>
    /// 这是径向投影与线性投影最重要的一处<b>刻意不同</b>：
    /// <see cref="LinearGradientProjection"/> 必须把偏移量换算成"沿轴投影跨度"的比例，
    /// 因为后端收的是一条有限长的轴；而径向渐变的 <c>[0,1]</c> 在<b>所有</b>后端里
    /// 都已经被统一成"焦点 → 椭圆边界"，与盒子尺寸无关。
    /// 所以这里若也去"重采样"一遍，就会把偏移量算错两次 ——
    /// 症状是"换个窗口尺寸，同一份 Brush 的颜色分布就变了"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 投影必须原样保留色标偏移量()
    {
        var brush = new RadialGradientBrush(
            new GradientStop(0d, Colors.Red),
            new GradientStop(0.35d, Colors.Green),
            new GradientStop(1d, Colors.Blue));

        // 两个差别很大的盒子：偏移量都必须一模一样。
        var wide = RadialGradientProjection.Project(brush, new Size(1000d, 20d));
        var tall = RadialGradientProjection.Project(brush, new Size(20d, 1000d));

        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(brush.GradientStops[i].Offset, wide.GradientStops[i].Offset, 1e-9d,
                $"宽盒子：第 {i} 个色标的偏移量不应被重采样");
            Assert.AreEqual(brush.GradientStops[i].Offset, tall.GradientStops[i].Offset, 1e-9d,
                $"高盒子：第 {i} 个色标的偏移量不应被重采样");
            Assert.AreEqual(brush.GradientStops[i].Color, wide.GradientStops[i].Color);
            Assert.AreEqual(brush.GradientStops[i].Color, tall.GradientStops[i].Color);
        }
    }

    /// <summary>
    /// 投影结果必须保留本次针对的盒子尺寸，方便调用方（与调试）核对。
    /// </summary>
    [TestMethod]
    public void 投影必须带上是哪个盒子()
    {
        var brush = new RadialGradientBrush(Colors.Red, Colors.Blue);
        var box = new Size(321d, 123d);

        var p = RadialGradientProjection.Project(brush, box);

        Assert.IsTrue(p.Box.Equals(box), "投影结果应记录本次的包围盒尺寸");
    }

    // —— 5. 退化输入（"绝不抛"契约）——

    /// <summary>
    /// 尺寸为 0（"还没布局"）时必须<b>不抛</b>，把半径收敛到 0 让渲染端跳过。
    ///
    /// <para>
    /// 这是 <see cref="IBackgroundSetter"/> 的"绝不抛"契约在径向渐变上的落点。
    /// "盒子高为 0"在真实生命周期里是常态：设 <c>Background</c> 往往发生在
    /// 首次布局之前，那时尺寸就是 0。若这里抛，"设置背景"这个无害操作会变成崩溃。
    /// </para>
    ///
    /// <para>
    /// 收敛到半径 0 而不是"给个 1 像素凑合画"，是因为 0 是一个渲染端能<b>明确识别</b>
    /// 并跳过的信号（GDI+ 与 Android 的径向画笔在半径 0 时都会抛，必须跳过）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 尺寸为零必须不抛且半径收敛为零()
    {
        var brush = new RadialGradientBrush(Colors.Red, Colors.Blue);

        var zero = RadialGradientProjection.Project(brush, Size.Zero);
        Assert.AreEqual(0d, zero.RadiusXPx, 1e-9d, "零尺寸下 X 半径应收敛到 0");
        Assert.AreEqual(0d, zero.RadiusYPx, 1e-9d, "零尺寸下 Y 半径应收敛到 0");

        var noWidth = RadialGradientProjection.Project(brush, new Size(0d, 300d));
        Assert.AreEqual(0d, noWidth.RadiusXPx, 1e-9d, "只有高度没有宽度时同样无法绘制");
        Assert.AreEqual(0d, noWidth.RadiusYPx, 1e-9d);

        var noHeight = RadialGradientProjection.Project(brush, new Size(300d, 0d));
        Assert.AreEqual(0d, noHeight.RadiusXPx, 1e-9d, "只有宽度没有高度时同样无法绘制");
        Assert.AreEqual(0d, noHeight.RadiusYPx, 1e-9d);
    }

    /// <summary>
    /// 尺寸为负 / 非有限值时也必须不抛，且像素点归零。
    ///
    /// <para>
    /// 负尺寸理论上不该出现（布局层会钳），但 <see cref="Size.Infinite"/> 是
    /// <c>Measure</c> 的真实输入，历史上也出现过"无穷约束被误传到背景映射"这类事故；
    /// 与其让那个越界错误穿过整个渲染栈，不如在这里收敛成"跳过绘制"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 非有限或负尺寸必须不抛且归零()
    {
        var brush = new RadialGradientBrush(Colors.Red, Colors.Blue);

        var infinite = RadialGradientProjection.Project(brush, Size.Infinite);
        Assert.AreEqual(0d, infinite.RadiusXPx, 1e-9d, "无穷尺寸必须收敛到 0 而不是把无穷传下去");
        Assert.AreEqual(0d, infinite.RadiusYPx, 1e-9d);
        Assert.AreEqual(0d, infinite.OriginPx.X, 1e-9d, "非有限输入下像素点应归零");
        Assert.AreEqual(0d, infinite.CenterPx.Y, 1e-9d);

        var nan = RadialGradientProjection.Project(brush, new Size(double.NaN, 100d));
        Assert.AreEqual(0d, nan.RadiusXPx, 1e-9d, "NaN 尺寸必须收敛到 0");

        var negative = RadialGradientProjection.Project(brush, new Size(-100d, -50d));
        Assert.AreEqual(0d, negative.RadiusXPx, 1e-9d, "负尺寸必须收敛到 0（而不是把负半径交给画笔）");
        Assert.AreEqual(0d, negative.RadiusYPx, 1e-9d);
    }

    /// <summary>
    /// 退化时仍要把色标原样带出来 —— 渲染端可能先拿它建画笔、再因半径为 0 而跳过绘制。
    ///
    /// <para>
    /// 若退化分支返回空色标列表，平台侧"先建资源"的代码路径会在遍历时拿到空数组，
    /// 症状变成"首次布局前设背景偶发崩溃"，比单纯不画要难查得多。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 退化时色标必须仍然完整()
    {
        var brush = new RadialGradientBrush(
            new GradientStop(0d, Colors.Red),
            new GradientStop(0.5d, Colors.Green),
            new GradientStop(1d, Colors.Blue));

        var degenerate = RadialGradientProjection.Project(brush, Size.Zero);

        Assert.AreEqual(3, degenerate.GradientStops.Count, "退化时色标数量不应变");
        Assert.AreEqual(Colors.Green, degenerate.GradientStops[1].Color);
        Assert.AreEqual(0.5d, degenerate.GradientStops[1].Offset, 1e-9d);
    }

    // —— 6. 与既有类型的关系 ——

    /// <summary>
    /// 径向渐变是 <see cref="Brush"/>，因此会被 <see cref="BrushExtensions.TryGetSolid"/> 判为"非纯色"。
    ///
    /// <para>
    /// 这条锁的是<b>降级路径的正确性</b>：只实现纯色的平台靠 <c>TryGetSolid</c> 决定
    /// "能不能画"，而"值是渐变"与"值是 null（不干预）"都收敛到同一个结果 ——
    /// 撤下框架设过的背景、交还平台默认外观。若径向被误判成纯色（比如
    /// <c>TryGetSolid</c> 里写了 <c>is GradientStop</c> 之类的错误匹配），
    /// 那些平台会拿默认色去填，画面变成"一块死色"而不是"平台原样"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 径向渐变在纯色收敛里必须被判为非纯色()
    {
        Brush radial = new RadialGradientBrush(Colors.Red, Colors.Blue);
        Brush linear = new LinearGradientBrush(Colors.Red, Colors.Blue);
        Brush solid = new SolidColorBrush(Colors.Red);

        Assert.IsTrue(solid.TryGetSolid(out var got), "纯色应能被收敛");
        Assert.AreEqual(Colors.Red, got);

        Assert.IsFalse(radial.TryGetSolid(out _), "径向渐变必须被判为非纯色（走降级路径）");
        Assert.IsFalse(linear.TryGetSolid(out _), "线性渐变必须被判为非纯色");
        Assert.IsFalse(((Brush?)null).TryGetSolid(out _), "null（不干预）必须被判为非纯色");
    }
}
