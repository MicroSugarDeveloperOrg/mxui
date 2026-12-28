using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: LayoutTransformControl.LayoutTransform, MenuItem PointerEnteredItem / PointerExitedItem.</summary>
[TestClass]
public class P4LayoutAndMenuMembersContractTests
{
    [TestMethod]
    public void LayoutTransformObjectSwapsTheLayoutBoxAndFollowsItsChanges()
    {
        using var child = new DrawingBorder { Width = 100, Height = 40 };
        var rotate = new RotateTransform { Angle = 90 };
        using var control = new DrawingLayoutTransformControl { Child = child, LayoutTransform = rotate };
        control.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(40, control.DesiredSize.Width, 1e-6); Assert.AreEqual(100, control.DesiredSize.Height, 1e-6);
        rotate.Angle = 0;
        control.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(100, control.DesiredSize.Width, 1e-6, "A change of the transform object re-measures.");
        control.LayoutTransform = null;
        rotate.Angle = 90;
        control.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(100, control.DesiredSize.Width, 1e-6, "A detached transform object no longer affects layout.");
    }

    [TestMethod]
    public void MenuItemPointerItemEventsBubbleToTheMenu()
    {
        using var scene = new DrawingScene(); using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu();
        var item = new DrawingMenuItem { Header = "File" }; menu.Items.Add(item);
        scene.Children.Add(menu); scene.Arrange(new Rect(0, 0, 400, 200)); menu.Arrange(new Rect(0, 0, 400, 30)); scene.OnLoaded(); scene.UpdateLayout();
        var ancestor = false; for (var p = item.VisualParent; p is not null; p = p.VisualParent) ancestor |= ReferenceEquals(p, menu);
        Assert.IsTrue(ancestor, "The item is in the menu visual tree.");
        var log = new List<string>();
        item.PointerEnteredItem += (_, _) => log.Add("item entered");
        using var entered = DrawingTree.AddHandler(menu, DrawingMenuItem.PointerEnteredItemEvent, (_, e) => log.Add("menu entered"));
        using var exited = DrawingTree.AddHandler(menu, DrawingMenuItem.PointerExitedItemEvent, (_, e) => log.Add("menu exited"));
        item.OnPointerEntered(new PointerEventArgs(PointerPhase.Entered, PointerDeviceType.Mouse) { X = 5, Y = 5 });
        item.OnPointerExited(new PointerEventArgs(PointerPhase.Exited, PointerDeviceType.Mouse) { X = 50, Y = 5 });
        CollectionAssert.AreEqual(new[] { "item entered", "menu entered", "menu exited" }, log);
    }
}
