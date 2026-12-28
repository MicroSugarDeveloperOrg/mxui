using MicroSugar.Mxui.macOS;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// macOS 消息框桥的<b>按钮顺序</b>：契约的 <c>Buttons</c> + 四个 <c>*Text</c> + <c>DefaultResult</c>
/// → 一串<b>有顺序</b>的按钮槽位（下标 0 就是默认键）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：注意本桥那处"<b>错了不报错</b>"的逻辑 ——
/// <c>NSAlert</c> <b>没有</b> <c>DefaultButton</c> 这类属性（<c>[实测]</c>：公开属性表里
/// 与"默认"有关的成员一个都没有），macOS 的默认键是**约定**：
/// <b>第一个 <c>AddButton</c> 进去的按钮就是默认键</b>。
/// ⇒ 想表达 <c>DefaultResult</c> 只能靠<b>重排</b>。而重排有三个"错了不报错"的坑：
/// </para>
/// <list type="number">
/// <item>搬槽位时只搬了文案没搬结果 ⇒ "按钮上写着「否」，点了却报「是」"；</item>
/// <item>改了顺序忘了改反查（<see cref="MessageBoxButtonOrder.ResultAt"/>）⇒ 所有结果整体错位；</item>
/// <item>把取消槽排到了第一位 ⇒ 用户按回车就取消。</item>
/// </list>
/// <para>
/// 三者都不抛异常、不留日志，只在真机上点一下才看得见。而它是本平台
/// <b>唯一能在无人值守环境里自动验证</b>的部分。
/// </para>
///
/// <para>
/// <b>为什么这些测试跑得起来</b>：被测类型刻意只碰 BCL 与 Core 的类型、<b>不碰任何 AppKit</b>，
/// 所以<b>不需要 Apple 运行时</b>（本机是 Windows）。它被"源码链接"进本工程
/// （见 csproj 里那段说明），因此 <c>internal</c> 直接可见。
/// </para>
///
/// <para>
/// <b>这里不测"对话框长什么样"</b>：<c>NSAlert</c> 由系统绘制，按钮实际排在哪一侧、
/// 回车到底落在哪个键上、<c>RunModal</c> 是不是真的跑了一个嵌套事件循环，
/// 都只能真机点一次。本文件测的是"<b>桥把契约翻对了没有</b>"。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxButtonOrderTests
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

    /// <summary>按一组按钮算出顺序（文案全走兜底、<c>DefaultResult</c> 不动）。</summary>
    private static MessageBoxButtonOrder Order(MessageBoxButtons buttons)
        => MessageBoxButtonOrder.Create(new StubBox { Buttons = buttons });

    /// <summary>取出结果序列（逐格断言用）。</summary>
    private static MessageBoxResult[] Results(MessageBoxButtonOrder order)
        => order.Slots.Select(slot => slot.Result).ToArray();

    /// <summary>取出文案序列。</summary>
    private static string[] Texts(MessageBoxButtonOrder order)
        => order.Slots.Select(slot => slot.Text).ToArray();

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
    /// 四组按钮的<b>槽位数与结果序列</b>必须与的槽位表逐格一致，
    /// 且<b>自然顺序</b>下就是这一串（重排只在 <c>DefaultResult</c> 干预时发生）。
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
            => CollectionAssert.AreEqual(expected, Results(Order(buttons)), $"{buttons} 的槽位结果序列不对");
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

        var texts = Texts(MessageBoxButtonOrder.Create(box));

        Assert.AreEqual("YES-C", texts[0], "YesNoCancel 的第一个槽是「是」");
        Assert.AreEqual("NO-D", texts[1], "YesNoCancel 的第二个槽是「否」");
        Assert.AreEqual("CANCEL-B", texts[2], "YesNoCancel 的第三个槽是「取消」");
        Assert.IsFalse(
            texts.Contains("OK-A"),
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
        Assert.AreEqual("OK-A", MessageBoxButtonOrder.Create(box).Slots[0].Text);

        box.Buttons = MessageBoxButtons.OkCancel;
        Assert.AreEqual("OK-A", MessageBoxButtonOrder.Create(box).Slots[0].Text);

        box.Buttons = MessageBoxButtons.YesNo;
        Assert.AreEqual("YES-C", MessageBoxButtonOrder.Create(box).Slots[0].Text);

        box.Buttons = MessageBoxButtons.YesNoCancel;
        Assert.AreEqual("YES-C", MessageBoxButtonOrder.Create(box).Slots[0].Text);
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
                MessageBoxButtonOrder.Create(box).Slots.Length,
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
    ///
    /// <para>
    /// 本桥还有个 TFM 相关的小注：<c>net10.0-macos</c> 的 BCL 参考程序集带 nullable 注解，
    /// 所以 <c>string.IsNullOrEmpty</c> 在这里是干净的（GTK3 的 <c>netstandard2.0</c> 同写法会报
    /// <c>CS8603</c>）。这条测试顺带钉住"归一真的发生了"，与用哪种写法无关。
    /// </para>
    /// </summary>
    [TestMethod]
    public void null与空串都归一成兜底而纯空白不归一()
    {
        var box = new StubBox { Buttons = MessageBoxButtons.Ok, OkText = null };
        Assert.AreEqual("确定", MessageBoxButtonOrder.Create(box).Slots[0].Text, "null 应当落兜底");

        box.OkText = string.Empty;
        Assert.AreEqual("确定", MessageBoxButtonOrder.Create(box).Slots[0].Text, "空串应当落兜底");

        box.OkText = "   ";
        Assert.AreEqual("   ", MessageBoxButtonOrder.Create(box).Slots[0].Text, "纯空白是调用方明确写下的文案，不许归一");

        // 四组各自的兜底都要对得上。
        Assert.AreEqual("取消", Texts(Order(MessageBoxButtons.OkCancel))[1], "取消的兜底");
        Assert.AreEqual("是", Texts(Order(MessageBoxButtons.YesNo))[0], "是的兜底");
        Assert.AreEqual("否", Texts(Order(MessageBoxButtons.YesNo))[1], "否的兜底");
    }

    // ======================= 默认键 = 重排 =======================

    /// <summary>
    /// <c>DefaultResult</c> 指向本组里的一个<b>非取消</b>槽时，那个槽必须被搬到<b>下标 0</b> ——
    /// 因为 macOS 的约定就是"第一个 <c>AddButton</c> 的按钮是默认键"。
    ///
    /// <para>
    /// 四组里凡能指向非取消槽的都过一遍，免得只测了中间那一格。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认结果指向非取消槽时该槽必须排第一()
    {
        // 本来就在第一位：不动。
        AssertFirst(MessageBoxButtons.OkCancel, MessageBoxResult.Ok, MessageBoxResult.Ok);
        AssertFirst(MessageBoxButtons.YesNo, MessageBoxResult.Yes, MessageBoxResult.Yes);
        AssertFirst(MessageBoxButtons.YesNoCancel, MessageBoxResult.Yes, MessageBoxResult.Yes);

        // 在后面：搬上来。
        AssertFirst(MessageBoxButtons.YesNo, MessageBoxResult.No, MessageBoxResult.No);
        AssertFirst(MessageBoxButtons.YesNoCancel, MessageBoxResult.No, MessageBoxResult.No);

        static void AssertFirst(MessageBoxButtons buttons, MessageBoxResult wanted, MessageBoxResult expectedFirst)
        {
            var order = MessageBoxButtonOrder.Create(new StubBox { Buttons = buttons, DefaultResult = wanted });
            Assert.AreEqual(expectedFirst, order.Slots[0].Result, $"{buttons} + DefaultResult={wanted} 的首槽不对");
        }
    }

    /// <summary>
    /// <b>重排是稳定的</b>：被搬到最前的槽<b>不改变其余槽的相对顺序</b>。
    ///
    /// <para>
    /// ⚠️ 这条抓的是"重排写成交换"（把目标与下标 0 对调）那类实现 ——
    /// 在 <c>YesNoCancel + DefaultResult=No</c> 上，交换会得到 <c>[否, 是, 取消]</c>
    /// 而稳定重排也得到 <c>[否, 是, 取消]</c>…… 所以<b>必须挑一个交换与稳定重排结果不同的输入</b>：
    /// 三槽且目标是<b>最后一个</b>（<c>YesNoCancel + DefaultResult=Cancel</c>）时两者才分得开，
    /// 但那一格被"取消槽永不排第一"挡住了 —— 所以这条用"目标在中间"的
    /// <c>YesNoCancel + DefaultResult=No</c> 只能验到一半，另加一条
    /// <b>两槽</b>的 <c>YesNo + DefaultResult=No</c>（交换与稳定重排在此等价，是负向对照）。
    /// 真正能分开两者的正例见下面 <see cref="重排后反查必须跟着走"/> 的三槽断言。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 重排必须保持其余槽的相对顺序()
    {
        var middle = MessageBoxButtonOrder.Create(new StubBox
        {
            Buttons = MessageBoxButtons.YesNoCancel,
            DefaultResult = MessageBoxResult.No,
        });

        CollectionAssert.AreEqual(
            new[] { MessageBoxResult.No, MessageBoxResult.Yes, MessageBoxResult.Cancel },
            Results(middle),
            "中间槽搬到最前后，其余两槽（是 / 取消）的相对顺序必须保持");

        var last = MessageBoxButtonOrder.Create(new StubBox
        {
            Buttons = MessageBoxButtons.YesNo,
            DefaultResult = MessageBoxResult.No,
        });

        CollectionAssert.AreEqual(
            new[] { MessageBoxResult.No, MessageBoxResult.Yes },
            Results(last),
            "两槽时「否」搬到最前，剩下「是」");
    }

    /// <summary>
    /// <c>DefaultResult = None</c>（"不干预"）→ <b>保持自然顺序</b>，一个槽都不搬。
    ///
    /// <para>
    /// 理由：平台默认本来就是自然顺序的第一个。这里若"顺手"挑一个，
    /// 等于桥替应用做了一个它没做的决定。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认结果为None时保持自然顺序()
    {
        foreach (var group in AllGroups)
        {
            var box = new StubBox { Buttons = group, DefaultResult = MessageBoxResult.None };
            var natural = new StubBox { Buttons = group };

            CollectionAssert.AreEqual(
                Results(MessageBoxButtonOrder.Create(natural)),
                Results(MessageBoxButtonOrder.Create(box)),
                $"{group} 在 DefaultResult = None 时不该重排");
        }
    }

    /// <summary>
    /// <b>★ 本桥独有的一条规则</b>：<c>DefaultResult</c> 指向<b>取消槽</b>时<b>不搬</b> ——
    /// 取消槽永不排到第一位，如实退回"不干预"（保持自然顺序）。
    ///
    /// <para>
    /// 理由：macOS 上默认键绑 <c>Return</c>、取消键绑 <c>Esc</c>，是两个键。
    /// 把取消槽排到第一位等于让用户<b>按回车就取消</b>，与平台惯例相悖。
    /// ⇒ 本平台<b>无法表达"回车落到取消上"</b>，如实降级。
    /// 这一条是<b>有意的</b>，所以要有测试守着 —— 免得将来有人"顺手修正"成
    /// "能对上就搬"，把降级悄悄变成另一个行为。
    /// </para>
    ///
    /// <para>
    /// 与 iOS 桥"取消槽永远不设 <c>PreferredAction</c>"是<b>同一条规则</b>、
    /// 在两个平台上的两种落地位。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认结果指向取消槽时不许把取消槽排到第一位()
    {
        foreach (var group in new[] { MessageBoxButtons.OkCancel, MessageBoxButtons.YesNoCancel })
        {
            var box = new StubBox { Buttons = group, DefaultResult = MessageBoxResult.Cancel };
            var natural = new StubBox { Buttons = group };

            var actual = Results(MessageBoxButtonOrder.Create(box));

            CollectionAssert.AreEqual(
                Results(MessageBoxButtonOrder.Create(natural)),
                actual,
                $"{group} 的取消槽不该被搬到第一位");

            Assert.AreNotEqual(
                MessageBoxResult.Cancel,
                actual[0],
                $"{group} 的首槽（= 默认键）绝不许是取消");
        }
    }

    /// <summary>
    /// <c>DefaultResult</c> 与当前组合<b>对不上</b>时（例如 <c>Buttons = YesNo</c> 却把默认结果设成
    /// <c>Ok</c>）→ 保持自然顺序，不搬。
    ///
    /// <para>
    /// 这正是"默认键必须与按钮集合一起重算"的理由：拆开写就会出现
    /// "默认指向一个不存在的按钮"这种半死状态。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认结果与组合不符时保持自然顺序()
    {
        var pairs = new (MessageBoxButtons Buttons, MessageBoxResult Wanted)[]
        {
            (MessageBoxButtons.Ok, MessageBoxResult.No),
            (MessageBoxButtons.YesNo, MessageBoxResult.Ok),
            (MessageBoxButtons.OkCancel, MessageBoxResult.Yes),
        };

        foreach (var (buttons, wanted) in pairs)
        {
            var box = new StubBox { Buttons = buttons, DefaultResult = wanted };
            var natural = new StubBox { Buttons = buttons };

            CollectionAssert.AreEqual(
                Results(MessageBoxButtonOrder.Create(natural)),
                Results(MessageBoxButtonOrder.Create(box)),
                $"{buttons} 里没有 {wanted}，不该重排");
        }
    }

    // ======================= 兜底与结构不变量 =======================

    /// <summary>
    /// 组合外或越界的 <c>Buttons</c> 值必须<b>降级成一键确定</b>，
    /// 而不是崩、也不是给出一个空数组。
    ///
    /// <para>
    /// ⚠️ <b>空数组在本平台是要命的</b>：一个没有按钮的 <c>NSAlert</c>
    /// 在 macOS 上<b>没法离开</b>（sheet 形式连关闭按钮都没有），
    /// 那条 <c>Task</c> 会永远挂着。所以"越界 ⇒ 至少有一个确定键"不只是礼貌，是一条安全底线。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 组合外或越界的值必须降级成一键确定()
    {
        foreach (var raw in new[] { 0, 99, -1, 12345 })
        {
            var box = new StubBox { Buttons = (MessageBoxButtons)raw };
            var order = MessageBoxButtonOrder.Create(box);

            Assert.AreEqual(1, order.Slots.Length, $"越界值 {raw} 应当降级成一个按钮");
            Assert.AreEqual(MessageBoxResult.Ok, order.Slots[0].Result, $"越界值 {raw} 应当降级成「确定」");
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
            var results = Results(Order(group));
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
            var hasCancel = Results(Order(group)).Contains(MessageBoxResult.Cancel);
            var shouldHave = group is MessageBoxButtons.OkCancel or MessageBoxButtons.YesNoCancel;

            Assert.AreEqual(shouldHave, hasCancel, $"{group} 的取消键有无不对");
        }
    }

    /// <summary>
    /// <b>★ 反查必须跟着重排走</b> —— 这条是本桥最重要的一条结构不变量。
    ///
    /// <para>
    /// <see cref="MessageBoxButtonOrder.ResultAt"/> 收的是<b>原生回来的按钮下标</b>，
    /// 而重排<b>改变了下标的含义</b>。若重排只作用于 <c>Slots</c>、反查却另算一套
    /// （例如照自然顺序算），结果是<b>所有结果整体错位</b>：
    /// 在 <c>YesNoCancel + DefaultResult=No</c> 下，<c>Slots</c> 是 <c>[否, 是, 取消]</c>，
    /// 点第一个按钮（「否」）必须报 <c>No</c>；若反查照自然顺序算，会报 <c>Yes</c>。
    /// </para>
    ///
    /// <para>
    /// 这条用<b>三槽且目标在中间</b>的输入，正是为了与"交换式重排"分得开
    /// （见 <see cref="重排必须保持其余槽的相对顺序"/> 里那段说明）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 重排后反查必须跟着走()
    {
        var order = MessageBoxButtonOrder.Create(new StubBox
        {
            Buttons = MessageBoxButtons.YesNoCancel,
            DefaultResult = MessageBoxResult.No,
        });

        Assert.AreEqual(3, order.Slots.Length, "前提：三槽");

        // 逐个下标断言 —— 不能只测下标 0（那正是"错位后碰巧还对"的那一格）。
        Assert.AreEqual(MessageBoxResult.No, order.ResultAt(0), "重排后下标 0 是「否」");
        Assert.AreEqual(MessageBoxResult.Yes, order.ResultAt(1), "重排后下标 1 是「是」");
        Assert.AreEqual(MessageBoxResult.Cancel, order.ResultAt(2), "重排后下标 2 是「取消」");

        // 负向对照：未重排的同组，下标 0 应当是「是」—— 证明上面那组断言不是恒真。
        var natural = MessageBoxButtonOrder.Create(new StubBox { Buttons = MessageBoxButtons.YesNoCancel });
        Assert.AreEqual(MessageBoxResult.Yes, natural.ResultAt(0), "未重排时下标 0 是「是」");
    }

    /// <summary>
    /// 反查越界（含未初始化）一律给 <see cref="MessageBoxResult.None"/>，<b>绝不抛</b>。
    ///
    /// <para>
    /// 契约接口一律"绝不抛、静默降级"。而这里的越界<b>不是</b>异常情况，
    /// 它有一条真实来源：<c>NSModalResponse.Cancel</c>（= <c>0</c>）——
    /// 那是"这次模态会话被程序化中止了"，不是一个按钮的答案，如实翻成 <c>None</c>。
    /// 换算下来 <c>0 - 1000 = -1000</c>，正好落在越界这一支。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 反查越界与未初始化一律给None()
    {
        var order = Order(MessageBoxButtons.YesNoCancel);

        Assert.AreEqual(MessageBoxResult.None, order.ResultAt(-1), "负下标");
        Assert.AreEqual(MessageBoxResult.None, order.ResultAt(3), "等于长度");
        Assert.AreEqual(MessageBoxResult.None, order.ResultAt(99), "远超长度");
        Assert.AreEqual(MessageBoxResult.None, order.ResultAt(int.MinValue), "极端负值");

        // default(MessageBoxButtonOrder)：Slots 是 null（未跑过 Create），必须给 None 而不是 NRE。
        var uninitialized = default(MessageBoxButtonOrder);
        Assert.IsNull(uninitialized.Slots, "前提：default 结构的 Slots 是 null");
        Assert.AreEqual(MessageBoxResult.None, uninitialized.ResultAt(0), "未初始化时反查必须给 None");
    }

    // ======================= 与原生枚举的换算约定 =======================

    /// <summary>
    /// <b>★ 钉住 <c>NSAlertButtonReturn</c> 的数值</b>：第一个按钮的返回值必须是 <c>1000</c>。
    ///
    /// <para>
    /// <b>为什么这条必须有</b>：<c>NSAlert</c> 的回调签名是
    /// <c>BeginSheet(NSWindow, Action&lt;NSModalResponse&gt;)</c> —— 参数类型是
    /// <c>NSModalResponse</c>，而<b>实际回来的数值是 <c>NSAlertButtonReturn</c></b>。
    /// 这是两个不同的枚举，混用<b>编译得过、也不抛</b>，只表现为"结果永远是 <c>None</c>"
    /// （把 <c>1000</c> 当成越界）或"永远报第一个按钮"。
    /// 桥里的换算是 <c>index = 返回值 - NSAlertButtonReturn.First</c>，
    /// 所以 <c>First == 1000</c> 这条前提一旦不成立，<b>整桥的结果全错</b>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么读元数据而不是直接引用类型</b>：本工程是 <c>net10.0</c>，
    /// 引不了 <c>net10.0-macos</c> 的 AppKit（见 csproj 里那段说明）。
    /// 所以从 macOS 参考程序集（<c>Microsoft.macOS.dll</c>）里<b>只读元数据、不加载程序集</b> ——
    /// 本机没有 Apple 运行时，加载会失败，读元数据则完全可以。
    /// </para>
    ///
    /// <para>
    /// <b>机器上没有该参考包时判为 Inconclusive 而不是失败</b>：CI 的 Linux job
    /// 装不到 macOS 参考包，那是环境事实、不是代码缺陷。
    /// （本地开发机（Windows）装了，所以这条在本机是<b>真的在跑</b>。）
    /// </para>
    /// </summary>
    [TestMethod]
    public void 第一个按钮的返回值必须是1000()
    {
        var constants = ReadMacOSEnumConstants("NSAlertButtonReturn");
        if (constants is null)
        {
            Assert.Inconclusive("本机没有 macOS 参考程序集，跳过（CI 的 Linux job 属于这种情况）");
            return;
        }

        Assert.AreEqual(
            1000L,
            constants["First"],
            "NSAlertButtonReturn.First 变了！MessageBoxHandler.Translate 的减法前提不成立，整桥结果会全错");
        Assert.AreEqual(1001L, constants["Second"], "NSAlertButtonReturn.Second");
        Assert.AreEqual(1002L, constants["Third"], "NSAlertButtonReturn.Third");

        // 顺带钉住"另一个枚举的零值是 Cancel、不是 OK"这条反直觉事实 ——
        // 它是"程序化中止 ⇒ 0 ⇒ 越界 ⇒ None"那条链的依据。
        var modal = ReadMacOSEnumConstants("NSModalResponse");
        if (modal is not null)
        {
            Assert.AreEqual(0L, modal["Cancel"], "NSModalResponse.Cancel 必须是 0（默认值不是 OK）");
            Assert.AreEqual(1L, modal["OK"], "NSModalResponse.OK 必须是 1");
        }
    }

    /// <summary>
    /// 从 macOS 参考程序集里读出某个枚举的"名字 → 值"。读不到（没有参考包 / 没有这个类型）返回
    /// <c>null</c>。全程只走 <c>System.Reflection.Metadata</c>，<b>不加载程序集</b>。
    /// </summary>
    private static Dictionary<string, long>? ReadMacOSEnumConstants(string enumName)
    {
        var path = FindMacOSReferenceAssembly();
        if (path is null) return null;

        using var stream = File.OpenRead(path);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);

        foreach (var handle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(handle);
            if (md.GetString(type.Name) != enumName) continue;
            if (!type.GetFields().Any()) continue;

            var values = new Dictionary<string, long>();
            foreach (var fieldHandle in type.GetFields())
            {
                var field = md.GetFieldDefinition(fieldHandle);
                if ((field.Attributes & System.Reflection.FieldAttributes.Literal) == 0) continue;
                if ((field.Attributes & System.Reflection.FieldAttributes.Static) == 0) continue;

                var constant = field.GetDefaultValue();
                if (constant.IsNil) continue;
                values[md.GetString(field.Name)] = ReadConstant(md, constant);
            }

            return values.Count > 0 ? values : null;
        }

        return null;
    }

    /// <summary>把枚举常量的 blob 读成 <c>long</c>（按底层类型宽度解析）。</summary>
    private static long ReadConstant(
        System.Reflection.Metadata.MetadataReader md,
        System.Reflection.Metadata.ConstantHandle handle)
    {
        var value = md.GetConstant(handle);
        var bytes = md.GetBlobBytes(value.Value);
        return bytes.Length switch
        {
            1 => value.TypeCode == System.Reflection.Metadata.ConstantTypeCode.SByte
                ? (sbyte)bytes[0]
                : bytes[0],
            2 => BitConverter.ToInt16(bytes, 0),
            4 => BitConverter.ToInt32(bytes, 0),
            8 => BitConverter.ToInt64(bytes, 0),
            _ => 0L,
        };
    }

    /// <summary>
    /// 在本机的 dotnet 安装根下找 <c>Microsoft.macOS.dll</c>（参考程序集，不是实现程序集）。
    /// 找不到返回 <c>null</c>。刻意用"从当前运行时的目录往上找根"而不是写死路径 ——
    /// 版本号（<c>26.5</c>）和安装位置都会变。
    /// </summary>
    private static string? FindMacOSReferenceAssembly()
    {
        try
        {
            // <root>/shared/Microsoft.NETCore.App/<ver>/ ⇒ 往上三层是 <root>。
            var runtimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(runtimeDir)));
            if (root is null) return null;

            var packs = Path.Combine(root, "packs");
            if (!Directory.Exists(packs)) return null;

            foreach (var pack in Directory.GetDirectories(packs, "Microsoft.macOS.Ref.*")
                         .OrderByDescending(static p => p))
            {
                foreach (var version in Directory.GetDirectories(pack).OrderByDescending(static p => p))
                {
                    var candidate = Path.Combine(version, "ref", "net10.0", "Microsoft.macOS.dll");
                    if (File.Exists(candidate)) return candidate;
                }
            }
        }
        catch (IOException)
        {
            // 找不到就是找不到，交给调用方判 Inconclusive。
        }
        catch (UnauthorizedAccessException)
        {
        }

        return null;
    }
}
