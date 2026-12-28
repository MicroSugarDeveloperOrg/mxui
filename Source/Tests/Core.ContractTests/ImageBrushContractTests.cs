using System.IO;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="ImageSource"/> / <see cref="ImageBrush"/> / <see cref="ImageProjection"/> 的
/// <b>值语义与几何契约</b>回归护栏。
///
/// <para>
/// 锁的核心命题有三条：
/// <list type="number">
/// <item><b><see cref="ImageSource"/> 必须有值语义</b> —— 这不是"顺手优化"。
/// 它同时是两个东西的前提：<see cref="ImageBrush"/> 的相等判断（否则每趟布局
/// 都会被判为"变了"而重新解码图像），以及各桥"自然尺寸缓存"的键
/// （没有值语义，缓存永远命中不了）。把两种构造形态的相等规则写死在这里，
/// 是为了防止有人后来"简化"成引用比较。</item>
/// <item><b><see cref="ImageBrush"/> 的相等短路必须真的生效</b> ——
/// 特别要锁住"两个不同 <see cref="ImageSource"/> 实例、同一个路径"这个最常见的调用形态。</item>
/// <item><b>四种 <see cref="ImageStretch"/> 的几何</b> ——
/// 尤其要锁住 <c>cover</c> 与 <c>contain</c> 取 max 还是 min（取反是这里的经典笔误），
/// 以及"四种模式都居中"这条与 CSS / WPF 对齐的约定。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么这些测试不需要加载平台程序集</b>：上面三条都是 Core 层语义。
/// 各平台是否真的把贴图画对了，靠编译探针 + GTK 离屏渲染 + 实机验证保证 ——
/// 那是另一层的事，不是这些测试能触及的。
/// </para>
/// </summary>
[TestClass]
public class ImageBrushContractTests
{
    // —— 1. ImageSource 值语义 ——

    /// <summary>
    /// 同路径构造的两个实例必须相等、且哈希一致。
    ///
    /// <para>
    /// 这是整条链路上最要紧的一条：用户写
    /// <c>Background = new ImageBrush(ImageSource.FromFile("a.png"))</c> 时，
    /// 每次布局都可能重新构造出<b>新的</b> <see cref="ImageSource"/> 实例。
    /// 若这里退化成引用比较，映射层的"新值是否等于旧值"短路永远不成立，
    /// 后果是每趟布局都重写原生属性并<b>重新解码 PNG</b>。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 同路径的图像源必须相等()
    {
        var a = ImageSource.FromFile("assets/a.png");
        var b = ImageSource.FromFile("assets/a.png");

        Assert.AreNotSame(a, b, "前提：这必须是两个不同的实例，否则测不到值语义");
        Assert.IsTrue(a.Equals(b), "同路径的两个实例必须相等");
        Assert.IsTrue(b.Equals(a), "相等必须是对称的");
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode(), "相等对象的哈希必须一致（否则放进字典会找不到）");
    }

    /// <summary>
    /// 路径比较必须是<b>序数</b>（区分大小写），不能猜平台的大小写敏感性。
    ///
    /// <para>
    /// <b>为什么这是一条明确的契约而不是疏漏</b>：路径大小写敏感性由文件系统决定 ——
    /// Windows 不敏感，Linux 敏感。若用不敏感比较，Linux 上
    /// <c>a.png</c> 与 <c>A.png</c>（两个不同的文件）会被判为同一个，
    /// 于是换图不生效；若反过来在 Windows 上用了敏感比较则只是偶尔多解码一次。
    /// 两种做法都不可能对所有平台都对，所以取"逐字符相同才算同一个"这个保守侧，
    /// 并把差异留给"多解码一次"这种无害后果。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 路径比较必须区分大小写()
    {
        var lower = ImageSource.FromFile("assets/a.png");
        var upper = ImageSource.FromFile("Assets/A.PNG");

        Assert.IsFalse(lower.Equals(upper), "大小写不同必须判定为不相等（序数比较）");
        Assert.IsFalse(ImageSource.FromFile("a.png").Equals(ImageSource.FromFile("a.PNG")),
            "仅扩展名大小写不同也必须判定为不相等");
    }

    /// <summary>
    /// 内容相同的两个字节数组必须相等，<b>哪怕它们是不同的数组实例</b>。
    /// </summary>
    [TestMethod]
    public void 内容相同的字节图像源必须相等()
    {
        var a = ImageSource.FromBytes(new byte[] { 0x89, 0x50, 0x4E, 0x47 });
        var b = ImageSource.FromBytes(new byte[] { 0x89, 0x50, 0x4E, 0x47 });

        Assert.AreNotSame(a, b, "前提：两个不同的数组实例");
        Assert.IsTrue(a.Equals(b), "内容相同必须相等（这是内容比较，不是引用比较）");
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode(), "内容相同则哈希必须一致");
    }

    /// <summary>
    /// 字节内容不同（长度不同 / 同长度不同字节）都必须判定为不相等。
    ///
    /// <para>
    /// 分两种情形是因为它们走的是不同的分支：长度不同是快速路径，
    /// 长度相同才逐字节比。只测一种会漏掉另一个分支的笔误
    /// （典型的是"只比了长度"或"只比了前几个字节"）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 内容不同的字节图像源必须不相等()
    {
        var baseline = ImageSource.FromBytes(new byte[] { 1, 2, 3, 4 });

        Assert.IsFalse(baseline.Equals(ImageSource.FromBytes(new byte[] { 1, 2, 3 })),
            "长度不同必须判定为不相等");
        Assert.IsFalse(baseline.Equals(ImageSource.FromBytes(new byte[] { 1, 2, 3, 4, 5 })),
            "长度不同必须判定为不相等（更长一侧）");
        Assert.IsFalse(baseline.Equals(ImageSource.FromBytes(new byte[] { 1, 2, 3, 9 })),
            "同长度但最后一字节不同必须判定为不相等");
        Assert.IsFalse(baseline.Equals(ImageSource.FromBytes(new byte[] { 9, 2, 3, 4 })),
            "同长度但首字节不同必须判定为不相等");
    }

    /// <summary>
    /// 空字节数组是个合法且在边界上的输入：两个空数组必须相等，且不能抛。
    /// </summary>
    [TestMethod]
    public void 空字节数组必须安全且相等()
    {
        var a = ImageSource.FromBytes(Array.Empty<byte>());
        var b = ImageSource.FromBytes(Array.Empty<byte>());

        Assert.IsTrue(a.Equals(b), "两个空数组必须相等（长度相同且逐字节为空）");
        Assert.IsFalse(a.Equals(ImageSource.FromBytes(new byte[] { 0 })), "空与非空必须不相等");
    }

    /// <summary>
    /// 流形态<b>只按引用比较</b> —— 同一个流实例相等，两个内容相同的流不相等。
    ///
    /// <para>
    /// 这是刻意的取舍，不是缺陷：流是一次性、带游标位置的。要在相等判断里做内容去重，
    /// 就必须把它整段读进内存 —— 那等于偷偷把 <c>Stream</c> 变成 <c>Bytes</c>，
    /// 还改变了调用方拿回流时的读取位置。所以这里锁住"引用比较"这个既有行为，
    /// 防止有人为了"看起来更一致"而把它改成内容比较。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 流图像源只能按引用比较()
    {
        var stream = new MemoryStream(new byte[] { 1, 2, 3 });

        var a = ImageSource.FromStream(stream);
        var b = ImageSource.FromStream(stream);

        Assert.IsTrue(a.Equals(b), "同一个流实例必须相等");

        var other = ImageSource.FromStream(new MemoryStream(new byte[] { 1, 2, 3 }));
        Assert.IsFalse(a.Equals(other),
            "内容相同但不同实例的流必须判定为不相等 —— 流形态不做内容去重（刻意的）");
    }

    /// <summary>
    /// 三种形态之间永远不相等 —— 不能因为"某个字段恰好都为 null"就判成相等。
    /// </summary>
    [TestMethod]
    public void 跨形态的图像源必须不相等()
    {
        var path = ImageSource.FromFile("a.png");
        var bytes = ImageSource.FromBytes(new byte[] { 1, 2, 3 });
        var stream = ImageSource.FromStream(new MemoryStream(new byte[] { 1, 2, 3 }));

        Assert.IsFalse(path.Equals(bytes), "路径形态与字节形态必须不相等");
        Assert.IsFalse(path.Equals(stream), "路径形态与流形态必须不相等");
        Assert.IsFalse(bytes.Equals(stream), "字节形态与流形态必须不相等");

        // 反向也要成立（防止 equals 写成了单向的不对称实现）。
        Assert.IsFalse(bytes.Equals(path), "反向比较也必须不相等");
        Assert.IsFalse(stream.Equals(bytes), "反向比较也必须不相等");
    }

    /// <summary>
    /// 与 <c>null</c> 比较必须返回 <c>false</c> 且不抛。
    ///
    /// <para>
    /// <c>Background</c> 在"不干预"时就是 <c>null</c>，映射路径上会真的比到它。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 图像源与空值比较必须返回假且不抛()
    {
        var source = ImageSource.FromFile("a.png");

        Assert.IsFalse(source.Equals(null), "与 null 比较必须返回 false");
        Assert.IsFalse(((ImageSource?)null) == source, "null 与实例用 == 比较必须为 false");
        Assert.IsTrue(((ImageSource?)null) == null, "null == null 必须为 true");
        Assert.IsTrue(source != null, "实例 != null 必须为 true");
        Assert.IsTrue(source == ImageSource.FromFile("a.png"), "== 必须走值比较而不是引用比较");
    }

    /// <summary>
    /// <c>GetHashCode</c> 不能抛，且同一实例重复调用必须稳定。
    ///
    /// <para>
    /// 这条看起来像形式主义，但它兜的是一类真实 bug：哈希若被写成
    /// "延迟计算 + 哨兵值表示未计算"，在哈希恰好为 0 时会失效；
    /// 若被写成依赖某个可变字段，则会破坏字典键的不变性。
    /// 本实现把所有哈希都在私有构造函数里算好，所以这里只需锁住"稳定"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 图像源哈希必须稳定()
    {
        ImageSource[] all =
        {
            ImageSource.FromFile("a.png"),
            ImageSource.FromBytes(new byte[] { 1, 2, 3 }),
            ImageSource.FromStream(new MemoryStream(new byte[] { 1 })),
        };

        foreach (var source in all)
        {
            int first = source.GetHashCode();
            Assert.AreEqual(first, source.GetHashCode(), "同一实例的哈希必须稳定");
        }
    }

    // —— 2. ImageBrush 值语义 ——

    /// <summary>
    /// 默认缩放语义必须是 <see cref="ImageStretch.UniformToFill"/>（<c>cover</c>）。
    ///
    /// <para>
    /// 这是个<b>有意偏离 WPF</b> 的决定（WPF 的 <see cref="ImageBrush"/> 默认是 <c>Fill</c>）。
    /// 理由：背景贴图最常见的意图是"铺满、不留白"，而 <c>Fill</c> 不保持宽高比、
    /// 会拉伸变形，是最少被想要的那种。这条测试锁住默认值不被"顺手改成与 WPF 一致"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 贴图画笔的默认缩放必须是铺满()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"));

        Assert.AreEqual(ImageStretch.UniformToFill, brush.Stretch,
            "默认必须是 UniformToFill（cover），这是有意偏离 WPF 的 Fill");
    }

    /// <summary>
    /// <b>两个不同 <see cref="ImageSource"/> 实例、同一个路径</b>构造出的画笔必须相等。
    ///
    /// <para>
    /// 这是整套值语义真正要服务的场景，也是最容易被写坏的一处：
    /// <see cref="Brush.Equals(Brush)"/> 里那句 <c>image.Source == Source</c>
    /// 读起来"像"在按值比较，但如果 <see cref="ImageSource"/> 没有重载
    /// <c>operator ==</c>，它就退化成引用比较 —— 而且<b>编译能通过</b>。
    /// 这条测试专门从"画笔"这一层再兜一次，确保那个重载真的存在且生效。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 同图同缩放的两份贴图画笔必须相等()
    {
        var a = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.Uniform);
        var b = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.Uniform);

        Assert.IsTrue(a.Equals(b), "同路径同缩放必须相等（否则每趟布局都会重新解码图像）");
        Assert.IsTrue(b.Equals(a), "相等必须是对称的");
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode(), "相等对象的哈希必须一致");
    }

    /// <summary>
    /// 图片或缩放任一项不同，都必须判定为不相等 —— 这是"漏比较字段"的护栏。
    /// </summary>
    [TestMethod]
    public void 图片或缩放任一不同都必须判定为不相等()
    {
        var baseline = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.Uniform);

        Assert.IsFalse(baseline.Equals(new ImageBrush(ImageSource.FromFile("b.png"), ImageStretch.Uniform)),
            "图片不同必须判定为不相等");
        Assert.IsFalse(baseline.Equals(new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.Fill)),
            "缩放不同必须判定为不相等");
        Assert.IsFalse(baseline.Equals(new ImageBrush(ImageSource.FromBytes(new byte[] { 1 }), ImageStretch.Uniform)),
            "来源形态不同必须判定为不相等");
    }

    /// <summary>
    /// 与 <c>null</c> 及其它形态的 Brush 比较必须返回 <c>false</c> 且不抛。
    /// </summary>
    [TestMethod]
    public void 贴图画笔与空值或其它形态比较必须返回假()
    {
        var image = new ImageBrush(ImageSource.FromFile("a.png"));
        var solid = new SolidColorBrush(Colors.Red);
        var linear = new LinearGradientBrush(Colors.Red, Colors.Blue);
        var radial = new RadialGradientBrush(Colors.Red, Colors.Blue);

        Assert.IsFalse(image.Equals(null), "与 null 比较必须返回 false");
        Assert.IsFalse(image.Equals(solid), "贴图与纯色必须不相等");
        Assert.IsFalse(image.Equals(linear), "贴图与线性渐变必须不相等");
        Assert.IsFalse(image.Equals(radial), "贴图与径向渐变必须不相等");

        Assert.IsFalse(solid.Equals(image), "反向比较也必须返回 false");
        Assert.IsFalse(linear.Equals(image), "反向比较也必须返回 false");
        Assert.IsFalse(radial.Equals(image), "反向比较也必须返回 false");
    }

    /// <summary>
    /// 贴图会被 <see cref="BrushExtensions.TryGetSolid"/> 判为"非纯色"。
    ///
    /// <para>
    /// 这条锁的是<b>降级路径的正确性</b>：只实现纯色的平台靠 <c>TryGetSolid</c> 决定
    /// "能不能画"，而"值是贴图"与"值是 null（不干预）"都收敛到同一个结果 ——
    /// 撤下框架设过的背景、交还平台默认外观。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 贴图在纯色收敛里必须被判为非纯色()
    {
        Brush image = new ImageBrush(ImageSource.FromFile("a.png"));

        Assert.IsFalse(image.TryGetSolid(out _), "贴图必须被判为非纯色（走降级路径）");
    }

    // —— 3. 构造期校验 ——

    /// <summary>
    /// 未定义的缩放模式必须在构造时抛，不能"到了平台上再说"。
    ///
    /// <para>
    /// 八个平台对认不出的枚举值会各自降级（有的画原尺寸、有的当 <c>Fill</c>、
    /// 有的直接不画），同一个输入八种结果。在入口拒绝是唯一能保证
    /// "八个平台画出同一个结果"的做法。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 未定义的缩放模式必须抛参数越界异常()
    {
        var source = ImageSource.FromFile("a.png");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new ImageBrush(source, (ImageStretch)99),
            "未定义的枚举值必须被拒绝");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new ImageBrush(source, (ImageStretch)(-1)),
            "负数枚举值必须被拒绝");
    }

    /// <summary>
    /// 所有合法枚举值都必须被放行 —— 别把校验写成过严。
    /// </summary>
    [TestMethod]
    public void 四种合法缩放模式必须全部被接受()
    {
        var source = ImageSource.FromFile("a.png");

        foreach (ImageStretch stretch in new[]
                 {
                     ImageStretch.None, ImageStretch.Fill,
                     ImageStretch.Uniform, ImageStretch.UniformToFill,
                 })
        {
            var brush = new ImageBrush(source, stretch);
            Assert.AreEqual(stretch, brush.Stretch, $"{stretch} 必须被接受并原样保留");
        }
    }

    /// <summary>来源为 <c>null</c> 必须在构造时拒绝，而不是留到解码时抛空引用。</summary>
    [TestMethod]
    public void 空来源必须抛参数空异常()
    {
        Assert.ThrowsExactly<ArgumentNullException>(
            () => new ImageBrush(null!),
            "null 来源必须被拒绝");
    }

    // —— 4. ImageProjection 几何 ——

    /// <summary>
    /// <see cref="ImageStretch.Fill"/> 时目标矩形必须<b>恰好等于</b>整个盒子。
    ///
    /// <para>
    /// 这条同时锁住两件事：各方向独立拉伸（不平移也不留边），以及
    /// "四种模式都居中"在 Fill 上的必然结果 —— 因为矩形与盒子同尺寸，
    /// 居中的偏移量必然是 0。若某处把 Fill 也写成了等比缩放，
    /// 这里会在非正方形盒子上立刻失败。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 填充模式的目标矩形必须等于整个盒子()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.Fill);
        var box = new Size(400d, 300d);

        var p = ImageProjection.Project(brush, new Size(200d, 100d), box);

        Assert.IsFalse(p.IsDegenerate, "合法输入不应被判为退化");
        Assert.AreEqual(0d, p.DestRectPx.X, 1e-9d, "Fill 必须从盒子左上角开始");
        Assert.AreEqual(0d, p.DestRectPx.Y, 1e-9d, "Fill 必须从盒子左上角开始");
        Assert.AreEqual(400d, p.DestRectPx.Width, 1e-9d, "Fill 的宽度必须等于盒子宽度");
        Assert.AreEqual(300d, p.DestRectPx.Height, 1e-9d, "Fill 的高度必须等于盒子高度");
    }

    /// <summary>
    /// <see cref="ImageStretch.Uniform"/>（<c>contain</c>）必须<b>完全放得下</b>：
    /// 两个方向都 ≤ 盒子，且取的是两个缩放系数里<b>较小</b>的那个。
    ///
    /// <para>
    /// 用 400×300 的盒子配 200×100 的图（系数 2 与 3）来测，是因为这个组合
    /// 能把"取 min 还是取 max"这个经典笔误直接暴露出来：
    /// 取 min 得 400×200（放得下），取 max 得 600×300（溢出了）。
    /// 若用正方形盒子两边系数相同，两种写法结果一模一样，测了等于没测。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 等比适配模式必须完全放得下()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.Uniform);
        var box = new Size(400d, 300d);

        var p = ImageProjection.Project(brush, new Size(200d, 100d), box);

        Assert.IsTrue(p.DestRectPx.Width <= box.Width + 1e-9d, "contain 的宽度不能超过盒子");
        Assert.IsTrue(p.DestRectPx.Height <= box.Height + 1e-9d, "contain 的高度不能超过盒子");

        Assert.AreEqual(400d, p.DestRectPx.Width, 1e-9d, "取较小系数 2：宽度 = 200 × 2");
        Assert.AreEqual(200d, p.DestRectPx.Height, 1e-9d, "取较小系数 2：高度 = 100 × 2");

        // 居中：上下各留 (300-200)/2 = 50
        Assert.AreEqual(0d, p.DestRectPx.X, 1e-9d, "宽度已撑满，X 偏移应为 0");
        Assert.AreEqual(50d, p.DestRectPx.Y, 1e-9d, "剩余高度应上下均分（居中）");

        // 至少有一个方向撑满 —— 这才能叫"缩放到放不下为止"。
        bool touched = Math.Abs(p.DestRectPx.Width - box.Width) < 1e-9d
                       || Math.Abs(p.DestRectPx.Height - box.Height) < 1e-9d;
        Assert.IsTrue(touched, "contain 必须至少有一个方向撑满，否则说明缩放系数算小了");
    }

    /// <summary>
    /// <see cref="ImageStretch.UniformToFill"/>（<c>cover</c>）必须<b>两个方向都铺满</b>：
    /// 目标矩形在两个方向上都 ≥ 盒子，且取的是两个系数里<b>较大</b>的那个；仍然居中。
    ///
    /// <para>
    /// 这是与上一条互为反面的判据，也是贴图默认模式必须锁住的行为。
    /// "居中"在 cover 下表现为<b>负偏移</b>（图像溢出到盒子左上角之外），
    /// 所以断言写成 <c>偏移 + 尺寸/2 == 盒子/2</c> 这种与符号无关的形式。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 铺满模式必须两方向都覆盖且居中()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.UniformToFill);
        var box = new Size(400d, 300d);

        var p = ImageProjection.Project(brush, new Size(200d, 100d), box);

        Assert.IsTrue(p.DestRectPx.Width >= box.Width - 1e-9d, "cover 宽度必须 ≥ 盒子（不能留白）");
        Assert.IsTrue(p.DestRectPx.Height >= box.Height - 1e-9d, "cover 高度必须 ≥ 盒子（不能留白）");

        Assert.AreEqual(600d, p.DestRectPx.Width, 1e-9d, "取较大系数 3：宽度 = 200 × 3");
        Assert.AreEqual(300d, p.DestRectPx.Height, 1e-9d, "取较大系数 3：高度 = 100 × 3");

        Assert.AreEqual(-100d, p.DestRectPx.X, 1e-9d, "溢出的 200 应在左右各裁 100（居中）");
        Assert.AreEqual(0d, p.DestRectPx.Y, 1e-9d, "高度刚好铺满，Y 偏移应为 0");

        // 居中的符号无关判据：矩形中心必须与盒子中心重合。
        Assert.AreEqual(box.Width / 2d, p.DestRectPx.X + p.DestRectPx.Width / 2d, 1e-9d,
            "目标矩形的中心必须与盒子中心重合（X）");
        Assert.AreEqual(box.Height / 2d, p.DestRectPx.Y + p.DestRectPx.Height / 2d, 1e-9d,
            "目标矩形的中心必须与盒子中心重合（Y）");
    }

    /// <summary>
    /// <see cref="ImageStretch.None"/> 必须<b>不缩放</b>：尺寸等于自然尺寸，并居中。
    ///
    /// <para>
    /// 一个容易搞错的细节：图比盒子<b>小</b>时它是居中留白，图比盒子<b>大</b>时
    /// 是居中溢出（超出部分裁剪）。两条都用同一个偏移公式，所以一并锁住。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 原始尺寸模式必须不缩放且居中()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.None);

        // 图比盒子小：居中留白
        var small = ImageProjection.Project(brush, new Size(200d, 100d), new Size(400d, 300d));
        Assert.AreEqual(200d, small.DestRectPx.Width, 1e-9d, "None 不能缩放（宽度）");
        Assert.AreEqual(100d, small.DestRectPx.Height, 1e-9d, "None 不能缩放（高度）");
        Assert.AreEqual(100d, small.DestRectPx.X, 1e-9d, "应水平居中：(400-200)/2");
        Assert.AreEqual(100d, small.DestRectPx.Y, 1e-9d, "应垂直居中：(300-100)/2");

        // 图比盒子大：居中溢出（允许负偏移）
        var large = ImageProjection.Project(brush, new Size(800d, 600d), new Size(400d, 300d));
        Assert.AreEqual(800d, large.DestRectPx.Width, 1e-9d, "None 下超大的图仍然不缩放");
        Assert.AreEqual(-200d, large.DestRectPx.X, 1e-9d, "溢出时偏移为负（居中裁剪）");
        Assert.AreEqual(-150d, large.DestRectPx.Y, 1e-9d, "溢出时偏移为负（居中裁剪）");
    }

    /// <summary>
    /// 四种模式都必须取<b>整块</b>源图。
    ///
    /// <para>
    /// <see cref="ImageProjection.SourceRectPx"/> 目前对四种模式都是整图 ——
    /// 它是为将来的裁剪语义预留的位置。这条测试锁住"现在确实没有意外的裁剪"，
    /// 免得将来有人改 <c>DestRectPx</c> 时顺手动了源矩形而没人发现。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 四种模式的源矩形都必须是整块图()
    {
        var natural = new Size(320d, 180d);
        var box = new Size(500d, 500d);

        foreach (ImageStretch stretch in new[]
                 {
                     ImageStretch.None, ImageStretch.Fill,
                     ImageStretch.Uniform, ImageStretch.UniformToFill,
                 })
        {
            var brush = new ImageBrush(ImageSource.FromFile("a.png"), stretch);
            var p = ImageProjection.Project(brush, natural, box);

            Assert.AreEqual(0d, p.SourceRectPx.X, 1e-9d, $"{stretch}：源矩形应从原点开始");
            Assert.AreEqual(0d, p.SourceRectPx.Y, 1e-9d, $"{stretch}：源矩形应从原点开始");
            Assert.AreEqual(320d, p.SourceRectPx.Width, 1e-9d, $"{stretch}：源矩形宽度应为整图");
            Assert.AreEqual(180d, p.SourceRectPx.Height, 1e-9d, $"{stretch}：源矩形高度应为整图");
        }
    }

    /// <summary>
    /// 投影结果必须记录本次用的自然尺寸与盒子尺寸，方便调用方与调试核对。
    /// </summary>
    [TestMethod]
    public void 投影必须带上是哪块图与哪个盒子()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.Uniform);
        var natural = new Size(321d, 123d);
        var box = new Size(77d, 55d);

        var p = ImageProjection.Project(brush, natural, box);

        Assert.IsTrue(p.NaturalSize.Equals(natural), "应记录本次使用的自然尺寸");
        Assert.IsTrue(p.Box.Equals(box), "应记录本次的盒子尺寸");
    }

    // —— 5. 退化输入（"绝不抛"契约）——

    /// <summary>
    /// 自然尺寸或盒子尺寸为 0 时必须<b>不抛</b>，而是标记为退化。
    ///
    /// <para>
    /// 这是 <see cref="IBackgroundSetter"/> 的"绝不抛"契约在贴图上的落点，
    /// 而且贴图比渐变<b>更容易踩到</b>：它有两个可能为 0 的输入源 ——
    /// 盒子侧是"还没布局"，图像侧是"还没解码完 / 解码失败"。
    /// 两者都是常态。若这里抛，"设置背景"这个无害操作会变成崩溃。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 零尺寸必须不抛且标记为退化()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"));

        Assert.IsTrue(ImageProjection.Project(brush, Size.Zero, new Size(100d, 100d)).IsDegenerate,
            "自然尺寸为 0（还没解码好）必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(100d, 100d), Size.Zero).IsDegenerate,
            "盒子尺寸为 0（还没布局）必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(0d, 100d), new Size(100d, 100d)).IsDegenerate,
            "只有宽度为 0 也必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(100d, 100d), new Size(100d, 0d)).IsDegenerate,
            "只有高度为 0 也必须判为退化");
    }

    /// <summary>
    /// 非有限值（<see cref="Size.Infinite"/> / NaN）与负尺寸也必须不抛，判为退化。
    ///
    /// <para>
    /// <see cref="Size.Infinite"/> 是 <c>Measure</c> 的真实输入，
    /// 历史上出现过"无穷约束被误传到背景映射"这类事故；
    /// 与其让那个越界错误穿过整个渲染栈，不如在这里收敛成"跳过绘制"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 非有限或负尺寸必须不抛且标记为退化()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"));

        Assert.IsTrue(ImageProjection.Project(brush, Size.Infinite, new Size(100d, 100d)).IsDegenerate,
            "无穷自然尺寸必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(100d, 100d), Size.Infinite).IsDegenerate,
            "无穷盒子尺寸必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(double.NaN, 100d), new Size(100d, 100d)).IsDegenerate,
            "NaN 自然尺寸必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(100d, 100d), new Size(double.NaN, 100d)).IsDegenerate,
            "NaN 盒子尺寸必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(-100d, -50d), new Size(100d, 100d)).IsDegenerate,
            "负自然尺寸必须判为退化");
        Assert.IsTrue(ImageProjection.Project(brush, new Size(100d, 100d), new Size(-100d, 50d)).IsDegenerate,
            "负盒子尺寸必须判为退化");
    }

    /// <summary>
    /// 退化时两个矩形都必须归零 —— 给渲染端一个明确可识别的"不要画"信号。
    ///
    /// <para>
    /// 不用"尺寸为 0 的矩形"本身当信号，是因为它与"合法的 0×0"无法区分；
    /// <see cref="ImageProjection.IsDegenerate"/> 才是那个明确指令。
    /// 但矩形也必须是干净的值 —— 否则渲染端若漏判标志位，
    /// 会拿一个看起来尺寸正常的矩形去画，得到一个随平台而异的垃圾结果。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 退化时两个矩形必须归零()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"));

        var p = ImageProjection.Project(brush, Size.Zero, new Size(100d, 100d));

        Assert.IsTrue(p.DestRectPx == Rect.Zero, "退化时目标矩形必须为零");
        Assert.IsTrue(p.SourceRectPx == Rect.Zero, "退化时源矩形必须为零");
    }

    /// <summary>
    /// 退化判定必须<b>只由输入决定</b>，与缩放模式无关。
    ///
    /// <para>
    /// 四种模式的几何分支各不相同，若有人把退化判断写进了某个 <c>case</c> 里，
    /// 就会出现"某个模式下不退化、换个模式才退化"这种极难查的不一致。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 退化判定必须与缩放模式无关()
    {
        foreach (ImageStretch stretch in new[]
                 {
                     ImageStretch.None, ImageStretch.Fill,
                     ImageStretch.Uniform, ImageStretch.UniformToFill,
                 })
        {
            var brush = new ImageBrush(ImageSource.FromFile("a.png"), stretch);

            Assert.IsTrue(ImageProjection.Project(brush, Size.Zero, new Size(10d, 10d)).IsDegenerate,
                $"{stretch}：图像侧为零时必须退化");
            Assert.IsTrue(ImageProjection.Project(brush, new Size(10d, 10d), Size.Zero).IsDegenerate,
                $"{stretch}：盒子侧为零时必须退化");
            Assert.IsFalse(ImageProjection.Project(brush, new Size(10d, 10d), new Size(10d, 10d)).IsDegenerate,
                $"{stretch}：合法输入必须不退化");
        }
    }

    /// <summary>
    /// 一个像素宽/高的极端输入必须被当作合法（而不是退化）。
    ///
    /// <para>
    /// "极小但合法"是最容易被校验误伤的一档：若把判定写成 <c>&gt;= 1</c> 或
    /// 类似的写法，1×1 的贴图或盒子就会被静默丢弃，症状是"小图不显示"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 极小但合法的尺寸必须被接受()
    {
        var brush = new ImageBrush(ImageSource.FromFile("a.png"), ImageStretch.UniformToFill);

        var p = ImageProjection.Project(brush, new Size(1d, 1d), new Size(1000d, 1000d));

        Assert.IsFalse(p.IsDegenerate, "1×1 的图是合法的，不能被当成退化");
        Assert.AreEqual(1000d, p.DestRectPx.Width, 1e-9d, "1×1 的图 cover 后应放大到铺满");
        Assert.AreEqual(1000d, p.DestRectPx.Height, 1e-9d);
    }
}
