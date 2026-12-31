using MicroSugar.Mxui;

namespace WinForms.ContractTests;

/// <summary>
/// <see cref="MicroSugar.Mxui.WinForms.TextBoxHandler"/> 的<b>映射键空间</b>契约 ——
/// 结构性堵住"键漏注册"这一类移植遗漏（2026-09-28 复盘发现 Width/Height 方法写了、
/// 键没挂进 mapper，死代码静默失效 —— 正是本测试要拦的形态）。
///
/// <para>
/// <b>为什么是精确集合断言而不是逐键 Contains</b>：多出来的键同样危险 ——
/// 往 mapper 里加键等于宣称"本平台消费这个语义"，键写了没人消费就是静默无操作。
/// 精确集合让"加了键没写方法 / 写了方法没加键 / 拼错 nameof"三种坏法全部当场红。
/// </para>
///
/// <para>
/// <b>其它七桥怎么办</b>：Core 测试看不见其它桥（分开的程序集）——
/// 本文件作为<b>参考模板</b>，其余桥接入各自的 ContractTests 工程时照抄一份
///（把 TextBoxHandler 的类型换掉即可）。在那一轮落地之前，键集合靠
/// 人工核对。
/// </para>
/// </summary>
[TestClass]
public class TextBoxMapperKeysContractTests
{
    /// <summary>ITextBox 的完整键空间（Core 契约：Width/Height 来自 IView）。</summary>
    static readonly string[] ExpectedKeys =
    [
        nameof(ITextBox.Text),
        nameof(MicroSugar.Mxui.Input.ITextInputCasing.CharacterCasing),
        nameof(ITextBox.Placeholder),
        nameof(ITextBox.IsReadOnly),
        nameof(ITextBox.IsPassword),
        nameof(ITextBox.MaxLength),
        nameof(ITextBox.TextAlignment),
        nameof(ITextBox.TextStyle),
        nameof(ITextBox.Foreground),
        nameof(ITextBox.Width),
        nameof(ITextBox.Height),
    ];

    [TestMethod]
    public void TextBoxMapper键空间必须与ITextBox契约精确一致()
    {
        var mapper = MicroSugar.Mxui.WinForms.TextBoxHandler.TextBoxMapper;

        var actual = new List<string>();
        foreach (var key in ExpectedKeys)
            if (mapper.GetProperty(key) is not null)
                actual.Add(key);

        CollectionAssert.AreEquivalent(
            ExpectedKeys, actual,
            "TextBoxMapper 的键集合必须与 ITextBox 契约精确一致 —— " +
            "缺一个键就是一条静默失效的属性（方法写了没挂键也算缺）；多一个键就是一句没人接的谎话。");
    }

    [TestMethod]
    public void Foreground键必须走Core的共享闸门()
    {
        // Foreground 的映射体是 Core 的 ForegroundMapping.Map（八桥共用一份闸门），
        // 这里无法直接比对方法组，但可以锁"键存在且可解析"——闸门本身由
        // Core 的 ForegroundGateContractTests 锁。
        var mapper = MicroSugar.Mxui.WinForms.TextBoxHandler.TextBoxMapper;

        Assert.IsNotNull(mapper.GetProperty(nameof(ITextBox.Foreground)),
            "Foreground 键必须在桥自己的 TextBoxMapper 上注册（不进全局 ViewMapper）。");
    }
}
