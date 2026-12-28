using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: TabItem Icon / IconTemplate / TabStripPlacement on the generated header.</summary>
[TestClass]
public class P4TabItemIconContractTests
{
    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        if (root is not IDrawingContainer container) yield break;
        foreach (var child in container.Children) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }

    [TestMethod]
    public void GeneratedHeaderShowsTheItemIcon()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var icon = new DrawingBorder { Width = 12, Height = 12 };
        var first = new DrawingTabItem { Header = "One", Icon = icon }; var second = new DrawingTabItem { Header = "Two" };
        using var tabs = new DrawingTabControl { TabStripPlacement = Dock.Left, ItemsSource = new[] { first, second } };
        scene.Children.Add(tabs); scene.Arrange(new Rect(0, 0, 400, 300)); tabs.Arrange(new Rect(0, 0, 400, 300)); scene.OnLoaded(); scene.UpdateLayout();
        var headers = Descendants(tabs).OfType<DrawingTabHeader>().ToArray();
        Assert.AreEqual(2, headers.Length);
        Assert.AreSame(icon, headers[0].Icon); Assert.IsTrue(headers[0].HasIcon); Assert.IsFalse(headers[1].HasIcon);
        Assert.AreEqual(Dock.Left, headers[0].TabStripPlacement);
        var presenter = headers[0].TemplateNameScope!.Get<DrawingContentPresenter>("PART_IconPresenter");
        Assert.IsTrue(presenter.IsVisible);
        Assert.IsFalse(headers[1].TemplateNameScope!.Get<DrawingContentPresenter>("PART_IconPresenter").IsVisible, "No icon, no slot.");
        second.Icon = "★";
        Assert.AreEqual("★", headers[1].Icon, "Item icon changes reach the header.");
        Assert.IsTrue(headers[1].HasIcon);
    }
}
