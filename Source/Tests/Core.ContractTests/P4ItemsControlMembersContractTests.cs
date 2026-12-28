using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: ItemsControl ItemContainerTheme / PreparingContainer.</summary>
[TestClass]
public class P4ItemsControlMembersContractTests
{
    [TestMethod]
    public void ContainersTakeTheThemeAndPreparingPrecedesPrepared()
    {
        using var scene = new DrawingScene();
        var theme = new DrawingControlTheme(typeof(DrawingItemContainer));
        using var items = new DrawingItemsControl { ItemContainerTheme = theme };
        var log = new List<string>();
        items.PreparingContainer += (_, e) => log.Add("preparing " + e.Index);
        items.ContainerPrepared += (_, e) => log.Add("prepared " + e.Index);
        items.ItemsSource = new[] { "a", "b", "c" };
        scene.Children.Add(items); scene.Arrange(new Rect(0, 0, 200, 200)); items.Arrange(new Rect(0, 0, 200, 200)); scene.OnLoaded(); scene.UpdateLayout();
        Assert.AreEqual(3, items.ItemContainers.Count);
        Assert.IsTrue(items.ItemContainers.All(container => ReferenceEquals(container.Theme, theme)));
        CollectionAssert.AreEqual(new[] { "preparing 0", "prepared 0", "preparing 1", "prepared 1", "preparing 2", "prepared 2" }, log, string.Join(", ", log));
        var replacement = new DrawingControlTheme(typeof(DrawingItemContainer));
        items.ItemContainerTheme = replacement;
        Assert.IsTrue(items.ItemContainers.All(container => ReferenceEquals(container.Theme, replacement)));
    }
}
