using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Items declared on ListBox/ItemsControl (XAML content, as in the standard XAML ItemsControl) and the
/// ToggleSwitch-style label of DrawingSwitch. Both were found missing by converting a third-party gallery.</summary>
[TestClass]
public class DrawingDeclaredItemsContractTests
{
    private static List<string> RowTexts(DrawingListBox list) =>
        DrawingTemplatedControl.EnumerateGeneratedTree(list).OfType<DrawingListBoxItem>()
            .OrderBy(row => row.ItemIndex).Select(row => row.Item?.ToString() ?? "").ToList();

    [TestMethod]
    public void DeclaredItemsArePresentedAsDataWithDeclaredEnabledState()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var list = new DrawingListBox { Width = 200, Height = 200 };
        var disabled = new DrawingListBoxItem { Content = "Beta", IsEnabled = false };
        list.Items.Add("Alpha"); list.Items.Add(disabled); list.Items.Add(42);
        scene.Children.Add(list); list.Arrange(new Rect(0, 0, 200, 200)); list.UpdateLayout();
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta", "42" }, RowTexts(list));
        Assert.IsNull(list.ItemsSource, "Declared items do not replace ItemsSource.");
        Assert.IsTrue(list.IsItemEnabled(0)); Assert.IsFalse(list.IsItemEnabled(1));
        Assert.IsNull(disabled.VisualParent, "A declaration is data, never attached itself.");
        list.SelectedIndex = 0; Assert.AreEqual("Alpha", list.SelectedItem);

        list.Items.Insert(0, "Zero"); list.UpdateLayout();
        CollectionAssert.AreEqual(new[] { "Zero", "Alpha", "Beta", "42" }, RowTexts(list));
        Assert.AreEqual(1, list.SelectedIndex, "Selection follows its item across an insertion.");
        list.Items.Clear(); list.UpdateLayout();
        Assert.AreEqual(0, RowTexts(list).Count);
        Assert.AreEqual(-1, list.SelectedIndex);
    }

    [TestMethod]
    public void ItemsAndItemsSourceAreMutuallyExclusive()
    {
        using var list = new DrawingListBox();
        list.Items.Add("Alpha");
        Assert.ThrowsExactly<InvalidOperationException>(() => list.ItemsSource = new[] { "x" });
        list.Items.Clear();
        list.ItemsSource = new[] { "x" };
        Assert.ThrowsExactly<InvalidOperationException>(() => list.Items.Add("Alpha"));
        Assert.ThrowsExactly<InvalidOperationException>(() => new DrawingListBox().Items.Add(new DrawingListBoxItem { Content = new DrawingTextBlock() }));
        Assert.ThrowsExactly<InvalidOperationException>(() => new DrawingListBox().Items.Add(new DrawingButton()));
    }

    [TestMethod]
    public void DeclaredItemElementsAreOwnedByTheirControl()
    {
        var declared = new DrawingListBoxItem { Content = "Alpha" };
        var list = new DrawingListBox(); list.Items.Add(declared);
        list.Dispose();
        Assert.IsTrue(declared.IsDisposed);
    }

    [TestMethod]
    public void ItemsControlRealizesDeclaredItemsAndSpaceKeepsLayoutChildren()
    {
        using var control = new DrawingItemsControl();
        control.Items.Add("One"); control.Items.Add(new DrawingListBoxItem { Content = "Two" });
        control.Measure(200, 200); control.Arrange(new Rect(0, 0, 200, 200));
        CollectionAssert.AreEqual(new object?[] { "One", "Two" }, control.ItemContainers.Select(c => c.Item).ToArray());
        control.Items.RemoveAt(0);
        CollectionAssert.AreEqual(new object?[] { "Two" }, control.ItemContainers.Select(c => c.Item).ToArray());
        Assert.ThrowsExactly<InvalidOperationException>(() => control.ItemsSource = new[] { "x" });

        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingSpace><DrawingButton Content="Kept as a layout child" /></DrawingSpace>
              <DrawingListBox>
                <x:String>Alpha</x:String>
                <DrawingListBoxItem Content="Beta" IsEnabled="False" />
                <x:Int32>3</x:Int32>
              </DrawingListBox>
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".Items.Add(\"Alpha\");");
        StringAssert.Contains(result.Generated, ".Items.Add((object)3);");
        StringAssert.Contains(result.Generated, ".Children.Add(", "DrawingSpace markup children stay layout children.");
    }

    [TestMethod]
    public void SwitchShowsContentAsALabelBesideTheTrackAndIsUnchangedWithoutIt()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var plain = new DrawingSwitch();
        var labelled = new DrawingSwitch { Content = "Email notifications" };
        var stack = new DrawingStack(); stack.Children.Add(plain); stack.Children.Add(labelled);
        scene.Children.Add(stack); stack.Measure(400, 200); stack.Arrange(new Rect(0, 0, 400, 200)); stack.UpdateLayout();

        var plainLabel = plain.TemplateNameScope!.Find<DrawingContentPresenter>("PART_Content")!;
        Assert.IsFalse(plainLabel.IsVisible, "Without Content the label collapses.");
        var track = plain.TemplateNameScope.Find<DrawingElement>("PART_Track")!;
        Assert.AreEqual(plain.LayoutRect.Width, track.LayoutRect.Width, "Without Content the control is exactly the track.");
        Assert.AreEqual(plain.MinWidth, plain.LayoutRect.Width, "Without Content the switch keeps its own width.");

        var label = labelled.TemplateNameScope!.Find<DrawingContentPresenter>("PART_Content")!;
        var labelledTrack = labelled.TemplateNameScope.Find<DrawingElement>("PART_Track")!;
        Assert.IsTrue(label.IsVisible);
        Assert.AreEqual("Email notifications", label.Content);
        Assert.AreEqual(labelled.MinWidth, labelledTrack.LayoutRect.Width, "The track keeps the switch width.");
        Assert.IsTrue(label.LayoutRect.X >= labelledTrack.LayoutRect.Right, "The label sits right of the track.");

        labelled.IsChecked = false; labelled.OnClick();
        Assert.AreEqual(true, labelled.IsChecked, "The labelled switch still toggles.");
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.Android, 48d)]
    [DataRow(AdaptivePlatform.IOS, 44d)]
    [DataRow(AdaptivePlatform.MacOS, 0d)]
    public void SwitchCentersTheRailWithinItsTouchTarget(AdaptivePlatform platform, double touchHeight)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        scene.OnLoaded();

        foreach (var (small, railHeight) in new[] { (false, 22d), (true, 16d) })
        {
            using var control = new DrawingSwitch();
            if (small) control.StyleClasses.Add("small");
            scene.Content = control;
            scene.Measure(320, 240);
            scene.Arrange(new Rect(0, 0, 320, 240));
            scene.UpdateLayout();

            var parts = control.TemplateNameScope!;
            var rail = DrawingVisualGeometry.GetBounds(control, parts.Get<DrawingElement>("PART_Rail"))!.Value;
            var presenter = DrawingVisualGeometry.GetBounds(control, parts.Get<AntDesignSwitchPresenter>("PART_Switch"))!.Value;
            var targetHeight = Math.Max(railHeight, touchHeight);
            Assert.AreEqual(targetHeight, control.LayoutRect.Height, 0.01);
            Assert.AreEqual(railHeight, rail.Height, 0.01);
            Assert.AreEqual((targetHeight - railHeight) / 2, rail.Y, 0.01);
            Assert.AreEqual(rail, presenter);
            scene.Content = null;
        }
    }

    [TestMethod]
    public void DeclaredTabItemsWorkInDrawingTabControlItems()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        var tabs = new DrawingTabControl { Width = 400, Height = 200 };
        var overview = new DrawingTabItem { Header = "Overview", Content = new DrawingTextBlock { Text = "Body 1" } };
        var settings = new DrawingTabItem { Header = "Settings", Content = new DrawingTextBlock { Text = "Body 2" } };
        tabs.Items.Add(overview);
        tabs.Items.Add(settings);
        scene.Content = tabs;
        scene.Measure(400, 200);
        scene.Arrange(new Rect(0, 0, 400, 200));
        scene.UpdateLayout();

        Assert.AreEqual(2, tabs.Items.Count);
        Assert.AreSame(overview, tabs.SelectedItem);
        Assert.AreSame(overview.Content, tabs.SelectedContent);
        tabs.SelectedIndex = 1;
        scene.UpdateLayout();
        Assert.AreSame(settings.Content, tabs.SelectedContent);
    }
}
