using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingThemeCandidateWorkTests
{
    [TestMethod, DataRow(false, false), DataRow(true, false), DataRow(false, true), DataRow(true, true)]
    public void ThemeRefreshIgnoresResourceRulesForOtherControlTypes(bool indexed, bool unusedVariables)
    {
        using var root = new DrawingPanel { Theme = null, ThemeVariant = "light" };
        for (var i = 0; i < 100; i++) root.Children.Add(new DrawingBorder { Theme = null });
        using var button = new DrawingButton { Theme = null }; root.Children.Add(button);
        root.Resources.ThemeDictionaries["light"] = new() { ["measure"] = 10d };
        root.Resources.ThemeDictionaries["dark"] = new() { ["measure"] = 20d };
        var rules = new List<DrawingStyleRule>([
            new(DrawingStyleSelector.OfType<DrawingBorder>(), [new(DrawingElement.WidthProperty, 200d)]),
            new(DrawingStyleSelector.OfType<DrawingButton>(), [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("measure"))])
        ]);
        if (indexed) for (var i = 0; i < 8; i++) rules.Add(new(DrawingStyleSelector.OfType<DrawingTextBox>(), [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("measure"))]));
        using var styles = new DrawingStyleSheet(rules, unusedVariables ? [new("--unused", new DrawingStyleResourceReference("measure"))] : null).AttachScope(root);
        var refreshes = 0;
        using var observer = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Styles.Cascade.Refresh") refreshes++; });
        root.ThemeVariant = "dark";
        Assert.AreEqual(20d, button.Width);
        Assert.AreEqual(200d, root.Children[0].Width);
        Console.WriteLine("Theme cascade refreshes: " + refreshes);
        Assert.AreEqual(1, refreshes, "Only the button can match the resource-dependent rule.");
    }

    [TestMethod]
    public void AResourceCallbackStillPublishesChangedClassRulesInTheSameThemeWave()
    {
        using var root = new DrawingPanel { Theme = null, ThemeVariant = "light" };
        using var border = new DrawingBorder { Theme = null }; using var button = new DrawingButton { Theme = null };
        root.Children.Add(border); root.Children.Add(button);
        root.Resources.ThemeDictionaries["light"] = new() { ["measure"] = 10d };
        root.Resources.ThemeDictionaries["dark"] = new() { ["measure"] = 20d };
        var rules = new List<DrawingStyleRule>([
            new(DrawingStyleSelector.OfType<DrawingBorder>(), [new(DrawingElement.WidthProperty, 200d)]),
            new(DrawingStyleSelector.OfType<DrawingBorder>().And(DrawingStyleSelector.ForClass("wide")), [new(DrawingElement.WidthProperty, 300d)]),
            new(DrawingStyleSelector.OfType<DrawingButton>(), [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("measure"))])
        ]);
        using var styles = new DrawingStyleSheet(rules).AttachScope(root);
        button.PropertyChanged += (_, args) => { if (args.PropertyName == "Width" && button.Width == 20) border.StyleClasses.Add("wide"); };
        root.ThemeVariant = "dark";
        Assert.AreEqual(300d, border.Width);
        Assert.AreEqual(20d, button.Width);
    }
    [TestMethod]
    public void VariableConsumersResolveThemeResourcesFromAnotherSheetsAncestorDeclarations()
    {
        using var root = new DrawingPanel { Theme = null, ThemeVariant = "light" };
        using var button = new DrawingButton { Theme = null }; root.Children.Add(button);
        root.Resources.ThemeDictionaries["light"] = new() { ["measure"] = 10d };
        root.Resources.ThemeDictionaries["dark"] = new() { ["measure"] = 20d };
        using var declarations = new DrawingStyleSheet([
            new(DrawingStyleSelector.OfType<DrawingPanel>(), [], variables: [new("--size", new DrawingStyleResourceReference("measure"))])
        ]).AttachScope(root);
        using var consumers = new DrawingStyleSheet([
            new(DrawingStyleSelector.OfType<DrawingButton>(), [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--size"))])
        ]).AttachScope(root);
        Assert.AreEqual(10d, button.Width);
        root.ThemeVariant = "dark";
        Assert.AreEqual(20d, button.Width);
        root.Resources.ThemeDictionaries["dark"]["measure"] = 30d;
        Assert.AreEqual(30d, button.Width);
        root.ThemeVariant = "light";
        Assert.AreEqual(10d, button.Width);
    }

    [TestMethod]
    public void ThemeVariablesResolveOnlyAtContributingLevels()
    {
        using var root = new DrawingPanel { Theme = null, ThemeVariant = "light" };
        var parent = root;
        for (var i = 0; i < 12; i++)
        {
            var next = new DrawingPanel { Theme = null };
            parent.Children.Add(next);
            parent = next;
        }
        using var button = new DrawingButton { Theme = null };
        parent.Children.Add(button);
        root.Resources.ThemeDictionaries["light"] = new() { ["measure"] = 10d };
        root.Resources.ThemeDictionaries["dark"] = new() { ["measure"] = 20d };
        using var lease = new DrawingStyleSheet([
            new(DrawingStyleSelector.OfType<DrawingButton>(), [
                new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--measure"))])
        ], [new("--measure", new DrawingStyleResourceReference("measure"))]).Attach(button);

        var cascades = 0;
        var levels = 0;
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage == "Styles.Variables.Resolve") cascades++;
            if (sample.Stage == "Styles.Variables.ResolveDeclarations") levels++;
        });
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 8; i++)
        {
            var dark = i % 2 == 0;
            root.ThemeVariant = dark ? "dark" : "light";
            Assert.AreEqual(dark ? 20d : 10d, button.Width);
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"Theme updates allocated {allocated} B in {cascades} cascades with {levels} declaration levels.");
        Assert.IsTrue(cascades >= 8);
        Assert.AreEqual(cascades, levels);
    }

    [TestMethod]
    public void AResourceThatReturnsAnUnresolvedValueStillContinuesThroughInheritance()
    {
        using var root = new DrawingPanel { Theme = null };
        using var middle = new DrawingPanel { Theme = null };
        using var button = new DrawingButton { Theme = null };
        root.Children.Add(middle);
        middle.Children.Add(button);
        root.Resources["alias"] = new DrawingStyleResourceReference("measure");
        middle.Resources["measure"] = 22d;
        using var lease = new DrawingStyleSheet([
            new(DrawingStyleSelector.OfType<DrawingButton>(), [
                new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--measure"))])
        ], [new("--measure", new DrawingStyleResourceReference("alias"))]).Attach(button);
        Assert.AreEqual(22d, button.Width);
    }
}
