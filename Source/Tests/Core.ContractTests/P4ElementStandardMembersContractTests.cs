using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: Control.ContextFlyout, InputElement.ContextRequested, Visual.Bounds, Layoutable.LayoutUpdated.</summary>
[TestClass]
public class P4ElementStandardMembersContractTests
{
    [TestMethod]
    public void ContextRequestOpensTheContextFlyoutUnlessHandled()
    {
        using var scene = new DrawingScene();
        using var anchor = new DrawingButton { Width = 100, Height = 40, Margin = new Thickness(20, 20, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        using var flyout = new DrawingFlyout { Content = new DrawingTextBlock { Text = "Actions" } };
        anchor.ContextFlyout = flyout;
        scene.Content = anchor; // the scene arranges and hit-tests its Content
        scene.Arrange(new Rect(0, 0, 360, 260)); scene.OnLoaded(); scene.UpdateLayout();

        var requests = 0; var handle = true;
        anchor.ContextRequested += (_, e) => { requests++; e.Handled = handle; };
        Assert.IsTrue(scene.TryOpenContextMenu(new Point(40, 30)), "A handled request counts as handled.");
        Assert.AreEqual(1, requests);
        Assert.IsFalse(flyout.IsOpen, "Handling ContextRequested suppresses the flyout.");

        handle = false;
        Assert.IsTrue(scene.TryOpenContextMenu(new Point(40, 30)));
        Assert.AreEqual(2, requests);
        Assert.IsTrue(flyout.IsOpen, "The ContextFlyout opens at its control.");
        Assert.AreSame(anchor, flyout.PlacementTarget);
        flyout.Hide();
        anchor.ContextFlyout = null;
        Assert.IsFalse(scene.TryOpenContextMenu(new Point(40, 30)), "Without a menu or flyout nothing opens.");
    }

    [TestMethod]
    public void BoundsIsTheArrangedRectAndLayoutUpdatedFollowsScenePasses()
    {
        using var scene = new DrawingScene();
        using var child = new DrawingBorder { Width = 50, Height = 30 };
        scene.Content = child; // the scene arranges its Content
        var updates = 0;
        child.LayoutUpdated += (_, _) => updates++;
        scene.Arrange(new Rect(0, 0, 200, 100)); scene.OnLoaded();
        scene.UpdateLayout();
        Assert.AreEqual(child.LayoutRect, child.Bounds);
        Assert.AreEqual(50, child.Bounds.Width);
        Assert.IsTrue(updates >= 1, "A completed scene layout pass raises LayoutUpdated.");
        var before = updates;
        child.Width = 80;
        scene.UpdateLayout();
        Assert.IsTrue(updates > before);
        Assert.AreEqual(80, child.Bounds.Width);
    }
}
