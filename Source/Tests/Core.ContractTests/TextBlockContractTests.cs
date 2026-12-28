using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="TextBlock"/>（native 文本控件）的<b>框架侧契约</b>回归护栏。
///
/// <para>
/// 锁的命题有四条：
/// <list type="bullet">
/// <item><b>缺省值 = 不干预</b>：<see cref="IForeground.Foreground"/> 默认 <c>null</c>、
/// <see cref="ITextBlock.TextStyle"/> 默认平台字体 —— 与 <see cref="Button"/> 同一立场，
/// 不写平台属性就保留原生主题观感。</item>
/// <item><b>样式非空</b>：<see cref="ITextBlock.TextStyle"/> 置 <c>null</c> 必须抛
/// <see cref="ArgumentNullException"/> —— "无字体"不是合法请求。</item>
/// <item><b>属性通知</b>：文本/排版/前景变更必须走到 <c>UpdateValue</c>
/// （平台桥靠它把新值落成原生属性）。</item>
/// <item><b>测量请求对空文本按空串处理</b>：<see cref="TextLayoutRequest"/> 不收 null，
/// <see cref="ITextBlock.Text"/> 为 null 时必须由控件侧收敛成空串，而不是把 null 漏给测量服务。</item>
/// </list>
/// </para>
///
/// <para>
/// 测量时序与缓存键的语义在 <see cref="NaturalSizeContractTests"/>；
/// 前景闸门的完整语义在 <see cref="ForegroundGateContractTests"/> —— 本文件不重复。
/// </para>
/// </summary>
[TestClass]
public class TextBlockContractTests
{
    /// <summary>记录属性通知的假 Handler（与 ButtonContractTests 的同名类同职责）。</summary>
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

    sealed class FakeTextMeasurer : IMeasureCapability<TextLayoutRequest>
    {
        public TextLayoutRequest? LastRequest { get; private set; }
        public bool IsSupported => true;
        public Size Measure(TextLayoutRequest request)
        {
            LastRequest = request;
            return new Size(10d, 10d);
        }
    }

    sealed class MeasurerScope : IDisposable
    {
        public readonly FakeTextMeasurer Measurer = new();
        public MeasurerScope() => TestAppContext.InstallTextMeasurer(Measurer);
        public void Dispose() => TestAppContext.InstallTextMeasurer(null);
    }

    // —— 1. 缺省值 ——

    [TestMethod]
    public void 缺省值必须是_不干预_语义()
    {
        TestAppContext.EnsureInitialized();

        var text = new TextBlock();

        Assert.IsNull(text.Text, "缺省无文字。");
        Assert.IsNull(text.Foreground,
            "缺省 null = 不干预：框架不写平台文字色，保留主题前景色（与 Button 同一条）。");
        // FontDescriptor 是引用类型且刻意不实现值相等，逐字段比。
        Assert.IsNull(text.TextStyle.FontFamily, "缺省平台默认字体族（null = 平台默认）。");
        Assert.AreEqual(14d, text.TextStyle.FontSize, 1e-9, "缺省平台默认字号（FontDescriptor 的默认值）。");
        Assert.AreEqual(FontWeight.Normal, text.TextStyle.Weight);
        Assert.AreEqual(FontStyle.Normal, text.TextStyle.Style);
        Assert.AreEqual(TextLayoutWrapping.NoWrap, text.Wrapping);
        Assert.AreEqual(TextLayoutAlignment.Start, text.TextAlignment);
        Assert.AreEqual(TextLayoutTrimming.None, text.Trimming);
        Assert.AreEqual(TextLayoutDirection.Auto, text.Direction);
        Assert.IsNull(text.MaxLines);
        Assert.IsNull(text.LineHeight);
        Assert.IsNull(text.Language);
    }

    [TestMethod]
    public void TextStyle置null必须抛ArgumentNullException()
    {
        TestAppContext.EnsureInitialized();

        var text = new TextBlock();

        Assert.ThrowsExactly<ArgumentNullException>(() => text.TextStyle = null!,
            "'无字体'不是合法请求 —— '平台默认'用默认实例表达，null 必须当场炸出来。");
    }

    // —— 2. 属性通知 ——

    [TestMethod]
    public void 文本与排版属性变更必须通知handler()
    {
        TestAppContext.EnsureInitialized();

        var text = new TextBlock();
        var handler = new RecordingHandler();
        handler.SetVirtualView(text);
        text.Handler = handler;

        text.Text = "你好";
        text.Wrapping = TextLayoutWrapping.Wrap;
        text.Trimming = TextLayoutTrimming.WordEllipsis;

        CollectionAssert.Contains(handler.PropertyUpdates, "Text");
        CollectionAssert.Contains(handler.PropertyUpdates, "Wrapping");
        CollectionAssert.Contains(handler.PropertyUpdates, "Trimming");
    }

    [TestMethod]
    public void 前景变更必须通知handler()
    {
        TestAppContext.EnsureInitialized();

        var text = new TextBlock();
        var handler = new RecordingHandler();
        handler.SetVirtualView(text);
        text.Handler = handler;

        text.Foreground = Colors.Red;
        CollectionAssert.Contains(handler.PropertyUpdates, "Foreground",
            "前景虽然不改布局，但平台要靠这个通知把颜色落到原生控件上。");
    }

    // —— 3. 前景闸门对 TextBlock 生效 ——

    [TestMethod]
    public void TextBlock实现IForeground且共享同一份映射闸门()
    {
        TestAppContext.EnsureInitialized();

        var text = new TextBlock { Foreground = Colors.DodgerBlue };
        var handler = new ForegroundGateContractTests.CapableHandler();

        ForegroundMapping.Map(handler, text);

        Assert.AreEqual(1, handler.Received.Count);
        Assert.AreEqual(Colors.DodgerBlue, handler.Received[0],
            "ITextBlock 与 IButton 必须走同一个 ForegroundMapping.Map —— " +
            "闸门收成一份正是 IForeground 泛化的全部目的。");
    }

    // —— 4. 测量请求的文本收敛 ——

    [TestMethod]
    public void Text为null时测量请求必须收敛成空串()
    {
        using var scope = new MeasurerScope();

        var text = new TextBlock();
        text.Measure(200d, 100d);

        Assert.AreEqual(string.Empty, scope.Measurer.LastRequest!.Text,
            "TextLayoutRequest 不收 null —— null 必须由控件侧收敛，不能把 null 漏给测量服务。");
    }
}
