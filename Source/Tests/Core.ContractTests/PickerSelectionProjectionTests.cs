using System.Collections;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class PickerSelectionProjectionTests
{
    private sealed class GuardedSource(params object[] items) : IEnumerable
    {
        public bool RejectReads;
        public IEnumerator GetEnumerator() => RejectReads ? throw new InvalidOperationException("Selection query traversed source.") : items.GetEnumerator();
    }

    [TestCategory("Performance")]
    [TestMethod, DataRow(false), DataRow(true)]
    public void ClosedSelectionPublishesOneStableLogicalItemWithoutReadingCandidates(bool cascader)
    {
        using var scene = new DrawingScene(null);
        using DrawingTreeSelect picker = cascader ? new DrawingCascader() : new DrawingTreeSelect();
        picker.Theme = null; picker.Width = 320; picker.Height = 32; picker.AutomationName = "地区";
        var first = new DrawingTreeViewItem { Header = "杭州😀" };
        var second = new DrawingTreeViewItem { Header = "杭州😀" };
        var source = new GuardedSource(first, second); picker.ItemsSource = source; picker.SelectedItem = first;
        var loads = 0; picker.LoadChildrenAsync = (_, _) => { loads++; throw new InvalidOperationException("Unexpected load."); };
        scene.Content = picker; scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 800, 600));
        source.RejectReads = true;
        using var bridge = new DrawingSemanticBridge(() => { }, true); bridge.SetRoot(scene);
        var owner = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.ComboBox);
        Assert.IsTrue(owner.HasSelection); Assert.IsFalse(owner.CanSelectMultiple);
        var selected = bridge.GetSelection(owner.Id).Single();
        Assert.IsTrue(bridge.TryGetNode(selected, out var item)); Assert.AreEqual("杭州😀", item.Name);
        Assert.AreEqual(owner.Id, item.SelectionOwnerId); Assert.AreEqual(owner.Id, bridge.GetParent(selected));
        Assert.IsTrue(item.IsSelected); Assert.IsTrue(item.IsVirtual);
        Assert.IsTrue(bridge.Snapshot().Any(node => node.Id == selected), "Snapshot platforms need the same logical selection.");
        var wire = new WasmSemanticSerializer().Serialize(bridge.Snapshot(), _ => null).Split('\n');
        var option = wire.Select(row => row.Split('\t')).Single(fields => fields[0] == selected.ToString());
        Assert.AreEqual("option", option[2]); Assert.AreEqual("true", option[19]); Assert.AreEqual(owner.Id.ToString(), option[31]);
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++) Assert.AreEqual(selected, bridge.GetSelection(owner.Id).Single());
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"Closed picker logical selection: 1000 queries, {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B; no drawing.");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(16L * 1024 * 1024, bytes);
        Assert.IsFalse(picker.IsDropDownOpen); Assert.AreEqual(0, loads);
        picker.IsEnabled = false; Assert.IsFalse(bridge.SelectItem(selected, false));
        picker.IsEnabled = true;
        source.RejectReads = false; picker.SelectedItem = second; source.RejectReads = true;
        var replacement = bridge.GetSelection(owner.Id).Single(); Assert.AreNotEqual(selected, replacement);
        Assert.IsFalse(bridge.TryGetNode(selected, out _)); Assert.IsFalse(bridge.SelectItem(selected, false));
        Assert.IsTrue(bridge.SelectItem(replacement, false)); Assert.IsNull(picker.SelectedItem);
        Assert.IsEmpty(bridge.GetSelection(owner.Id)); Assert.IsFalse(picker.IsDropDownOpen); Assert.AreEqual(0, loads);
        scene.Content = null; Assert.IsFalse(bridge.SelectItem(replacement, true));
    }
}
