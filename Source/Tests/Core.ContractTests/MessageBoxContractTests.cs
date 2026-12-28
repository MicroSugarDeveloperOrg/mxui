using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 消息框的 Core 契约：<c>IMessageBox</c> 的成员集合、默认值、
/// 三个枚举的取值集合、「三条出路」的返回值语义，以及静态糖的两条行为。
///
/// <para>
/// <b>这里测的不是平台行为</b>（本机跑不出八个平台的消息框）：
/// 本文件里所有 handler 都不碰任何原生对象。
/// 本文件能覆盖的是：契约的<b>形状</b>、默认值、Core 向外<b>发了什么通知</b>，
/// 以及"不支持的平台"这条分支确实返回中性值而不是抛。
/// </para>
///
/// <para>
/// <b>视觉与平台语义一概不覆盖</b>：例如"WinUI 上按 Esc 到底报 <c>None</c> 还是 <c>Cancel</c>"
/// 属于桥内行为，只有真机点一次才知道。
/// </para>
/// </summary>
[TestClass]
public class MessageBoxContractTests
{
    /// <summary>只记录"平台收到了哪些属性变更"，不实现呈现能力。</summary>
    sealed class NoopMessageBoxHandler : IViewHandler
    {
        public List<string> UpdatedProperties { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => UpdatedProperties.Add(property);
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }

    /// <summary>实现了 <see cref="IMessageBoxPresenter"/> 的 handler，用来走"平台支持"那一侧。</summary>
    sealed class RecordingPresenter : IViewHandler, IMessageBoxPresenter
    {
        public int ShowCount { get; private set; }
        public IVirtualView? LastOwner { get; private set; }
        public bool OwnerWasPassed { get; private set; }
        public MessageBoxResult? NextResult { get; set; }

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;

        public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
        {
            ShowCount++;
            OwnerWasPassed = true;
            LastOwner = owner;
            return Task.FromResult(NextResult);
        }
    }

    private static MessageBox CreateBox()
    {
        TestAppContext.EnsureInitialized();
        return new MessageBox();
    }

    private static (MessageBox Box, NoopMessageBoxHandler Handler) CreateRecordingBox()
    {
        TestAppContext.EnsureInitialized();
        var box = new MessageBox();
        var handler = new NoopMessageBoxHandler();
        handler.SetVirtualView(box);
        box.Handler = handler;
        return (box, handler);
    }

    // ============================================================
    // 一、契约的形状：成员集合被测试锁住
    // ============================================================

    /// <summary>
    /// 锁定 <see cref="IMessageBox"/> <b>自己声明</b>的成员集合。往契约上加成员是<b>破坏性变更</b>
    /// （八桥都要跟着补），所以让它先红一次，等于强制一次 review ——
    /// 与 <c>IFileDialog</c> / <c>ViewHandler.ViewMapper</c> 的键空间被锁住是同一个手法。
    ///
    /// <para>
    /// <c>Type.GetProperties</c> 在<b>接口</b>上只返回本接口声明的成员，
    /// <b>不含</b>继承自 <see cref="IVirtualView"/> 的 <c>Handler</c> / <c>Parent</c>。
    /// </para>
    /// </summary>
    [TestMethod]
    public void IMessageBox自己声明的成员集合必须被锁住()
    {
        var expected = new[]
        {
            nameof(IMessageBox.Title),
            nameof(IMessageBox.Message),
            nameof(IMessageBox.Detail),
            nameof(IMessageBox.Buttons),
            nameof(IMessageBox.OkText),
            nameof(IMessageBox.CancelText),
            nameof(IMessageBox.YesText),
            nameof(IMessageBox.NoText),
            nameof(IMessageBox.Icon),
            nameof(IMessageBox.DefaultResult),
        };

        var actual = typeof(IMessageBox)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            expected.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            actual,
            "IMessageBox 的成员集合变了。往契约加成员是破坏性变更（八桥都要补），" +
            "确认无误后再改这条测试的期望值。");
    }

    /// <summary>
    /// 锁定 <see cref="IMessageBoxPresenter"/> 的成员集合 —— 它只有一个方法，
    /// 且<b>刻意没有 <c>CancellationToken</c></b>（八平台都取消不了，见类型注释）。
    /// 这条测试就是那个决定的守卫。
    ///
    /// <para>
    /// 同时锁住<b>它不提供同步重载</b>：同步形态在 WinUI / GTK4 / iOS / Android 上
    /// 实现不了（原生只有回调或 <c>Task</c>），两种形态并存会诱使调用方选错那个。
    /// </para>
    /// </summary>
    [TestMethod]
    public void IMessageBoxPresenter只暴露一个无取消令牌的ShowAsync()
    {
        var methods = typeof(IMessageBoxPresenter)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance);

        Assert.AreEqual(1, methods.Length, "契约形态只允许有一个方法（且不许有同步重载）");

        var showAsync = methods[0];
        Assert.AreEqual(nameof(IMessageBoxPresenter.ShowAsync), showAsync.Name);
        Assert.AreEqual(typeof(Task<MessageBoxResult?>), showAsync.ReturnType);

        var parameters = showAsync.GetParameters();
        Assert.AreEqual(1, parameters.Length);
        Assert.AreEqual(typeof(IVirtualView), parameters[0].ParameterType);
        Assert.IsTrue(
            parameters[0].ParameterType.IsInterface,
            "owner 声明的必须是 IVirtualView（一个『代表平台宿主的虚拟视图』），不是某个具体宿主类型");
    }

    /// <summary>
    /// 锁定<b>定位</b>：消息框是"虚拟对象"档，<b>不是 <see cref="IView"/></b>。
    ///
    /// <para>
    /// 判据是"有没有内容 / 几何要布局"——消息框的文字与按钮全部由平台自己排，
    /// 框架侧没有内容、不参与 Measure / Arrange。
    /// 若哪天有人让它继承 <see cref="IView"/>，它会凭空得到一整批
    /// <b>没有任何平台会去读</b>的成员，而那种"设了、没报错、没效果"正是本框架明确拒绝的噪音。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 注意<b>不能</b>用"不进视觉树"当判据：<c>IPopup : IView</c> 同样不进视觉树。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 消息框必须是虚拟对象而不是视图()
    {
        Assert.IsTrue(typeof(IVirtualView).IsAssignableFrom(typeof(IMessageBox)));
        Assert.IsFalse(typeof(IView).IsAssignableFrom(typeof(IMessageBox)));
        Assert.IsFalse(typeof(IView).IsAssignableFrom(typeof(MessageBox)));
        Assert.IsTrue(typeof(IVirtualView).IsAssignableFrom(typeof(MessageBox)));
    }

    /// <summary>
    /// 锁定三个枚举的取值集合。<b>它们本身就是契约的一部分</b> ——
    /// 加一个值意味着八桥都要给出落地位或如实降级，所以同样让它先红一次。
    /// </summary>
    [TestMethod]
    public void 三个枚举的取值集合必须被锁住()
    {
        CollectionAssert.AreEqual(
            new[] { "Ok", "OkCancel", "YesNo", "YesNoCancel" },
            Enum.GetNames(typeof(MessageBoxButtons)),
            "MessageBoxButtons 变了。★ 注意按钮数上限：WinUI 与 Android 各只有三个按钮位，" +
            "四档已经是用满的边界，再加档位没有平台装得下。");

        CollectionAssert.AreEqual(
            new[] { "None", "Information", "Warning", "Error", "Question" },
            Enum.GetNames(typeof(MessageBoxIcon)),
            "MessageBoxIcon 变了。★ Question 是 2026-09-21 用户拍板保留的（原生只有 2/8）。");

        CollectionAssert.AreEqual(
            new[] { "None", "Ok", "Cancel", "Yes", "No" },
            Enum.GetNames(typeof(MessageBoxResult)),
            "MessageBoxResult 变了。它与 MessageBoxButtons 是对称的，改一边要同时想另一边。");
    }

    /// <summary>
    /// <see cref="MessageBoxResult.None"/> 必须是 <c>0</c>。
    ///
    /// <para>
    /// <b>为什么这条值得单独钉住</b>：<c>default(MessageBoxResult)</c> 就是它，
    /// 而 <see cref="IMessageBox.DefaultResult"/> 的默认值也是它 ——
    /// 两者若是不同的值，"没设过"与"设成 None"就会在桥里分叉成两种行为。
    /// 同时它是"用户没有做出选择"这一档，语义上就该是零值。
    /// </para>
    /// </summary>
    [TestMethod]
    public void None必须是零值()
    {
        var none = Enum.Parse<MessageBoxResult>("None");
        Assert.AreEqual(0, (int)none);
        Assert.AreEqual(default(MessageBoxResult), none);
    }

    // ============================================================
    // 二、默认值
    // ============================================================

    [TestMethod]
    public void 默认值必须与契约声明一致()
    {
        var box = CreateBox();

        Assert.IsNull(box.Title);
        Assert.IsNull(box.Message);
        Assert.IsNull(box.Detail);
        Assert.AreEqual(MessageBoxButtons.Ok, box.Buttons);

        // 文案属性的默认值必须是 null（= "不干预，用桥的兜底文案"）。
        // ⚠️ 不能是空串 —— 空串在 WinUI 上是"隐藏这个按钮"，
        //    默认值若是空串，不设文案的应用会得到一个没有按钮的对话框。
        Assert.IsNull(box.OkText);
        Assert.IsNull(box.CancelText);
        Assert.IsNull(box.YesText);
        Assert.IsNull(box.NoText);

        Assert.AreEqual(MessageBoxIcon.None, box.Icon);
        Assert.AreEqual(MessageBoxResult.None, box.DefaultResult);
    }

    [TestMethod]
    public void 配置属性变化必须通知平台()
    {
        var (box, handler) = CreateRecordingBox();

        box.Title = "未保存的更改";
        box.Message = "要保存吗？";
        box.Detail = "不保存将丢失更改。";
        box.Buttons = MessageBoxButtons.YesNoCancel;
        box.OkText = "确定";
        box.CancelText = "取消";
        box.YesText = "保存";
        box.NoText = "不保存";
        box.Icon = MessageBoxIcon.Warning;
        box.DefaultResult = MessageBoxResult.Yes;

        CollectionAssert.AreEqual(
            new[]
            {
                nameof(IMessageBox.Title),
                nameof(IMessageBox.Message),
                nameof(IMessageBox.Detail),
                nameof(IMessageBox.Buttons),
                nameof(IMessageBox.OkText),
                nameof(IMessageBox.CancelText),
                nameof(IMessageBox.YesText),
                nameof(IMessageBox.NoText),
                nameof(IMessageBox.Icon),
                nameof(IMessageBox.DefaultResult),
            },
            handler.UpdatedProperties);
    }

    /// <summary>
    /// 赋相同值不重复通知 —— 由 <c>BindableObject.SetValue</c> 的相等比较负责，
    /// 但消息框上有<b>十个</b>属性都依赖它，值得钉住。
    /// </summary>
    [TestMethod]
    public void 赋相同值不得重复通知平台()
    {
        var (box, handler) = CreateRecordingBox();

        box.Buttons = MessageBoxButtons.Ok;
        box.Icon = MessageBoxIcon.None;
        box.DefaultResult = MessageBoxResult.None;
        box.OkText = null;
        box.NoText = null;

        Assert.AreEqual(0, handler.UpdatedProperties.Count);
    }

    /// <summary>
    /// <b>★ 文案属性的相等比较必须按"值"而不是按"引用"。</b>
    ///
    /// <para>
    /// <b>为什么单独一条</b>：文案是字符串，而 <c>BindableProperty</c> 的相等短路
    /// 靠 <c>EqualityComparer&lt;T&gt;.Default</c> —— 对 <c>string</c> 它走
    /// <c>string.Equals</c>（值相等）。若哪天有人把它换成引用比较，
    /// <b>不会有任何东西报错</b>，只会让桥收到一堆无意义的重绘通知
    /// （文案每次都被重新赋一遍 → <c>MapButtons</c> 反复重写三个按钮槽）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>必须用两个不同实例的等值字符串</b>：C# 的字符串字面量会被<b>驻留</b>，
    /// 用两个字面量的话即使比较器是引用相等也照样通过 —— 那条测试就白写了。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 文案属性的相等比较必须按值而不是按引用()
    {
        var (box, handler) = CreateRecordingBox();

        var first = new string(new[] { '确', '定' });
        var second = new string(new[] { '确', '定' });
        Assert.AreNotSame(first, second, "前提：这两个字符串必须是不同实例，否则本条测试测不到值相等");

        box.OkText = first;
        box.OkText = second;

        Assert.AreEqual(
            1,
            handler.UpdatedProperties.Count,
            "第二次赋『等值但不同实例』的文案不得再通知平台 —— BindableProperty 必须用值相等。" +
            "改成引用相等不会报任何错，只会让桥收到一堆无意义的重绘通知。");
    }

    /// <summary>
    /// <b>四个文案属性必须与 <see cref="MessageBoxResult"/> 的四档按钮结果一一对称</b>：
    /// <c>Ok</c> / <c>Cancel</c> / <c>Yes</c> / <c>No</c> 各有一个 <c>&lt;X&gt;Text</c>，
    /// 而 <see cref="MessageBoxResult.None"/> <b>没有</b>
    /// （它是"没有按钮语义"，不是一个按钮，没有可改文案的地方）。
    ///
    /// <para>
    /// <b>为什么值得钉住</b>：这条对称是"文案 ↔ 按钮槽"映射的<b>唯一依据</b>。
    /// 少了任何一个，那个按钮在<b>六个平台</b>上就永远只能吃桥的兜底文案、应用改不了；
    /// 多出一个 <c>NoneText</c> 则是纯噪音 —— 它没有对应的按钮槽，
    /// 八个桥都会"如实忽略"，也就是又一个 0/8 被读取的契约成员
    /// （<c>IPopup.FlipOnOverflow</c> 那种黑洞）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 四个文案属性必须与按钮结果四档一一对称()
    {
        var textProperties = typeof(IMessageBox)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name.EndsWith("Text", StringComparison.Ordinal))
            .ToArray();

        // 按钮结果的四档 —— None 刻意不在其中。
        var expected = new[] { "Ok", "Cancel", "Yes", "No" }
            .Select(name => name + "Text")
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            expected,
            textProperties.Select(property => property.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray(),
            "文案属性必须与 MessageBoxResult 的四档按钮结果一一对称（None 没有文案，不该有 NoneText）。");

        foreach (var property in textProperties)
        {
            Assert.AreEqual(
                typeof(string),
                property.PropertyType,
                $"{property.Name} 的类型必须是 string?（可空引用类型在反射里仍是 string）");
            Assert.IsTrue(
                property.CanRead && property.CanWrite,
                $"{property.Name} 必须可读可写（它是配置面成员，与 ShowAsync 那种动作成员不同）");
        }
    }

    // ============================================================
    // 三、三条出路
    // ============================================================

    /// <summary>
    /// <b>不支持时必须返回 <c>null</c> 且不抛</b>：这是契约接口的硬约束。
    /// 同时 <see cref="MessageBox.IsSupported"/> 必须如实报 <c>false</c> ——
    /// 它就是把"平台不支持"与"这次起不来"分开的那个位。
    /// </summary>
    [TestMethod]
    public async Task 不支持呈现能力时必须返回null而不是抛()
    {
        var (box, _) = CreateRecordingBox();

        Assert.IsFalse(box.IsSupported, "handler 没实现 IMessageBoxPresenter，IsSupported 必须报 false");

        var result = await box.ShowAsync(null);

        Assert.IsNull(result, "不支持时必须是 null（『没拿到结果』），不是 None（那会被当成『用户关掉了』）");
    }

    /// <summary>
    /// 平台支持时，结果必须<b>原样透传</b>，且 owner 必须真的送到 handler 手里
    /// （owner 是显式参数，不能在中途丢掉）。
    /// </summary>
    [TestMethod]
    public async Task 支持呈现能力时结果必须原样透传()
    {
        TestAppContext.EnsureInitialized();
        var box = new MessageBox();
        var handler = new RecordingPresenter { NextResult = MessageBoxResult.Yes };
        handler.SetVirtualView(box);
        box.Handler = handler;

        Assert.IsTrue(box.IsSupported);

        var result = await box.ShowAsync(null);

        Assert.AreEqual(1, handler.ShowCount);
        Assert.IsTrue(handler.OwnerWasPassed, "owner 是显式参数，必须传下去（哪怕它是 null）");
        Assert.IsNull(handler.LastOwner);
        Assert.AreEqual(MessageBoxResult.Yes, result);
    }

    /// <summary>
    /// <c>None</c> 这一档必须能原样穿出来 —— 它是"对话框消失但没有按钮语义"，
    /// 与 <c>null</c>（没拿到结果）是两件事，不能在中途被合并。
    /// </summary>
    [TestMethod]
    public async Task 无按钮语义的关闭必须与没拿到结果区分开()
    {
        TestAppContext.EnsureInitialized();
        var box = new MessageBox();
        var handler = new RecordingPresenter { NextResult = MessageBoxResult.None };
        handler.SetVirtualView(box);
        box.Handler = handler;

        var result = await box.ShowAsync(null);

        Assert.IsTrue(result.HasValue);
        Assert.AreEqual(MessageBoxResult.None, result.Value);
    }

    // ============================================================
    // 四、静态糖
    // ============================================================

    /// <summary>
    /// 静态糖的签名被锁住：<b>只有一个重载</b>。
    ///
    /// <para>
    /// <b>为什么"只有一个"是要锁的事</b>：若再加一个
    /// <c>ShowAsync(string, string?, IVirtualView? = null)</c>，
    /// 那么 <c>ShowAsync("a", null)</c> 会在两个候选之间<b>歧义</b>（CS0121）——
    /// 第二个参数既可解释成本重载的 <c>owner</c>，也可解释成那个重载的标题。
    /// 这条测试就是防止那种重载被顺手加进来。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 静态糖只允许有一个重载()
    {
        var methods = typeof(MessageBox)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.Name == nameof(MessageBox.ShowAsync))
            .ToArray();

        Assert.AreEqual(1, methods.Length, "静态糖只允许一个重载（见注释里的 CS0121 歧义理由）");

        var parameters = methods[0].GetParameters();
        Assert.AreEqual(2, parameters.Length);
        Assert.AreEqual(typeof(string), parameters[0].ParameterType);
        Assert.AreEqual(typeof(IVirtualView), parameters[1].ParameterType);
        Assert.IsTrue(parameters[1].IsOptional, "owner 必须是可选参数（默认 null）");

        Assert.AreEqual(typeof(Task<MessageBoxResult?>), methods[0].ReturnType);
    }

    /// <summary>
    /// 静态糖在 <c>message</c> 为 <c>null</c> 时返回 <c>null</c>，<b>不抛</b> ——
    /// 与实例路径保持一致（<c>new MessageBox { Message = null }.ShowAsync(o)</c> 同样不可能抛，
    /// 因为属性 setter 必须同步、不做校验）。同一个输入在两条路径上不该有两种行为。
    /// </summary>
    [TestMethod]
    public async Task 静态糖在参数为null时必须返回null而不是抛()
    {
        TestAppContext.EnsureInitialized();

        var result = await MessageBox.ShowAsync(null!);

        Assert.IsNull(result);
    }

    /// <summary>
    /// <b>★ 静态糖必须在 <c>Task</c> 完成之后才释放那个临时对象。</b>
    ///
    /// <para>
    /// 这是它存在的<b>主要理由</b>：调用方自己写
    /// <c>using var box = ...; return box.ShowAsync(o);</c> 会在 <c>Task</c> 完成<b>之前</b>
    /// 就释放掉对象 —— 而那时原生对话框还开着。
    /// </para>
    ///
    /// <para>
    /// <b>怎么观测</b>：临时对象是静态糖内部建的，测试拿不到它；
    /// 但它的 handler 一定来自 <c>MxuiApplication.SharedApplication.ViewHandlerProvider</c>，
    /// 而应用上的那个容器是 <c>internal</c> 可换的（测试程序集有 <c>InternalsVisibleTo</c>），
    /// 所以这里<b>临时换上一个记账容器</b>，看 <c>DisconnectHandler</c> 有没有被调用。
    /// </para>
    /// </summary>
    [TestMethod]
    public async Task 静态糖必须在Task完成之后才释放临时对象()
    {
        var recording = new RecordingMessageBoxProvider();

        // 替身排在旧容器**之前**，所以 IMessageBox 一定落在它身上 ——
        // 旧容器（RecordingHandlerProvider）也认识 IMessageBox，排在前面会抢先命中，
        // 那正是这条测试以前"只能全量跑才绿"的原因。
        using var providers = TestAppContext.OverrideProvider(_ => recording);

        var result = await MessageBox.ShowAsync("保存成功");

        Assert.IsNull(result, "记账 handler 不实现呈现能力，应返回 null");
        Assert.AreEqual(1, recording.Handlers.Count, "静态糖应当只建一个临时对象");
        Assert.IsTrue(
            recording.Handlers[0].Disconnected,
            "静态糖必须在 Task 完成之后释放那个临时对象（否则调用方就得自己管释放）");
    }

    /// <summary>记账用的 Provider：给 <see cref="IMessageBox"/> 发一个会被记下来的 handler。</summary>
    sealed class RecordingMessageBoxProvider : ViewHandlerProviderBase
    {
        public List<RecordingHandler> Handlers { get; } = new();

        protected override IViewHandler? OnCreateViewHandler(Type type)
        {
            if (!typeof(IMessageBox).IsAssignableFrom(type)) return null;

            var handler = new RecordingHandler();
            Handlers.Add(handler);
            return handler;
        }
    }

    /// <summary>只记"有没有被断开"，不碰任何原生对象。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public bool Disconnected { get; private set; }
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() => Disconnected = true;
        public bool Invoke(string command, object? args = null) => true;
    }
}
