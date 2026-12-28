using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: TabControl.IndicatorTemplate replaces the theme indicator and follows the selection.</summary>
[TestClass]
public class P4TabIndicatorTemplateContractTests
{
    private sealed class Ink : DrawingBorder { }

    [TestMethod]
    public void CustomIndicatorShowsUnderTheSelectedTabOnly()
    {
        using var scene = new DrawingScene();
        using var tabs = new DrawingTabControl { ItemsSource = new[] { "one", "two", "three" }, SelectedIndex = 0 };
        scene.Children.Add(tabs); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 400, 200)); tabs.Arrange(new Rect(0, 0, 400, 200)); scene.OnLoaded(); scene.UpdateLayout();
        IEnumerable<IDrawingElement> Tree() => DrawingTemplatedControl.EnumerateGeneratedTree(tabs);
        Assert.IsFalse(Tree().OfType<Ink>().Any());
        Assert.IsTrue(Tree().OfType<AntDesignMenuSelectionIndicator>().Any(i => i.IsVisible), "Theme indicator by default.");

        tabs.IndicatorTemplate = new DrawingDataTemplate(_ => new Ink { Height = 4, Background = new SolidColorBrush(Colors.Red) });
        scene.UpdateLayout();
        var inks = Tree().OfType<Ink>().ToList();
        Assert.AreEqual(3, inks.Count, "One indicator per header.");
        Assert.AreEqual(1, inks.Count(i => i.IsVisible), "Only the selected header shows it.");
        Assert.IsFalse(Tree().OfType<AntDesignMenuSelectionIndicator>().Any(i => i.IsVisible), "The theme indicator is hidden.");
        var first = inks.Single(i => i.IsVisible);
        Assert.AreEqual(4, first.LayoutRect.Height, 0.01);

        tabs.SelectedIndex = 2; scene.UpdateLayout();
        Assert.IsFalse(first.IsVisible);
        Assert.AreEqual(1, Tree().OfType<Ink>().Count(i => i.IsVisible));

        tabs.IndicatorTemplate = null; scene.UpdateLayout();
        Assert.IsFalse(Tree().OfType<Ink>().Any());
        Assert.IsTrue(Tree().OfType<AntDesignMenuSelectionIndicator>().Any(i => i.IsVisible), "The theme indicator returns.");
    }
}
