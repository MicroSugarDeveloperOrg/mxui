using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary><see cref="DrawingListBox.SelectedItems"/> is one writable collection for the control's lifetime (WPF).</summary>
[TestClass]
public class DrawingSelectedItemCollectionTests
{
    private sealed record Row(string Name);

    private static (DrawingListBox List, List<SelectionChangedEventArgs> Selections, List<NotifyCollectionChangedEventArgs> Changes) Create(
        IEnumerable source, SelectionMode mode = SelectionMode.Multiple)
    {
        var list = new DrawingListBox { ItemsSource = source, SelectionMode = mode };
        var selections = new List<SelectionChangedEventArgs>(); var changes = new List<NotifyCollectionChangedEventArgs>();
        list.SelectionChanged += (_, e) => selections.Add(e);
        list.SelectedItems.CollectionChanged += (_, e) => changes.Add(e);
        return (list, selections, changes);
    }

    [TestMethod]
    public void TheCollectionIsOneLiveInstance()
    {
        var (list, _, _) = Create(new[] { "a", "b", "c" });
        using var _list = list;
        var items = list.SelectedItems;
        list.Select(1); list.Select(2, toggle: true); list.SelectedIndex = 0; list.ClearSelection();
        list.ItemsSource = new[] { "x" }; list.SelectedIndex = 0;
        Assert.AreSame(items, list.SelectedItems);
        Assert.AreSame(items, ((IDrawingListBox)list).SelectedItems, "The interface keeps IReadOnlyList and returns the same instance.");
        CollectionAssert.AreEqual(new object?[] { "x" }, items.ToArray());
    }

    [TestMethod]
    public void AddAndRemoveSelectOnceAndKeepIndexAndItemInStep()
    {
        var (list, selections, changes) = Create(new[] { "a", "b", "c", "d" });
        using var _list = list;
        list.SelectedItems.Add("c");
        Assert.AreEqual(2, list.SelectedIndex); Assert.AreEqual("c", list.SelectedItem);
        list.SelectedItems.Add("a");
        CollectionAssert.AreEqual(new object?[] { "a", "c" }, list.SelectedItems.ToArray(), "Members stay in item order.");
        Assert.AreEqual(0, list.SelectedIndex); Assert.AreEqual("a", list.SelectedItem);
        Assert.IsTrue(list.SelectedItems.Remove("c"));
        Assert.IsFalse(list.SelectedItems.Remove("zzz"));
        CollectionAssert.AreEqual(new[] { 0 }, list.SelectedIndexes.ToArray());
        Assert.AreEqual(3, selections.Count, "Each write raises SelectionChanged once; a no-op raises none.");
        Assert.AreEqual("c", selections[0].AddedItems.Single()); Assert.AreEqual("c", selections[2].RemovedItems.Single());
        Assert.AreEqual(3, changes.Count);
        Assert.AreEqual(NotifyCollectionChangedAction.Add, changes[1].Action); Assert.AreEqual(0, changes[1].NewStartingIndex);
        Assert.AreEqual(NotifyCollectionChangedAction.Remove, changes[2].Action); Assert.AreEqual(1, changes[2].OldStartingIndex);
    }

    [TestMethod]
    public void ItemsOutsideTheListAreIgnored()
    {
        var (list, selections, changes) = Create(new[] { "a", "b" });
        using var _list = list;
        list.SelectedItems.Add("zzz");
        Assert.AreEqual(-1, ((IList)list.SelectedItems).Add("missing"));
        Assert.AreEqual(0, ((IList)list.SelectedItems).Add("b"), "IList.Add returns the selected occurrence's position.");
        Assert.AreEqual(1, selections.Count); Assert.AreEqual(1, changes.Count);
    }

    [TestMethod]
    public void DuplicateOccurrencesSelectTheFirstUnselectedAndRemoveTheFirstSelected()
    {
        var shared = new Row("same");
        var (list, _, _) = Create(new object[] { shared, new Row("other"), shared, shared });
        using var _list = list;
        list.SelectedItems.Add(shared); list.SelectedItems.Add(shared);
        CollectionAssert.AreEqual(new[] { 0, 2 }, list.SelectedIndexes.ToArray());
        list.SelectedItems.Add(new Row("same"));
        CollectionAssert.AreEqual(new[] { 0, 2, 3 }, list.SelectedIndexes.ToArray(), "An equal value selects by Equals when no reference matches.");
        list.SelectedItems.Remove(shared);
        CollectionAssert.AreEqual(new[] { 2, 3 }, list.SelectedIndexes.ToArray());
    }

    [TestMethod]
    public void SingleSelectionAcceptsOneItemAndRejectsASecond()
    {
        var (list, selections, _) = Create(new[] { "a", "b" }, SelectionMode.Single);
        using var _list = list;
        list.SelectedItems.Add("b");
        Assert.AreEqual("b", list.SelectedItem);
        Assert.ThrowsExactly<InvalidOperationException>(() => list.SelectedItems.Add("a"));
        Assert.AreEqual("b", list.SelectedItem); Assert.AreEqual(1, selections.Count, "A rejected write changes nothing.");
        list.SelectedItems.Add("b"); Assert.AreEqual(1, selections.Count, "Adding the selected item again is a no-op, not an error.");
        list.SelectedItems[0] = "a";
        Assert.AreEqual("a", list.SelectedItem); Assert.AreEqual(2, selections.Count, "Replacing the single member is one change.");
        list.SelectedItems.Clear(); Assert.AreEqual(-1, list.SelectedIndex);
    }

    [TestMethod]
    public void AlwaysSelectedKeepsItsRequiredMember()
    {
        var (list, _, _) = Create(new[] { "a", "b", "c" }, SelectionMode.Multiple | SelectionMode.AlwaysSelected);
        using var _list = list;
        Assert.AreEqual("a", list.SelectedItems.Single());
        list.SelectedItems.Remove("a");
        Assert.AreEqual(1, list.SelectedItems.Count, "Removing the last member leaves the required selection.");
        list.SelectedItems.Add("c"); list.SelectedItems.Clear();
        Assert.AreEqual(1, list.SelectedItems.Count);
    }

    [TestMethod]
    public void ReplacingAMemberRaisesOneSelectionChange()
    {
        var (list, selections, changes) = Create(new[] { "a", "b", "c" });
        using var _list = list;
        list.SelectedItems.Add("a"); list.SelectedItems.Add("b"); selections.Clear(); changes.Clear();
        list.SelectedItems[1] = "c";
        CollectionAssert.AreEqual(new object?[] { "a", "c" }, list.SelectedItems.ToArray());
        Assert.AreEqual("b", selections.Single().RemovedItems.Single()); Assert.AreEqual("c", selections.Single().AddedItems.Single());
        Assert.AreEqual(NotifyCollectionChangedAction.Reset, changes.Single().Action);
        list.SelectedItems.Insert(0, "b");
        CollectionAssert.AreEqual(new object?[] { "a", "b", "c" }, list.SelectedItems.ToArray(), "Insert selects; item order decides the position.");
        list.SelectedItems.RemoveAt(0);
        CollectionAssert.AreEqual(new object?[] { "b", "c" }, list.SelectedItems.ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.SelectedItems.RemoveAt(2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.SelectedItems.Insert(3, "a"));
    }

    [TestMethod]
    public void DisabledItemsFollowTheSelectedItemRule()
    {
        var (list, _, _) = Create(new[] { "a", "b" });
        using var _list = list;
        list.ItemEnabledSelector = item => !Equals(item, "b");
        list.SelectedItem = "b"; Assert.AreEqual("b", list.SelectedItem, "Code selection is not limited by IsItemEnabled.");
        list.SelectedItems.Add("a"); list.SelectedItems.Clear(); list.SelectedItems.Add("b");
        Assert.AreEqual("b", list.SelectedItems.Single());
    }

    [TestMethod]
    public void SourceChangesUpdateTheSameCollectionAndNotify()
    {
        var source = new ObservableCollection<string> { "a", "b", "c" };
        var (list, _, changes) = Create(source);
        using var _list = list;
        list.SelectedItems.Add("b"); list.SelectedItems.Add("c"); changes.Clear();
        source.Remove("b");
        CollectionAssert.AreEqual(new object?[] { "c" }, list.SelectedItems.ToArray());
        Assert.AreEqual(NotifyCollectionChangedAction.Remove, changes.Single().Action);
        source.Insert(0, "z");
        Assert.AreEqual(1, changes.Count, "Shifting indexes without changing members does not notify the collection.");
        list.ItemsSource = new[] { "q" };
        Assert.AreEqual(0, list.SelectedItems.Count); Assert.AreEqual(NotifyCollectionChangedAction.Remove, changes[1].Action);
    }

    [TestMethod]
    public void VirtualizedRowsAreSelectedWithoutContainers()
    {
        var rows = Enumerable.Range(0, 10_000).Select(i => new Row("r" + i)).ToArray();
        var (list, selections, _) = Create(rows);
        using var _list = list;
        list.SelectedItems.Add(rows[9_000]); list.SelectedItems.Add(rows[5]);
        CollectionAssert.AreEqual(new[] { 5, 9_000 }, list.SelectedIndexes.ToArray());
        Assert.AreEqual(2, selections.Count);
    }

    [TestMethod]
    public void HandlersThatSelectAgainSeeConsistentCollectionNotifications()
    {
        var (list, _, _) = Create(new[] { "a", "b", "c" });
        using var _list = list;
        var mirror = new List<object?>();
        list.SelectedItems.CollectionChanged += (_, e) =>
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add: mirror.Insert(e.NewStartingIndex, e.NewItems![0]); break;
                case NotifyCollectionChangedAction.Remove: mirror.RemoveAt(e.OldStartingIndex); break;
                default: mirror.Clear(); mirror.AddRange(list.SelectedItems); break;
            }
        };
        var reentered = false;
        // Reenter after the owner commits but before the outer publication announces its members.
        ((System.ComponentModel.INotifyPropertyChanged)list).PropertyChanged += (_, e) =>
        { if (e.PropertyName == nameof(DrawingListBox.SelectedIndexes) && !reentered) { reentered = true; list.SelectedItems.Add("c"); } };
        list.SelectedItems.Add("a");
        CollectionAssert.AreEqual(new object?[] { "a", "c" }, list.SelectedItems.ToArray());
        CollectionAssert.AreEqual(list.SelectedItems.ToArray(), mirror.ToArray(), "Observers applying each notification end at the live members.");
    }

    [TestMethod]
    public void BindingToSelectedItemsFollowsTheLiveCollection()
    {
        var (list, _, _) = Create(new[] { "a", "b", "c" });
        using var _list = list;
        using var echo = new DrawingListBox();
        using var binding = new Binding(list, nameof(DrawingListBox.SelectedItems), echo, DrawingListBox.ItemsSourceProperty);
        Assert.AreSame(list.SelectedItems, echo.ItemsSource);
        list.SelectedItems.Add("b"); list.SelectedItems.Add("c");
        echo.SelectionMode = SelectionMode.Multiple; echo.SelectAll();
        CollectionAssert.AreEqual(new object?[] { "b", "c" }, echo.SelectedItems.ToArray(), "The bound list sees members added after binding.");
    }

    [TestMethod]
    public void MarkupBindsToSelectedItems()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingListBox x:Name="Source" SelectionMode="Multiple" />
              <DrawingListBox ItemsSource="{Binding SelectedItems, ElementName=Source}" />
              <DrawingTextBlock Text="{Binding SelectedItems.Count, ElementName=Source}" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void DisposedListsEmptyTheCollectionAndRejectWrites()
    {
        var (list, _, _) = Create(new[] { "a" });
        var items = list.SelectedItems;
        items.Add("a");
        list.Dispose();
        Assert.AreEqual(0, items.Count);
        Assert.ThrowsExactly<ObjectDisposedException>(() => items.Add("a"));
    }
}
