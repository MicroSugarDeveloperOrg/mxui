using MicroSugar.Mxui.Android;
using MicroSugar.Mxui;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Android 消息框桥的<b>按钮指派表</b>：契约的 <c>Buttons</c> + 四个 <c>*Text</c>
/// → <c>AlertDialog</c> 的三个<b>有名字的</b>槽位（Positive / Negative / Neutral），
/// 以及反查（原生按钮 id → 契约结果）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：平台把本桥的按钮落地位写成了
/// "三个槽位，恰好够 <c>YesNoCancel</c>"，而这里有两处"<b>错了不报错</b>"的逻辑：
/// </para>
/// <list type="number">
/// <item><b>语义 → 槽位的指派</b>：把「否」放进 Positive 会得到一个"两个肯定"的对话框
/// —— 编译得过、运行也不抛，用户点了才发现。</item>
/// <item><b>三个原生按钮 id 是负数</b>（<c>-1</c> / <c>-2</c> / <c>-3</c>），
/// 而它们看起来"应该是" <c>0/1/2</c>。按 <c>0/1/2</c> 去比会<b>永远匹配不上</b>，
/// 于是每一次点击都落到"认不出的 id"那条路（结果全变 <c>None</c>）——
/// 同样是编译得过、也不抛。</item>
/// </list>
///
/// <para>
/// <b>为什么这些测试跑得起来</b>：被测类型刻意只碰 BCL 与 Core 的类型、<b>不碰任何
/// <c>Android.*</c></b>，所以<b>不需要 Android 运行时</b>。它被"源码链接"进本工程
/// （见 csproj 里那段说明），因此 <c>internal</c> 直接可见。
/// </para>
///
/// <para>
/// <b>这里不测"对话框长什么样"</b>：三个槽位实际排在哪一侧、返回键报不报 <c>None</c>、
/// 主题图标画不画得出来，都只能真机点一次。
/// 本文件测的是"<b>桥把契约翻对了没有</b>"。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxButtonAssignmentTests
{
    /// <summary>
    /// 只实现契约、不接任何 handler 的桩 —— 被测函数是纯函数，
    /// 不需要虚拟视图被挂上（也不需要应用上下文）。
    /// </summary>
    private sealed class StubBox : IMessageBox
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

    /// <summary>按一组按钮算出指派（文案全走兜底、<c>DefaultResult</c> 不动）。</summary>
    private static MessageBoxButtonAssignment Assignment(MessageBoxButtons buttons)
        => MessageBoxButtonAssignment.Create(new StubBox { Buttons = buttons });

    /// <summary>按一组按钮 + 四个指定文案算出指派。</summary>
    private static MessageBoxButtonAssignment WithTexts(
        MessageBoxButtons buttons,
        string? ok = null,
        string? cancel = null,
        string? yes = null,
        string? no = null)
        => MessageBoxButtonAssignment.Create(new StubBox
        {
            Buttons = buttons,
            OkText = ok,
            CancelText = cancel,
            YesText = yes,
            NoText = no,
        });

    /// <summary>三个槽位里"有内容"的那些（按 Positive → Negative → Neutral 固定顺序）。</summary>
    private static MessageBoxResult[] Results(MessageBoxButtonAssignment assignment)
    {
        var results = new List<MessageBoxResult>(3);
        if (assignment.Positive is { } positive) results.Add(positive.Result);
        if (assignment.Negative is { } negative) results.Add(negative.Result);
        if (assignment.Neutral is { } neutral) results.Add(neutral.Result);
        return results.ToArray();
    }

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
    /// </summary>
    [TestMethod]
    public void 四组按钮的槽位指派必须逐格对()
    {
        var ok = Assignment(MessageBoxButtons.Ok);
        Assert.IsNotNull(ok.Positive, "Ok：只有 Positive");
        Assert.IsNull(ok.Negative, "Ok：Negative 必须空着（否则会多出一个空按钮）");
        Assert.IsNull(ok.Neutral, "Ok：Neutral 必须空着");
        Assert.AreEqual(MessageBoxResult.Ok, ok.Positive!.Value.Result);

        var okCancel = Assignment(MessageBoxButtons.OkCancel);
        Assert.AreEqual(MessageBoxResult.Ok, okCancel.Positive!.Value.Result, "OkCancel：Positive = 确定");
        Assert.AreEqual(MessageBoxResult.Cancel, okCancel.Negative!.Value.Result, "OkCancel：Negative = 取消");
        Assert.IsNull(okCancel.Neutral, "OkCancel：Neutral 必须空着");

        var yesNo = Assignment(MessageBoxButtons.YesNo);
        Assert.AreEqual(MessageBoxResult.Yes, yesNo.Positive!.Value.Result, "YesNo：Positive = 是");
        Assert.AreEqual(MessageBoxResult.No, yesNo.Negative!.Value.Result, "YesNo：Negative = 否");
        Assert.IsNull(yesNo.Neutral, "YesNo：Neutral 必须空着");

        var three = Assignment(MessageBoxButtons.YesNoCancel);
        Assert.AreEqual(MessageBoxResult.Yes, three.Positive!.Value.Result, "YesNoCancel：Positive = 是");
        Assert.AreEqual(MessageBoxResult.No, three.Negative!.Value.Result, "YesNoCancel：Negative = 否");
        Assert.AreEqual(MessageBoxResult.Cancel, three.Neutral!.Value.Result, "YesNoCancel：Neutral = 取消");
    }

    /// <summary>
    /// ★ <b>三键组合里「取消」落在 <c>Neutral</c> 而不是 <c>Negative</c></b>
    /// —— 这是本平台最容易"顺手放错"的一格，单列一条。
    ///
    /// <para>
    /// Android 的三个槽位<b>是有名字、有固定观感位置的</b>：Negative 是"否定回答"（否）的位置，
    /// Neutral 才是"不想表态"（取消）的位置。放错了<b>结果不会串味</b>
    /// （回报值由反查表决定），但对话框上按钮的排布与语义会对不上。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 三键组合里取消必须落在Neutral而不是Negative()
    {
        var three = Assignment(MessageBoxButtons.YesNoCancel);

        Assert.AreEqual(
            MessageBoxResult.Cancel,
            three.Neutral!.Value.Result,
            "取消必须落在 Neutral（设计文档 §4.7 写死的那条）");
        Assert.AreEqual(
            MessageBoxResult.No,
            three.Negative!.Value.Result,
            "Negative 是「否」的位置，不许被取消占掉");
        Assert.AreNotEqual(
            MessageBoxResult.Cancel,
            three.Negative!.Value.Result,
            "Negative 一旦变成取消，对话框上「否」与「取消」的观感位置就对调了");
    }

    /// <summary>
    /// 每个槽的文案必须取自<b>本组</b>的槽位表 —— 四组逐格，且用四段互不相同的字，
    /// 这样"取错槽位"一定会被看见（用同一段字的话，取错也测不出来）。
    /// </summary>
    [TestMethod]
    public void 每个槽的文案必须取自本组的槽位表()
    {
        var ok = WithTexts(MessageBoxButtons.Ok, ok: "OK字");
        Assert.AreEqual("OK字", ok.Positive!.Value.Text);

        var okCancel = WithTexts(MessageBoxButtons.OkCancel, ok: "OK字", cancel: "取消字", yes: "是字", no: "否字");
        Assert.AreEqual("OK字", okCancel.Positive!.Value.Text, "OkCancel：Positive 读 OkText");
        Assert.AreEqual("取消字", okCancel.Negative!.Value.Text, "OkCancel：Negative 读 CancelText");

        var yesNo = WithTexts(MessageBoxButtons.YesNo, ok: "OK字", cancel: "取消字", yes: "是字", no: "否字");
        Assert.AreEqual("是字", yesNo.Positive!.Value.Text, "YesNo：Positive 读 YesText（不是 OkText）");
        Assert.AreEqual("否字", yesNo.Negative!.Value.Text, "YesNo：Negative 读 NoText");

        var three = WithTexts(MessageBoxButtons.YesNoCancel, ok: "OK字", cancel: "取消字", yes: "是字", no: "否字");
        Assert.AreEqual("是字", three.Positive!.Value.Text, "YesNoCancel：Positive 读 YesText");
        Assert.AreEqual("否字", three.Negative!.Value.Text, "YesNoCancel：Negative 读 NoText");
        Assert.AreEqual("取消字", three.Neutral!.Value.Text, "YesNoCancel：Neutral 读 CancelText");
    }

    /// <summary>
    /// <b>用不到的文案属性不许改变按钮个数</b> ——
    /// 给 <c>Buttons = Ok</c> 设上 <c>YesText</c> / <c>NoText</c> / <c>CancelText</c>，
    /// 槽位数必须仍然是 1。
    ///
    /// <para>
    /// 这条抓的是"照单全收"式的写法（把四个文案都变成按钮），
    /// 那会让 <c>Buttons = Ok</c> 的对话框长出三个按钮来。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 用不到的文案属性不许改变按钮个数()
    {
        var polluted = WithTexts(MessageBoxButtons.Ok, ok: "OK字", cancel: "取消字", yes: "是字", no: "否字");

        Assert.IsNull(polluted.Negative, "Buttons = Ok 时不许因为设了 YesText/NoText 就长出第二个按钮");
        Assert.IsNull(polluted.Neutral, "Buttons = Ok 时不许长出第三个按钮");
        Assert.AreEqual(1, Results(polluted).Length);
    }

    /// <summary>
    /// <c>null</c> 与<b>空串</b>都归一成桥的兜底文案，而<b>纯空白不归一</b>。
    ///
    /// <para>
    /// ⚠️ 空串那一格是<b>硬要求</b>：WinUI 上空串是"隐藏这个按钮"，
    /// 而本契约里"隐藏某个按钮"本来就不是可表达的语义（按钮组合由 <c>Buttons</c> 唯一决定）。
    /// 八桥一律照做。
    /// </para>
    /// </summary>
    [TestMethod]
    public void null与空串都归一成兜底而纯空白不归一()
    {
        var unset = Assignment(MessageBoxButtons.Ok);
        Assert.AreEqual("确定", unset.Positive!.Value.Text, "没给 OkText 时用兜底「确定」");

        var empty = WithTexts(MessageBoxButtons.Ok, ok: string.Empty);
        Assert.AreEqual("确定", empty.Positive!.Value.Text, "空串必须按「没给」处理");

        var blank = WithTexts(MessageBoxButtons.Ok, ok: "   ");
        Assert.AreEqual("   ", blank.Positive!.Value.Text, "纯空白是调用方明确写下的内容，不许归一");

        var three = WithTexts(MessageBoxButtons.YesNoCancel, cancel: string.Empty, no: null);
        Assert.AreEqual("取消", three.Neutral!.Value.Text, "CancelText 空串 → 兜底「取消」");
        Assert.AreEqual("否", three.Negative!.Value.Text, "NoText 为 null → 兜底「否」");
    }

    /// <summary>
    /// 组合值越界（或将来枚举加了新值没覆盖到）必须<b>降级成一键「确定」</b>，
    /// 而不是抛、也不是"大概想要三键"。
    /// </summary>
    [TestMethod]
    public void 组合外或越界的值必须降级成一键确定()
    {
        foreach (var value in new[] { (MessageBoxButtons)4, (MessageBoxButtons)99, (MessageBoxButtons)(-1) })
        {
            var assignment = Assignment(value);

            Assert.IsNotNull(assignment.Positive, $"越界值 {(int)value} 必须降级成单键确定");
            Assert.IsNull(assignment.Negative, $"越界值 {(int)value} 不许长出第二个按钮");
            Assert.IsNull(assignment.Neutral, $"越界值 {(int)value} 不许长出第三个按钮");
            Assert.AreEqual(MessageBoxResult.Ok, assignment.Positive!.Value.Result);
        }
    }

    // ======================= 结构性不变量 =======================

    /// <summary>
    /// 每一组产出的结果必须<b>落在本组的集合里</b>，且<b>两两不重复</b>。
    ///
    /// <para>
    /// 前者保证"我设了 <c>OkCancel</c> 就不会收到 <c>Yes</c>"；
    /// 后者抓的是"两个槽位被指派了同一个语义"——那会让其中一个按钮点了没反应
    /// （反查只会命中第一个）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 每组的结果必须落在本组的集合里且两两不重复()
    {
        foreach (var buttons in AllGroups)
        {
            var allowed = AllowedResults(buttons);
            var actual = Results(Assignment(buttons));

            Assert.AreEqual(allowed.Length, actual.Length, $"{buttons} 的槽位数");

            foreach (var result in actual)
            {
                CollectionAssert.Contains(allowed, result, $"{buttons} 产出了不属于本组的结果 {result}");
            }

            CollectionAssert.AllItemsAreUnique(actual, $"{buttons} 的槽位结果重复了");
        }
    }

    /// <summary>
    /// <see cref="MessageBoxButtonAssignment.HasAny"/> 必须与"有没有槽位"一致 ——
    /// 它是 Handler 判"这次呈现起不来"的依据（一个没有按钮的对话框用户只能靠返回键关掉）。
    /// </summary>
    [TestMethod]
    public void HasAny必须与槽位数一致()
    {
        foreach (var buttons in AllGroups)
        {
            var assignment = Assignment(buttons);
            Assert.IsTrue(assignment.HasAny, $"{buttons} 至少有 1 个槽位");
        }
    }

    // ======================= 反查 =======================

    /// <summary>
    /// 反查必须<b>跟着槽位走</b>：三个原生 id 各自映射到本槽位的语义。
    /// 这是"用户点了哪个按钮就报哪个结果"的唯一依据。
    /// </summary>
    [TestMethod]
    public void 反查必须跟着槽位走()
    {
        var three = Assignment(MessageBoxButtons.YesNoCancel);
        Assert.AreEqual(MessageBoxResult.Yes, three.ResultAt(MessageBoxButtonAssignment.PositiveId));
        Assert.AreEqual(MessageBoxResult.No, three.ResultAt(MessageBoxButtonAssignment.NegativeId));
        Assert.AreEqual(MessageBoxResult.Cancel, three.ResultAt(MessageBoxButtonAssignment.NeutralId));

        var okCancel = Assignment(MessageBoxButtons.OkCancel);
        Assert.AreEqual(MessageBoxResult.Ok, okCancel.ResultAt(MessageBoxButtonAssignment.PositiveId));
        Assert.AreEqual(MessageBoxResult.Cancel, okCancel.ResultAt(MessageBoxButtonAssignment.NegativeId));

        // 文案改了不许影响反查（反查只认 id，一个字都不看）。
        var renamed = WithTexts(MessageBoxButtons.OkCancel, ok: "继续", cancel: "算了");
        Assert.AreEqual(MessageBoxResult.Ok, renamed.ResultAt(MessageBoxButtonAssignment.PositiveId));
        Assert.AreEqual(MessageBoxResult.Cancel, renamed.ResultAt(MessageBoxButtonAssignment.NegativeId));
    }

    /// <summary>
    /// <b>没有用到的槽位，其 id 必须给 <c>None</c></b>。
    ///
    /// <para>
    /// 这条看着像废话，其实是一道真实的防线：如果反查写成"没有就退回第一个槽位"，
    /// 那么一个 <c>OkCancel</c> 的对话框在收到 Neutral 的 id 时会报「确定」——
    /// 一个用户从没按过的按钮。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 未用到的槽位对应的id必须给None()
    {
        var okCancel = Assignment(MessageBoxButtons.OkCancel);
        Assert.AreEqual(MessageBoxResult.None, okCancel.ResultAt(MessageBoxButtonAssignment.NeutralId));

        var ok = Assignment(MessageBoxButtons.Ok);
        Assert.AreEqual(MessageBoxResult.None, ok.ResultAt(MessageBoxButtonAssignment.NegativeId));
        Assert.AreEqual(MessageBoxResult.None, ok.ResultAt(MessageBoxButtonAssignment.NeutralId));
    }

    /// <summary>
    /// 认不出的 id 一律给 <c>None</c> —— 特别是 <c>0/1/2</c>（"看起来像"的那三个）
    /// 与极端值。
    ///
    /// <para>
    /// ⚠️ 这一条正是"按 <c>0/1/2</c> 比"那个坑的反面：
    /// 它保证"万一真按 <c>0/1/2</c> 比了"，得到的是<b>明显的 <c>None</c></b>
    /// 而不是某个错误按钮的结果 —— 前者在人工验收时一眼能看出，后者会被当成"用户点了确定"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 认不出的id一律给None()
    {
        var three = Assignment(MessageBoxButtons.YesNoCancel);

        foreach (var id in new[] { 0, 1, 2, 3, -4, -100, int.MinValue, int.MaxValue })
        {
            Assert.AreEqual(
                MessageBoxResult.None,
                three.ResultAt(id),
                $"id {id} 认不出，必须给 None（别退回某个槽位）");
        }
    }

    /// <summary>
    /// ★★ <b>三个按钮 id 必须是负数</b> —— 不依赖参考程序集的那一半断言
    /// （CI 的 Linux job 也会跑这一条）。
    ///
    /// <para>
    /// Android 的约定是 <c>ButtonPositive = -1</c> / <c>ButtonNegative = -2</c> /
    /// <c>ButtonNeutral = -3</c>，而"看起来应该"是 <c>0/1/2</c>。
    /// 按 <c>0/1/2</c> 比<b>编译得过、也不抛</b>，只是永远匹配不上。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 三个按钮id必须是负数()
    {
        Assert.IsLessThan(0, MessageBoxButtonAssignment.PositiveId, "Positive 的 id 是负数（-1）");
        Assert.IsLessThan(0, MessageBoxButtonAssignment.NegativeId, "Negative 的 id 是负数（-2）");
        Assert.IsLessThan(0, MessageBoxButtonAssignment.NeutralId, "Neutral 的 id 是负数（-3）");

        CollectionAssert.AllItemsAreUnique(
            new[]
            {
                MessageBoxButtonAssignment.PositiveId,
                MessageBoxButtonAssignment.NegativeId,
                MessageBoxButtonAssignment.NeutralId,
            },
            "三个槽位的 id 必须互不相同");

        // 别名也要挡一下：Button1/2/3 与 ButtonPositive/Negative/Neutral 是**同值别名**，
        // 所以三个 id 之间必须是"连着的三个负数"，不是 0/1/2 也不是随便三个负数。
        int Published(string name) => (int)typeof(MessageBoxButtonAssignment).GetField(name,
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!.GetRawConstantValue()!;
        Assert.AreEqual(Published(nameof(MessageBoxButtonAssignment.PositiveId)) - 1, Published(nameof(MessageBoxButtonAssignment.NegativeId)));
        Assert.AreEqual(Published(nameof(MessageBoxButtonAssignment.NegativeId)) - 1, Published(nameof(MessageBoxButtonAssignment.NeutralId)));
    }

    // ======================= 用参考程序集钉住平台常量 =======================

    /// <summary>
    /// ★★ <b>三个按钮 id 必须与 <c>Mono.Android.dll</c> 里 <c>DialogInterface</c> 的常量一致</b>
    /// —— 上面那条"必须是负数"只证明了形状，这一条证明<b>具体值</b>。
    ///
    /// <para>
    /// <b>为什么必须钉</b>：<c>MessageBoxButtonAssignment</c> 里那三个值是<b>写死的字面量</b>
    /// （为了让它不碰任何 <c>Android.*</c> 类型、从而能在纯 <c>net10.0</c> 测试工程里编译）。
    /// 字面量一旦与平台的真实常量脱节，后果是"每次点击都报 <c>None</c>"或"报错按钮"——
    /// 编译得过、也不抛。所以这里把"脱节"变成一条会红的断言。
    /// </para>
    ///
    /// <para>
    /// <b>为什么读元数据而不是直接引用类型</b>：本工程是 <c>net10.0</c>，
    /// 引不了 <c>net10.0-android</c> 的 <c>Mono.Android</c>（见 csproj 里那段说明）。
    /// 所以从 Android 参考程序集（<c>Mono.Android.dll</c>）里<b>只读元数据、不加载程序集</b>。
    /// </para>
    ///
    /// <para>
    /// <b>机器上没有该参考包时判为 Inconclusive 而不是失败</b>：CI 的 Linux job
    /// 装不到 Android 参考包，那是环境事实、不是代码缺陷。
    /// （本地开发机（Windows）装了，所以这条在本机是<b>真的在跑</b> ——
    /// 证据是输出里的 <c>Skipped: 0</c>。）
    /// </para>
    /// </summary>
    [TestMethod]
    public void 三个按钮id必须与DialogInterface的常量一致()
    {
        var constants = ReadAndroidTypeConstants("Android.Content.DialogInterface");
        if (constants is null)
        {
            Assert.Inconclusive("本机没有 Android 参考程序集，跳过（CI 的 Linux job 属于这种情况）");
            return;
        }

        // 正式名。
        Assert.AreEqual(-1L, constants["ButtonPositive"], "DialogInterface.ButtonPositive 变了！本桥的 PositiveId 前提不成立");
        Assert.AreEqual(-2L, constants["ButtonNegative"], "DialogInterface.ButtonNegative 变了！本桥的 NegativeId 前提不成立");
        Assert.AreEqual(-3L, constants["ButtonNeutral"], "DialogInterface.ButtonNeutral 变了！本桥的 NeutralId 前提不成立");

        // 别名（同值）—— 顺手钉住，因为"Button1/2/3"是另一套常见的叫法，容易以为它们是 0/1/2。
        Assert.AreEqual(-1L, constants["Button1"], "DialogInterface.Button1 是 ButtonPositive 的别名");
        Assert.AreEqual(-2L, constants["Button2"], "DialogInterface.Button2 是 ButtonNegative 的别名");
        Assert.AreEqual(-3L, constants["Button3"], "DialogInterface.Button3 是 ButtonNeutral 的别名");

        // ★ 收口：桥里写死的那三个字面量必须正好等于平台常量。
        Assert.AreEqual(
            (long)MessageBoxButtonAssignment.PositiveId, constants["ButtonPositive"], "桥里的 PositiveId 与平台常量脱节了 —— 后果是每次点击都报 None");
        Assert.AreEqual(
            (long)MessageBoxButtonAssignment.NegativeId, constants["ButtonNegative"], "桥里的 NegativeId 与平台常量脱节了");
        Assert.AreEqual(
            (long)MessageBoxButtonAssignment.NeutralId, constants["ButtonNeutral"], "桥里的 NeutralId 与平台常量脱节了");
    }

    /// <summary>
    /// ★★ <b><c>Android.Resource.Attribute.AlertDialogIcon</c> 必须是 <c>16843605</c></b>
    /// —— <c>MapIcon</c> 那条"主题图标"路径的<b>唯一输入</b>。
    ///
    /// <para>
    /// 这个值传错<b>不会抛</b>（<c>SetIconAttribute</c> 收的就是个 <c>int</c>），
    /// 只会让对话框上的图标变成一个<b>风马牛不相及的东西</b>，或者干脆不显示。
    /// 所以它值得一条会红的断言。
    /// </para>
    ///
    /// <para>
    /// 顺带钉住 <c>DialogIcon</c>（<c>16843252</c>）—— 它是另一个候选，
    /// 本桥<b>刻意没用</b>它（<c>AlertDialogIcon</c> 才是"对话框图标"那个语义位）。
    /// 钉住它不是为了用，是为了让"这两个值不一样"这件事在代码里可查。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 主题图标属性必须是AlertDialogIcon()
    {
        var constants = ReadAndroidTypeConstants("Android.Resource.Attribute");
        if (constants is null)
        {
            Assert.Inconclusive("本机没有 Android 参考程序集，跳过（CI 的 Linux job 属于这种情况）");
            return;
        }

        Assert.AreEqual(
            16843605L,
            constants["AlertDialogIcon"],
            "AlertDialogIcon 变了！MapIcon 传给 SetIconAttribute 的那个值会指到别处去");

        Assert.AreEqual(16843252L, constants["DialogIcon"], "DialogIcon（本桥刻意没用的那个候选）");

        Assert.AreNotEqual(
            constants["DialogIcon"],
            constants["AlertDialogIcon"],
            "两个候选一旦变成同值，MapIcon 里那条选择就需要重新论证");
    }

    // ======================= 元数据读取（与 macOS 轮同款手法） =======================

    /// <summary>
    /// 从 Android 参考程序集里读出某个类型的"字面常量名 → 值"。
    /// 读不到（没有参考包 / 没有这个类型）返回 <c>null</c>。
    /// 全程只走 <c>System.Reflection.Metadata</c>，<b>不加载程序集</b>。
    ///
    /// <para>
    /// ⚠️ 与 macOS 那一份的差别：那边读的是<b>枚举</b>，这边读的是
    /// <b>普通类型上的 <c>const int</c> 字段</b>（<c>DialogInterface.ButtonPositive</c> 那种）。
    /// 两者在元数据里是<b>同一种东西</b>（<c>Literal | Static</c> 字段 + 常量 blob），
    /// 所以读取逻辑一样；差别只在"怎么定位类型"—— 这里要处理<b>嵌套类型</b>
    /// （<c>Android.Resource.Attribute</c> 里的 <c>Attribute</c> 是嵌套在 <c>Resource</c> 里的）。
    /// </para>
    /// </summary>
    private static Dictionary<string, long>? ReadAndroidTypeConstants(string typeFullName)
    {
        var path = FindAndroidReferenceAssembly();
        if (path is null) return null;

        using var stream = File.OpenRead(path);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);

        foreach (var handle in md.TypeDefinitions)
        {
            if (!string.Equals(FullName(md, handle), typeFullName, StringComparison.Ordinal)) continue;

            var type = md.GetTypeDefinition(handle);
            var values = new Dictionary<string, long>(StringComparer.Ordinal);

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

    /// <summary>
    /// 拼出类型的全名（含嵌套链）—— <c>Android.Resource</c> 里的 <c>Attribute</c>
    /// 必须拼成 <c>Android.Resource.Attribute</c>，否则按名字找不到。
    /// </summary>
    private static string FullName(
        System.Reflection.Metadata.MetadataReader md,
        System.Reflection.Metadata.TypeDefinitionHandle handle)
    {
        var type = md.GetTypeDefinition(handle);
        var name = md.GetString(type.Name);

        var declaring = type.GetDeclaringType();
        if (!declaring.IsNil) return FullName(md, declaring) + "." + name;

        var ns = md.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    /// <summary>把常量的 blob 读成 <c>long</c>（按底层类型宽度解析）。</summary>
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
    /// 在本机的 dotnet 安装根下找 <c>Mono.Android.dll</c>（参考程序集，不是实现程序集）。
    /// 找不到返回 <c>null</c>。刻意用"从当前运行时的目录往上找根"而不是写死路径 ——
    /// 版本号（<c>36.1.69</c>）和安装位置都会变。
    /// </summary>
    private static string? FindAndroidReferenceAssembly()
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

            foreach (var pack in Directory.GetDirectories(packs, "Microsoft.Android.Ref*")
                         .OrderByDescending(static p => p))
            {
                foreach (var version in Directory.GetDirectories(pack).OrderByDescending(static p => p))
                {
                    var candidate = Path.Combine(version, "ref", "net10.0", "Mono.Android.dll");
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
