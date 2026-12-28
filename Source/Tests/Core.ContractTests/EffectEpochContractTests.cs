using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 效果纪元的契约护栏（键控栅格效果缓存的正确性前提）。
///
/// <para>
/// 锁的核心命题：<b>任何会改变效果子树渲染像素的失效都必须推进该效果承载者的纪元；
/// 无关元素的失效不得推进</b>。前者漏掉 = 键控缓存把旧像素当新像素复用（渲染错误）；
/// 后者失守 = 缓存无谓失效（性能优化失效）。见 <see cref="EffectLayerKey"/> 与
/// DrawingDamageTracker.Record 的提升注释。
/// </para>
/// </summary>
[TestClass]
public class EffectEpochContractTests
{
    private sealed class ShadowPanel : DrawingPanel
    {
        public ShadowPanel() =>
            Effects = new DrawingEffectChain(new DrawingDropShadowEffect(2, 3, 4, Color.FromArgb(160, 0, 0, 0)));
    }

    private static (DrawingScene Scene, ShadowPanel Panel, DrawingTextBlock Child) CreateFixture()
    {
        var scene = new DrawingScene();
        var panel = new ShadowPanel { LocalInkBounds = new Rect(0, 0, 200, 100) };
        var child = new DrawingTextBlock { Text = "hello" };
        panel.Children.Add(child);
        scene.Children.Add(panel);
        scene.Arrange(new Rect(0, 0, 400, 300));
        return (scene, panel, child);
    }

    [TestMethod]
    public void 自身失效推进效果承载者的纪元()
    {
        var (scene, panel, _) = CreateFixture();
        var before = panel.EffectEpoch;

        panel.InvalidateVisual();

        Assert.IsTrue(panel.EffectEpoch > before,
            "带效果元素的自身失效会改变其合成输出 —— 纪元必须前进，否则键控缓存会复用旧像素。");
    }

    [TestMethod]
    public void 后代失效沿祖先提升推进纪元()
    {
        var (scene, panel, child) = CreateFixture();
        var before = panel.EffectEpoch;

        child.InvalidateVisual();

        Assert.IsTrue(panel.EffectEpoch > before,
            "后代失效经由 damage 提升路径命中效果承载者 —— 纪元必须前进。");
    }

    [TestMethod]
    public void 按下态与内容变化走同一条提升路径()
    {
        var (scene, panel, child) = CreateFixture();
        var before = panel.EffectEpoch;

        child.Text = "changed";   // BindableProperty AffectsRender → InvalidateVisual

        Assert.IsTrue(panel.EffectEpoch > before,
            "内容属性变化触发的失效与直接 InvalidateVisual 必须等价地推进纪元。");
    }

    [TestMethod]
    public void 无关元素的失效不影响纪元()
    {
        var (scene, panel, _) = CreateFixture();
        var outsider = new DrawingTextBlock { Text = "outside" };
        scene.Children.Add(outsider);
        scene.Arrange(new Rect(0, 0, 400, 300));
        var before = panel.EffectEpoch;

        outsider.InvalidateVisual();

        Assert.AreEqual(before, panel.EffectEpoch,
            "无祖先关系的元素失效与该效果子树无关 —— 纪元必须保持，否则缓存的省事归零。");
    }

    [TestMethod]
    public void 多层效果嵌套时每一层都被推进()
    {
        var scene = new DrawingScene();
        var outer = new ShadowPanel { LocalInkBounds = new Rect(0, 0, 200, 100) };
        var inner = new ShadowPanel { LocalInkBounds = new Rect(0, 0, 100, 50) };
        var child = new DrawingTextBlock { Text = "leaf" };
        inner.Children.Add(child);
        outer.Children.Add(inner);
        scene.Children.Add(outer);
        scene.Arrange(new Rect(0, 0, 400, 300));
        var outerBefore = outer.EffectEpoch;
        var innerBefore = inner.EffectEpoch;

        child.InvalidateVisual();

        Assert.IsTrue(inner.EffectEpoch > innerBefore, "直接效果承载者必须推进。");
        Assert.IsTrue(outer.EffectEpoch > outerBefore, "外层效果承载者的合成输出同样改变，必须推进。");
    }

    [TestMethod]
    public void 键控缓存按纪元与参数命中()
    {
        var cache = new DrawingKeyedEffectCache(static _ => { });
        var element = new DrawingTextBlock();
        var key = new EffectLayerKey(element, epoch: 5);
        var color = Color.FromArgb(160, 0, 0, 0);
        var source = DrawingImage.FromRgba32(4, 4, new byte[4 * 4 * 4]);
        var result = new DrawingRasterEffectResult(source, offsetX: 1, offsetY: 2);

        Assert.IsFalse(cache.TryGet(key, kind: 1, sigma: 2, offsetX: 3, offsetY: 4,
            color, layerWidth: 8, layerHeight: 8, out _), "未存储前不得命中。");

        cache.Store(key, kind: 1, sigma: 2, offsetX: 3, offsetY: 4,
            color, layerWidth: 8, layerHeight: 8, result, native: new object());

        Assert.IsTrue(cache.TryGet(key, kind: 1, sigma: 2, offsetX: 3, offsetY: 4,
            color, layerWidth: 8, layerHeight: 8, out var hit), "同纪元同参数必须命中。");
        Assert.AreSame(result, hit.Result, "命中必须返回存入的那份滤波结果。");
        Assert.AreEqual(1, cache.KeyedHits);

        var nextEpoch = new EffectLayerKey(element, epoch: 6);
        Assert.IsFalse(cache.TryGet(nextEpoch, kind: 1, sigma: 2, offsetX: 3, offsetY: 4,
            color, layerWidth: 8, layerHeight: 8, out _),
            "纪元前进后旧条目必须失效 —— 这是缓存正确性的根基。");
    }

    [TestMethod]
    public void 键控缓存按层尺寸区分条目()
    {
        var cache = new DrawingKeyedEffectCache(static _ => { });
        var element = new DrawingTextBlock();
        var key = new EffectLayerKey(element, epoch: 1);
        var source = DrawingImage.FromRgba32(4, 4, new byte[4 * 4 * 4]);
        var result = new DrawingRasterEffectResult(source, 0, 0);

        cache.Store(key, kind: 0, sigma: 2, offsetX: 0, offsetY: 0,
            Colors.Black, layerWidth: 64, layerHeight: 64, result, native: new object());

        Assert.IsFalse(cache.TryGet(key, kind: 0, sigma: 2, offsetX: 0, offsetY: 0,
            Colors.Black, layerWidth: 128, layerHeight: 64, out _),
            "层尺寸不同意味着几何不同 —— 不允许跨尺寸复用。");
    }

    [TestMethod]
    public void 相同参数的效果链位置与绘制上下文分别缓存()
    {
        var cache = new DrawingKeyedEffectCache(static _ => { });
        using var element = new DrawingTextBlock();
        var first = new EffectLayerKey(element, 1, 0);
        var second = new EffectLayerKey(element, 1, 1);
        var image = DrawingImage.FromRgba32(4, 4, new byte[64]);
        var result = new DrawingRasterEffectResult(image, 0, 0);
        cache.Store(first, 0, 2, 0, 0, Colors.Black, 8, 8, result, image, ("clip", 10));
        Assert.IsFalse(cache.TryGet(second, 0, 2, 0, 0, Colors.Black, 8, 8, ("clip", 10), out _));
        Assert.IsFalse(cache.TryGet(first, 0, 2, 0, 0, Colors.Black, 8, 8, ("clip", 20), out _));
        cache.Store(second, 0, 2, 0, 0, Colors.Black, 8, 8, result, image, ("clip", 10));
        Assert.IsTrue(cache.TryGet(first, 0, 2, 0, 0, Colors.Black, 8, 8, ("clip", 10), out _));
        Assert.IsTrue(cache.TryGet(second, 0, 2, 0, 0, Colors.Black, 8, 8, ("clip", 10), out _));
        cache.Clear();
        Assert.IsFalse(cache.TryGet(first, 0, 2, 0, 0, Colors.Black, 8, 8, ("clip", 10), out _));
    }

    [TestMethod]
    public void 无键请求永远走不进缓存()
    {
        var cache = new DrawingKeyedEffectCache(static _ => { });
        var key = default(EffectLayerKey);
        var source = DrawingImage.FromRgba32(4, 4, new byte[4 * 4 * 4]);
        var result = new DrawingRasterEffectResult(source, 0, 0);

        Assert.IsFalse(cache.TryGet(key, 0, 1, 0, 0, Colors.Black, 8, 8, out _));
        Assert.ThrowsExactly<ArgumentException>(() =>
            cache.Store(key, 0, 1, 0, 0, Colors.Black, 8, 8, result, new object()),
            "无键存储是调用方 bug —— 元素纪元管线没有接上，静默存入会永久占住内存。");
    }
}
