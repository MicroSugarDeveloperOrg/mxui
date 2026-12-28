using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: ScrollBar Scroll / IsExpanded / ShowDelay / HideDelay.</summary>
[TestClass]
public class P4ScrollBarMembersContractTests
{
    [TestMethod]
    public void ScrollReportsUserInteractionsOnly()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingScrollBar { Orientation = Orientation.Vertical, Minimum = 0, Maximum = 100, ViewportSize = 20, AutoHide = false };
        scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 100, 300)); bar.Arrange(new Rect(0, 0, 12, 200)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout();
        var events = new List<(ScrollEventType, double)>();
        bar.Scroll += (_, e) => events.Add((e.ScrollEventType, e.NewValue));

        bar.Value = 30;
        Assert.AreEqual(0, events.Count, "Programmatic changes are not scroll interactions.");
        Assert.IsTrue(bar.Focus());
        bar.OnKeyDown(new KeyEventArgs(Key.Down));
        bar.OnKeyDown(new KeyEventArgs(Key.PageDown));
        CollectionAssert.AreEqual(new[] { (ScrollEventType.SmallIncrement, 30 + bar.SmallChange), (ScrollEventType.LargeIncrement, 30 + bar.SmallChange + bar.LargeChange) }, events);
        events.Clear();

        bar.TemplateNameScope!.Get<DrawingRepeatButton>("PART_IncreaseButton").OnClick();
        Assert.AreEqual(ScrollEventType.SmallIncrement, events.Single().Item1);

        Assert.IsTrue(bar.IsExpanded, "Without auto-hide the presenter shows the expanded bar.");
        Assert.AreEqual(TimeSpan.Zero, bar.ShowDelay); Assert.AreEqual(TimeSpan.Zero, bar.HideDelay);
    }
}
