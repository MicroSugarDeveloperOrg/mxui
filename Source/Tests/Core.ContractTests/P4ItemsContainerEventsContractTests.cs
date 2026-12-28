using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: ItemsControl ContainerPrepared / ContainerIndexChanged / ContainerClearing.</summary>
[TestClass]
public class P4ItemsContainerEventsContractTests
{
    [TestMethod]
    public void ItemsControlReportsPreparedMovedAndClearedContainers()
    {
        var items = new ObservableCollection<string> { "a", "b" };
        using var control = new DrawingItemsControl();
        var log = new List<string>();
        control.ContainerPrepared += (_, e) => log.Add($"prepared {e.Container.Item}@{e.Index}");
        control.ContainerIndexChanged += (_, e) => log.Add($"index {e.Container.Item} {e.OldIndex}->{e.NewIndex}");
        control.ContainerClearing += (_, e) => log.Add($"clearing {e.Container.Item}");

        control.ItemsSource = items;
        CollectionAssert.AreEqual(new[] { "prepared a@0", "prepared b@1" }, log); log.Clear();

        items.Insert(0, "z");
        CollectionAssert.AreEquivalent(new[] { "prepared z@0", "index a 0->1", "index b 1->2" }, log); log.Clear();

        items.Move(2, 0); // b to the front
        CollectionAssert.AreEquivalent(new[] { "index b 2->0", "index z 0->1", "index a 1->2" }, log); log.Clear();

        items.RemoveAt(1); // z
        CollectionAssert.AreEquivalent(new[] { "clearing z", "index a 2->1" }, log); log.Clear();
    }

    [TestMethod]
    public void ListBoxRaisesTheEventsForItsRows()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 200, 300));
        using var list = new DrawingListBox { ItemsSource = new ObservableCollection<string> { "a", "b", "c" } };
        var prepared = new List<int>();
        var cleared = 0;
        list.ContainerPrepared += (_, e) => { Assert.IsInstanceOfType<DrawingListBoxItem>(e.Container); prepared.Add(e.Index); };
        list.ContainerClearing += (_, _) => cleared++;
        scene.Children.Add(list); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 200, 300)); list.Arrange(new Rect(0, 0, 200, 300)); scene.OnLoaded(); scene.UpdateLayout();
        CollectionAssert.AreEquivalent(new[] { 0, 1, 2 }, prepared, "Rows realized after subscribing are reported.");
        ((ObservableCollection<string>)list.ItemsSource!).RemoveAt(0);
        scene.UpdateLayout();
        Assert.IsTrue(cleared >= 1);
    }
}
