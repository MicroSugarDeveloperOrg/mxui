using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 batch 4: tap events, Expander Expanding/Collapsing, ListBox ItemContainerTheme / ItemCount.</summary>
[TestClass]
public class P4EventsContractTests
{
    private static PointerEventArgs Mouse(PointerPhase phase, double x, double y, MouseButton button = MouseButton.Left) =>
        new(phase, PointerDeviceType.Mouse) { X = x, Y = y, Button = button };

    [TestMethod]
    public void TapsDoubleTapsAndRightTapsBubble()
    {
        using var scene = new DrawingScene();
        var outer = new DrawingStack(); var inner = new DrawingButton { Width = 100, Height = 100, Content = "t", HorizontalAlignment = HorizontalAlignment.Left };
        outer.Children.Add(inner); scene.Children.Add(outer);
        scene.Measure(200, 200); scene.Arrange(new Rect(0, 0, 200, 200)); outer.Measure(200, 200); outer.Arrange(new Rect(0, 0, 200, 200)); scene.OnLoaded();
        var log = new List<string>();
        inner.Tapped += (_, _) => log.Add("tap");
        outer.Tapped += (sender, _) => log.Add(ReferenceEquals(sender, outer) ? "outer-tap" : "?");
        inner.DoubleTapped += (_, _) => log.Add("double");
        inner.RightTapped += (_, _) => log.Add("right");

        Assert.AreSame(inner, scene.HitTest(new Point(10, 10)));
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 10, 10)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 11, 11));
        CollectionAssert.AreEqual(new[] { "tap", "outer-tap" }, log, "Tapped bubbles from the tapped element.");
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 10, 10)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 10, 10));
        CollectionAssert.Contains(log, "double", "A second quick tap is a double tap.");

        log.Clear();
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 10, 10)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 60, 60));
        CollectionAssert.DoesNotContain(log, "tap", "Moving past the slop is not a tap.");
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 20, 20, MouseButton.Right));
        CollectionAssert.Contains(log, "right");
    }

    [TestMethod]
    public void ExpanderExpandingAndCollapsingCanCancel()
    {
        using var expander = new DrawingExpander();
        var cancel = true;
        expander.Expanding += (_, e) => e.Cancel = cancel;
        expander.IsExpanded = true;
        Assert.IsFalse(expander.IsExpanded);
        cancel = false; expander.IsExpanded = true;
        Assert.IsTrue(expander.IsExpanded);
        expander.Collapsing += (_, e) => e.Cancel = true;
        expander.IsExpanded = false;
        Assert.IsTrue(expander.IsExpanded, "A canceled Collapsing keeps it expanded.");
    }

    [TestMethod]
    public void ItemContainerThemeStylesGeneratedRows()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var theme = new DrawingControlTheme(typeof(DrawingListBoxItem));
        var list = new DrawingListBox { Width = 200, Height = 200, ItemContainerTheme = theme };
        list.Items.Add("a"); list.Items.Add("b");
        scene.Children.Add(list); list.Arrange(new Rect(0, 0, 200, 200)); list.UpdateLayout();
        var rows = DrawingTemplatedControl.EnumerateGeneratedTree(list).OfType<DrawingListBoxItem>().ToList();
        Assert.AreEqual(2, rows.Count);
        Assert.IsTrue(rows.All(row => ReferenceEquals(row.Theme, theme)));
        Assert.AreEqual(2, list.ItemCount);
        var other = new DrawingControlTheme(typeof(DrawingListBoxItem));
        list.ItemContainerTheme = other;
        Assert.IsTrue(rows.All(row => ReferenceEquals(row.Theme, other)), "Changing the theme restyles realized rows.");
    }
}
