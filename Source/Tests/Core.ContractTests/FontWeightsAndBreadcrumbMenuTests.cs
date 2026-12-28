using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class FontWeightsAndBreadcrumbMenuTests
{
    private static byte[] Header() => [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    [TestMethod]
    public void ExistingBreadcrumbTemplateDoesNotRequireADropdownButton()
    {
        using var item = new DrawingBreadcrumbItem { Theme = null, Content = "plain", Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "third-party" }) };
        item.Measure(400, 100); Assert.IsNotNull(item.TemplateRoot);
        Assert.IsInstanceOfType<DrawingButton>(item); Assert.IsFalse(item.OpenDropDown());
    }
    [TestMethod]
    public void RichTextTransferRetainsNumericFontWeights()
    {
        var document = new MicroSugar.Mxui.Rendering.RichTextDocument(new[] { new MicroSugar.Mxui.Rendering.RichTextRun("中文 English", new(new FontDescriptor(weight: FontWeight.Medium))) });
        var restored = RichTextTransfer.Import(RichTextTransfer.Export(document));
        Assert.AreEqual(FontWeight.Medium, restored!.Runs[0].Style.Font!.Weight);
        var html = RichTextTransfer.ToHtml(document);
        StringAssert.Contains(html, "font-weight:500");
        Assert.AreEqual(FontWeight.Medium, RichTextTransfer.FromHtml(html).Runs[0].Style.Font!.Weight);
    }
    [TestMethod]
    public void NumericWeightsPreserveLegacyValuesAndCssMatchingOrder()
    {
        Assert.AreEqual(0, (int)FontWeight.Normal); Assert.AreEqual(1, (int)FontWeight.Bold);
        Assert.AreEqual(400, FontWeight.Normal.ToOpenTypeWeight()); Assert.AreEqual(700, FontWeight.Bold.ToOpenTypeWeight());
        var fonts = new FontRegistry();
        foreach (var weight in new[] { 250, 300, 400, 500, 600, 700, 800, 900, 1000 })
            fonts.Register(new FontAsset("body", "body", Header(), FontWeightExtensions.FromOpenTypeWeight(weight)));
        foreach (var pair in new[] { (100, 250), (250, 250), (350, 300), (450, 500), (550, 600), (850, 900), (1000, 1000) })
        {
            Assert.IsTrue(fonts.TryGet("body", FontWeightExtensions.FromOpenTypeWeight(pair.Item1), FontStyle.Normal, out var asset));
            Assert.AreEqual(pair.Item2, asset!.Weight.ToOpenTypeWeight());
        }
        Assert.AreEqual(new FontDescriptor(weight: FontWeight.Normal), new FontDescriptor(weight: (FontWeight)400));
        Assert.AreNotEqual(new FontDescriptor(weight: FontWeight.Medium), new FontDescriptor(weight: FontWeight.SemiBold));
    }
    [TestMethod]
    public void DeferredFontSourceLoadsOnceAndValidatesItsDeclaredBounds()
    {
        var reads = 0;
        var asset = FontAsset.FromSource("deferred", "body", 12, () => { reads++; return new MemoryStream(Header()); }, []);
        var fonts = new FontRegistry(); fonts.Register(asset); fonts.Seal();
        Assert.AreEqual(0, reads); Assert.AreEqual(12, asset.Length);
        Parallel.For(0, 8, _ => { using var stream = asset.OpenRead(); Assert.AreEqual(12, stream.Length); });
        Assert.AreEqual(1, reads); var copy = asset.GetBytes(); copy[0] = 255; Assert.AreEqual(0, asset.GetBytes()[0]);
        var shortSource = FontAsset.FromSource("short", "body", 13, () => new MemoryStream(Header()), []);
        Assert.ThrowsExactly<InvalidDataException>(() => shortSource.OpenRead());
        var extraSource = FontAsset.FromSource("extra", "body", 12, () => new MemoryStream(Header().Concat(new byte[] { 0 }).ToArray()), []);
        Assert.ThrowsExactly<InvalidDataException>(() => extraSource.OpenRead());
    }
    [TestMethod]
    public void FontWeightMarkupAndCssAreTypedAtBuildTime()
    {
        var css = BuiltInCompilerMetadataContractTests.Compile("DrawingTextBlock { font-weight: 600; }", extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors); StringAssert.Contains(css.Generated, "FromOpenTypeWeight(600)");
        var markup = BuiltInCompilerMetadataContractTests.Compile("<DrawingTextBlock xmlns=\"urn:mxui:drawing\" FontWeight=\"ExtraBold\"/>");
        Assert.AreEqual(0, markup.Code, markup.Errors); StringAssert.Contains(markup.Generated, "FontWeight.ExtraBold");
    }
    [TestMethod]
    public void BreadcrumbMenuCandidatesAreIndependentAndFollowModelReplacement()
    {
        var first = new Route(); var last = new Route(); var routes = new ObservableCollection<Route> { first, last };
        object? selected = null; var allowed = true;
        var command = new Command<object?>(value => selected = value, _ => allowed);
        using var breadcrumb = new DrawingBreadcrumb { Theme = null, ItemsSource = routes, ItemMenuSourceSelector = value => ((Route)value!).Options, MenuNavigateCommand = command };
        breadcrumb.Measure(800, 120);
        var item = (DrawingBreadcrumbItem)breadcrumb.ItemContainers[1].TemplateRoot!;
        Assert.IsTrue(item.IsCurrent); Assert.IsTrue(item.HasMenu); Assert.AreSame(last.Options, item.MenuItemsSource);
        Assert.IsFalse(breadcrumb.NavigateTo(1)); Assert.IsTrue(item.IsEnabledEffective, "Current route must still offer its independent dropdown.");
        item.MenuNavigateCommand!.Execute("A"); Assert.AreEqual("A", breadcrumb.SelectedMenuItem);
        Assert.AreEqual(new DrawingBreadcrumbMenuSelection(last, "A"), selected); Assert.AreEqual(-1, breadcrumb.CurrentIndex);
        allowed = false; command.RaiseCanExecuteChanged(); Assert.IsFalse(item.MenuNavigateCommand.CanExecute("A"));
        selected = null; item.MenuNavigateCommand.Execute("A"); Assert.IsNull(selected);
        last.Options = new() { "replacement" }; Assert.AreSame(last.Options, item.MenuItemsSource);
        last.Options.Clear(); Assert.IsFalse(item.HasMenu);
        last.Options.Add("restored"); Assert.IsTrue(item.HasMenu);
        routes.Remove(last); breadcrumb.Measure(800, 120); Assert.IsFalse(item.MenuNavigateCommand.CanExecute("restored"));
    }
    private sealed class Route : INotifyPropertyChanged
    {
        private ObservableCollection<string> _options = new() { "A", "B" };
        public ObservableCollection<string> Options { get => _options; set { _options = value; PropertyChanged?.Invoke(this, new(nameof(Options))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
        public override string ToString() => "Route";
    }
}
