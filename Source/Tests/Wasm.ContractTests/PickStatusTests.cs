using MicroSugar.Mxui.Wasm;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Wasm 桥文件对话框的"<c>status</c> → 三条出路"判定（<see cref="PickStatus"/>）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：它钉的是本桥一处<b>错了不报错</b>的逻辑。
/// JS 侧 <c>pickFile</c> 会交回三种 <c>status</c>，而契约把结果分成三条出路
/// （选中 / 用户取消 / 这次没拿到结果）。最自然、也最错的写法是
/// "不是 <c>picked</c> 就当取消" —— 那会把 <c>blocked</c> 说成
/// <b>"用户取消了"</b>，而 <c>blocked</c> 的真实含义是
/// <b>"选择器连界面都没出现过"</b>（浏览器因为缺少有效的用户手势拒绝了这次打开）。
/// 代码读起来完全正确，任何非浏览器的测试也发现不了，只有真浏览器上会看到
/// 一句假话："用户取消了"。
/// </para>
///
/// <para>
/// <b>这条判定不是理论上的</b>：Chromium 的 transient activation 只活 5 秒，
/// 过期之后 <c>input.click()</c> 会被<b>静默丢弃</b>（没有 <c>change</c>、没有 <c>cancel</c>）。
/// 于是 <c>await ShowAsync(); await ShowAsync();</c> 这种完全正当的写法在浏览器上
/// 第二次就落进 <c>blocked</c> —— 2026-09-22 用"headed + 真系统对话框 + ESC"实测到
/// （真对话框关掉之后 <c>navigator.userActivation.isActive</c> 仍是 <c>false</c>，
/// 第二次 <c>click()</c> 只留下控制台一句告警）。
/// </para>
///
/// <para>
/// <b>为什么这些测试跑得起来</b>：<see cref="PickStatus"/> 刻意只碰 <see cref="string"/>，
/// <b>不碰任何 JS / DOM</b>，被本工程以源码链接的方式编译进来（见 csproj 的注释）。
/// </para>
/// </summary>
[TestClass]
public class PickStatusTests
{
    /// <summary>选中的唯一写法就是 <c>picked</c>（精确匹配）。</summary>
    [TestMethod]
    public void picked判为选中()
    {
        Assert.AreEqual(PickOutcome.Picked, PickStatus.Classify(PickStatus.Picked));
    }

    /// <summary>用户取消是<b>空结果</b> —— 这是一句真话，界面确实出现过。</summary>
    [TestMethod]
    public void canceled判为用户取消()
    {
        Assert.AreEqual(PickOutcome.Canceled, PickStatus.Classify(PickStatus.Canceled));
    }

    /// <summary>
    /// ★ 本组测试存在的理由：<c>blocked</c> 必须判为"没拿到结果"，
    /// <b>绝不能</b>落成"用户取消" —— 后者是把没发生的事说成发生了。
    /// </summary>
    [TestMethod]
    public void blocked必须判为没拿到结果而不是用户取消()
    {
        var outcome = PickStatus.Classify(PickStatus.Blocked);

        Assert.AreEqual(PickOutcome.Unavailable, outcome);
        Assert.AreNotEqual(PickOutcome.Canceled, outcome, "blocked 不是「用户取消」：选择器连界面都没出现过。");
    }

    /// <summary>
    /// 认不出来的 <c>status</c> 一律"没拿到结果"。这一条守的是同一条口径：
    /// <b>只有明确写着 <c>canceled</c> 才算取消</b>；缺失 / 空串 / 拼错 / 大小写不符，
    /// 都不能被解释成"用户取消了"。
    /// </summary>
    [TestMethod]
    public void 认不出的status一律判为没拿到结果()
    {
        string?[] unrecognized =
        {
            null,          // JS 没给 status 字段
            string.Empty,  // 给了但为空
            "PICKED",      // 大小写不符（线协议是精确匹配）
            "Canceled",
            "cancelled",   // 拼写不同 —— 不是本桥的词
            "blocked ",    // 多一个空格
            "{}",
        };

        foreach (var status in unrecognized)
        {
            Assert.AreEqual(
                PickOutcome.Unavailable,
                PickStatus.Classify(status),
                $"status = {status ?? "<null>"} 不能被当成「用户取消」。");
        }
    }

    /// <summary>
    /// 线协议的字面量就是这几个 —— 它们与 <c>mxui.js</c> 的 <c>pickFile</c> 里
    /// 写出去的那几个字符串必须逐字一致（JS 侧由 <c>file-dialog.test.mjs</c> 钉）。
    /// </summary>
    [TestMethod]
    [DataRow("picked", "Picked")]
    [DataRow("canceled", "Canceled")]
    [DataRow("blocked", "Unavailable")]
    public void 线协议字面量与JS侧一致(string wireValue, string expected)
    {
        Assert.AreEqual(Enum.Parse<PickOutcome>(expected), PickStatus.Classify(wireValue));
    }
}
