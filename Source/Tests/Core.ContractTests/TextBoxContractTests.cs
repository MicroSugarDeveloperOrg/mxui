using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="TextBox"/>（native 文本输入）的<b>框架侧契约</b>回归护栏。
///
/// <para>
/// 锁的命题有五组：
/// <list type="bullet">
/// <item><b>缺省值</b>：可聚焦（输入控件的天性）、MaxLength 0 = 不限、
/// Foreground null = 不干预、TextStyle 平台默认字体。</item>
/// <item><b>防回环三连</b>（本文件的核心，<see cref="ScrollViewerContractTests"/> 的
/// 「平台回灌的偏移不再下发回平台」同款命题）：
/// ① 程序化赋值正常下发；② <see cref="ITextBox.OnTextChanged"/> 回灌后
/// <c>UpdateValue</c> 零次、<see cref="ITextBox.TextChanged"/> 恰好一次；
/// ③ 回灌之后用户再程序化赋值，恢复正常下发。</item>
/// <item><b>null 容错</b>：<c>OnTextChanged(null)</c> 必须补参不抛。</item>
/// <item><b>事件内改 Text</b>：订阅方在 TextChanged 回调里赋值走"程序化"路径，
/// 正常下发（事件在闸门外触发的原因）。</item>
/// <item><b>自然尺寸</b>：高度 = 行高（"Mg" 量出）、宽度 = max(Text, Placeholder)，
/// 显式尺寸优先、无 measurer 降级（与 NaturalSizeContractTests 的护栏同源）。</item>
/// </list>
/// </para>
///
/// <para>
/// 桥侧值比较（程序化写入不上报）是 WinForms 桥的实现义务，Core 测试看不见 ——
/// 与 ForegroundGateContractTests 的"review 项而非测试项"同一分工。
/// </para>
/// </summary>
[TestClass]
public class TextBoxContractTests
{
    /// <summary>记录属性通知的假 Handler（Button/TextBlock 契约测试的同名类同职责）。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<string> PropertyUpdates { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }

    /// <summary>假测量服务：默认返回固定尺寸，记录请求（NaturalSizeContractTests 同款）。</summary>
    sealed class FakeTextMeasurer : IMeasureCapability<TextLayoutRequest>
    {
        public int CallCount { get; private set; }
        public Size Default { get; set; } = new Size(40d, 18d);
        public bool IsSupported => true;

        public Size Measure(TextLayoutRequest request)
        {
            CallCount++;
            return Default;
        }
    }

    sealed class MeasurerScope : IDisposable
    {
        public readonly FakeTextMeasurer Measurer;

        /// <summary>接受外部 measurer：测试需要"先构造控件、后挂服务"的顺序
        ///（构造期 InvalidateMeasure 会触发测量，见各测试内注释）。</summary>
        public MeasurerScope(FakeTextMeasurer measurer)
        {
            Measurer = measurer;
            TestAppContext.InstallTextMeasurer(Measurer);
        }

        public void Dispose() => TestAppContext.InstallTextMeasurer(null);
    }

    sealed class TextBoxFixture
    {
        public TextBox TextBox { get; }
        public RecordingHandler Handler { get; }

        public TextBoxFixture()
        {
            TestAppContext.EnsureInitialized();

            TextBox = new TextBox();
            Handler = new RecordingHandler();
            Handler.SetVirtualView(TextBox);
            TextBox.Handler = Handler;
        }
    }

    // —— 1. 缺省值 ——

    [TestMethod]
    public void 缺省值契约()
    {
        TestAppContext.EnsureInitialized();

        var textBox = new TextBox();

        Assert.IsTrue(textBox.Focusable,
            "文字输入是焦点控件：Tab 能走到、点击能聚焦（Button 构造器同一条）。");
        Assert.IsNull(textBox.Text);
        Assert.IsNull(textBox.Placeholder);
        Assert.IsFalse(textBox.IsReadOnly);
        Assert.IsFalse(textBox.IsPassword);
        Assert.AreEqual(0, textBox.MaxLength, "0 = 不限（WinForms/GTK/WinUI/Android 同语义）。");
        Assert.AreEqual(TextLayoutAlignment.Start, textBox.TextAlignment);
        Assert.IsNull(textBox.Foreground, "null = 不干预，保留平台主题前景色。");
        Assert.AreEqual(14d, textBox.TextStyle.FontSize, 1e-9, "FontDescriptor 的默认字号（平台默认字体）。");
    }

    // —— 2. 防回环三连 ——

    [TestMethod]
    public void 程序化赋值必须正常下发平台()
    {
        var f = new TextBoxFixture();

        f.TextBox.Text = "hello";

        CollectionAssert.Contains(f.Handler.PropertyUpdates, "Text",
            "用户程序化赋值是第 ① 条写路径：必须下发给平台。");
    }

    [TestMethod]
    public void 平台回灌的文本不再下发回平台且事件恰好一次()
    {
        var f = new TextBoxFixture();
        f.TextBox.Text = "old";
        f.Handler.PropertyUpdates.Clear();

        var fired = 0;
        f.TextBox.TextChanged += (_, _) => fired++;

        // 平台侧输入了 "old world" —— 平台是权威，Core 原样接受。
        f.TextBox.OnTextChanged(new TextChangedEventArgs("old world"));

        Assert.AreEqual("old world", f.TextBox.Text, "回灌必须原样接受平台的最终值。");
        Assert.AreEqual(0, f.Handler.PropertyUpdates.Count,
            "回灌赋值不得再下发回平台 —— 否则 Core → 平台 → Core 成死循环" +
            "（ScrollViewer 的同名契约，ScrollViewerContractTests 有同款断言）。");
        Assert.AreEqual(1, fired, "回灌恰好触发一次 TextChanged。");
    }

    [TestMethod]
    public void 回灌之后用户再程序化赋值恢复正常下发()
    {
        var f = new TextBoxFixture();

        f.TextBox.OnTextChanged(new TextChangedEventArgs("from platform"));
        f.Handler.PropertyUpdates.Clear();

        f.TextBox.Text = "from code";

        CollectionAssert.Contains(f.Handler.PropertyUpdates, "Text",
            "闸门只作用于回灌那一趟 —— 退出后程序化赋值必须恢复正常下发。");
    }

    [TestMethod]
    public void OnTextChanged传null必须容错补参()
    {
        var f = new TextBoxFixture();
        f.TextBox.Text = "current";

        var received = new List<TextChangedEventArgs>();
        f.TextBox.TextChanged += (_, e) => received.Add(e!);

        // 早期无参调用点（第三方桥 / 程序化触发）会自然写出 null —— 绝不抛。
        f.TextBox.OnTextChanged(null);

        Assert.AreEqual(1, received.Count, "null 也要触发一次事件（补参，不是吞掉）。");
        Assert.AreEqual("current", received[0].Text,
            "补参用当前文本 —— 订阅方永远拿到非 null 且值完整的参数。");
    }

    [TestMethod]
    public void 事件订阅者在回调里改Text必须正常下发()
    {
        var f = new TextBoxFixture();

        f.TextBox.TextChanged += (_, _) => f.TextBox.Text = "changed in handler";
        f.Handler.PropertyUpdates.Clear();

        f.TextBox.OnTextChanged(new TextChangedEventArgs("from platform"));

        CollectionAssert.Contains(f.Handler.PropertyUpdates, "Text",
            "TextChanged 在闸门外触发 —— 订阅方的赋值走'程序化'路径，正常下发。" +
            "这是事件刻意不放在闸门内的原因。");
        Assert.AreEqual("changed in handler", f.TextBox.Text);
    }

    // —— 3. 属性通知 ——

    [TestMethod]
    public void 输入相关属性变更必须通知handler()
    {
        var f = new TextBoxFixture();

        f.TextBox.Placeholder = "请输入";
        f.TextBox.IsReadOnly = true;
        f.TextBox.IsPassword = true;
        f.TextBox.MaxLength = 10;
        f.TextBox.TextAlignment = TextLayoutAlignment.Center;
        f.TextBox.Foreground = Colors.Red;

        CollectionAssert.Contains(f.Handler.PropertyUpdates, "Placeholder");
        CollectionAssert.Contains(f.Handler.PropertyUpdates, "IsReadOnly");
        CollectionAssert.Contains(f.Handler.PropertyUpdates, "IsPassword");
        CollectionAssert.Contains(f.Handler.PropertyUpdates, "MaxLength");
        CollectionAssert.Contains(f.Handler.PropertyUpdates, "TextAlignment");
        CollectionAssert.Contains(f.Handler.PropertyUpdates, "Foreground");
    }

    [TestMethod]
    public void TextStyle置null必须抛ArgumentNullException()
    {
        TestAppContext.EnsureInitialized();

        var textBox = new TextBox();

        Assert.ThrowsExactly<ArgumentNullException>(() => textBox.TextStyle = null!,
            "'无字体'不是合法请求 —— '平台默认'用默认实例表达（TextBlock 同一条）。");
    }

    // —— 4. 自然尺寸 ——

    [TestMethod]
    public void 未设尺寸时高度为行高_宽度取Text与Placeholder较宽者()
    {
        var measurer = new FakeTextMeasurer { Default = new Size(40d, 18d) };
        // 刻意先构造后挂服务（构造期 InvalidateMeasure 会触发测量，
        // 与 NaturalSizeContractTests 的同一处理）。
        var textBox = new TextBox { Text = "ab", Placeholder = "占位提示文本较长" };
        using var _ = new MeasurerScope(measurer);


        textBox.Measure(400d, 200d);

        // 高度 = "Mg" 行高那一测（FakeTextMeasurer 恒回 18）；
        // 宽度 = max(Text 宽 40, Placeholder 宽 40) —— 两次宽度测量 + 一次行高测量。
        Assert.AreEqual(18d, textBox.DesiredSize.Height, 1e-9, "高度来自行高测量。");
        Assert.AreEqual(40d, textBox.DesiredSize.Width, 1e-9);
        Assert.IsTrue(measurer.CallCount >= 3,
            "行高 + Text 宽 + Placeholder 宽 = 至少三次测量请求。");
    }

    [TestMethod]
    public void 显式尺寸优先于自然尺寸()
    {
        var textBox = new TextBox { Width = 120d, Height = 30d };

        var measurer = new FakeTextMeasurer();
        using var _ = new MeasurerScope(measurer);

        textBox.Measure(400d, 200d);

        Assert.AreEqual(120d, textBox.DesiredSize.Width, 1e-9);
        Assert.AreEqual(30d, textBox.DesiredSize.Height, 1e-9);
        Assert.AreEqual(0, measurer.CallCount, "显式尺寸都在时不需要平台测量。");
    }

    [TestMethod]
    public void 没注册测量服务时缺省尺寸仍按0处理()
    {
        TestAppContext.EnsureInitialized();
        Assert.IsFalse(MxuiApplication.SharedApplication.Capabilities.Get<IMeasureCapability<TextLayoutRequest>>().IsSupported,
            "测量服务是进程级状态，前一个测试的 MeasurerScope 必须 Dispose 摘干净。");

        var textBox = new TextBox { Text = "你好" };
        textBox.Measure(200d, 200d);

        Assert.AreEqual(0d, textBox.DesiredSize.Width, 1e-9,
            "没注册测量服务 ⇒ 固有尺寸按 0（与 TextBlock 同一条降级）。");
        Assert.AreEqual(0d, textBox.DesiredSize.Height, 1e-9);
    }

    // —— 5. 映射键空间 ——

    [TestMethod]
    public void 前景的键_不进全局上游()
    {
        // 与 ForegroundGateContractTests 同一条设计记录：ITextBox 的键注册在各桥
        // 自己的 TextBoxMapper 上（桥内文件），不进全局 ViewMapper。
        Assert.IsNull(ViewHandler.ViewMapper.GetProperty(nameof(IForeground.Foreground)),
            "Foreground 的键必须在各桥控件 mapper 上，不进全局 ViewMapper。");
    }
}
