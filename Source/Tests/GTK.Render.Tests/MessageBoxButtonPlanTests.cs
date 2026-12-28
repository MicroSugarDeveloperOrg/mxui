using System.Collections.Generic;
using System.Linq;
using MicroSugar.Mxui.GTK;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// GTK3 消息框桥的<b>按钮映射</b>：契约的按钮配置 → （文案数组 / response id 数组 / 默认按钮），
/// 以及反过来的（response id → 契约结果）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：注意"把某个 response id 挂到错误的按钮上
/// <b>不会报错</b>，只会<b>在用户点「是」的时候回报「否」</b>"——
/// 这类缺陷只有人工点一次才可能发现，而它是本桥唯一能在无人值守环境里自动验证的部分。
/// </para>
///
/// <para>
/// <b>为什么放在 GTK.Render.Tests 里</b>：本工程（经 <c>Mxui.GTK.Render</c>）
/// 本来就引用了 <c>Mxui.GTK</c>，而 <c>MessageBoxButtonPlan</c> 刻意只碰 BCL 类型，
/// 所以这些测试<b>不需要 GTK 原生库</b>、在哪台机器上都能跑
/// （同一工程里那几个测试则需要，见它们的 <c>DllNotFoundException</c>）。
/// 被测类型是 internal，靠 <c>Mxui.GTK/AssemblyInfo.cs</c> 里的 <c>InternalsVisibleTo</c> 可见。
/// </para>
///
/// <para>
/// <b>这里不测"原生对话框长什么样"</b>：那要真机点一次。
/// 本文件测的是"桥把契约翻对了没有"。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxButtonPlanTests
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

    /// <summary>契约里的五个结果值，用来逐格扫"默认按钮"那张表。</summary>
    private static readonly MessageBoxResult[] AllResults =
    {
        MessageBoxResult.None,
        MessageBoxResult.Ok,
        MessageBoxResult.Cancel,
        MessageBoxResult.Yes,
        MessageBoxResult.No,
    };

    /// <summary>某一组按钮应当产出的<b>语义槽位</b>（顺序即添加顺序）。</summary>
    private static MessageBoxResult[] Slots(MessageBoxButtons group) => group switch
    {
        MessageBoxButtons.OkCancel => new[] { MessageBoxResult.Ok, MessageBoxResult.Cancel },
        MessageBoxButtons.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
        MessageBoxButtons.YesNoCancel => new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel },
        _ => new[] { MessageBoxResult.Ok },
    };

    /// <summary>
    /// 文案数组必须<b>按槽位表</b>取，且<b>只取本组用得到的那些</b>
    /// （对七桥的统一要求）。
    ///
    /// <para>
    /// 四个文案属性<b>全都设上互不相同的值</b>，再断言产出的数组，
    /// 这样"取错了属性"和"多取了一个"都会被抓到。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 文案数组必须按槽位表取且只取本组用得到的那些()
    {
        var box = new StubBox
        {
            OkText = "OK",
            CancelText = "CANCEL",
            YesText = "YES",
            NoText = "NO",
        };

        box.Buttons = MessageBoxButtons.Ok;
        CollectionAssert.AreEqual(new[] { "OK" }, MessageBoxButtonPlan.Create(box).Labels);

        box.Buttons = MessageBoxButtons.OkCancel;
        CollectionAssert.AreEqual(new[] { "OK", "CANCEL" }, MessageBoxButtonPlan.Create(box).Labels);

        box.Buttons = MessageBoxButtons.YesNo;
        CollectionAssert.AreEqual(new[] { "YES", "NO" }, MessageBoxButtonPlan.Create(box).Labels);

        box.Buttons = MessageBoxButtons.YesNoCancel;
        CollectionAssert.AreEqual(new[] { "YES", "NO", "CANCEL" }, MessageBoxButtonPlan.Create(box).Labels);
    }

    /// <summary>
    /// <c>null</c> 与<b>空串</b>都必须归一成兜底，而<b>纯空白不归一</b>。
    ///
    /// <para>
    /// 空串在 WinUI 上是"隐藏这个按钮"，原样透传会得到一个与 <c>Buttons</c> 矛盾的对话框；
    /// 纯空白则是应用<b>有意</b>选的标签，与"没想清楚"的空串是两件事。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 空串与null都必须归一成兜底而纯空白不归一()
    {
        var box = new StubBox { Buttons = MessageBoxButtons.OkCancel };

        box.OkText = null;
        box.CancelText = "";
        CollectionAssert.AreEqual(new[] { "确定", "取消" }, MessageBoxButtonPlan.Create(box).Labels);

        // 纯空白原样保留 —— 它不是"没给"。
        box.OkText = "   ";
        CollectionAssert.AreEqual(new[] { "   ", "取消" }, MessageBoxButtonPlan.Create(box).Labels);

        // 四个槽位各验一遍，避免"只归一了 OkText"这种只做一半的实现：
        // 把四个文案全设成 null / 空串，四组都应当只看到兜底文案。
        foreach (var group in AllGroups)
        {
            var blank = new StubBox
            {
                Buttons = group,
                OkText = null,
                CancelText = "",
                YesText = null,
                NoText = "",
            };

            var fallbacks = new List<string>();
            foreach (var slot in Slots(group))
            {
                fallbacks.Add(slot switch
                {
                    MessageBoxResult.Ok => "确定",
                    MessageBoxResult.Cancel => "取消",
                    MessageBoxResult.Yes => "是",
                    _ => "否",
                });
            }

            CollectionAssert.AreEqual(fallbacks, MessageBoxButtonPlan.Create(blank).Labels,
                group + " 的兜底文案不对");
        }
    }

    /// <summary>
    /// 文案<b>不能</b>反过来影响"出现了哪几个按钮"—— 按钮组合由 <c>Buttons</c> 唯一决定。
    /// </summary>
    [TestMethod]
    public void 没被本组用到的文案不得改变按钮个数()
    {
        foreach (var group in AllGroups)
        {
            var expected = Slots(group).Length;

            // 一个文案都不设。
            Assert.AreEqual(expected, MessageBoxButtonPlan.Create(new StubBox { Buttons = group }).Labels.Length,
                group + " 不设文案时按钮个数不对");

            // 四个文案全设成空串（最容易诱发"空串 = 隐藏按钮"那种实现）。
            var box = new StubBox
            {
                Buttons = group,
                OkText = "",
                CancelText = "",
                YesText = "",
                NoText = "",
            };
            Assert.AreEqual(expected, MessageBoxButtonPlan.Create(box).Labels.Length,
                group + " 文案全空串时按钮个数不对");
        }
    }

    /// <summary>
    /// <b>★ 本文件最重要的一条</b>：五个 response id 必须与 <c>Gtk.ResponseType</c>
    /// 的对应成员<b>逐值相同</b>。
    ///
    /// <para>
    /// <b>为什么必须有人钉住它</b>：<see cref="MessageBoxButtonPlan"/> 刻意只碰 BCL 类型
    /// （这样它才能在没有 GTK 原生库的机器上被测），于是它<b>不能</b>写成
    /// <c>(int)Gtk.ResponseType.Ok</c>，只能写死字面量 —— 而"字面量必须与那个枚举一致"
    /// 这条约束就<b>没有类型系统兜着了</b>。改错一个数字的后果是
    /// "点「确定」回报「取消」"这类静默错位，所以这里用编译器折叠出来的
    /// <c>(int)Gtk.ResponseType.X</c> 去对，把那条约束重新焊上。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 这里引用 <c>Gtk.ResponseType</c> 是<b>零运行期成本</b>的：
    /// 枚举成员是编译期常量，整个表达式被折叠成一个 <c>ldc.i4</c>，
    /// <b>不会</b>加载 GtkSharp、更不会去探原生 <c>libgtk-3</c>（本文件其余测试同理）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void response_id必须与Gtk的ResponseType逐值相同()
    {
        foreach (var name in new[] { "None", "Ok", "Cancel", "Yes", "No" })
        {
            var published = typeof(MessageBoxButtonPlan).GetField("Response" + name,
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!.GetRawConstantValue();
            Assert.AreEqual((int)Enum.Parse<Gtk.ResponseType>(name), published, "Response" + name);
        }
    }

    /// <summary>
    /// 两条数组必须<b>逐位平行</b>：<c>Labels[i]</c> 那个按钮的语义，
    /// 必须正好是 <c>Translate(ResponseIds[i])</c> 报出来的语义。
    ///
    /// <para>
    /// 这一条是"点「是」回报「否」"那个缺陷的<b>正面防线</b>：
    /// 它同时检查了文案顺序、id 顺序、以及 id → 语义的翻译，三处任一处错位都会红。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 每个槽位的id必须能反查回它自己的语义()
    {
        foreach (var group in AllGroups)
        {
            var plan = MessageBoxButtonPlan.Create(new StubBox { Buttons = group });
            var slots = Slots(group);

            Assert.AreEqual(slots.Length, plan.ResponseIds.Length, group + " 的 id 个数不对");

            for (var i = 0; i < slots.Length; i++)
            {
                Assert.AreEqual(slots[i], MessageBoxButtonPlan.Translate(plan.ResponseIds[i]),
                    group + " 的第 " + i + " 个按钮：id " + plan.ResponseIds[i] + " 翻出来的语义不对");
            }
        }
    }

    /// <summary>
    /// 默认按钮：<b>4 组 × 5 档</b>逐格对上，且与按钮组合不符时退回
    /// <see cref="MessageBoxButtonPlan.ResponseNone"/>（= 不指定，契约要求"静默按平台默认处理"）。
    ///
    /// <para>
    /// <b>本平台能如实表达"不干预"</b>：<c>gtk_dialog_set_default_response</c> 在动作区里
    /// 找不到相符的按钮就<b>谁都不是默认</b>（按回车什么都不做）。
    /// 这与 WinForms 相反 —— 那边 Win32 没有"我不指定"这一档，只能落成 <c>Button1</c>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>本平台写错的症状特别隐蔽</b>：id 是全局唯一的，所以"默认落在一个不存在的按钮上"
    /// 不会报错，只表现为<b>回车没反应</b>。所以这张表必须逐格钉住。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 默认按钮必须逐格对上且与按钮组合不符时退回不指定()
    {
        foreach (var group in AllGroups)
        {
            var slots = Slots(group);

            foreach (var wanted in AllResults)
            {
                var box = new StubBox { Buttons = group, DefaultResult = wanted };
                var actual = MessageBoxButtonPlan.Create(box).DefaultResponseId;

                // 期望：DefaultResult 必须<b>真的在</b>这一组的槽位里，才可能成为默认按钮。
                var expected = slots.Contains(wanted)
                    ? slots.Select((slot, index) => new { slot, index })
                           .First(x => x.slot == wanted).index
                    : -1;

                if (expected >= 0)
                {
                    // 那一槽的 id 必须正好是它自己的语义（不是别的按钮的 id）。
                    var plan = MessageBoxButtonPlan.Create(box);
                    Assert.AreEqual(plan.ResponseIds[expected], actual,
                        group + " / " + wanted + "：默认按钮指到了别的槽位上");

                    Assert.AreEqual(wanted, MessageBoxButtonPlan.Translate(actual),
                        group + " / " + wanted + "：默认按钮的语义不对");
                }
                else
                {
                    Assert.AreEqual(MessageBoxButtonPlan.ResponseNone, actual,
                        group + " / " + wanted + "：本不该有默认按钮（组合里没有这一档），却给了 " + actual);
                }
            }
        }
    }

    /// <summary>
    /// 组合外的 response id 一律报 <see cref="MessageBoxResult.None"/>（"对话框消失但没有按钮语义"），
    /// <b>不硬塞一个近似值</b>。
    ///
    /// <para>
    /// <b>★ 这一条同时钉住了本桥与 WinForms 相反的那个能力</b>：按 Esc / 点窗口关闭按钮时
    /// GTK3 回报的是 <c>None</c>（<c>-1</c>）或 <c>DeleteEvent</c>（<c>-4</c>），
    /// <b>不是</b>「取消」的 <c>-6</c> —— 因为 GTK3 把 Esc 绑在 <c>GtkDialog</c> 的
    /// <c>close</c> 动作信号上（<c>gtk_window_close()</c>），<b>不会</b>去激活「取消」按钮。
    /// ⇒ 契约的三分在本平台完整成立。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 组合外或未知的response_id一律报无按钮语义()
    {
        // Esc / 窗口关闭按钮那两条路。
        Assert.AreEqual(MessageBoxResult.None, MessageBoxButtonPlan.Translate(MessageBoxButtonPlan.ResponseNone));
        Assert.AreEqual(MessageBoxResult.None,
            MessageBoxButtonPlan.Translate((int)Gtk.ResponseType.DeleteEvent));

        // 我们从不挂上去的 id（对话框上不会有这些按钮）。
        Assert.AreEqual(MessageBoxResult.None, MessageBoxButtonPlan.Translate((int)Gtk.ResponseType.Close));
        Assert.AreEqual(MessageBoxResult.None, MessageBoxButtonPlan.Translate((int)Gtk.ResponseType.Apply));
        Assert.AreEqual(MessageBoxResult.None, MessageBoxButtonPlan.Translate(0));
        Assert.AreEqual(MessageBoxResult.None, MessageBoxButtonPlan.Translate(12345));
        Assert.AreEqual(MessageBoxResult.None, MessageBoxButtonPlan.Translate(int.MinValue));
    }

    /// <summary>
    /// 枚举将来若加了值，"没覆盖到"必须降级成<b>最保守的一组</b>（一个确定键），
    /// 而不是崩、也不是给空数组。
    /// </summary>
    [TestMethod]
    public void 枚举将来加值时必须降级成一键确定而不是崩或给空数组()
    {
        var box = new StubBox
        {
            Buttons = (MessageBoxButtons)99,
            OkText = "OK",
            CancelText = "CANCEL",
            YesText = "YES",
            NoText = "NO",
            DefaultResult = MessageBoxResult.Ok,
        };

        var plan = MessageBoxButtonPlan.Create(box);

        CollectionAssert.AreEqual(new[] { "OK" }, plan.Labels);
        CollectionAssert.AreEqual(new[] { MessageBoxButtonPlan.ResponseOk }, plan.ResponseIds);
        Assert.AreEqual(MessageBoxButtonPlan.ResponseOk, plan.DefaultResponseId);
    }

    /// <summary>
    /// 结构性不变量：把 4 组 × 5 档全部扫一遍，断言四条"任何实现都不许破"的性质。
    ///
    /// <list type="number">
    /// <item>两条数组<b>长度相等</b>（平行）；</item>
    /// <item>长度等于该组的槽位数；</item>
    /// <item>组内 id <b>互不重复</b>、且<b>不含</b> <c>ResponseNone</c>（那是"没有按钮语义"，
    /// 挂到按钮上就等于把一个按钮声明成"不是按钮"）；</item>
    /// <item>含「取消」键<b>当且仅当</b>该组真的有取消槽位 —— 这条防的是
    /// "OkCancel 里塞了「否」"那种跨组串味。</item>
    /// </list>
    /// </summary>
    [TestMethod]
    public void 两条数组必须逐位平行且组内不许出现重复或无效id()
    {
        foreach (var group in AllGroups)
        {
            var slots = Slots(group);

            foreach (var wanted in AllResults)
            {
                var plan = MessageBoxButtonPlan.Create(new StubBox { Buttons = group, DefaultResult = wanted });
                var where = group + " / " + wanted;

                Assert.AreEqual(plan.Labels.Length, plan.ResponseIds.Length, where + "：两条数组长度不等");
                Assert.AreEqual(slots.Length, plan.ResponseIds.Length, where + "：id 个数与槽位数不符");

                Assert.AreEqual(plan.ResponseIds.Length, plan.ResponseIds.Distinct().Count(),
                    where + "：组内出现了重复的 id");

                CollectionAssert.DoesNotContain(plan.ResponseIds, MessageBoxButtonPlan.ResponseNone,
                    where + "：组内出现了 ResponseNone（" + MessageBoxButtonPlan.ResponseNone + "）");

                foreach (var id in plan.ResponseIds)
                {
                    Assert.AreNotEqual(MessageBoxResult.None, MessageBoxButtonPlan.Translate(id),
                        where + "：id " + id + " 翻出来是「没有按钮语义」，不该挂在按钮上");
                }

                var hasCancelKey = slots.Contains(MessageBoxResult.Cancel);
                Assert.AreEqual(hasCancelKey, plan.ResponseIds.Contains(MessageBoxButtonPlan.ResponseCancel),
                    where + "：取消键的有无与按钮组合不符");

                // 默认按钮要么是"不指定"，要么它的语义就是 DefaultResult。
                if (plan.DefaultResponseId != MessageBoxButtonPlan.ResponseNone)
                {
                    Assert.AreEqual(wanted, MessageBoxButtonPlan.Translate(plan.DefaultResponseId),
                        where + "：默认按钮的语义与 DefaultResult 不符");
                }
            }
        }
    }
}
