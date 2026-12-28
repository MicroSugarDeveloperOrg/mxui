using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 锁住"逻辑像素 ↔ 印刷磅"这条换算。<b>方向和数值都要锁</b>：
/// 仓库里同时存在反向的 <c>96d / 72d</c>（CSS 长度表的 pt→px 乘数），
/// 抄反了照样编译通过、无警告，只会在界面上表现为"字号大 1.78 倍"——
/// 那种缺陷肉眼要在两个平台之间对比才看得出来，所以必须由测试兜住。
/// </summary>
[TestClass]
public class FontUnitsContractTests
{
    /// <summary>14 逻辑像素（默认字号）= 10.5 磅 —— 与设计文档的实例一致。</summary>
    [TestMethod]
    public void DefaultFontSizeConvertsToTenAndAHalfPoints()
    {
        Assert.AreEqual(10.5d, FontUnits.ToPoints(new FontDescriptor().FontSize));
        Assert.AreEqual(10.5d, FontUnits.ToPoints(14d));
    }

    /// <summary>96 逻辑像素 = 1 英寸 = 72 磅。这一对是定义的直接体现。</summary>
    [TestMethod]
    public void AnInchIsNinetySixPixelsOrSeventyTwoPoints()
    {
        Assert.AreEqual(72d, FontUnits.ToPoints(96d));
        Assert.AreEqual(96d, FontUnits.ToPixels(72d));
    }

    [TestMethod]
    public void KnownSizesConvertExactly()
    {
        Assert.AreEqual(21d, FontUnits.ToPoints(28d));
        Assert.AreEqual(9.75d, FontUnits.ToPoints(13d));
        Assert.AreEqual(0.375d, FontUnits.ToPoints(0.5d));
        Assert.AreEqual(14d, FontUnits.ToPixels(10.5d));
    }

    /// <summary>
    /// <b>方向锁</b>：换算一定让数值变小（磅 &lt; 像素），反向一定让它变大。
    /// 若有人把 <see cref="FontUnits.ToPoints"/> 写成乘 <c>96/72</c>，这条立刻红。
    /// </summary>
    [TestMethod]
    public void DirectionsAreNotSwapped()
    {
        foreach (var pixels in new[] { 0.5d, 1d, 9d, 13d, 14d, 28d, 96d })
        {
            var points = FontUnits.ToPoints(pixels);
            Assert.IsTrue(points < pixels, $"ToPoints({pixels}) 应小于自身，实得 {points}（乘反了？）");
            Assert.IsTrue(FontUnits.ToPixels(pixels) > pixels, $"ToPixels({pixels}) 应大于自身（乘反了？）");
        }
    }

    /// <summary>往返换算回到原值（这几个取值都是二进制可精确表示的）。</summary>
    [TestMethod]
    public void RoundTripsBackToTheOriginal()
    {
        foreach (var pixels in new[] { 0.5d, 1d, 9d, 13d, 14d, 28d, 96d })
            Assert.AreEqual(pixels, FontUnits.ToPixels(FontUnits.ToPoints(pixels)));
    }

    /// <summary>非精确值：只保证数学上等价（容差取 1e-9，远小于排版能感知的精度）。</summary>
    [TestMethod]
    public void RoundTripsArbitrarySizesWithinTolerance()
    {
        const double delta = 1e-9d;
        foreach (var pixels in new[] { 13.3333d, 15.7d, 100d / 3d })
            Assert.AreEqual(pixels, FontUnits.ToPixels(FontUnits.ToPoints(pixels)), delta);
    }

    /// <summary>0 磅仍是 0 磅（不引入偏移量）。</summary>
    [TestMethod]
    public void ZeroStaysZero()
    {
        Assert.AreEqual(0d, FontUnits.ToPoints(0d));
        Assert.AreEqual(0d, FontUnits.ToPixels(0d));
    }
}
