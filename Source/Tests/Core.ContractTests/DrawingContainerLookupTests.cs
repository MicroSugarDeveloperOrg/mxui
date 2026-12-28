using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingContainerLookupTests
{
    [TestMethod]
    public void SourceIndexLookupNeverRealizesOrReturnsARecycledSlot()
    {
        using var panel = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder()),
            ItemsSource = new[] { "A", "B", "C", "D", "E" }
        };
        Assert.AreSame(panel.ItemContainers[2], panel.ContainerFromIndex(2));
        Assert.IsNull(panel.ContainerFromIndex(-1));
        Assert.IsNull(panel.ContainerFromIndex(5));
        panel.SetRealizationWindow(2, 2);
        Assert.AreEqual("C", panel.ContainerFromIndex(2)?.Item);
        Assert.IsNull(panel.ContainerFromIndex(1));
        panel.SetRealizationIndexes([0, 4]);
        Assert.AreEqual("E", panel.ContainerFromIndex(4)?.Item);
        Assert.IsNull(panel.ContainerFromIndex(2));
        Assert.AreEqual(2, panel.ItemContainers.Count);
        panel.SetRealizationWindow(1, 1);
        Assert.IsNull(panel.ContainerFromIndex(4));
        Assert.AreEqual("B", panel.ContainerFromIndex(1)?.Item);
    }
}
