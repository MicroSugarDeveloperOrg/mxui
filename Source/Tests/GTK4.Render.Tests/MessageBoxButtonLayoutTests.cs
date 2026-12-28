using System.Collections.Generic;
using System.Linq;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// GTK4 消息框桥的<b>索引映射</b>：契约的按钮配置 → <c>Gtk.AlertDialog</c> 要的
/// （文案数组 / 取消索引 / 默认索引），以及反过来的（按钮索引 → 契约结果）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：注意"索引映射错了<b>不会报错</b>，
/// 只会返回错的值"—— 也就是"点了取消却报确定"这种只有人工点一次才可能发现的缺陷。
/// 它是本桥唯一能在无人值守环境里自动验证的部分。
/// </para>
///
/// <para>
/// <b>为什么放在 GTK4.Render.Tests 里</b>：本工程（经 <c>Mxui.GTK4.Render</c>）
/// 本来就引用了 <c>Mxui.GTK4</c>，而 <c>MessageBoxButtonLayout</c> 刻意只碰 BCL 类型，
/// 所以这些测试<b>不需要 GTK 原生库</b>、在哪台机器上都能跑
/// （同一工程里那几个 <c>PangoCairo</c> 的测试则需要，见它们的 <c>DllNotFoundException</c>）。
/// 被测类型是 internal，靠 <c>Mxui.GTK4.csproj</c> 里的 <c>InternalsVisibleTo</c> 可见。
/// </para>
///
/// <para>
/// <b>这里不测"原生对话框长什么样"</b>：那要真机点一次。
/// 本文件测的是"桥把契约翻对了没有"。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxButtonLayoutTests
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

    private static MessageBoxButtonLayout Build(IMessageBox box) => MessageBoxButtonLayout.Create(box);

    // ======================= 文案槽位 =======================

    /// <summary>
    /// 四个文案设成互不相同的值，于是"取错了槽位"会立刻显形 ——
    /// 这正是那张槽位表要防的错。
    /// </summary>
    [TestMethod]
    public void 文案数组必须按槽位表取且只取本组用得到的那些()
    {
        var box = new StubBox
        {
            OkText = "OK文案",
            CancelText = "取消文案",
            YesText = "是文案",
            NoText = "否文案",
        };

        box.Buttons = MessageBoxButtons.Ok;
        CollectionAssert.AreEqual(new[] { "OK文案" }, Build(box).Labels);

        box.Buttons = MessageBoxButtons.OkCancel;
        CollectionAssert.AreEqual(new[] { "OK文案", "取消文案" }, Build(box).Labels);

        box.Buttons = MessageBoxButtons.YesNo;
        CollectionAssert.AreEqual(new[] { "是文案", "否文案" }, Build(box).Labels);

        // YesNoCancel 的顺序是「是 / 否 / 取消」—— 取消在**最后**，不是中间。
        // 顺序错了同样不报错，只会让三个按钮各错一位。
        box.Buttons = MessageBoxButtons.YesNoCancel;
        CollectionAssert.AreEqual(new[] { "是文案", "否文案", "取消文案" }, Build(box).Labels);
    }

    /// <summary>
    /// ⚠️ 只有 <c>null</c> 与<b>空串</b>算"没给"。纯空白<b>不</b>归一 ——
    /// 它不是"没想清楚"，而是应用明确想要一个看起来空的文案，桥不替它改
    /// （WinUI 桥的 <c>Pick</c> 是同一条判据，八桥要一致）。
    /// </summary>
    [TestMethod]
    public void 空串与null都必须归一成兜底而纯空白不归一()
    {
        var box = new StubBox
        {
            Buttons = MessageBoxButtons.OkCancel,
            OkText = string.Empty,
            CancelText = null,
        };
        CollectionAssert.AreEqual(new[] { "确定", "取消" }, Build(box).Labels);

        box.OkText = " ";
        Assert.AreEqual(" ", Build(box).Labels[0]);
    }

    /// <summary>
    /// 契约的另一面：<b>按钮组合由 <c>Buttons</c> 唯一决定</b>，
    /// 文案不许把按钮"叫出来"（"隐藏某个按钮"在本契约里不是可表达的语义）。
    /// </summary>
    [TestMethod]
    public void 没被本组用到的文案不得改变按钮个数()
    {
        var box = new StubBox
        {
            Buttons = MessageBoxButtons.Ok,
            CancelText = "取消",
            YesText = "是",
            NoText = "否",
        };

        var layout = Build(box);
        Assert.AreEqual(1, layout.Labels.Length);
        Assert.AreEqual(MessageBoxButtonLayout.NoButton, layout.CancelIndex);
    }

    // ======================= 取消索引 =======================

    /// <summary>
    /// <c>cancel-button</c> 在 GTK4 上管的是"<b>按 Esc 算点了哪个按钮</b>"。
    /// ⇒ 只有真的含「取消」键的两组才给索引；另两组给 <c>-1</c>，
    /// 让 Esc 走到"被关掉"那条路（桥翻成 <c>None</c>）。
    ///
    /// <para>
    /// ⚠️ 这条断言防的是"为了给 Esc 找个结果，把 Esc 指到「确定」或「否」上" ——
    /// 那是在编造用户没做的选择。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 取消索引必须只落在真的含取消键的两组上()
    {
        var box = new StubBox();

        box.Buttons = MessageBoxButtons.Ok;
        Assert.AreEqual(MessageBoxButtonLayout.NoButton, Build(box).CancelIndex);

        box.Buttons = MessageBoxButtons.YesNo;
        Assert.AreEqual(MessageBoxButtonLayout.NoButton, Build(box).CancelIndex);

        box.Buttons = MessageBoxButtons.OkCancel;
        Assert.AreEqual(1, Build(box).CancelIndex);

        box.Buttons = MessageBoxButtons.YesNoCancel;
        Assert.AreEqual(2, Build(box).CancelIndex);
    }

    // ======================= 默认索引 =======================

    /// <summary>
    /// 四组 × 五档默认结果 = 20 格逐格对上。
    /// 其中 12 格是"与按钮组合不符"⇒ 必须静默退回不干预（<c>-1</c>），
    /// 而不是抛、也不是硬塞一个近似值（契约要求：不相符时按平台默认处理）。
    /// </summary>
    [TestMethod]
    public void 默认按钮索引必须逐格对上且与按钮组合不符时退回不干预()
    {
        var cases = new (MessageBoxButtons Buttons, MessageBoxResult Wanted, int Expected)[]
        {
            // —— Ok：只有一个槽 ——
            (MessageBoxButtons.Ok, MessageBoxResult.None, -1),
            (MessageBoxButtons.Ok, MessageBoxResult.Ok, 0),
            (MessageBoxButtons.Ok, MessageBoxResult.Cancel, -1),
            (MessageBoxButtons.Ok, MessageBoxResult.Yes, -1),
            (MessageBoxButtons.Ok, MessageBoxResult.No, -1),

            // —— OkCancel：索引 1 在这一组是「取消」——
            (MessageBoxButtons.OkCancel, MessageBoxResult.None, -1),
            (MessageBoxButtons.OkCancel, MessageBoxResult.Ok, 0),
            (MessageBoxButtons.OkCancel, MessageBoxResult.Cancel, 1),
            (MessageBoxButtons.OkCancel, MessageBoxResult.Yes, -1),
            (MessageBoxButtons.OkCancel, MessageBoxResult.No, -1),

            // —— YesNo：索引 1 在这一组是「否」（同一个索引，另一个语义）——
            (MessageBoxButtons.YesNo, MessageBoxResult.None, -1),
            (MessageBoxButtons.YesNo, MessageBoxResult.Ok, -1),
            (MessageBoxButtons.YesNo, MessageBoxResult.Cancel, -1),
            (MessageBoxButtons.YesNo, MessageBoxResult.Yes, 0),
            (MessageBoxButtons.YesNo, MessageBoxResult.No, 1),

            // —— YesNoCancel：三个槽都用上，「取消」在索引 2 ——
            (MessageBoxButtons.YesNoCancel, MessageBoxResult.None, -1),
            (MessageBoxButtons.YesNoCancel, MessageBoxResult.Ok, -1),
            (MessageBoxButtons.YesNoCancel, MessageBoxResult.Cancel, 2),
            (MessageBoxButtons.YesNoCancel, MessageBoxResult.Yes, 0),
            (MessageBoxButtons.YesNoCancel, MessageBoxResult.No, 1),
        };

        foreach (var (buttons, wanted, expected) in cases)
        {
            var box = new StubBox { Buttons = buttons, DefaultResult = wanted };
            Assert.AreEqual(expected, Build(box).DefaultIndex, $"{buttons} + {wanted}");
        }
    }

    // ======================= 索引反查 =======================

    /// <summary>
    /// 每个合法索引都要翻回它那个按钮的语义；越界一律给
    /// <see cref="MessageBoxResult.None"/>（"对话框消失但没有按钮语义"），
    /// <b>不硬塞近似值</b>。
    /// </summary>
    [TestMethod]
    public void 索引反查必须与按钮组合一一对应且越界一律报无按钮语义()
    {
        var table = new (MessageBoxButtons Buttons, MessageBoxResult[] Expected)[]
        {
            (MessageBoxButtons.Ok, new[] { MessageBoxResult.Ok }),
            (MessageBoxButtons.OkCancel, new[] { MessageBoxResult.Ok, MessageBoxResult.Cancel }),
            (MessageBoxButtons.YesNo, new[] { MessageBoxResult.Yes, MessageBoxResult.No }),
            (MessageBoxButtons.YesNoCancel,
                new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel }),
        };

        var box = new StubBox();

        foreach (var (buttons, expected) in table)
        {
            box.Buttons = buttons;
            var layout = Build(box);

            for (var i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], layout.Translate(i), $"{buttons} 的第 {i} 个按钮");

            // -1 是 GTK 用来表示"没有这个按钮"的值；再往后就是纯粹的越界。
            Assert.AreEqual(MessageBoxResult.None, layout.Translate(-1), $"{buttons} 的 -1");
            Assert.AreEqual(
                MessageBoxResult.None, layout.Translate(expected.Length), $"{buttons} 的越界索引");
        }
    }

    // ======================= 结构性不变量 =======================

    /// <summary>
    /// 把"文案数组"与"反查表"当成一对来看：<b>数组有多长，合法索引就该有多少个</b>。
    ///
    /// <para>
    /// 这条不变量抓的是"两处各写一半"那一类缺陷 —— 比如将来有人给
    /// <c>YesNoCancel</c> 多加了一个按钮文案，却忘了让 <c>Translate</c> 认识新索引
    /// （或者反过来）。两边的"按钮个数"必须永远一致，而这一点用逐格断言是<b>看不出来</b>的。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 文案数组长度必须等于合法索引个数且组内不许出现无按钮语义()
    {
        var box = new StubBox();

        foreach (var buttons in AllGroups)
        {
            box.Buttons = buttons;
            var layout = Build(box);

            Assert.IsTrue(layout.Labels.Length >= 1, $"{buttons} 至少要有一个按钮");
            Assert.AreEqual(
                layout.Labels.Length,
                layout.Labels.Distinct().Count(),
                $"{buttons} 的文案不该重复（重复说明取错了槽）");

            var results = new List<MessageBoxResult>();
            for (var i = 0; i < layout.Labels.Length; i++)
            {
                var result = layout.Translate(i);
                Assert.AreNotEqual(
                    MessageBoxResult.None,
                    result,
                    $"{buttons} 的索引 {i} 在数组范围内，却报「没有按钮语义」");
                results.Add(result);
            }

            CollectionAssert.AllItemsAreUnique(results, $"{buttons} 的两个索引翻出了同一个结果");

            // 「取消」必须恰好出现在本组真的有取消键的时候，且位置就是 CancelIndex。
            if (layout.CancelIndex == MessageBoxButtonLayout.NoButton)
            {
                Assert.IsFalse(
                    results.Contains(MessageBoxResult.Cancel),
                    $"{buttons} 没有取消键，却翻出了 Cancel");
            }
            else
            {
                Assert.AreEqual(
                    MessageBoxResult.Cancel,
                    layout.Translate(layout.CancelIndex),
                    $"{buttons} 的 CancelIndex 没有指向「取消」");
            }

            // 默认索引只能是 -1 或数组内的合法下标（指向不存在的按钮等于没设）。
            Assert.IsTrue(
                layout.DefaultIndex == MessageBoxButtonLayout.NoButton
                    || layout.DefaultIndex >= 0 && layout.DefaultIndex < layout.Labels.Length,
                $"{buttons} 的 DefaultIndex={layout.DefaultIndex} 越界");
        }
    }

    /// <summary>
    /// 枚举将来若加了值：<b>不许崩、不许给空数组</b>，按最保守的一键「确定」降级，
    /// 且反查也按降级后的组合解释（否则会出现"布局是一键、翻回来却是三键"的错位）。
    /// </summary>
    [TestMethod]
    public void 枚举将来加值时必须降级成一键确定而不是崩或给空数组()
    {
        var box = new StubBox { Buttons = (MessageBoxButtons)999, OkText = "兜底槽" };

        var layout = Build(box);
        CollectionAssert.AreEqual(new[] { "兜底槽" }, layout.Labels);
        Assert.AreEqual(MessageBoxButtonLayout.NoButton, layout.CancelIndex);
        Assert.AreEqual(MessageBoxButtonLayout.NoButton, layout.DefaultIndex);
        Assert.AreEqual(MessageBoxResult.Ok, layout.Translate(0));
        Assert.AreEqual(MessageBoxResult.None, layout.Translate(1));
    }
}
