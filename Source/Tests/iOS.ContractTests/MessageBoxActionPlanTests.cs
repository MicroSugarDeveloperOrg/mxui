using MicroSugar.Mxui.iOS;
using MicroSugar.Mxui;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// iOS 消息框桥的<b>动作映射</b>：契约的 <c>Buttons</c> + 四个 <c>*Text</c> + <c>DefaultResult</c>
/// → 有序的动作槽（文案 / 结果 / 取消样式 / 默认动作）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：注意本桥那处"<b>错了不报错</b>"的逻辑 ——
/// 把某一组按钮的文案<b>取错槽</b>（例如 <c>YesNoCancel</c> 把 <c>OkText</c> 读进来），
/// 或把<b>取消样式</b>挂错槽（iOS 会把 <c>Cancel</c> 样式的动作自动挪到最下面，
/// 挂错就等于"取消键跑到中间"）。两者都不抛异常、不留日志，只在真机上点一下才看得见。
/// 而它是本平台<b>唯一能在无人值守环境里自动验证</b>的部分。
/// </para>
///
/// <para>
/// <b>为什么这些测试跑得起来</b>：被测的两个类型刻意只碰 BCL 与 Core 的类型、
/// <b>不碰任何 UIKit</b>，所以<b>不需要 Apple 运行时</b>（本机是 Windows）。
/// 它们被"源码链接"进本工程（见 csproj 里那段说明），因此 <c>internal</c> 直接可见。
/// </para>
///
/// <para>
/// <b>这里不测"对话框长什么样"</b>：<c>UIAlertController</c> 由系统绘制，
/// 按钮顺序、取消键的位置、<c>PreferredAction</c> 到底加不加粗，都只能真机点一次。本文件测的是"<b>桥把契约翻对了没有</b>"。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxActionPlanTests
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

    /// <summary>按一组按钮算出计划（文案全走兜底）。</summary>
    private static MessageBoxActionPlan Plan(MessageBoxButtons buttons)
        => MessageBoxActionPlan.Create(new StubBox { Buttons = buttons });

    /// <summary>
    /// 一组按钮<b>允许</b>产出哪些结果 —— 取值与按钮组合对称。
    /// 这是下面几条结构性断言的依据。
    /// </summary>
    private static MessageBoxResult[] AllowedResults(MessageBoxButtons buttons) => buttons switch
    {
        MessageBoxButtons.Ok => new[] { MessageBoxResult.Ok },
        MessageBoxButtons.OkCancel => new[] { MessageBoxResult.Ok, MessageBoxResult.Cancel },
        MessageBoxButtons.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
        MessageBoxButtons.YesNoCancel => new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel },
        _ => new[] { MessageBoxResult.Ok },
    };

    // ======================= 逐格钉住槽位 =======================

    /// <summary>
    /// 四组按钮的<b>槽位数与结果序列</b>必须与的槽位表逐格一致。
    ///
    /// <para>
    /// ⚠️ 这一格错了不会报错，只会表现为"某个组合下少一个按钮"或"点了某个按钮回报成别的东西"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 四组按钮的槽位数与结果序列必须逐格对()
    {
        AssertSlots(MessageBoxButtons.Ok, MessageBoxResult.Ok);
        AssertSlots(MessageBoxButtons.OkCancel, MessageBoxResult.Ok, MessageBoxResult.Cancel);
        AssertSlots(MessageBoxButtons.YesNo, MessageBoxResult.Yes, MessageBoxResult.No);
        AssertSlots(MessageBoxButtons.YesNoCancel, MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel);

        static void AssertSlots(MessageBoxButtons buttons, params MessageBoxResult[] expected)
        {
            var actual = Plan(buttons).Slots.Select(slot => slot.Result).ToArray();
            CollectionAssert.AreEqual(expected, actual, $"{buttons} 的槽位结果序列不对");
        }
    }

    /// <summary>
    /// 每个槽的文案必须<b>取自本组用得到的那个属性</b>。
    ///
    /// <para>
    /// 手段：把四个文案设成<b>互不相同</b>的字面量，于是"取错槽"立刻显形。
    /// 同时断言<b>用不到的那个文案一个槽都不许沾上</b> —— 契约要求
    /// 按钮组合由 <c>Buttons</c> 唯一决定，文案不能反过来影响按钮个数与归属。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 每个槽的文案必须取自本组的槽位表()
    {
        var box = new StubBox
        {
            Buttons = MessageBoxButtons.YesNoCancel,
            OkText = "OK-A",
            CancelText = "CANCEL-B",
            YesText = "YES-C",
            NoText = "NO-D",
        };

        var slots = MessageBoxActionPlan.Create(box).Slots;

        Assert.AreEqual("YES-C", slots[0].Text, "YesNoCancel 的第一个槽是「是」");
        Assert.AreEqual("NO-D", slots[1].Text, "YesNoCancel 的第二个槽是「否」");
        Assert.AreEqual("CANCEL-B", slots[2].Text, "YesNoCancel 的第三个槽是「取消」");
        Assert.IsFalse(
            slots.Any(slot => slot.Text == "OK-A"),
            "YesNoCancel 用不到 OkText，它不许出现在任何槽上");
    }

    /// <summary>
    /// <c>Ok</c> 与 <c>OkCancel</c> 用 <c>OkText</c>（不是 <c>YesText</c>）——
    /// 这两组里「确定」是主槽，而 <c>YesNo</c> 系里主槽是「是」。<b>取错就是取错一组语义。</b>
    /// </summary>
    [TestMethod]
    public void 确定系的组必须读OkText而是否系读YesText()
    {
        var box = new StubBox
        {
            OkText = "OK-A",
            YesText = "YES-C",
        };

        box.Buttons = MessageBoxButtons.Ok;
        Assert.AreEqual("OK-A", MessageBoxActionPlan.Create(box).Slots[0].Text);

        box.Buttons = MessageBoxButtons.OkCancel;
        Assert.AreEqual("OK-A", MessageBoxActionPlan.Create(box).Slots[0].Text);

        box.Buttons = MessageBoxButtons.YesNo;
        Assert.AreEqual("YES-C", MessageBoxActionPlan.Create(box).Slots[0].Text);

        box.Buttons = MessageBoxButtons.YesNoCancel;
        Assert.AreEqual("YES-C", MessageBoxActionPlan.Create(box).Slots[0].Text);
    }

    /// <summary>
    /// <b>只有</b>结果等于 <see cref="MessageBoxResult.Cancel"/> 的槽才用取消样式。
    ///
    /// <para>
    /// ⚠️ 这一格错了不会报错：iOS 会把取消样式的动作<b>自动挪到最下面</b>，
    /// 挂错就等于"取消键跑到中间"或"取消键没在最下面"，违反 iOS 惯例。
    /// </para>
    ///
    /// <para>
    /// 顺带钉住另一半：<see cref="MessageBoxResult.No"/> <b>不用</b> <c>Destructive</c>
    /// （那是"这个操作会删东西"的应用层语义，我们不知道调用方的上下文）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 只有取消槽用取消样式()
    {
        foreach (var group in AllGroups)
        {
            foreach (var slot in Plan(group).Slots)
            {
                var shouldBeCancelStyle = slot.Result == MessageBoxResult.Cancel;
                Assert.AreEqual(
                    shouldBeCancelStyle,
                    slot.IsCancelStyle,
                    $"{group} 里 {slot.Result} 的取消样式判定不对");
            }
        }

        // 「否」不是破坏性动作。
        var yesNo = Plan(MessageBoxButtons.YesNo).Slots;
        Assert.IsFalse(yesNo[1].IsCancelStyle, "「否」不该用取消样式（也不用 Destructive）");
    }

    /// <summary>
    /// <b>用不到的文案属性不许改变按钮个数</b>：把四个文案全设上，
    /// 各组的槽位数必须与不设时一模一样。
    ///
    /// <para>
    /// 这条抓的是"顺手把某个文案也当成一个按钮"那类错误 ——
    /// 它会让 <c>Buttons = Ok</c> 的对话框凭空多出几个按钮。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 用不到的文案属性不许改变按钮个数()
    {
        var counts = new Dictionary<MessageBoxButtons, int>
        {
            [MessageBoxButtons.Ok] = 1,
            [MessageBoxButtons.OkCancel] = 2,
            [MessageBoxButtons.YesNo] = 2,
            [MessageBoxButtons.YesNoCancel] = 3,
        };

        foreach (var group in AllGroups)
        {
            var box = new StubBox
            {
                Buttons = group,
                OkText = "A",
                CancelText = "B",
                YesText = "C",
                NoText = "D",
            };

            Assert.AreEqual(
                counts[group],
                MessageBoxActionPlan.Create(box).Slots.Length,
                $"{group} 的按钮个数被文案影响了");
        }
    }

    // ======================= 文案归一 =======================

    /// <summary>
    /// <c>null</c> 与<b>空串</b>都归一成兜底，<b>纯空白不归一</b>。
    ///
    /// <para>
    /// ⚠️ 空串必须归一：在 WinUI 上它是"隐藏这个按钮"，原样透传会得到与 <c>Buttons</c>
    /// 声明矛盾的对话框。八桥统一按同一条规矩办。
    /// </para>
    /// </summary>
    [TestMethod]
    public void null与空串都归一成兜底而纯空白不归一()
    {
        var box = new StubBox { Buttons = MessageBoxButtons.Ok, OkText = null };
        Assert.AreEqual("确定", MessageBoxActionPlan.Create(box).Slots[0].Text, "null 应当落兜底");

        box.OkText = string.Empty;
        Assert.AreEqual("确定", MessageBoxActionPlan.Create(box).Slots[0].Text, "空串应当落兜底");

        box.OkText = "   ";
        Assert.AreEqual("   ", MessageBoxActionPlan.Create(box).Slots[0].Text, "纯空白是调用方明确写下的文案，不许归一");

        // 四组各自的兜底都要对得上。
        Assert.AreEqual("取消", PickOne(MessageBoxButtons.OkCancel, 1), "取消的兜底");
        Assert.AreEqual("是", PickOne(MessageBoxButtons.YesNo, 0), "是的兜底");
        Assert.AreEqual("否", PickOne(MessageBoxButtons.YesNo, 1), "否的兜底");

        static string PickOne(MessageBoxButtons buttons, int index) => Plan(buttons).Slots[index].Text;
    }

    // ======================= 默认动作（preferredAction）=======================

    /// <summary>
    /// <c>DefaultResult</c> 指向本组里的一个<b>非取消</b>槽时，<b>恰好一个</b>槽被标成默认。
    /// </summary>
    [TestMethod]
    public void 默认结果指向非取消槽时恰好一个槽是默认()
    {
        var box = new StubBox { Buttons = MessageBoxButtons.YesNoCancel, DefaultResult = MessageBoxResult.No };
        var slots = MessageBoxActionPlan.Create(box).Slots;

        Assert.AreEqual(1, slots.Count(slot => slot.IsDefault), "应当恰好一个默认槽");
        Assert.IsTrue(slots[1].IsDefault, "默认槽应当是「否」");
    }

    /// <summary>
    /// <c>DefaultResult = None</c>（"不干预"）→ <b>一个默认槽都不标</b>，由系统决定。
    /// 这与 GTK4 的 <c>default-button = -1</c>、WinUI 的 <c>ContentDialogButton.None</c> 是同一档。
    /// </summary>
    [TestMethod]
    public void 默认结果为None时不标任何默认槽()
    {
        foreach (var group in AllGroups)
        {
            var box = new StubBox { Buttons = group, DefaultResult = MessageBoxResult.None };
            Assert.IsFalse(
                MessageBoxActionPlan.Create(box).Slots.Any(slot => slot.IsDefault),
                $"{group} 在 DefaultResult = None 时不该有默认槽");
        }
    }

    /// <summary>
    /// <b>★ 本桥独有的一条规则</b>：<c>DefaultResult</c> 指向<b>取消槽</b>时也<b>不标默认</b>。
    ///
    /// <para>
    /// 理由：<c>UIAlertController.PreferredAction</c> 的语义是"<b>接收回车键</b>的动作"，
    /// 把取消设成它等于让用户按回车<b>取消</b>，与平台惯例相悖。
    /// ⇒ 本平台<b>无法表达"回车落到取消上"</b>，如实降级成"不干预"。
    /// 这一条是<b>有意的</b>，所以要有测试守着 —— 免得将来有人"顺手修正"成
    /// "能对上就设"，把降级悄悄变成另一个行为。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认结果指向取消槽时不标默认槽()
    {
        var box = new StubBox { Buttons = MessageBoxButtons.OkCancel, DefaultResult = MessageBoxResult.Cancel };

        Assert.IsFalse(
            MessageBoxActionPlan.Create(box).Slots.Any(slot => slot.IsDefault),
            "取消槽永远不做 preferredAction（见 MessageBoxActionPlan.IsDefaultOf）");
    }

    /// <summary>
    /// <c>DefaultResult</c> 与当前组合<b>对不上</b>时（例如 <c>Buttons = Ok</c> 却把默认结果设成
    /// <c>No</c>）→ 一个默认槽都不标。
    ///
    /// <para>
    /// 这正是"默认动作必须与按钮集合一起重算"的理由：拆开写就会出现
    /// "默认指向一个不存在的按钮"这种半死状态。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认结果与组合不符时不标默认槽()
    {
        var box = new StubBox { Buttons = MessageBoxButtons.Ok, DefaultResult = MessageBoxResult.No };

        Assert.IsFalse(
            MessageBoxActionPlan.Create(box).Slots.Any(slot => slot.IsDefault),
            "组合里没有「否」，不该有默认槽");
    }

    // ======================= 兜底与结构不变量 =======================

    /// <summary>
    /// 组合外或越界的 <c>Buttons</c> 值必须<b>降级成一键确定</b>，
    /// 而不是崩、也不是给出一个空数组。
    ///
    /// <para>
    /// ⚠️ <b>空数组在本平台是要命的</b>：一个没有按钮的 <c>UIAlertController</c>
    /// 在 iOS 上<b>没法离开</b>，那条 <c>Task</c> 会永远挂着。
    /// 所以"越界 ⇒ 至少有一个确定键"不只是礼貌，是一条安全底线。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 组合外或越界的值必须降级成一键确定()
    {
        foreach (var raw in new[] { 0, 99, -1, 12345 })
        {
            var box = new StubBox { Buttons = (MessageBoxButtons)raw };
            var slots = MessageBoxActionPlan.Create(box).Slots;

            Assert.AreEqual(1, slots.Length, $"越界值 {raw} 应当降级成一个按钮");
            Assert.AreEqual(MessageBoxResult.Ok, slots[0].Result, $"越界值 {raw} 应当降级成「确定」");
        }
    }

    /// <summary>
    /// <b>结构性不变量</b>（逐格断言看不出来的那一类）：
    /// 每一组里<b>结果两两不重复</b>、且<b>都落在该组自己的结果集合里</b>。
    ///
    /// <para>
    /// 这条抓的是"两处各写一半"（改了槽位表忘了改结果集合）以及
    /// "把某个槽的结果抄成邻居的"—— 例如 <c>YesNoCancel</c> 的第三个槽
    /// 顺手写成 <c>No</c>，于是"点取消报否"，而逐格断言如果也照抄了同样的错就抓不到。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 每组的结果必须两两不重复且落在本组的集合里()
    {
        foreach (var group in AllGroups)
        {
            var results = Plan(group).Slots.Select(slot => slot.Result).ToArray();
            var allowed = AllowedResults(group);

            CollectionAssert.AllItemsAreUnique(results, $"{group} 里出现了重复的结果");
            CollectionAssert.IsSubsetOf(results, allowed, $"{group} 里出现了不属于本组的结果");
        }
    }

    /// <summary>
    /// <b>取消键恰好出现在含取消键的那两组里</b>：<c>OkCancel</c> 与 <c>YesNoCancel</c> 有，
    /// 另两组没有。
    ///
    /// <para>
    /// 这条与上一条互补：上一条管"结果合不合法"，这一条管"该有的键有没有出现"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 取消键恰好出现在含取消键的两组里()
    {
        foreach (var group in AllGroups)
        {
            var hasCancel = Plan(group).Slots.Any(slot => slot.Result == MessageBoxResult.Cancel);
            var shouldHave = group is MessageBoxButtons.OkCancel or MessageBoxButtons.YesNoCancel;

            Assert.AreEqual(shouldHave, hasCancel, $"{group} 的取消键有无不对");
        }
    }
}
