using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 场景剔除（阶段三）的契约护栏：剔除判定是<b>纯函数</b>,锁它的边界条件 ——
/// 剔除漏一个该画的元素是渲染错误,多剔一个不该剔的是闪烁/缺块;
/// 保守方向永远是对的：拿不准（无墨迹界、带栅格效果、无脏区）就不剔。
/// </summary>
[TestClass]
public class SceneCullerTests
{
    private static readonly Rect Cull = new(100, 100, 50, 50);   // 脏区 (100,100)-(150,150)

    [TestMethod]
    public void 无脏区时永不剔除()
    {
        Assert.IsFalse(SceneCuller.ShouldSkipDraw(DrawingTransform.Identity, new Rect(0, 0, 10, 10),
            hasRasterEffect: false, cull: null), "null 脏区 = 全失效帧,行为必须与剔除前一致。");
        Assert.IsFalse(SceneCuller.SkipSubtree(DrawingTransform.Identity, clipToBounds: true,
            new Rect(0, 0, 10, 10), hasRasterEffect: false, cull: null));
    }

    [TestMethod]
    public void 墨迹界未知时不剔除()
    {
        Assert.IsFalse(SceneCuller.ShouldSkipDraw(DrawingTransform.Identity, inkBounds: null,
            hasRasterEffect: false, cull: Cull),
            "LocalInkBounds 为空 = 元素可能画到布局界外,拿不准就不剔。");
    }

    [TestMethod]
    public void 栅格效果元素永不剔除()
    {
        // 元素本体在脏区外,但模糊/阴影的合成输出可能延伸进脏区。
        Assert.IsFalse(SceneCuller.ShouldSkipDraw(DrawingTransform.Identity, new Rect(0, 0, 10, 10),
            hasRasterEffect: true, cull: Cull));
        Assert.IsFalse(SceneCuller.SkipSubtree(DrawingTransform.Identity, clipToBounds: true,
            new Rect(0, 0, 10, 10), hasRasterEffect: true, cull: Cull));
    }

    [TestMethod]
    public void 界外元素被剔除且界内元素保留()
    {
        Assert.IsTrue(SceneCuller.ShouldSkipDraw(DrawingTransform.Identity, new Rect(0, 0, 10, 10),
            hasRasterEffect: false, cull: Cull), "左上角元素与脏区不相交,应剔除。");
        Assert.IsFalse(SceneCuller.ShouldSkipDraw(DrawingTransform.Identity, new Rect(120, 120, 10, 10),
            hasRasterEffect: false, cull: Cull), "脏区内部元素必须保留。");
        Assert.IsFalse(SceneCuller.ShouldSkipDraw(DrawingTransform.Identity, new Rect(145, 145, 10, 10),
            hasRasterEffect: false, cull: Cull), "与脏区边缘相交的元素必须保留（相交判定为开区间重叠）。");
    }

    [TestMethod]
    public void 变换后的界参与判定()
    {
        // 元素布局在原点,经平移变换落到脏区上 —— 不剔除;平移到别处 —— 剔除。
        var onto = DrawingTransform.Translation(110, 110);
        var away = DrawingTransform.Translation(300, 300);

        Assert.IsFalse(SceneCuller.ShouldSkipDraw(onto, new Rect(0, 0, 20, 20),
            hasRasterEffect: false, cull: Cull));
        Assert.IsTrue(SceneCuller.ShouldSkipDraw(away, new Rect(0, 0, 20, 20),
            hasRasterEffect: false, cull: Cull));
    }

    [TestMethod]
    public void 子树跳过仅限带裁剪且布局界不相交的元素()
    {
        Assert.IsTrue(SceneCuller.SkipSubtree(DrawingTransform.Identity, clipToBounds: true,
            new Rect(0, 0, 10, 10), hasRasterEffect: false, cull: Cull),
            "ClipToBounds 元素布局界在脏区外:子元素被父裁剪传播锁死,整棵子树不可见。");

        Assert.IsFalse(SceneCuller.SkipSubtree(DrawingTransform.Identity, clipToBounds: false,
            new Rect(0, 0, 10, 10), hasRasterEffect: false, cull: Cull),
            "不裁剪的容器,子元素可经 RenderTransform 越出父布局界 —— 只能逐元素判定。");

        Assert.IsFalse(SceneCuller.SkipSubtree(DrawingTransform.Identity, clipToBounds: true,
            new Rect(0, 0, 200, 200), hasRasterEffect: false, cull: Cull),
            "布局界覆盖脏区的元素,子树可能可见。");
    }

    [TestMethod]
    public void 墨迹界口径与损伤跟踪一致()
    {
        var layout = new Rect(0, 0, 100, 50);
        var ink = new Rect(-20, -20, 140, 90);

        Assert.AreEqual(layout, SceneCuller.ResolveInkBounds(clipToBounds: true, layout, ink),
            "ClipToBounds 元素的可见墨迹就是布局界 —— 与 DamageTracker.Visit 同口径。");
        Assert.AreEqual(ink, SceneCuller.ResolveInkBounds(clipToBounds: false, layout, ink));
        Assert.IsNull(SceneCuller.ResolveInkBounds(clipToBounds: false, layout, null));
    }

    [TestMethod]
    public void 渲染帧默认携带空脏区()
    {
        var frame = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        Assert.IsNull(frame.Damage, "三参构造（全失效帧/既有调用点）必须保持 null —— 剔除退化为不生效。");
        Assert.AreEqual(Cull, new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero, Cull).Damage);
    }
}
