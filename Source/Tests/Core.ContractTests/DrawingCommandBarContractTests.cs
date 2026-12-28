using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML CommandBar family on top of the toolbar: primary / secondary commands, overflow state, labels.</summary>
[TestClass]
public class DrawingCommandBarContractTests
{
    private static DrawingCommandBarButton Command(string label) => new() { Label = label, Width = 60, Height = 40 };

    [TestMethod]
    public void SecondaryCommandsLiveInTheOverflowAndCommandsKnowIt()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var bar = new DrawingCommandBar { Content = new DrawingTextBlock { Text = "Title" } };
        var save = Command("Save"); var share = Command("Share"); var settings = Command("Settings");
        bar.PrimaryCommands.Add(save); bar.PrimaryCommands.Add(share); bar.SecondaryCommands.Add(settings);
        scene.Children.Add(bar); bar.Arrange(new Rect(0, 0, 800, 48)); bar.UpdateLayout();

        Assert.IsTrue(DomNativeControlPolicy.IsSupported(bar));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(save));
        Assert.AreEqual("Save", ((IDrawingSemanticElement)save).SemanticName);
        Assert.IsTrue(bar.HasSecondaryCommands);
        Assert.AreEqual(3, bar.Items.Count, "Primary then secondary commands become the toolbar's items.");
        Assert.AreEqual(DrawingToolBarOverflowMode.Always, DrawingToolBar.GetOverflowMode(settings));
        CollectionAssert.Contains(bar.OverflowItems.ToList(), settings);
        Assert.IsTrue(settings.IsInOverflow); Assert.IsFalse(save.IsInOverflow);
        Assert.IsTrue(bar.IsOverflowButtonVisible, "Auto: visible with overflow items.");
        CollectionAssert.Contains(settings.StyleStates.ToList(), "overflow");

        bar.SecondaryCommands.Clear(); bar.UpdateLayout();
        Assert.IsFalse(settings.IsInOverflow); Assert.IsFalse(bar.IsOverflowButtonVisible);
        bar.OverflowButtonVisibility = CommandBarOverflowButtonVisibility.Visible;
        Assert.IsTrue(bar.IsOverflowButtonVisible);
        settings.Dispose();
    }

    [TestMethod]
    public void DynamicOverflowCanBeTurnedOff()
    {
        using var bar = new DrawingCommandBar { IsDynamicOverflowEnabled = false };
        var a = Command("A"); bar.PrimaryCommands.Add(a);
        Assert.AreEqual(DrawingToolBarOverflowMode.Never, DrawingToolBar.GetOverflowMode(a));
        bar.IsDynamicOverflowEnabled = true;
        Assert.AreEqual(DrawingToolBarOverflowMode.Auto, DrawingToolBar.GetOverflowMode(a));
    }

    [TestMethod]
    public void LabelPositionFollowsTheBarUnlessSet()
    {
        using var bar = new DrawingCommandBar { DefaultLabelPosition = CommandBarDefaultLabelPosition.Right };
        var follow = Command("A"); var own = Command("B"); own.LabelPosition = CommandBarDefaultLabelPosition.Collapsed;
        var toggle = new DrawingCommandBarToggleButton { Label = "T" };
        bar.PrimaryCommands.Add(follow); bar.PrimaryCommands.Add(own); bar.PrimaryCommands.Add(toggle);
        Assert.AreEqual(CommandBarDefaultLabelPosition.Right, follow.EffectiveLabelPosition);
        Assert.AreEqual(CommandBarDefaultLabelPosition.Collapsed, own.EffectiveLabelPosition);
        Assert.AreEqual(CommandBarDefaultLabelPosition.Right, toggle.EffectiveLabelPosition);
        CollectionAssert.Contains(follow.StyleStates.ToList(), "label-right");
        bar.DefaultLabelPosition = CommandBarDefaultLabelPosition.Bottom;
        Assert.AreEqual(CommandBarDefaultLabelPosition.Bottom, follow.EffectiveLabelPosition);
    }

    [TestMethod]
    public void OpenStateRaisesEvents()
    {
        using var bar = new DrawingCommandBar();
        var log = new List<string>();
        bar.Opening += (_, _) => log.Add("opening"); bar.Opened += (_, _) => log.Add("opened");
        bar.Closing += (_, _) => log.Add("closing"); bar.Closed += (_, _) => log.Add("closed");
        bar.IsOpen = true; bar.IsOpen = false;
        CollectionAssert.AreEqual(new[] { "opening", "opened", "closing", "closed" }, log);
    }

    [TestMethod]
    public void XamlCommandsCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingCommandBar xmlns="urn:mxui:drawing" DefaultLabelPosition="Right">
              <DrawingCommandBar.Content><DrawingTextBlock Text="Docs" /></DrawingCommandBar.Content>
              <DrawingCommandBarButton Label="Save" />
              <DrawingCommandBarSeparator />
              <DrawingCommandBarToggleButton Label="Bold" />
              <DrawingCommandBar.SecondaryCommands>
                <DrawingCommandBarButton Label="Settings" />
              </DrawingCommandBar.SecondaryCommands>
            </DrawingCommandBar>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".SecondaryCommands.Add(");
        StringAssert.Contains(result.Generated, ".PrimaryCommands.Add(");

        var explicitPrimary = TemplatePartAliasContractTests.Compile("""
            <DrawingCommandBar xmlns="urn:mxui:drawing">
              <DrawingCommandBar.PrimaryCommands><DrawingCommandBarButton Label="Save" /></DrawingCommandBar.PrimaryCommands>
            </DrawingCommandBar>
            """);
        Assert.AreEqual(0, explicitPrimary.Code, "The content collection can also be written as a property element. " + explicitPrimary.Errors);
    }

    [TestMethod]
    public void ItemWidthsFollowEachCommandsLabelPositionAndYieldToLocalWidth()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var bar = new DrawingCommandBar { IsDynamicOverflowEnabled = false };
        var save = new DrawingCommandBarButton { Label = "Save" }; var pin = new DrawingCommandBarToggleButton { Label = "Pin", LabelPosition = CommandBarDefaultLabelPosition.Right };
        var fixedWidth = new DrawingCommandBarButton { Label = "Fixed", Width = 33 };
        var settings = new DrawingCommandBarButton { Label = "Settings" };
        bar.PrimaryCommands.Add(save); bar.PrimaryCommands.Add(pin); bar.PrimaryCommands.Add(fixedWidth); bar.SecondaryCommands.Add(settings);
        scene.Children.Add(bar); bar.Arrange(new Rect(0, 0, 800, 48)); bar.UpdateLayout();
        Assert.AreEqual(0d, save.ItemWidth, "Default 0: commands size to content.");
        bar.ItemWidthBottom = 70; bar.ItemWidthRight = 102; bar.ItemWidthCollapsed = 42;
        bar.Arrange(new Rect(0, 0, 800, 48)); bar.UpdateLayout();
        Assert.AreEqual(70d, save.ItemWidth); Assert.AreEqual(70d, save.Width, "The theme applies ItemWidth.");
        Assert.AreEqual(102d, pin.ItemWidth); Assert.AreEqual(102d, pin.Width);
        Assert.AreEqual(33d, fixedWidth.Width, "A local Width wins over the theme.");
        Assert.AreEqual(0d, settings.ItemWidth, "Overflow menu items keep their own width.");
        bar.DefaultLabelPosition = CommandBarDefaultLabelPosition.Collapsed;
        Assert.AreEqual(42d, save.ItemWidth); Assert.AreEqual(102d, pin.ItemWidth, "An explicit LabelPosition keeps its own width.");
        scene.Children.Remove(bar); bar.Dispose();
    }
}
