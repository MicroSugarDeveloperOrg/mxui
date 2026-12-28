using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AntDesignDeferredInputChromeTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FirstLayoutAfterLoadingPageArrangesChromeWithoutPointerInput(bool password)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var prototype = new DrawingTextBox();
        scene.Content = prototype;
        var template = prototype.Template;
        Assert.IsNotNull(template);

        using var loading = new DrawingTextBlock { Text = "Loading" };
        using var box = new DrawingTextBox { Width = 280, Text = "Example", IsPassword = password };
        scene.Content = loading;
        scene.OnLoaded();
        Layout(scene);

        using (DrawingStyles.BeginUpdate())
        {
            scene.Content = box;
            // Ensure the real Ant Design template is available during this layout,
            // even though the implicit theme cascade is still queued.
            box.Template = template;
            Assert.IsNotNull(box.TemplateNameScope);
            Layout(scene);
        }

        // Inspect the layout used for the first paint, before another layout pass.
        AssertChrome(box);
    }

    [TestMethod]
    [DataRow(false, InputSize.Medium, false, false, false, 32d)]
    [DataRow(true, InputSize.Medium, false, false, false, 100d)]
    [DataRow(false, InputSize.Large, false, false, false, 40d)]
    [DataRow(false, InputSize.Small, true, false, false, 24d)]
    [DataRow(false, InputSize.Medium, true, true, false, 32d)]
    [DataRow(false, InputSize.Medium, true, false, true, 32d)]
    public void DeferredFirstLayoutSettlesMetricsAndInputParts(
        bool multiline, InputSize size, bool affixes, bool disabled, bool rtl, double height)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var loading = new DrawingTextBlock { Text = "Loading" };
        using var page = new DrawingStack();
        using var box = new DrawingTextBox
        {
            Width = 280, Text = multiline ? "First line\nSecond line" : "Example",
            AcceptsReturn = multiline, IsEnabled = !disabled,
            FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight
        };
        InputAssist.SetSize(box, size);
        using var prefixContent = new DrawingBorder { Width = 24, Height = 12 };
        using var suffixContent = new DrawingBorder { Width = 16, Height = 12 };
        if (affixes)
        {
            InputAssist.SetPrefix(box, prefixContent);
            InputAssist.SetSuffix(box, suffixContent);
            InputAssist.SetAllowClear(box, true);
        }
        page.Children.Add(box);
        scene.Content = loading;
        scene.OnLoaded();
        Layout(scene);

        using (scene.EnterLayoutBatch())
        {
            scene.Content = page;
            Layout(scene);
        }
        Layout(scene);

        var chrome = AssertChrome(box);
        Assert.AreEqual(height, box.Height);
        Assert.AreEqual(height, box.LayoutRect.Height);
        if (disabled)
        {
            Assert.IsTrue(box.TryFindResource("antd.surface-disabled", out var disabledBrush));
            Assert.AreEqual(disabledBrush, chrome.Background);
        }
        if (affixes)
        {
            var names = box.TemplateNameScope!;
            var prefix = names.Get<DrawingContentPresenter>("PART_Prefix");
            var suffix = names.Get<DrawingContentPresenter>("PART_Suffix");
            var clear = names.Get<DrawingButton>("PART_ClearButton");
            Assert.IsGreaterThan(0d, prefix.LayoutRect.Width);
            Assert.IsGreaterThan(0d, suffix.LayoutRect.Width);
            Assert.AreEqual(rtl, prefix.LayoutRect.X > suffix.LayoutRect.X);
            Assert.AreEqual(!disabled, clear.IsVisible);
            if (!disabled) Assert.AreEqual(16d, clear.LayoutRect.Width);
        }
    }

    [TestMethod]
    public void ThemeSwitchAndRemountKeepChromeAndPasswordAction()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false, RequestedThemeVariant = ThemeVariant.Light };
        using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Width = 280, Text = "Example", IsPassword = true };
        scene.OnLoaded();
        scene.Content = box;
        Layout(scene);
        var light = AssertChrome(box).Background;
        using (scene.EnterLayoutBatch())
        {
            scene.Content = null;
            scene.RequestedThemeVariant = ThemeVariant.Dark;
            scene.Content = box;
            Layout(scene);
        }
        scene.UpdateLayout();
        var dark = AssertChrome(box).Background;
        Assert.AreNotEqual(light, dark);
        Assert.AreEqual("Example", box.Text);
        var reveal = box.TemplateNameScope!.Get<DrawingButton>("PART_RevealButton");
        Assert.IsTrue(reveal.IsVisible);
        Assert.AreEqual(16d, reveal.LayoutRect.Width);
    }

    [TestMethod]
    public void RefreshWithoutMetricChangesKeepsTemplateMeasureValid()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Width = 280, Text = "Example" };
        scene.OnLoaded();
        scene.Content = box;
        Layout(scene);
        scene.UpdateLayout();
        var layout = box.TemplateNameScope!.Get<AntDesignInputLayout>("PART_InputLayout");
        Assert.IsTrue(layout.IsMeasureValid);

        // A style-class notification reaches the appearance callback without changing any setters.
        var callbacks = 0;
        var thread = Environment.CurrentManagedThreadId;
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.ThreadId == thread && sample.Stage == "Styles.Batch.Callback" &&
                sample.Subject == nameof(DrawingStylePresentationUpdate)) callbacks++;
        });
        using (scene.EnterLayoutBatch()) box.StyleClasses.Add("unmatched-input-state");
        Assert.AreEqual(1, callbacks);
        Assert.IsTrue(layout.IsMeasureValid);
        AssertChrome(box);
    }

    [TestMethod]
    public void FirstPaintAfterLoadingUsesSettledImplicitInputGeometry()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var loading = new DrawingTextBlock { Text = "Loading" };
        using var page = new DrawingStack { Spacing = 6 };
        using var prefix = new DrawingBorder { Width = 24, Height = 12 };
        using var suffix = new DrawingBorder { Width = 16, Height = 12 };

        DrawingTextBox Add(string text = "Example")
        {
            var box = new DrawingTextBox { Width = 240, Text = text };
            page.Children.Add(box);
            return box;
        }

        var normal = Add();
        var password = Add(); password.IsPassword = true;
        var multiline = Add("First line\nSecond line"); multiline.AcceptsReturn = true;
        var large = Add(); InputAssist.SetSize(large, InputSize.Large);
        var small = Add(); InputAssist.SetSize(small, InputSize.Small);
        var affixes = Add(); InputAssist.SetPrefix(affixes, prefix); InputAssist.SetSuffix(affixes, suffix);
        var clearable = Add(); InputAssist.SetAllowClear(clearable, true);
        var disabled = Add(); disabled.IsEnabled = false;
        var rtl = Add(); rtl.FlowDirection = DrawingFlowDirection.RightToLeft;
        var expected = new[] { (normal, 32d), (password, 32d), (multiline, 100d), (large, 40d), (small, 24d),
            (affixes, 32d), (clearable, 32d), (disabled, 32d), (rtl, 32d) };

        var frame = TestSnapshots.Capture(640, 480, drawingContext =>
        {
            var surface = new InputFrameSurface(drawingContext);
            var renderer = scene.CreateRenderer();
            scene.Content = loading;
            scene.OnLoaded();
            renderer.Attach(surface);
            try
            {
                renderer.Resize(surface.Info);
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                using (scene.EnterLayoutBatch())
                {
                    scene.Content = page;
                    Layout(scene);
                }
                renderer.Render(new(2, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16)));

                // Snapshot and inspect the first submitted frame, without another layout or paint.
                Assert.AreEqual(2, surface.Frames);
                var deviations = new List<string>();
                for (var i = 0; i < expected.Length; i++)
                {
                    var (box, height) = expected[i];
                    AssertChrome(box);
                    if (box.LayoutRect.Height != height)
                        deviations.Add($"row {i}: height {box.LayoutRect.Height}, expected {height}");
                }
                CheckPart(password, "PART_RevealButton", 16);
                CheckPart(clearable, "PART_ClearButton", 16);
                CheckPart(affixes, "PART_Prefix", 24);
                CheckPart(affixes, "PART_Suffix", 16);
                Assert.AreEqual(0, deviations.Count, string.Join(Environment.NewLine, deviations));

                void CheckPart(DrawingTextBox box, string name, double width)
                {
                    var part = box.TemplateNameScope!.Get<DrawingElement>(name);
                    if (!part.IsVisible || part.LayoutRect.Width != width)
                        deviations.Add($"{name}: visible={part.IsVisible}, width {part.LayoutRect.Width}, expected {width}");
                }
            }
            finally { renderer.Detach(); }
        });
        Assert.AreEqual(640, frame.PixelWidth);
    }

    private sealed class InputFrameSurface(IDrawingContext context) : IRenderSurface, IDrawingSurfaceFeature
    {
        internal int Frames { get; private set; }
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(640, 480), 640, 480, 1, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Frame(this, context);

        private sealed class Frame(InputFrameSurface surface, IDrawingContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() => surface.Frames++;
        }
    }

    private static void Layout(DrawingScene scene)
    {
        scene.Measure(640, 480);
        scene.Arrange(new Rect(0, 0, 640, 480));
    }

    private static AntDesignInteractionBorder AssertChrome(DrawingTextBox box)
    {
        var chrome = box.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_FocusHalo");
        var expected = new Rect(0, 0, box.LayoutRect.Width, box.LayoutRect.Height);
        Console.WriteLine($"password={box.IsPassword}, input={box.LayoutRect}, halo={chrome.LayoutRect}, background={chrome.Background}, border={chrome.BorderBrush}");
        Assert.IsGreaterThan(0d, expected.Width);
        Assert.IsGreaterThan(0d, expected.Height);
        Assert.AreEqual(expected, chrome.LayoutRect);
        Assert.IsNotNull(chrome.Background);
        Assert.IsNotNull(chrome.BorderBrush);
        Assert.AreEqual(box.Background, chrome.Background);
        Assert.AreEqual(box.BorderBrush, chrome.BorderBrush);
        return chrome;
    }
}
