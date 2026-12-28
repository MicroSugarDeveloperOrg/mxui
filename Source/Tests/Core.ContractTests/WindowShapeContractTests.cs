using System.Collections.Generic;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 窗口<b>形状（圆角）</b>的契约护栏（异形窗口骨架的第 ① 块能力）。
///
/// <para>
/// 锁的核心命题与 <see cref="WindowInputContractTests"/> 同构：
/// <b><see cref="IWindow.CornerRadius"/> 只负责"裁"，与视觉/输入语义严格正交</b>。
/// 最容易被破坏的边界是两条：① 设圆角顺手去开"窗口透明"（把形状意图翻译成
/// 合成意图 —— 那是 <see cref="IWindow.Backdrop"/> 的职责）；② 设圆角顺手去改
/// 输入命中（形状是否影响命中是<b>平台实现差异</b>：GTK3 region 连输入一起裁、
/// macOS layer 只裁视觉、Win11 DWM 由系统处理 —— Core 层绝不能替平台做这个决定）。
/// </para>
///
/// <para>
/// 各平台真实表现（DWM 量化 / region 硬边 / CSS 命中跟随）不属于本文件范围 ——
/// 那是平台能力，靠各 Bridge 的注释与实机验证保证。本文件只保证 Core 层语义。
/// </para>
/// </summary>
[TestClass]
public class WindowShapeContractTests
{
    /// <summary>记录属性通知的假 Handler —— 只关心"通知了什么"，不关心画了什么。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<string> PropertyUpdates { get; } = new();

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null) => true;
    }

    sealed class Fixture
    {
        public Window Window { get; }
        public RecordingHandler Handler { get; }

        public Fixture()
        {
            Window = new Window();
            Handler = new RecordingHandler();
            Handler.SetVirtualView(Window);
            Window.Handler = Handler;
        }
    }

    // —— 1. 默认值 ——

    [TestMethod]
    public void CornerRadius默认必须是0()
    {
        var f = new Fixture();
        Assert.AreEqual(0d, f.Window.CornerRadius,
            "默认必须是方角 —— 圆角是显式 opt-in 的能力，不能默认打开，否则普通窗口会莫名被裁。");
    }

    // —— 2. 变更必须通知到平台 ——

    [TestMethod]
    public void 设置CornerRadius必须通知平台()
    {
        var f = new Fixture();
        f.Window.CornerRadius = 18d;

        CollectionAssert.Contains(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.CornerRadius),
            "改了圆角却没通知平台，平台侧的形状设置就不会更新。");
    }

    [TestMethod]
    public void 从正数改回0也必须通知()
    {
        var f = new Fixture();
        f.Window.CornerRadius = 18d;
        int afterOn = f.Handler.PropertyUpdates.Count;

        f.Window.CornerRadius = 0d;

        Assert.IsTrue(f.Handler.PropertyUpdates.Count > afterOn,
            "撤销圆角同样是一次真实变更，必须通知 —— 否则窗口会永久卡在圆角状态。");
        Assert.AreEqual(0d, f.Window.CornerRadius);
    }

    // —— 3. 正交性护栏（本文件最重要的一组）——

    [TestMethod]
    public void 改圆角不得牵动合成与输入属性()
    {
        var f = new Fixture();
        f.Window.CornerRadius = 18d;

        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.Backdrop),
            "圆角只负责'裁'，被裁角落露什么是材质的职责 —— 改圆角绝不能顺手改 Backdrop。");
        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.Opacity),
            "同理，绝不能牵动 Opacity（WinForms 上乱动分层窗口有整窗全透的前科）。");
        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.IsInputTransparent),
            "形状是否影响命中是平台实现差异（GTK3 裁 / macOS 不裁），Core 不能替平台决定。");
    }

    [TestMethod]
    public void 改合成与输入属性也不得牵动圆角()
    {
        var f = new Fixture();
        f.Window.Opacity = 0.5d;
        f.Window.Backdrop = WindowBackdropKind.Transparent;
        f.Window.IsInputTransparent = true;

        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.CornerRadius),
            "反向同样成立：设透明材质或穿透，都不能顺手裁窗口形状。");
        Assert.AreEqual(0d, f.Window.CornerRadius, "值本身也不能被别的操作改掉。");
    }

    [TestMethod]
    public void 圆角与穿透与置顶可以任意组合()
    {
        var f = new Fixture();
        f.Window.TopMost = true;
        f.Window.IsInputTransparent = true;
        f.Window.CornerRadius = 18d;

        Assert.IsTrue(f.Window.TopMost);
        Assert.IsTrue(f.Window.IsInputTransparent,
            "置顶 + 穿透 + 圆角正是桌面挂件的典型组合（GTK3 上输入 region 由穿透优先，"
            + "但 Core 层的值必须能共存，优先级是 Bridge 的实现细节）。");
        Assert.AreEqual(18d, f.Window.CornerRadius);

        f.Window.CornerRadius = 0d;
        Assert.IsTrue(f.Window.IsInputTransparent, "撤销圆角不该影响穿透。");
    }

    // —— 4. 幂等 ——

    [TestMethod]
    public void 重复设相同值不产生多余通知()
    {
        var f = new Fixture();
        f.Window.CornerRadius = 18d;
        int afterFirst = f.Handler.PropertyUpdates.Count(
            p => p == nameof(IWindow.CornerRadius));

        f.Window.CornerRadius = 18d;
        f.Window.CornerRadius = 18d;

        int afterRepeat = f.Handler.PropertyUpdates.Count(
            p => p == nameof(IWindow.CornerRadius));
        Assert.AreEqual(afterFirst, afterRepeat,
            "值没变就不该再通知 —— 否则 GTK3 那种要重建 region 的平台每次都白干一遍。");
    }

    // —— 5. 负值 ——

    [TestMethod]
    public void 负半径作为无效值保留原样传递由平台钳制()
    {
        var f = new Fixture();
        f.Window.CornerRadius = -5d;

        // Core 不做钳制：负数与 0 在所有平台的判断里都落在"方角"分支
        // （> 0 才裁），钳制留给平台侧（WASM 的 MapCornerRadius 里有显式 < 0 → 0）。
        // 这里锁的是"负值不会在 Core 层被悄悄改写或吞掉通知"。
        CollectionAssert.Contains(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.CornerRadius));
        Assert.AreEqual(-5d, f.Window.CornerRadius);
    }

    // —— 6. 自由形状（WindowShape / IWindow.Shape）——

    [TestMethod]
    public void Shape默认必须是null()
    {
        var f = new Fixture();
        Assert.IsNull(f.Window.Shape,
            "默认必须是矩形 —— 自由形状是显式 opt-in 的能力，不能默认裁剪。");
    }

    [TestMethod]
    public void 设置Shape必须通知平台()
    {
        var f = new Fixture();
        f.Window.Shape = new WindowShape(new WindowShapeRectangle(new Rect(0.1, 0.1, 0.8, 0.8)));

        CollectionAssert.Contains(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.Shape),
            "设了形状却没通知平台，平台侧的轮廓就不会更新。");
    }

    [TestMethod]
    public void Shape设回null也必须通知()
    {
        var f = new Fixture();
        f.Window.Shape = new WindowShape(new WindowShapeEllipse(new Point(0.5, 0.5), 0.5, 0.5));
        int afterOn = f.Handler.PropertyUpdates.Count;

        f.Window.Shape = null;

        Assert.IsTrue(f.Handler.PropertyUpdates.Count > afterOn,
            "撤销形状同样是一次真实变更，必须通知 —— 否则窗口永久卡在异形轮廓。");
        Assert.IsNull(f.Window.Shape);
    }

    [TestMethod]
    public void 改Shape不得牵动合成输入与圆角属性()
    {
        var f = new Fixture();
        f.Window.Shape = new WindowShape(new WindowShapeRectangle(new Rect(0, 0, 1, 1)));

        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.Backdrop),
            "Shape 只负责'裁'，被裁区域露什么是材质的职责 —— 改形状绝不能顺手改 Backdrop。");
        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.IsInputTransparent),
            "输入是否跟随形状是平台能力差异（region 系跟随、macOS 不跟随），Core 不能替平台决定。");
        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.CornerRadius),
            "圆角与形状正交可叠加（见 IWindow.Shape 的注释），设形状不得清圆角。");
    }

    [TestMethod]
    public void 改其他属性也不得牵动Shape()
    {
        var f = new Fixture();
        var shape = new WindowShape(new WindowShapeRectangle(new Rect(0, 0, 1, 1)));
        f.Window.Shape = shape;

        f.Window.Backdrop = WindowBackdropKind.Transparent;
        f.Window.IsInputTransparent = true;
        f.Window.CornerRadius = 18d;

        Assert.AreSame(shape, f.Window.Shape,
            "反向同样成立：材质/穿透/圆角都不得改写或清掉形状。");
    }

    [TestMethod]
    public void 同一Shape实例重复设置不产生多余通知()
    {
        var f = new Fixture();
        var shape = new WindowShape(new WindowShapeRectangle(new Rect(0, 0, 1, 1)));
        f.Window.Shape = shape;
        int afterFirst = f.Handler.PropertyUpdates.Count(p => p == nameof(IWindow.Shape));

        f.Window.Shape = shape;
        f.Window.Shape = shape;

        int afterRepeat = f.Handler.PropertyUpdates.Count(p => p == nameof(IWindow.Shape));
        Assert.AreEqual(afterFirst, afterRepeat,
            "同一实例重复设不应重复通知 —— 否则平台侧每次都白重建一遍轮廓。");
        // 注：Shape 未实现值相等（并集对象的 Equals 是引用比较），内容相同的新实例
        // 会通知 —— 这是有意的保守行为，平台侧靠"应用前比对"自行兜底（WASM 的
        // _appliedClip 缓存），不值得为省一次映射引入深比较。
    }

    // —— 7. WindowShape 构造契约（早失败，与渐变色标同一精神）——

    [TestMethod]
    public void 空形状构造必须抛异常()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new WindowShape(),
            "空并集在每个平台上都是'看起来没效果'的静默 bug，构造时必须当场失败。");
    }

    [TestMethod]
    public void 少于三个顶点的多边形构造必须抛异常()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new WindowShapePolygon(new Point(0, 0), new Point(1, 0)));
    }

    [TestMethod]
    public void 全共线多边形构造必须抛异常()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new WindowShapePolygon(new Point(0, 0), new Point(0.5, 0.5), new Point(1, 1)),
            "共线多边形围不出面积，region/clip 都是空 —— 与少顶点同罪。");
    }

    [TestMethod]
    public void 逆时针多边形被规范为顺时针()
    {
        // 顺时针（屏幕坐标，y 向下）：(0,0)→(1,0)→(1,1)。
        var clockwise = new WindowShapePolygon(new Point(0, 0), new Point(1, 0), new Point(1, 1));
        // 同一形状的逆时针给点顺序。
        var counter = new WindowShapePolygon(new Point(0, 0), new Point(1, 1), new Point(1, 0));

        // nonzero 并集的前提是所有子路径同向。锁住"构造时规范方向"这个契约：
        // 两种给点顺序必须产出同一条多边形。倒序不旋转起点，所以按环序比较
        // （从 counter 的某个顶点起转一圈，应与 clockwise 逐点相等）。
        var cw = clockwise.Points;
        var cc = counter.Points;
        Assert.AreEqual(cw.Count, cc.Count);

        int offset = -1;
        for (int i = 0; i < cc.Count; i++)
        {
            if (cc[i].Equals(cw[0])) { offset = i; break; }
        }
        Assert.IsTrue(offset >= 0, "规范化后的顶点集应与原顶点集相同。");
        for (int i = 0; i < cw.Count; i++)
            Assert.AreEqual(cw[i], cc[(offset + i) % cc.Count],
                $"环序第 {i} 个顶点不一致 —— 规范化后不是同一条顺时针多边形。");
    }

    [TestMethod]
    public void 构造时深拷贝顶点数组外部改动不影响形状()
    {
        var points = new Point[] { new(0, 0), new(1, 0), new(1, 1) };
        var polygon = new WindowShapePolygon(points);
        points[0] = new Point(9, 9);

        Assert.AreEqual(0d, polygon.Points[0].X,
            "外部改动传入数组不得影响已构造的形状 —— 形状是不可变值对象。");
    }
}
