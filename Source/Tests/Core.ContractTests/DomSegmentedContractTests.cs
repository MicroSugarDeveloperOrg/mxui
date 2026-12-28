using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomSegmentedContractTests
{
    [TestMethod]
    public void NativeOptionOwnershipSurvivesCollectionChangesAndSkipsDisabledFallback()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        var first = new DrawingSegmentedOption { Label = "Disabled", IsEnabled = false };
        var second = new DrawingSegmentedOption { Label = "Second" };
        var third = new DrawingSegmentedOption { Label = "Third" };
        var source = new ObservableCollection<DrawingSegmentedOption> { first, second, third };
        using var segmented = new DrawingSegmented { ItemsSource = source };
        scene.Content = segmented;
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);

        using var bridge = new DrawingSemanticBridge(() => { });
        bridge.SetRoot(scene);
        void Layout() { scene.Measure(600, 500); scene.Arrange(new Rect(0, 0, 600, 500)); scene.UpdateLayout(); }
        Layout();
        segmented.Focus();
        var presenter = segmented.TemplateNameScope!.Get<DrawingSegmentedPresenter>("PART_ItemsPresenter");
        var oldOption = presenter.Containers[1];
        Assert.AreSame(segmented, DomNativeControlPolicy.NativeSegmentedOwner(presenter));
        Assert.IsTrue(presenter.Containers.All(DomNativeControlPolicy.IsSupported));
        Assert.AreSame(second, segmented.SelectedItem);
        Assert.AreEqual(true, oldOption.SemanticIsChecked);
        Assert.IsFalse(presenter.Containers[0].InvokeSemantic());

        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreSame(third, segmented.SelectedItem);
        source.Move(2, 1);
        Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(oldOption));
        Assert.AreSame(third, segmented.SelectedItem);
        Assert.AreSame(segmented, scene.FocusedElement);
        source.Remove(third);
        Layout();
        Assert.AreSame(second, segmented.SelectedItem);
        var rows = bridge.Snapshot().Where(node => node.Role == DrawingSemanticRole.RadioButton).ToArray();
        Assert.HasCount(2, rows);
        Assert.IsFalse(rows[0].IsEnabled);
        Assert.AreEqual(true, rows[1].IsChecked);
        Assert.IsTrue(rows[1].IsFocused);
        Assert.AreEqual(rows[0].SelectionGroupId, rows[1].SelectionGroupId);
        Assert.IsGreaterThan(0, rows[1].SelectionGroupId);
    }
}
