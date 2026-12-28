using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="Image"/>（native 图片控件）的<b>框架侧契约</b>回归护栏。
///
/// <para>
/// 锁的命题有四组：
/// <list type="bullet">
/// <item><b>缺省值</b>：Source null（不显示）、Stretch Uniform（等比放得下 ——
/// 与 ImageBrush 的 UniformToFill 默认刻意不同，见 IImage.Stretch 的注释）。</item>
/// <item><b>属性通知</b>：Source/Stretch 变更必须走到 <c>UpdateValue</c>。</item>
/// <item><b>自然尺寸</b>：Source 非空且服务可用 → 上报图片原始尺寸；
/// Source 为 null / 服务没注册 / 测量失败（Zero）→ 降级 0 不抛；
/// 显式尺寸优先且不发起测量；Source 变更产生新键重测（同一来源吃缓存）；
/// Stretch 变更<b>不</b>触发测量（不影响自然尺寸）。</item>
/// <item><b>不进全局上游</b>：Image 没有需要全局 mapper 的属性
///（背景等走 IView 既有通道）。</item>
/// </list>
/// </para>
///
/// <para>
/// 构造期注意：设属性会触发 InvalidateMeasure → 根视图立即 PerformLayout
///（"失效即算"）—— 需要"先构造后挂服务"顺序的测试都遵循
/// NaturalSizeContractTests/TextBoxContractTests 的同一处理。
/// </para>
/// </summary>
[TestClass]
public class ImageContractTests
{
    /// <summary>记录属性通知的假 Handler（Button/TextBlock/TextBox 契约测试的同名类同职责）。</summary>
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

    /// <summary>假图片测量服务：计数、可注入固定结果。</summary>
    sealed class FakeImageMeasurer : IMeasureCapability<ImageSource>
    {
        public Size Result { get; set; } = new Size(300d, 200d);
        public int CallCount { get; private set; }
        public ImageSource? LastSource { get; private set; }
        public bool IsSupported => true;

        public Size Measure(ImageSource source)
        {
            CallCount++;
            LastSource = source;
            return Result;
        }
    }

    sealed class MeasurerScope : IDisposable
    {
        public readonly FakeImageMeasurer Measurer;

        public MeasurerScope(FakeImageMeasurer measurer)
        {
            Measurer = measurer;
            TestAppContext.InstallImageMeasurer(Measurer);
        }

        public void Dispose() => TestAppContext.InstallImageMeasurer(null);
    }

    // —— 1. 缺省值 ——

    [TestMethod]
    public void 缺省值契约()
    {
        TestAppContext.EnsureInitialized();

        var image = new Image();

        Assert.IsNull(image.Source, "缺省不显示任何图片。");
        Assert.AreEqual(ImageStretch.Uniform, image.Stretch,
            "控件默认'等比放得下'——与 ImageBrush 的 UniformToFill 默认刻意不同" +
            "（背景填充要铺满，控件显示要不变形），见 IImage.Stretch 的注释。");
    }

    // —— 2. 属性通知 ——

    [TestMethod]
    public void Source与Stretch变更必须通知handler()
    {
        TestAppContext.EnsureInitialized();

        var image = new Image();
        var handler = new RecordingHandler();
        handler.SetVirtualView(image);
        image.Handler = handler;

        image.Source = ImageSource.FromBytes(new byte[] { 1, 2, 3 });
        image.Stretch = ImageStretch.Fill;

        CollectionAssert.Contains(handler.PropertyUpdates, "Source");
        CollectionAssert.Contains(handler.PropertyUpdates, "Stretch");
    }

    // —— 3. 自然尺寸 ——

    [TestMethod]
    public void 未设尺寸时上报图片原始尺寸()
    {
        // 先构造后挂服务（构造期失效会触发测量 —— 类注释的顺序注意）。
        var image = new Image { Source = ImageSource.FromBytes(new byte[] { 1, 2, 3 }) };

        var measurer = new FakeImageMeasurer { Result = new Size(300d, 200d) };
        using var _ = new MeasurerScope(measurer);

        image.Measure(400d, 400d);

        Assert.AreEqual(300d, image.DesiredSize.Width, 1e-9);
        Assert.AreEqual(200d, image.DesiredSize.Height, 1e-9);
        Assert.AreEqual(1, measurer.CallCount);
        Assert.IsNotNull(measurer.LastSource, "测量请求必须带着 Source（它是缓存键）。");
    }

    [TestMethod]
    public void 同一Source只测量一次_换图后重测()
    {
        var image = new Image { Source = ImageSource.FromBytes(new byte[] { 1 }) };

        var measurer = new FakeImageMeasurer();
        using var _ = new MeasurerScope(measurer);

        image.Measure(400d, 400d);
        image.Measure(400d, 400d);
        Assert.AreEqual(1, measurer.CallCount, "Source 没变（键相等）就必须吃缓存。");

        image.Source = ImageSource.FromBytes(new byte[] { 2 });
        image.Measure(400d, 400d);
        Assert.AreEqual(2, measurer.CallCount, "换了图产生新键，必须重测。");
    }

    [TestMethod]
    public void ClearingImageDropsThePreviousMeasurementKey()
    {
        var source = ImageSource.FromBytes([1]);
        var image = new Image { Source = source };
        var measurer = new FakeImageMeasurer();
        using var scope = new MeasurerScope(measurer);
        image.Measure(400d, 400d);
        image.Source = null;
        image.Source = source;
        image.Measure(400d, 400d);
        Assert.AreEqual(2, measurer.CallCount);
    }

    [TestMethod]
    public void Source为null时降级为0且不发起测量()
    {
        var image = new Image();

        var measurer = new FakeImageMeasurer();
        using var _ = new MeasurerScope(measurer);

        image.Measure(200d, 200d);

        Assert.AreEqual(0d, image.DesiredSize.Width, 1e-9, "没图就没有自然尺寸。");
        Assert.AreEqual(0d, image.DesiredSize.Height, 1e-9);
        Assert.AreEqual(0, measurer.CallCount);
    }

    [TestMethod]
    public void 没注册测量服务时缺省尺寸仍按0处理()
    {
        TestAppContext.EnsureInitialized();
        Assert.IsFalse(MxuiApplication.SharedApplication.Capabilities.Get<IMeasureCapability<ImageSource>>().IsSupported,
            "测量服务是进程级状态，前一个测试的 MeasurerScope 必须 Dispose 摘干净。");

        var image = new Image { Source = ImageSource.FromBytes(new byte[] { 1 }) };
        image.Measure(200d, 200d);

        Assert.AreEqual(0d, image.DesiredSize.Width, 1e-9, "降级语义与 TextBlock/TextBox 同一条。");
        Assert.AreEqual(0d, image.DesiredSize.Height, 1e-9);
    }

    [TestMethod]
    public void 测量失败返回Zero时降级为0且不抛()
    {
        var image = new Image { Source = ImageSource.FromBytes(new byte[] { 1 }) };

        var measurer = new FakeImageMeasurer { Result = Size.Zero };
        using var _ = new MeasurerScope(measurer);

        // 解码失败（文件不存在/格式不支持）—— 不抛、按 0 处理。
        image.Measure(200d, 200d);

        Assert.AreEqual(0d, image.DesiredSize.Width, 1e-9);
        Assert.AreEqual(0d, image.DesiredSize.Height, 1e-9);
    }

    [TestMethod]
    public void 显式尺寸优先于自然尺寸且不发起测量()
    {
        var image = new Image
        {
            Source = ImageSource.FromBytes(new byte[] { 1 }),
            Width = 120d,
            Height = 80d,
        };

        var measurer = new FakeImageMeasurer();
        using var _ = new MeasurerScope(measurer);

        image.Measure(400d, 400d);

        Assert.AreEqual(120d, image.DesiredSize.Width, 1e-9);
        Assert.AreEqual(80d, image.DesiredSize.Height, 1e-9);
        Assert.AreEqual(0, measurer.CallCount, "显式尺寸都在时不需要平台测量。");
    }

    [TestMethod]
    public void Stretch变更不触发重测()
    {
        var image = new Image { Source = ImageSource.FromBytes(new byte[] { 1 }) };

        var measurer = new FakeImageMeasurer();
        using var _ = new MeasurerScope(measurer);

        image.Measure(400d, 400d);
        image.Stretch = ImageStretch.Fill;
        image.Measure(400d, 400d);

        Assert.AreEqual(1, measurer.CallCount,
            "自然尺寸 = 原始比例，与缩放语义无关 —— Stretch 不该产生新测量键。");
    }

    // —— 4. 下限仍然赢（与 MinMaxSizeContractTests 呼应） ——

    [TestMethod]
    public void 下限仍然赢过自然尺寸()
    {
        var image = new Image
        {
            Source = ImageSource.FromBytes(new byte[] { 1 }),
            MinWidth = 500d,
            MinHeight = 400d,
        };

        var measurer = new FakeImageMeasurer { Result = new Size(300d, 200d) };
        using var _ = new MeasurerScope(measurer);

        image.Measure(400d, 400d);

        Assert.AreEqual(500d, image.DesiredSize.Width, 1e-9,
            "下限的意义正是'上报得比内容还大'（NaturalSizeContractTests 同一条）。");
        Assert.AreEqual(400d, image.DesiredSize.Height, 1e-9);
    }

    // —— 5. 旧来源随变更释放 ——

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void 更换来源后不再持有旧图片(bool fixedSize)
    {
        var measurer = new FakeImageMeasurer();
        using var _ = new MeasurerScope(measurer);
        var image = new Image();
        var old = MeasureTemporarySource(image);
        if (fixedSize) { image.Width = 20d; image.Height = 20d; }
        image.Source = fixedSize ? ImageSource.FromBytes(new byte[] { 2 }) : null;
        image.Measure(400d, 400d);
        // 假测量服务会记下最近的来源，不属于被测对象。
        measurer.Measure(ImageSource.FromBytes(new byte[] { 3 }));

        ImageBytesContractTests.Collect();

        Assert.IsFalse(old.IsAlive, "清空来源或改为固定尺寸后不会再测量，测量缓存不能继续持有旧图片。");
        GC.KeepAlive(image);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference MeasureTemporarySource(Image image)
    {
        var source = ImageSource.FromBytes(new byte[] { 1 });
        image.Source = source;
        image.Measure(400d, 400d);
        return new WeakReference(source);
    }
}
