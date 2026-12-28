using MicroSugar.Mxui.Wasm;
using MicroSugar.Mxui;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Wasm 消息框桥的<b>映射表</b>：契约的 <see cref="MessageBoxButtons"/> →
/// （调哪个浏览器原语 + 两个答案各翻成什么），以及正文的合成规则。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：注意本桥唯一一处"<b>错了不报错</b>"的逻辑 ——
/// 把 <see cref="MessageBoxButtons.YesNo"/> 的 <c>false</c> 顺手写成
/// <see cref="MessageBoxResult.Cancel"/>（照抄 <see cref="MessageBoxButtons.OkCancel"/> 那一行），
/// 症状是"<b>用户点了「否」却报「取消」</b>"：不抛异常、不留日志，
/// 只在真机上按一下才看得见。而它是本平台<b>唯一能在无人值守环境里自动验证</b>的部分。
/// </para>
///
/// <para>
/// <b>为什么这些测试跑得起来</b>：被测的两个类型刻意只碰 BCL 与 Core 的类型，
/// <b>不碰任何 JS / DOM</b>，所以<b>不需要浏览器</b>。
/// 被测类型是 internal —— 它们被<b>源码链接</b>进本工程（见 csproj 里那段说明），
/// 因此直接可见。（2026-09-21 订正：原文写的是"靠 <c>Mxui.Wasm/AssemblyInfo.cs</c> 里的
/// <c>InternalsVisibleTo</c> 可见"—— 那个文件已经撤掉了，因为引用工程那条路绕不开
/// <c>CA1416</c> 传染，Release 下会把测试工程挡在 CI 门外。）
/// </para>
///
/// <para>
/// <b>这里不测"对话框长什么样"</b>：<c>alert</c> / <c>confirm</c> 由浏览器自绘，
/// 网页碰不到 —— 那只能真机点一次。
/// 本文件测的是"<b>桥把契约翻对了没有</b>"。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxCallPlanTests
{
    /// <summary>
    /// 只实现契约、不接任何 handler 的桩 —— 被测函数是纯函数，
    /// 不需要虚拟视图被挂上（也不需要应用上下文，所以这里没有 <c>TestAppContext</c>）。
    /// </summary>
    sealed class StubBox : IMessageBox
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }

        public string? Title { get; set; }
        public string? Message { get; set; }
        public string? Detail { get; set; }
        public MessageBoxButtons Buttons { get; set; }
        public string? OkText { get; set; }
        public string? CancelText { get; set; }
        public string? YesText { get; set; }
        public string? NoText { get; set; }
        public MessageBoxIcon Icon { get; set; }
        public MessageBoxResult DefaultResult { get; set; }
    }

    /// <summary>契约里的四组按钮（顺序固定，测试里反复用）。</summary>
    private static readonly MessageBoxButtons[] AllGroups =
    {
        MessageBoxButtons.Ok,
        MessageBoxButtons.OkCancel,
        MessageBoxButtons.YesNo,
        MessageBoxButtons.YesNoCancel,
    };

    /// <summary>按一组按钮算出映射。</summary>
    private static MessageBoxCallPlan Plan(MessageBoxButtons buttons)
        => MessageBoxCallPlan.Create(new StubBox { Buttons = buttons });

    /// <summary>
    /// 一组按钮<b>允许</b>产出哪些结果 —— 取值与按钮组合对称。
    /// 这是下面几条结构性断言的依据。
    /// </summary>
    private static MessageBoxResult[] AllowedResults(MessageBoxButtons buttons) => buttons switch
    {
        MessageBoxButtons.Ok => new[] { MessageBoxResult.Ok },
        MessageBoxButtons.OkCancel => new[] { MessageBoxResult.Ok, MessageBoxResult.Cancel },
        MessageBoxButtons.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
        MessageBoxButtons.YesNoCancel => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
        _ => new[] { MessageBoxResult.Ok },
    };

    // ======================= 原语的选择 =======================

    /// <summary>
    /// <see cref="MessageBoxButtons.Ok"/> <b>必须走 <c>alert</c></b>（一个确定键），
    /// 其余三组走 <c>confirm</c>（两个键）。
    ///
    /// <para>
    /// ⚠️ 这一格错了不会报错，只会表现为"本来该只有一个「确定」的框多出一个取消键"——
    /// 用户按了取消，桥却报出一个该组合里根本不存在的结果。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 只有Ok走alert其余三组走confirm()
    {
        Assert.IsFalse(Plan(MessageBoxButtons.Ok).IsConfirm, "Ok 应当走 alert（一个确定键）");

        foreach (var group in new[]
                 {
                     MessageBoxButtons.OkCancel,
                     MessageBoxButtons.YesNo,
                     MessageBoxButtons.YesNoCancel,
                 })
        {
            Assert.IsTrue(Plan(group).IsConfirm, $"{group} 应当走 confirm（两个键）");
        }
    }

    // ======================= 逐格钉住两个答案 =======================

    /// <summary>OkCancel：<c>true</c> → 确定、<c>false</c> → 取消。</summary>
    [TestMethod]
    public void OkCancel的两个答案必须是确定与取消()
    {
        var plan = Plan(MessageBoxButtons.OkCancel);

        Assert.AreEqual(MessageBoxResult.Ok, plan.TrueResult);
        Assert.AreEqual(MessageBoxResult.Cancel, plan.FalseResult);
    }

    /// <summary>
    /// ★ <b>YesNo：<c>true</c> → 是、<c>false</c> → 否</b> ——
    /// 本文件最要紧的一条。
    ///
    /// <para>
    /// <b>为什么单独把"不是 Cancel"也断言一遍</b>：这一格最可能的写法错误就是
    /// 照抄上面 OkCancel 那行，把 <c>false</c> 落成 <see cref="MessageBoxResult.Cancel"/>。
    /// 只断言"等于 No"其实已经能抓住它，但把"<b>不等于 Cancel</b>"也写出来，
    /// 是为了让<b>失败信息直接说出那个错误假设</b>（否则读的人要自己反推
    /// "No 和 Cancel 是不是同一个值"）。两个枚举值不同（2 与 4），所以这条是实打实的。
    /// </para>
    /// </summary>
    [TestMethod]
    public void YesNo的false必须是No而不是Cancel()
    {
        var plan = Plan(MessageBoxButtons.YesNo);

        Assert.AreEqual(MessageBoxResult.Yes, plan.TrueResult);
        Assert.AreEqual(MessageBoxResult.No, plan.FalseResult, "点了「否」必须报 No");
        Assert.AreNotEqual(MessageBoxResult.Cancel, plan.FalseResult,
            "点了「否」绝不能报 Cancel —— 那是照抄 OkCancel 那一行才会有的错误");
    }

    /// <summary>
    /// ★ <b><see cref="MessageBoxButtons.YesNoCancel"/> 必须与
    /// <see cref="MessageBoxButtons.YesNo"/> 逐格相同</b>（降级）。
    ///
    /// <para>
    /// <c>window.confirm</c> 只有两个键，第三个键表达不了 ——
    /// 于是 <see cref="MessageBoxResult.Cancel"/> 在本平台<b>永远返回不了</b>。
    /// 这条断言把"降级"这件事从注释变成可执行的事实：将来若有人把
    /// YesNoCancel 改成"<c>false</c> → Cancel"，这里会红。
    /// </para>
    /// </summary>
    [TestMethod]
    public void YesNoCancel必须与YesNo逐格相同()
    {
        var degraded = Plan(MessageBoxButtons.YesNoCancel);
        var plain = Plan(MessageBoxButtons.YesNo);

        Assert.AreEqual(plain.IsConfirm, degraded.IsConfirm, "两组的原语必须相同");
        Assert.AreEqual(plain.TrueResult, degraded.TrueResult, "true 的落点必须相同");
        Assert.AreEqual(plain.FalseResult, degraded.FalseResult, "false 的落点必须相同");
    }

    // ======================= 结构性不变量 =======================

    /// <summary>
    /// 每一组的两个答案<b>必须互不相同</b>。
    ///
    /// <para>
    /// 这条抓的是"两个答案写成同一个值"那类缺陷：对话框有两个键，
    /// 用户点哪个都会得到同一个结果 —— 契约的三分在那一组上就废了。
    /// 逐格断言也能发现，但这条<b>覆盖将来新增的组</b>（逐格的不会）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 每一组的两个答案必须互不相同()
    {
        foreach (var group in AllGroups)
        {
            var plan = Plan(group);
            if (!plan.IsConfirm) continue;

            Assert.AreNotEqual(plan.TrueResult, plan.FalseResult,
                $"{group} 的两个答案不能是同一个值");
        }
    }

    /// <summary>
    /// 每组算出来的结果<b>必须落在该组自己的槽位集合里</b> ——
    /// 例如 <see cref="MessageBoxButtons.Ok"/> 不该产出
    /// <see cref="MessageBoxResult.Yes"/>（那一档上根本没有「是」这个键）。
    ///
    /// <para>
    /// 这是把"取值与按钮组合对称"从文档变成断言。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>断言的是"被读到的答案"，不是"所有字段"</b> —— 这条不变量第一次写出来时
    /// 漏了这一点，被本测试自己抓了个正着：<c>alert</c> 档的
    /// <see cref="MessageBoxCallPlan.FalseResult"/> 是<b>刻意的 <c>None</c> 占位</b>，
    /// 而呈现路径<b>不会读它</b>（见 <c>MessageBoxHandler.ShowCore</c>：
    /// 那一档直接 <c>return plan.TrueResult</c>）。所以：
    /// <list type="bullet">
    /// <item>走 <c>confirm</c> 的组：<b>两个答案都</b>必须在集合里；</item>
    /// <item>走 <c>alert</c> 的组：只查 <see cref="MessageBoxCallPlan.TrueResult"/>，
    /// 并且<b>反过来锁住</b> <c>FalseResult</c> 恰好是那个占位 ——
    /// 不是"跳过不管"，否则这里就成了一个洞。</item>
    /// </list>
    /// </para>
    /// </summary>
    [TestMethod]
    public void 每组的结果必须落在该组自己的槽位集合里()
    {
        foreach (var group in AllGroups)
        {
            var allowed = AllowedResults(group);
            var plan = Plan(group);

            Assert.IsTrue(allowed.Contains(plan.TrueResult),
                $"{group} 的 TrueResult 是 {plan.TrueResult}，不在该组的槽位集合里");

            if (plan.IsConfirm)
            {
                Assert.IsTrue(allowed.Contains(plan.FalseResult),
                    $"{group} 的 FalseResult 是 {plan.FalseResult}，不在该组的槽位集合里");
            }
            else
            {
                Assert.AreEqual(MessageBoxResult.None, plan.FalseResult,
                    $"{group} 走 alert，FalseResult 应当保持 None 这个占位（该字段不会被读）");
            }
        }
    }

    /// <summary>
    /// ★ <b>只有 <c>alert</c> 那一档允许出现"无意义的占位"</b>。
    ///
    /// <para>
    /// <c>alert</c> 没有第二个答案，所以它的 <see cref="MessageBoxCallPlan.FalseResult"/>
    /// 被刻意填成 <see cref="MessageBoxResult.None"/>（"没有按钮语义"）。
    /// 反过来，<b>任何一个走 <c>confirm</c> 的组都不许出现 <c>None</c></b> ——
    /// 那意味着"某个键按下去会报『没有按钮语义』"，是一句假话
    /// （本平台上 <c>None</c> 本来就不可达）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 只有alert那一档允许出现无意义的None占位()
    {
        foreach (var group in AllGroups)
        {
            var plan = Plan(group);
            if (!plan.IsConfirm) continue;

            Assert.AreNotEqual(MessageBoxResult.None, plan.TrueResult,
                $"{group} 走 confirm，true 的落点不该是 None");
            Assert.AreNotEqual(MessageBoxResult.None, plan.FalseResult,
                $"{group} 走 confirm，false 的落点不该是 None");
        }
    }

    /// <summary>
    /// <c>alert</c> 档下 <c>FalseResult</c> <b>必须是刻意的占位</b>，不是一个看起来像答案的值。
    ///
    /// <para>
    /// 呈现路径不读这个字段（见 <c>MessageBoxHandler.ShowCore</c>），
    /// 但填什么会影响读代码的人：填 <see cref="MessageBoxResult.Ok"/> 会让人以为
    /// "点取消会得到确定"，填 <see cref="MessageBoxResult.None"/> 至少让"这里没有答案"一眼可见。
    /// 这条断言锁住那个决定。
    /// </para>
    /// </summary>
    [TestMethod]
    public void alert档的FalseResult是刻意的占位()
    {
        var plan = Plan(MessageBoxButtons.Ok);

        Assert.IsFalse(plan.IsConfirm);
        Assert.AreEqual(MessageBoxResult.Ok, plan.TrueResult, "alert 的唯一答案就是 Ok");
        Assert.AreEqual(MessageBoxResult.None, plan.FalseResult,
            "alert 没有第二个答案，该字段应当保持 None 这个占位");
    }

    // ======================= 将来的枚举值 =======================

    /// <summary>
    /// 给 <see cref="MessageBoxButtons"/> 加值（或传进一个越界值）时，
    /// 必须<b>降级成一键确定</b>，而不是崩、也不是给出一组不存在的语义。
    ///
    /// <para>
    /// 本设计已论证不该再加第四档（三键组合是"按钮数上限"的硬约束，
    /// WinUI / Android 都恰好只有三个位）。这条断言是给"万一将来加了"留的护栏 ——
    /// 与 GTK3 桥那条"枚举加值必须降级成一键确定"同款。
    /// </para>
    ///
    /// <para>
    /// 用 <c>(MessageBoxButtons)99</c> 而不是真去加一个枚举成员：
    /// 契约接口"绝不抛"的硬约束在这里同样成立，越界值也走同一条兜底。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 组合外或越界的值必须降级成一键确定()
    {
        foreach (var bogus in new[] { (MessageBoxButtons)99, (MessageBoxButtons)(-1) })
        {
            var plan = MessageBoxCallPlan.Create(new StubBox { Buttons = bogus });

            Assert.IsFalse(plan.IsConfirm, $"{bogus} 应当降级成一键确定（alert）");
            Assert.AreEqual(MessageBoxResult.Ok, plan.TrueResult,
                $"{bogus} 降级后的答案应当是 Ok");
        }
    }

    // ======================= 正文合成 =======================

    /// <summary>
    /// 四种组合的合成都对：只有正文 / 只有次级文本 / 两者都有（空行分隔）/ 两者都没有。
    ///
    /// <para>
    /// ⚠️ 本桥没有次级文本槽位（浏览器只收一个字符串），所以 <c>Detail</c> 是
    /// <b>追加到正文之后</b>（对五桥的统一口径：降级但仍可见）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 四种合成组合都必须对()
    {
        Assert.AreEqual("正文", MessageBoxText.Compose("正文", null));
        Assert.AreEqual("正文", MessageBoxText.Compose("正文", ""));
        Assert.AreEqual("次级", MessageBoxText.Compose(null, "次级"));
        Assert.AreEqual("次级", MessageBoxText.Compose("", "次级"));
        Assert.AreEqual("", MessageBoxText.Compose(null, null));
        Assert.AreEqual("", MessageBoxText.Compose("", ""));
        Assert.AreEqual("正文\n\n次级", MessageBoxText.Compose("正文", "次级"));
    }

    /// <summary>
    /// ★ <b>合成结果不许以空行开头或结尾</b> —— 两个"空"都不能留下痕迹。
    ///
    /// <para>
    /// 这是"合成得太机械"才会有的缺陷：不判空就直接拼，
    /// 会得到 <c>"\n\n正文"</c>（对话框顶上多一块空白）或 <c>"正文\n\n"</c>（底下多一块）。
    /// 它不抛、不报错，只在真机上多出一块空白 —— 所以值得单列一条断言。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 合成结果不许以空行开头或结尾()
    {
        var cases = new (string? message, string? detail)[]
        {
            ("正文", "次级"),
            ("正文", null),
            (null, "次级"),
            ("正文", ""),
            ("", "次级"),
        };

        foreach (var (message, detail) in cases)
        {
            var composed = MessageBoxText.Compose(message, detail);

            Assert.IsFalse(composed.StartsWith("\n"), $"({message ?? "null"}, {detail ?? "null"}) 以换行开头");
            Assert.IsFalse(composed.EndsWith("\n"), $"({message ?? "null"}, {detail ?? "null"}) 以换行结尾");
            Assert.AreEqual(composed.TrimEnd('\n'), composed, "合成结果不该有尾随换行");
        }
    }

    /// <summary>
    /// <b>纯空白不归一</b>（与按钮文案同一条口径）：<c>Detail = "   "</c> 是调用方
    /// 明确写下的内容，照样追加进去 —— 归一只发生在 <c>null</c> 与<b>空串</b>上。
    ///
    /// <para>
    /// 这条与"空串按没给处理"是<b>两个不同的决定</b>，很容易被一起改掉。
    /// 契约里"空串"永远等于"没给"（因为空串在 WinUI 上是"隐藏按钮"、
    /// 在本平台是"什么都不显示"），但空白串是另一回事：它长得像"没给"，
    /// 却是调用方<b>主动选择</b>的一段文本。框架替它归一，就是在改用户的内容。
    /// </para>
    /// </summary>
    [TestMethod]
    public void null与空串都当没有而纯空白不归一()
    {
        Assert.AreEqual("正文", MessageBoxText.Compose("正文", "   ").TrimEnd(),
            "纯空白的 Detail 应当被追加（合成结果是「正文\\n\\n   」）");
        Assert.AreEqual("正文\n\n   ", MessageBoxText.Compose("正文", "   "));

        // 反面对照：空串不追加。
        Assert.AreEqual("正文", MessageBoxText.Compose("正文", ""));
    }
}
