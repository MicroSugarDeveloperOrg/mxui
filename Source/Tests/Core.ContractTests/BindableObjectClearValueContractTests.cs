using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="BindableObject.ClearValue(BindableProperty)"/> 的<b>默认值解析</b>契约。
///
/// <para>
/// <b>锁的命题</b>：清掉本地值之后，报给订阅方与 <c>OnBindablePropertyValueChanged</c>
/// （即 Handler 那条路）的"新值"，必须与随后 <see cref="BindableObject.GetValue(BindableProperty)"/>
/// 读到的默认值<b>一致</b> —— 包括"默认值由 <c>DefaultValueCreator</c> 按实例算出来"这种属性。
/// </para>
///
/// <para>
/// <b>为什么值得钉</b>：<c>ClearValue</c> 原先直接把 <c>property.DefaultValue</c> 当成新值传出去，
/// 而 <c>DefaultValue</c> 对创建器型默认值通常是 <c>null</c>。于是订阅方收到
/// <c>newValue == null</c>，自己去读属性却读到真实默认值 —— 两边不一致，
/// 且<b>不抛任何异常</b>：表现出来只是"清值之后该刷的东西没刷对"。
/// </para>
///
/// <para>
/// <b>为什么同一个变量要锁两条测试</b>：回调与下发走的是同一个 <c>defaultValue</c>，
/// 但出口是两条（<c>meta.PropertyChanged</c> 与 <c>OnBindablePropertyValueChanged</c>）。
/// 分开锁，将来若有人只修了一处、漏了另一处，测试仍然抓得到。
/// </para>
/// </summary>
[TestClass]
public class BindableObjectClearValueContractTests
{
    /// <summary>
    /// 创建器型默认值的取值。两个出口的断言共用这一个字面量来源 ——
    /// 免得"创建器算出来的"与"测试期望的"各写一份，改一处漏一处。
    /// </summary>
    const string CreatedDefault = "由创建器算出的默认值";

    /// <summary>
    /// 默认值由创建器按实例算出来的探针。
    ///
    /// <para>
    /// 继承 <see cref="BindableObject"/> 而不是 <see cref="MxObject"/>：本文件测的是依赖属性层
    /// 的默认值解析，与 Handler 装配无关；走 <c>MxObject</c> 反而要给
    /// <see cref="MxuiApplication.SharedApplication"/> 装配夹具，多一层无关变量。
    /// </para>
    /// </summary>
    class Probe : BindableObject
    {
        public static readonly BindableProperty<Probe, string?> LabelProperty =
            BindableProperty<Probe, string?>.Create(
                nameof(Label),
                defaultValue: null,
                defaultValueCreator: _ => CreatedDefault,
                propertyChanged: (probe, oldValue, newValue) =>
                    probe.CallbackInvocations.Add((oldValue, newValue)));

        public static readonly BindableProperty<Probe, double> LayoutProperty =
            BindableProperty<Probe, double>.Create(
                "Layout",
                defaultValue: 0d,
                options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);

        public string? Label
        {
            get => GetValue(LabelProperty);
            set => SetValue(LabelProperty, value);
        }

        /// <summary>
        /// 记下 <c>propertyChanged</c> 回调收到的实参。
        ///
        /// <para>
        /// ⚠️ 只能在 <c>Create</c> 时登记，<b>不能</b>写 <c>LabelProperty.PropertyChanged += …</c>：
        /// <see cref="BindableProperty"/> 上那个成员是<b>只读属性</b>
        /// （把元数据里的委托暴露出来），不是事件 —— 编译器会报 CS0200。
        /// </para>
        /// </summary>
        public List<(object? Old, object? New)> CallbackInvocations { get; } = new();

        /// <summary>
        /// 记下 <c>OnBindablePropertyValueChanged</c> 收到的实参。
        /// <c>MxObject</c> 把它接到 <c>Handler.UpdateValue</c> 上，所以这条就是"下发到平台"那条路。
        /// </summary>
        public List<(object? Old, object? New)> Notifications { get; } = new();

        protected override void OnBindablePropertyValueChanged(
            BindableProperty property, object? oldValue, object? newValue)
            => Notifications.Add((oldValue, newValue));
    }

    [TestMethod]
    public void 未设值时读到的默认值来自创建器()
    {
        // 前置条件：确认"创建器型默认值"这条路本身是通的 —— 否则后面几条测试测的不是同一个场景。
        var probe = new Probe();

        Assert.AreEqual(CreatedDefault, probe.Label, "GetValue 必须走 DefaultValueCreator");
        Assert.AreEqual(ValueSource.Default, probe.GetValueSource(Probe.LabelProperty));
    }

    [TestMethod]
    public void 清值后属性读回创建器算出的默认值()
    {
        var probe = new Probe();
        probe.Label = "本地值";
        Assert.AreEqual("本地值", probe.Label);

        probe.ClearValue(Probe.LabelProperty);

        Assert.AreEqual(CreatedDefault, probe.Label);
        Assert.AreEqual(ValueSource.Default, probe.GetValueSource(Probe.LabelProperty),
            "清值必须把值来源退回 Default");
    }

    [TestMethod]
    public void 清值时上报给回调的新值必须是创建器算出的默认值()
    {
        // 回归护栏（2026-09-22）：原先这里上报的是 property.DefaultValue（创建器型默认值下为 null），
        // 与"清完之后 GetValue 读到什么"不一致。
        var probe = new Probe();
        probe.Label = "本地值";
        probe.CallbackInvocations.Clear();

        probe.ClearValue(Probe.LabelProperty);

        Assert.AreEqual(1, probe.CallbackInvocations.Count, "清值必须调恰好一次 propertyChanged");
        Assert.AreEqual(CreatedDefault, probe.CallbackInvocations[0].New,
            "★ 清值上报的新值必须与清完之后读到的默认值一致 —— " +
            "否则订阅方按 newValue 算'该刷成什么'会算错，而且不抛任何异常。");
        Assert.AreEqual("本地值", probe.CallbackInvocations[0].Old, "旧值应当是清掉的那个本地值");
    }

    [TestMethod]
    public void 清值下发到Handler的新值也必须是创建器算出的默认值()
    {
        // 与上一条是同一个变量，但出口不同（OnBindablePropertyValueChanged ⇒ Handler.UpdateValue）。
        var probe = new Probe();
        probe.Label = "本地值";
        probe.Notifications.Clear();

        probe.ClearValue(Probe.LabelProperty);

        Assert.AreEqual(1, probe.Notifications.Count, "清值必须下发恰好一次");
        Assert.AreEqual(CreatedDefault, probe.Notifications[0].New,
            "★ 下发到平台的新值同样必须是创建器算出的默认值。");
        Assert.AreEqual("本地值", probe.Notifications[0].Old, "旧值应当是清掉的那个本地值");
    }

    [TestMethod]
    public void 样式值低于本地值且清除本地值后重新显露()
    {
        var probe = new Probe();
        probe.SetStyleValue(Probe.LabelProperty, "样式一");
        Assert.AreEqual("样式一", probe.Label);
        Assert.AreEqual(ValueSource.Style, probe.GetValueSource(Probe.LabelProperty));

        probe.Label = "本地值";
        probe.SetStyleValue(Probe.LabelProperty, "样式二");
        Assert.AreEqual("本地值", probe.Label, "重算样式不能覆盖本地值");
        Assert.AreEqual(ValueSource.Local, probe.GetValueSource(Probe.LabelProperty));

        probe.ClearValue(Probe.LabelProperty);
        Assert.AreEqual("样式二", probe.Label, "清除本地值后应显露仍然保存的样式层");
        Assert.AreEqual(ValueSource.Style, probe.GetValueSource(Probe.LabelProperty));

        probe.ClearStyleValue(Probe.LabelProperty);
        Assert.AreEqual(CreatedDefault, probe.Label);
        Assert.AreEqual(ValueSource.Default, probe.GetValueSource(Probe.LabelProperty));
    }

    [TestMethod]
    public void 本地值即使等于样式值也必须建立更高优先级来源()
    {
        var probe = new Probe();
        probe.SetStyleValue(Probe.LabelProperty, "相同值");

        probe.Label = "相同值";
        Assert.AreEqual(ValueSource.Local, probe.GetValueSource(Probe.LabelProperty));

        probe.SetStyleValue(Probe.LabelProperty, "新样式");
        Assert.AreEqual("相同值", probe.Label, "后续样式变化不能穿透已建立的本地值来源");
    }

    [TestMethod]
    public void 多来源值按动画本地状态模板样式依次显露()
    {
        var probe = new Probe();
        var style = new object(); var template = new object();
        var trigger = new object(); var animation = new object();

        probe.SetValueFromProvider(Probe.LabelProperty, "样式", BindableValuePriority.Style, style);
        probe.SetValueFromProvider(Probe.LabelProperty, "模板", BindableValuePriority.Template, template);
        probe.SetValueFromProvider(Probe.LabelProperty, "状态", BindableValuePriority.StyleTrigger, trigger);
        Assert.AreEqual("状态", probe.Label);
        Assert.AreEqual(ValueSource.StyleTrigger, probe.GetValueSource(Probe.LabelProperty));

        probe.Label = "本地";
        probe.SetValueFromProvider(Probe.LabelProperty, "动画", BindableValuePriority.Animation, animation);
        Assert.AreEqual("动画", probe.Label);
        Assert.AreEqual(ValueSource.Animation, probe.GetValueSource(Probe.LabelProperty));

        probe.ClearValueFromProvider(Probe.LabelProperty, animation);
        Assert.AreEqual("本地", probe.Label);
        probe.ClearValue(Probe.LabelProperty);
        Assert.AreEqual("状态", probe.Label);
        probe.ClearValueFromProvider(Probe.LabelProperty, trigger);
        Assert.AreEqual("模板", probe.Label);
        probe.ClearValueFromProvider(Probe.LabelProperty, template);
        Assert.AreEqual("样式", probe.Label);
        probe.ClearValueFromProvider(Probe.LabelProperty, style);
        Assert.AreEqual(CreatedDefault, probe.Label);
    }

    [TestMethod]
    public void 同优先级由显式顺序决定且每个贡献者可独立撤销()
    {
        var probe = new Probe();
        var earlier = new object(); var later = new object();
        probe.SetValueFromProvider(Probe.LabelProperty, "先声明", BindableValuePriority.Style, earlier, order: 10);
        probe.SetValueFromProvider(Probe.LabelProperty, "后声明", BindableValuePriority.Style, later, order: 20);
        Assert.AreEqual("后声明", probe.Label);

        probe.SetValueFromProvider(Probe.LabelProperty, "先声明已更新", BindableValuePriority.Style, earlier, order: 10);
        Assert.AreEqual("后声明", probe.Label, "更新较早 Setter 不得把自己提升到较晚声明之后");
        probe.ClearValueFromProvider(Probe.LabelProperty, later);
        Assert.AreEqual("先声明已更新", probe.Label);
    }

    [TestMethod]
    public void 属性注册表沿所有者继承链查找且保留Aot安全元数据()
    {
        _ = Probe.LayoutProperty;
        var resolved = BindableProperty.FindRegistered(typeof(DerivedProbe), "Layout");

        Assert.AreSame(Probe.LayoutProperty, resolved);
        Assert.IsTrue((resolved!.Options & BindablePropertyOptions.AffectsMeasure) != 0);
        Assert.IsTrue((resolved.Options & BindablePropertyOptions.AffectsRender) != 0);
        Assert.IsNull(BindableProperty.FindRegistered(typeof(DerivedProbe), "Missing"));
    }

    private sealed class DerivedProbe : Probe { }
}
