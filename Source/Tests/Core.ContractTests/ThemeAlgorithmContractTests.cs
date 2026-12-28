using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ThemeAlgorithmContractTests
{
    private static readonly ThemeTokenKey<int> Number = new("test.number");
    private sealed class NumberAlgorithm : IThemeAlgorithm<int>
    {
        public bool FailDark { get; set; }
        public ThemeTokenSnapshot Generate(int seed, ThemeAlgorithmContext context)
        {
            if (FailDark && context.Variant.Equals(ThemeVariant.Dark)) throw new FormatException("Bad dark variant.");
            return new ThemeTokenBuilder().Set(Number, seed + (context.Variant.Equals(ThemeVariant.Dark) ? 100 : 0)).Build();
        }
    }
    private sealed class NumberMapper : IThemeResourceMapper
    {
        public DrawingResourceDictionary? Retained { get; private set; }
        public DrawingResourceDictionary Map(ThemeTokenSnapshot tokens, ThemeVariant variant)
            => Retained = new() { [Number.Name] = tokens.Get(Number) };
    }
    private sealed class IncrementAlgorithm : IThemeAlgorithm<int>
    {
        public ThemeTokenSnapshot Generate(int seed, ThemeAlgorithmContext context)
            => new ThemeTokenBuilder().Set(Number, context.Input.Get(Number) + 1).Build();
    }
    private sealed class BrandOverrideAlgorithm : IThemeAlgorithm<AntDesignSeed>
    {
        public ThemeTokenSnapshot Generate(AntDesignSeed seed, ThemeAlgorithmContext context)
        {
            Assert.IsTrue(context.Input.TryGet(AntDesignTokens.Primary, out _));
            return new ThemeTokenBuilder().Set(AntDesignTokens.Primary, Colors.Gold).Build();
        }
    }

    [TestMethod]
    public void TypedSnapshotsCopyBuildersAndRejectConflictingTypes()
    {
        var builder = new ThemeTokenBuilder().Set(Number, 10); var snapshot = builder.Build();
        builder.Set(Number, 20);
        Assert.AreEqual(10, snapshot.Get(new ThemeTokenKey<int>(Number.Name)));
        Assert.ThrowsExactly<ArgumentException>(() => builder.Set(new ThemeTokenKey<string>(Number.Name), "wrong"));
        Assert.ThrowsExactly<ArgumentException>(() => snapshot.Get(new ThemeTokenKey<string>(Number.Name)));
        Assert.ThrowsExactly<KeyNotFoundException>(() => snapshot.Get(new ThemeTokenKey<int>("missing")));
    }

    [TestMethod]
    public void PipelineCopiesAlgorithmListAndPassesImmutablePreviousTokens()
    {
        IThemeAlgorithm<int>[] stages = [new NumberAlgorithm(), new IncrementAlgorithm()];
        var pipeline = new ThemeAlgorithmPipeline<int>(stages); stages[0] = new IncrementAlgorithm();
        Assert.AreEqual(11, pipeline.Generate(10, new(ThemeVariant.Light)).Get(Number));
        Assert.AreEqual(111, pipeline.Generate(10, new(new ThemeVariant("dark"))).Get(Number));
    }

    [TestMethod]
    [DataRow("#1890ff", false, "#e6f7ff,#bae7ff,#91d5ff,#69c0ff,#40a9ff,#1890ff,#096dd9,#0050b3,#003a8c,#002766")]
    [DataRow("#1890ff", true, "#111d2c,#112a45,#15395b,#164c7e,#1765ad,#177ddc,#3c9ae8,#65b7f3,#8dcff8,#b7e3fa")]
    [DataRow("#1677ff", false, "#e6f4ff,#bae0ff,#91caff,#69b1ff,#4096ff,#1677ff,#0958d9,#003eb3,#002c8c,#001d66")]
    [DataRow("#52c41a", false, "#f6ffed,#d9f7be,#b7eb8f,#95de64,#73d13d,#52c41a,#389e0d,#237804,#135200,#092b00")]
    [DataRow("#808080", false, "#bfbfbf,#b3b3b3,#a6a6a6,#999999,#8c8c8c,#808080,#595959,#333333,#0d0d0d,#000000")]
    public void AntPalettesMatchUpstreamVectorsAndGrayRounding(string seed, bool dark, string expected)
    {
        var actual = AntDesignThemeAlgorithm.GeneratePalette(Color.FromHtml(seed), dark);
        CollectionAssert.AreEqual(expected.Split(',').Select(Color.FromHtml).ToArray(), actual.Select(c => c.Color).ToArray());
    }

    [TestMethod]
    public void AntDarkMappingUsesVisualHoverActiveAndIndependentStatusSeeds()
    {
        var algorithm = new AntDesignThemeAlgorithm(); var seed = AntDesignSeed.Default;
        var dark = algorithm.Generate(seed, new(new ThemeVariant("dark")));
        Assert.AreEqual(Color.FromHtml("#1668dc"), dark.Get(AntDesignTokens.Primary));
        Assert.AreEqual(Color.FromHtml("#3c89e8"), dark.Get(AntDesignTokens.PrimaryHover));
        Assert.AreEqual(Color.FromHtml("#1554ad"), dark.Get(AntDesignTokens.PrimaryActive));
        var changed = algorithm.Generate(seed.WithPrimary(Color.FromHtml("#722ed1")), new(ThemeVariant.Dark));
        Assert.AreEqual(dark.Get(AntDesignTokens.Success), changed.Get(AntDesignTokens.Success));
        Assert.AreEqual(dark.Get(AntDesignTokens.Error), changed.Get(AntDesignTokens.Error));
        Assert.AreEqual(AntDesignTokens.All.Count + AntDesignTokens.AllMetrics.Count, changed.Count);
        Assert.ThrowsExactly<ArgumentException>(() => new AntDesignSeed(Color.FromArgb(128, 0, 0, 255)));
        Assert.ThrowsExactly<ArgumentException>(() => algorithm.Generate(seed, new(new ThemeVariant("unknown"))));
        Assert.AreNotEqual(AntDesignThemeAlgorithm.GeneratePalette(seed.Primary, true)[5].Color,
            AntDesignThemeAlgorithm.GeneratePalette(seed.Primary, true, Colors.Black)[5].Color);
    }

    [TestMethod]
    public void AntAcceptsExplicitPipelineWithFinalTokenOverrideWithoutRecomputingStatusColors()
    {
        var theme = new AntDesignTheme(AntDesignSeed.Default,
            new ThemeAlgorithmPipeline<AntDesignSeed>(new AntDesignThemeAlgorithm(), new BrandOverrideAlgorithm()));
        theme.Seed = theme.Seed.WithPrimary(Color.FromHtml("#722ed1"));
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Assert.AreEqual(Colors.Gold, theme.Snapshot.Variants[variant].Get(AntDesignTokens.Primary));
            Assert.AreNotEqual(Colors.Gold, theme.Snapshot.Variants[variant].Get(AntDesignTokens.PrimaryHover));
        }
    }

    [TestMethod]
    public void VariantFallbackUsesValueEqualityAndPreservesExplicitResources()
    {
        var publisher = new DrawingThemeResourcePublisher<int>(1, new NumberAlgorithm(), new NumberMapper(),
            variants: new[] { new ThemeVariant("light"), new ThemeVariant("dark") });
        Assert.IsTrue(publisher.Resources.TryFindResource(Number.Name, out var fallback)); Assert.AreEqual(1, fallback);
        publisher.Resources["explicit"] = "keep"; publisher.Update(2);
        Assert.IsTrue(publisher.Resources.TryFindResource(Number.Name, out fallback)); Assert.AreEqual(2, fallback);
        Assert.AreEqual("keep", Lookup(publisher.Resources, "explicit", "dark"));
    }

    [TestMethod]
    public void PublisherEmitsOneCompleteSnapshotPreservingUserAndVariantOverrides()
    {
        var mapper = new NumberMapper();
        var publisher = new DrawingThemeResourcePublisher<int>(1, new NumberAlgorithm(), mapper);
        var resources = publisher.Resources; var notifications = 0;
        publisher.Overrides["custom"] = "keep";
        publisher.Overrides.ThemeDictionaries.Add("dark", new() { [Number.Name] = 999 });
        resources.Changed += (_, _) =>
        {
            notifications++;
            Assert.AreEqual(2, Lookup(resources, Number.Name, "light"));
            Assert.AreEqual(999, Lookup(resources, Number.Name, "dark"));
            Assert.AreEqual(102, publisher.Current.Variants[ThemeVariant.Dark].Get(Number));
        };
        publisher.Update(2);
        Assert.AreSame(resources, publisher.Resources); Assert.AreEqual(1, notifications);
        Assert.AreEqual("keep", Lookup(resources, "custom", "light"));
        mapper.Retained![Number.Name] = -10; // Published dictionary structure is isolated from mapper mutation.
        Assert.AreEqual(1, notifications);
        Assert.AreEqual(999, Lookup(resources, Number.Name, "dark"));
    }

    [TestMethod]
    public void GenerationFailureKeepsBothPreviousVariantsAndSnapshot()
    {
        var algorithm = new NumberAlgorithm(); var publisher = new DrawingThemeResourcePublisher<int>(1, algorithm, new NumberMapper());
        var previous = publisher.Current; var changed = 0; publisher.Resources.Changed += (_, _) => changed++;
        algorithm.FailDark = true;
        Assert.ThrowsExactly<FormatException>(() => publisher.Update(2));
        Assert.AreSame(previous, publisher.Current); Assert.AreEqual(1L, publisher.Generation); Assert.AreEqual(1, publisher.Seed);
        Assert.AreEqual(1, Lookup(publisher.Resources, Number.Name, "light"));
        Assert.AreEqual(101, Lookup(publisher.Resources, Number.Name, "dark")); Assert.AreEqual(0, changed);
    }

    [TestMethod]
    public void ReentrantRequestsPublishAfterCurrentNotificationAndLatestWins()
    {
        var publisher = new DrawingThemeResourcePublisher<int>(1, new NumberAlgorithm(), new NumberMapper());
        var observations = new List<int>();
        publisher.Resources.Changed += (_, _) =>
        {
            observations.Add(publisher.Seed);
            if (publisher.Seed != 2) return;
            publisher.Update(3); publisher.Update(4);
            Assert.AreEqual(2, Lookup(publisher.Resources, Number.Name, "light"));
        };
        publisher.Update(2);
        CollectionAssert.AreEqual(new[] { 2, 4 }, observations);
        Assert.AreEqual(4, publisher.Seed); Assert.AreEqual(104, Lookup(publisher.Resources, Number.Name, "dark"));
    }

    [TestMethod]
    public void NotificationFailureIsPostCommitAndDoesNotPreventOtherListenersOrNextUpdate()
    {
        var publisher = new DrawingThemeResourcePublisher<int>(1, new NumberAlgorithm(), new NumberMapper()); var last = 0;
        EventHandler<DrawingResourceChangedEventArgs> bad = (_, _) => throw new FormatException("Subscriber failed.");
        publisher.Resources.Changed += bad; publisher.Resources.Changed += (_, _) => last = publisher.Seed;
        Assert.ThrowsExactly<FormatException>(() => publisher.Update(2));
        Assert.AreEqual(2, last); Assert.AreEqual(102, Lookup(publisher.Resources, Number.Name, "dark"));
        publisher.Resources.Changed -= bad; publisher.Update(3); Assert.AreEqual(3, last);
    }

    [TestMethod]
    public void PublicationRejectsAnotherThreadWithoutChangingResources()
    {
        var publisher = new DrawingThemeResourcePublisher<int>(1, new NumberAlgorithm(), new NumberMapper());
        Exception? error = null;
        var thread = new Thread(() => { try { publisher.Update(2); } catch (Exception e) { error = e; } });
        thread.Start(); thread.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(error); Assert.AreEqual(1, publisher.Seed);
    }

    [TestMethod]
    public void AntLiveThemeKeepsTemplatesTextSelectionAndLocalOverrides()
    {
        using var scene = new DrawingScene(null);
        var theme = new AntDesignTheme(); using var lease = theme.Attach(scene);
        var button = new DrawingButton { Content = "Brand" }; button.StyleClasses.Add("primary");
        var box = new DrawingTextBox { Text = "preserved" };
        scene.Children.Add(button); scene.Children.Add(box); box.SelectText(1, 4);
        var buttonRoot = button.TemplateRoot; var editorRoot = box.TemplateRoot; var selection = box.Selection;
        theme.Overrides["antd.primary"] = Brushes.Red;
        theme.Seed = theme.Seed.WithPrimary(Color.FromHtml("#722ed1"));
        Assert.AreSame(buttonRoot, button.TemplateRoot); Assert.AreSame(editorRoot, box.TemplateRoot);
        Assert.AreEqual("preserved", box.Text); Assert.AreEqual(selection, box.Selection);
        Assert.AreEqual(Brushes.Red, Lookup(theme.Resources, "antd.primary", "light"));
        theme.Overrides.Remove("antd.primary");
        Assert.AreEqual(Color.FromHtml("#722ed1"), ((SolidColorBrush)Lookup(theme.Resources, "antd.primary", "light")!).Color);
        button.Background = Brushes.Green; scene.RequestedThemeVariant = ThemeVariant.Dark;
        theme.Seed = theme.Seed.WithPrimary(Color.FromHtml("#fa8c16")); Assert.AreEqual(Brushes.Green, button.Background);
        theme.Resources["antd.primary"] = Brushes.Gold;
        Assert.AreEqual(Brushes.Gold, Lookup(theme.Resources, "antd.primary", "dark"));
    }

    [TestMethod]
    public void SharedAndSeparateInstallationsHaveExplicitScopeAndDetachCleanly()
    {
        using var first = new DrawingScene(null); using var second = new DrawingScene(null);
        var theme = new AntDesignTheme(); var lease = theme.Attach(first); using var otherLease = theme.Attach(second);
        theme.Seed = new(Color.FromHtml("#722ed1"));
        Assert.AreEqual(Lookup(first.Resources, "antd.primary", "light"), Lookup(second.Resources, "antd.primary", "light"));
        lease.Dispose(); Assert.IsFalse(first.Resources.TryFindResource("antd.primary", out _));
        var independent = new AntDesignTheme(); Assert.AreEqual(Color.FromHtml("#1677ff"), independent.Seed.Primary);
    }

    [TestMethod]
    public void ThirdPartySampleUsesSameContractsAndPreservesItsOwnUserOverrides()
    {
        using var sample = new RenderSampleAlgorithmThemes();
        sample.StudioTheme.Overrides["studio.brand"] = Brushes.Gold;
        var template = ((DrawingButton)sample.AntPreview.Children[0]).TemplateRoot;
        sample.SetPrimary(Color.FromHtml("#fa8c16"));
        Assert.AreEqual(Brushes.Gold, Lookup(sample.StudioTheme.Resources, "studio.brand", "dark"));
        Assert.AreSame(template, ((DrawingButton)sample.AntPreview.Children[0]).TemplateRoot);
        Assert.IsFalse(sample.StudioTheme.Resources.TryFindResource("antd.primary", out _));
        Assert.AreEqual(Color.FromHtml("#fa8c16"), sample.AntTheme.Seed.Primary);
    }

    private static object? Lookup(DrawingResourceDictionary resources, string key, string variant)
    {
        Assert.IsTrue(resources.TryFindResource(key, variant, out var value)); return value;
    }
}
