using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard AutomationProperties.AccessibilityView / LiveSetting / IsOffscreenBehavior on the semantic tree.</summary>
[TestClass]
public sealed class AutomationPropertiesTests
{
    private static (DrawingScene Scene, DrawingStack Root) Scene()
    {
        var scene = new DrawingScene(null); var root = new DrawingStack(); scene.Children.Add(root);
        scene.Arrange(new Rect(0, 0, 400, 300)); root.Arrange(new Rect(0, 0, 400, 300));
        return (scene, root);
    }
    private static DrawingButton Button(DrawingStack root, string name)
    {
        var button = new DrawingButton { Theme = null, Content = name, AutomationName = name, Width = 100, Height = 30 };
        root.Children.Add(button); button.Arrange(new Rect(0, 0, 100, 30)); return button;
    }

    [TestMethod]
    public void RawViewLeavesTheElementOutButKeepsItsChildren()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var button = Button(root, "Save");
            Assert.IsTrue(DrawingSemanticTree.GetChildren(root).Contains(button));
            DrawingAutomation.SetAccessibilityView(button, AccessibilityView.Raw);
            Assert.IsFalse(DrawingSemanticTree.GetChildren(root).Contains(button), "Raw elements are not in the tree.");
            DrawingAutomation.SetAccessibilityView(button, AccessibilityView.Content);
            Assert.IsTrue(DrawingSemanticTree.GetChildren(root).Contains(button), "Control/Content keep the element.");
        }
    }

    [TestMethod]
    public void LiveNodesAnnounceNameChangesOnly()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var spoken = new List<string>();
            var button = Button(root, "Idle");
            using var bridge = new DrawingSemanticBridge(() => { }, false, spoken.Add); bridge.SetRoot(scene);
            DrawingAutomation.SetLiveSetting(button, AutomationLiveSetting.Polite);
            _ = bridge.Snapshot();
            Assert.AreEqual(0, spoken.Count, "First appearance is not announced.");
            button.AutomationName = "Saved"; button.InvalidateVisual(); _ = bridge.Snapshot();
            CollectionAssert.AreEqual(new[] { "Saved" }, spoken);
            DrawingAutomation.SetLiveSetting(button, AutomationLiveSetting.Off);
            button.AutomationName = "Again"; button.InvalidateVisual(); _ = bridge.Snapshot();
            Assert.AreEqual(1, spoken.Count, "Off nodes are not announced.");
            Assert.AreEqual(AutomationLiveSetting.Off, bridge.Snapshot().Single(n => n.Name == "Again").LiveSetting);
        }
    }

    [TestMethod]
    public void IsOffscreenFollowsTheBehavior()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var button = Button(root, "Item");
            using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
            bool Offscreen() => bridge.Snapshot().Single(n => n.Name == "Item").IsOffscreen;
            Assert.IsFalse(Offscreen());
            DrawingAutomation.SetIsOffscreenBehavior(button, IsOffscreenBehavior.Offscreen);
            Assert.IsTrue(Offscreen());
            DrawingAutomation.SetIsOffscreenBehavior(button, IsOffscreenBehavior.Onscreen);
            Assert.IsFalse(Offscreen());
        }
    }
}

[TestClass]
public sealed class AutomationPropertiesXamlTests
{
    [TestMethod]
    public void ConvertedAutomationSettingsCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingAutomation.AccessibilityView="Raw">
              <DrawingTextBlock Text="A" DrawingAutomation.LiveSetting="Assertive" DrawingAutomation.IsOffscreenBehavior="FromClip" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "AutomationLiveSetting.Assertive");
    }
}

[TestClass]
public sealed class AutomationInfoTests
{
    [TestMethod]
    public void AutomationPropertiesReachTheSemanticNode()
    {
        using var scene = new DrawingScene(null); var root = new DrawingStack(); scene.Children.Add(root);
        scene.Arrange(new Rect(0, 0, 400, 300)); root.Arrange(new Rect(0, 0, 400, 300));
        DrawingButton Add(string name) { var b = new DrawingButton { Theme = null, AutomationName = name, Width = 100, Height = 30 }; root.Children.Add(b); b.Arrange(new Rect(0, 0, 100, 30)); return b; }
        var label = Add("Label"); var save = Add("Save");
        DrawingAutomation.SetName(save, "Save document"); DrawingAutomation.SetHelpText(save, "Writes the file");
        DrawingAutomation.SetAutomationId(save, "save"); DrawingAutomation.SetLabeledBy(save, label);
        DrawingAutomation.SetHeadingLevel(save, 2); DrawingAutomation.SetLandmarkType(save, AutomationLandmarkType.Main);
        DrawingAutomation.SetPositionInSet(save, 3); DrawingAutomation.SetSizeOfSet(save, 5);
        DrawingAutomation.SetControlTypeOverride(save, AutomationControlType.CheckBox);
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var nodes = bridge.Snapshot();
        var node = nodes.Single(n => n.Name == "Save document");
        var labelNode = nodes.Single(n => n.Name == "Label");
        Assert.AreEqual(DrawingSemanticRole.CheckBox, node.Role);
        Assert.AreEqual("Writes the file", node.Automation!.HelpText);
        Assert.AreEqual("save", node.Automation.AutomationId);
        Assert.AreEqual(labelNode.Id, node.Automation.LabeledById);
        Assert.IsNull(node.Automation.LabeledBy, "Nodes carry ids, not elements.");
        Assert.AreEqual(2, node.Automation.HeadingLevel);
        Assert.AreEqual(AutomationLandmarkType.Main, node.Automation.LandmarkType);
        Assert.AreEqual(3, node.HierarchyState!.Value.PositionInSet);
        Assert.AreEqual(5, node.HierarchyState.Value.SetSize);
        Assert.IsNull(labelNode.Automation, "Elements without AutomationProperties carry no info.");
        DrawingAutomation.SetHeadingLevel(save, 12);
        Assert.AreEqual(2, DrawingAutomation.GetHeadingLevel(save), "Heading levels are 0-9.");
    }
}

[TestClass]
public sealed class AutomationInfoXamlTests
{
    [TestMethod]
    public void ConvertedAutomationPropertiesCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingAutomation.LandmarkType="Main">
              <DrawingTextBlock Text="T" DrawingAutomation.HeadingLevel="1" DrawingAutomation.Name="Title" DrawingAutomation.HelpText="h"
                                DrawingAutomation.AutomationId="t1" DrawingAutomation.ControlTypeOverride="Text" DrawingAutomation.IsRequiredForForm="True" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "AutomationLandmarkType.Main");
    }
}
