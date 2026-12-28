using MicroSugar.Mxui.Android;
using MicroSugar.Mxui;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Android 消息框桥的<b>正文合成规则</b>：<c>Message</c> + <c>Detail</c> → 一段正文
/// （本平台只有一个文本槽位 <c>Builder.SetMessage</c>，<c>Detail</c> 只能追加）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：合成逻辑错了<b>不抛、不报错</b>，
/// 只表现为"对话框顶上/底下多了一块空白"，或者"次级文本整个不见了"——
/// 前者靠眼睛能看出来，后者<b>只有人记得自己设过 <c>Detail</c> 才会发现</b>。
/// 而这四种组合是有限的，逐格钉住比人工看一遍便宜得多。
/// </para>
///
/// <para>
/// <b>它与 WinForms / WinUI / Wasm / iOS 四桥的实现逐字同款</b>
/// （<b>第 5 份拷贝</b>；
/// 本轮刻意只照写、不合并，理由见 <c>MessageBoxText</c> 的类注释）。
/// 所以这组断言也是那四桥该有的断言。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxTextTests
{
    /// <summary>
    /// 四种组合逐格：两段都有 → 空行分隔；只有一段 → 原样；两段都空 → 空串。
    /// </summary>
    [TestMethod]
    public void 四种合成组合都必须对()
    {
        Assert.AreEqual("正文\n\n次级", MessageBoxText.Compose("正文", "次级"), "两段都有：空行分隔");
        Assert.AreEqual("正文", MessageBoxText.Compose("正文", null), "只有正文");
        Assert.AreEqual("正文", MessageBoxText.Compose("正文", string.Empty), "只有正文（次级是空串）");
        Assert.AreEqual("次级", MessageBoxText.Compose(null, "次级"), "只有次级");
        Assert.AreEqual("次级", MessageBoxText.Compose(string.Empty, "次级"), "只有次级（正文是空串）");
        Assert.AreEqual(string.Empty, MessageBoxText.Compose(null, null), "两段都空");
    }

    /// <summary>
    /// <b>两个"空"都不能留下痕迹</b>：正文不许以空行<b>收尾</b>，也不许以空行<b>开头</b>。
    ///
    /// <para>
    /// 这条抓的是"机械地 <c>message + "\n\n" + detail</c>"那种写法 ——
    /// 它会在用户看到的地方多出空白（顶上或底下），而代码看起来完全正常。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 合成结果不许以空行开头或结尾()
    {
        string[] cases =
        {
            MessageBoxText.Compose("正文", "次级"),
            MessageBoxText.Compose("正文", null),
            MessageBoxText.Compose(null, "次级"),
            MessageBoxText.Compose("正文", "   "),
        };

        foreach (var text in cases)
        {
            Assert.IsFalse(text.StartsWith('\n'), $"正文不该以换行开头：{Describe(text)}");
            Assert.IsFalse(text.EndsWith('\n'), $"正文不该以换行结尾：{Describe(text)}");
        }

        static string Describe(string text) => "「" + text.Replace("\n", "\\n") + "」";
    }

    /// <summary>
    /// <c>null</c> 与<b>空串</b>都当"没有"，而<b>纯空白不归一</b>。
    ///
    /// <para>
    /// ⚠️ 纯空白那一格是<b>刻意</b>的：<c>Detail = "   "</c> 是调用方明确写下的内容，
    /// 本方法照样把它追加进去（与按钮文案同一条口径）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void null与空串都当没有而纯空白不归一()
    {
        // 纯空白要留下来 —— 所以结果里必须出现那个空行分隔符。
        Assert.AreEqual("正文\n\n   ", MessageBoxText.Compose("正文", "   "), "纯空白应当被原样追加");

        // 反证：空串不该留下分隔符。
        Assert.AreEqual("正文", MessageBoxText.Compose("正文", string.Empty), "空串不该留下分隔符");
    }
}
