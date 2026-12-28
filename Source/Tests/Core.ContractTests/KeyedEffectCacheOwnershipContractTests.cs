using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="DrawingKeyedEffectCache"/> 的<b>资源所有权</b>护栏。
///
/// <para>
/// 与 <see cref="EffectEpochContractTests"/> 分工：那边锁"纪元正确性"（键控快路径的前提），
/// 这边锁"原生位图的生命周期"。<b>两条都不可省</b> —— 键控缓存是唯一一条"把 native 所有权
/// 交给缓存、由缓存代为释放"的渲染通路，一旦释放时机错了就是 use-after-free / double free /
/// 静默泄漏，而这类缺陷在画面上完全看不出来。
/// </para>
///
/// <para>
/// ⚠️ 这里的每条用例都注入<b>真的会被调用并计数</b>的 dispose 委托。这是本文件存在的理由：
/// 键控缓存的另外 4 条用例注入的是 <c>static _ => { }</c>（不释放），所以它们测的是
/// "缓存能不能命中"，对"资源有没有正确释放"完全无鉴别力。
/// </para>
/// </summary>
[TestClass]
public class KeyedEffectCacheOwnershipContractTests
{
    /// <summary>可观测的原生资源：模拟 Android Bitmap / iOS CachedImage 的释放计数。</summary>
    private sealed class TrackedNative
    {
        public int DisposeCount;
        public override string ToString() => $"native(已释放 {DisposeCount} 次)";
    }

    private static DrawingKeyedEffectCache CreateCache(long capacityBytes)
        => new(native => ((TrackedNative)native).DisposeCount++, capacityBytes);

    private static DrawingRasterEffectResult Layer(int side) =>
        new(DrawingImage.FromRgba32(side, side, new byte[side * side * 4]), 0, 0);

    private static long BytesOf(int side) => (long)side * side * 4;

    [TestMethod]
    public void 预算超限时不得释放本次刚移交给缓存的原生位图()
    {
        // 预算 1024 字节，每层 32x32 = 4096 字节 ⇒ 第一次 Store 就超预算。
        var cache = CreateCache(1024);
        using var element = new DrawingTextBlock();

        for (var i = 0; i < 3; i++)
        {
            var owned = new TrackedNative();
            cache.Store(new EffectLayerKey(element, epoch: (uint)i), kind: 0, sigma: 2,
                offsetX: 0, offsetY: 0, Colors.Black, layerWidth: 32, layerHeight: 32,
                Layer(32), owned);

            // 调用方在 Store 之后立刻用 owned 合成（IOSDrawingSession.cs:217 / AndroidDrawingSession.cs:241）。
            Assert.AreEqual(0, owned.DisposeCount,
                $"第 {i + 1} 次 Store：调用方刚交出去的原生位图被本次 Store 内部释放了。" +
                "下一行合成即 use-after-free（Android 抛 recycled bitmap，iOS/macOS 是未定义行为）。");
        }
    }

    [TestMethod]
    public void 整体清空之后同参数重存不得二次释放同一个原生位图()
    {
        var cache = CreateCache(16L * 1024 * 1024);
        using var element = new DrawingTextBlock();
        var key = new EffectLayerKey(element, epoch: 1);
        var owned = new TrackedNative();

        cache.Store(key, 0, 2, 0, 0, Colors.Black, 64, 64, Layer(64), owned);
        cache.Clear();
        Assert.AreEqual(1, owned.DisposeCount, "Clear 应释放恰好一次。");

        // 下一帧重绘：同参数再存一次（最常见的稳态帧）。
        // 驱逐循环必须跳过上一世代的残留条目 —— 它已经被 Clear 释放过了。
        cache.Store(key, 0, 2, 0, 0, Colors.Black, 64, 64, Layer(64), new TrackedNative());

        Assert.AreEqual(1, owned.DisposeCount,
            $"同一原生位图被释放 {owned.DisposeCount} 次 —— double free" +
            "（Android 抛 IllegalArgumentException，iOS/macOS 是原生堆损坏且不可复现）。");
    }

    [TestMethod]
    public void 整体清空之后该元素的预算必须继续被统计且原生位图仍可回收()
    {
        var cache = CreateCache(16L * 1024 * 1024);
        using var element = new DrawingTextBlock();

        // 先触发一次 Clear（宿主 resize / dispose 走的就是这条路）。
        cache.Store(new EffectLayerKey(element, epoch: 1), 0, 2, 0, 0, Colors.Black,
            8, 8, Layer(8), new TrackedNative());
        cache.Clear();

        // Clear 之后再存 4 条不同参数，每条 8x8 = 256 字节。
        var stored = new List<TrackedNative>();
        for (var i = 0; i < 4; i++)
        {
            var owned = new TrackedNative();
            stored.Add(owned);
            cache.Store(new EffectLayerKey(element, epoch: (uint)(i + 2)), 0, 2, i, 0,
                Colors.Black, 8, 8, Layer(8), owned);
        }

        Assert.AreEqual(4 * BytesOf(8), cache.Bytes,
            $"计数器应为 4×{BytesOf(8)}={4 * BytesOf(8)}，实际 {cache.Bytes}。" +
            "条目落进了 Clear 之后未被登记的孤儿 List —— 预算统计不到，16 MB 上限形同虚设。");

        // 这条最关键：孤儿 List 里的条目永远不会被 Clear 碰到 ⇒ 原生位图永久泄漏。
        cache.Clear();
        foreach (var owned in stored)
            Assert.AreEqual(1, owned.DisposeCount,
                $"{owned} 未被第二次 Clear 回收 —— 它在孤儿 List 里，Clear 遍历不到 ⇒ 原生内存泄漏。");
        Assert.AreEqual(0, cache.Bytes);
    }

    [TestMethod]
    public void 恰好装满预算时不得触发整体清空()
    {
        // 预算 8192 = 恰好两条 32x32 层。第二条刚好装满 ⇒ 不该触发 Clear。
        var cache = CreateCache(2 * BytesOf(32));
        using var first = new DrawingTextBlock();
        using var second = new DrawingTextBlock();

        var a = new TrackedNative();
        var b = new TrackedNative();
        cache.Store(new EffectLayerKey(first, epoch: 1), 0, 2, 0, 0, Colors.Black, 32, 32, Layer(32), a);
        cache.Store(new EffectLayerKey(second, epoch: 1), 0, 2, 0, 0, Colors.Black, 32, 32, Layer(32), b);

        Assert.AreEqual(0, a.DisposeCount, "刚好装满不该释放任何条目。");
        Assert.AreEqual(0, b.DisposeCount, "刚好装满不该释放任何条目。");
        Assert.AreEqual(2 * BytesOf(32), cache.Bytes);
    }

    [TestMethod]
    public void 超出预算时清空旧条目但必须保住本次移交给缓存的位图()
    {
        // 预算只够一条：存第二条时超预算 ⇒ 释放旧条目腾位，但本次的位图必须存活。
        var cache = CreateCache(BytesOf(32));
        using var first = new DrawingTextBlock();
        using var second = new DrawingTextBlock();

        var a = new TrackedNative();
        var b = new TrackedNative();
        cache.Store(new EffectLayerKey(first, epoch: 1), 0, 2, 0, 0, Colors.Black, 32, 32, Layer(32), a);
        Assert.AreEqual(0, a.DisposeCount);

        cache.Store(new EffectLayerKey(second, epoch: 1), 0, 2, 0, 0, Colors.Black, 32, 32, Layer(32), b);

        Assert.AreEqual(0, b.DisposeCount, "本次移交给缓存的位图必须存活（use-after-free 护栏）。");
        Assert.AreEqual(1, a.DisposeCount, "腾预算必须真的释放旧条目，否则上限只是空转。");
        Assert.AreEqual(BytesOf(32), cache.Bytes, "清空后只剩本次这一条。");
    }
}
