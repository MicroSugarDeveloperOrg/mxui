using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML TabStrip: a list-box selector with tab containers, laid out horizontally, always selected.</summary>
[TestClass]
public class DrawingTabStripContractTests
{
    [TestMethod]
    public void ItemsBecomeHorizontalTabItemsWithASelection()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var strip = new DrawingTabStrip();
        strip.Items.Add("Home"); strip.Items.Add("Docs"); strip.Items.Add("About");
        scene.Children.Add(strip); strip.Arrange(new Rect(0, 0, 600, 60)); strip.UpdateLayout();

        var rows = DrawingTemplatedControl.EnumerateGeneratedTree(strip).OfType<DrawingListBoxItem>().OrderBy(r => r.ItemIndex).ToList();
        Assert.AreEqual(3, rows.Count);
        Assert.IsTrue(rows.All(r => r is DrawingTabStripItem), "Generated containers are TabStripItems.");
        Assert.AreEqual(0, strip.SelectedIndex, "A tab strip always keeps a selection.");
        Assert.IsTrue(rows[0].IsSelected);
        Assert.IsTrue(rows[1].LayoutRect.X > rows[0].LayoutRect.X && rows[1].LayoutRect.Y == rows[0].LayoutRect.Y, "Tabs flow horizontally.");

        strip.SelectedIndex = 2; strip.UpdateLayout();
        Assert.IsTrue(rows[2].IsSelected);
        Assert.IsTrue(MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.CreateResources().TryFindResource(typeof(DrawingTabStripItem), out _));
    }

    [TestMethod]
    public void VisibleStandaloneTabsUseHorizontalSharedSelection()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var strip = new DrawingTabStrip { ItemsSource = new[] { "A", "B", "C" },
            ItemEnabledSelector = static item => !Equals(item, "B") };
        scene.Content = strip;
        scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 600, 120));
        scene.OnGotFocus(EventArgs.Empty);
        scene.UpdateLayout();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(strip));
        var tabs = DrawingTemplatedControl.EnumerateGeneratedTree(strip).OfType<DrawingTabStripItem>().ToArray();
        Assert.IsTrue(tabs.All(tab => DomNativeControlPolicy.IsSupported(tab) && tab.SemanticRole == DrawingSemanticRole.TabItem));
        Assert.IsTrue(strip.Focus());
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual(2, strip.SelectedIndex);
        Assert.AreSame(strip, scene.FocusedElement);
    }

    [TestMethod]
    public void DeclaredTabStripItemsAreItems()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingTabStrip xmlns="urn:mxui:drawing" SelectedIndex="1"><DrawingTabStripItem Content="A" /><DrawingTabStripItem Content="B" /></DrawingTabStrip>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);

        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var strip = new DrawingTabStrip();
        strip.Items.Add(new DrawingTabStripItem { Content = "A" }); strip.Items.Add(new DrawingTabStripItem { Content = "B" });
        scene.Children.Add(strip); strip.Arrange(new Rect(0, 0, 600, 60)); strip.UpdateLayout();
        var rows = DrawingTemplatedControl.EnumerateGeneratedTree(strip).OfType<DrawingTabStripItem>().OrderBy(r => r.ItemIndex).ToList();
        CollectionAssert.AreEqual(new[] { "A", "B" }, rows.Select(r => r.Item?.ToString()).ToList(), "Declared items contribute their Content as data.");
    }

    [TestMethod]
    public void DefaultsWithoutATheme()
    {
        using var strip = new DrawingTabStrip();
        Assert.AreSame(DrawingTabStrip.HorizontalPanel, strip.ItemsPanel);
        Assert.IsTrue((strip.SelectionMode & SelectionMode.AlwaysSelected) != 0);
    }
}
