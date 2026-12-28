namespace MicroSugar.Mxui.ContractTests;

/// <summary>Native View arranges Stretch children like WPF ArrangeCore, the same rule gives drawing elements.</summary>
[TestClass]
public class NativeViewWpfAlignmentTests
{
    // A childless Border: the test fixture resolves handlers by interface (IPanel), and a Border with no child
    // measures to zero, so only View.ApplyAlignment decides the placement.
    private sealed class Leaf : Border { }

    [TestInitialize]
    public void Initialize() => TestAppContext.EnsureInitialized();

    private static Rect Place(View view, Rect slot)
    {
        view.Measure(slot.Width, slot.Height);
        view.Arrange(slot);
        return view.LayoutRect;
    }

    [TestMethod]
    public void StretchWithAnExplicitSizeIsCentredInALargerSlot()
        => Assert.AreEqual(new Rect(110, 80, 100, 40), Place(new Leaf { Width = 100, Height = 40 }, new Rect(10, 0, 300, 200)));

    [TestMethod]
    public void StretchHeldByAMaximumSizeIsCentred()
        => Assert.AreEqual(new Rect(50, 0, 200, 200), Place(new Leaf { MaxWidth = 200 }, new Rect(0, 0, 300, 200)));

    [TestMethod]
    public void OnlyTheConstrainedAxisIsCentred()
        => Assert.AreEqual(new Rect(0, 75, 300, 50), Place(new Leaf { Height = 50 }, new Rect(0, 0, 300, 200)));

    [TestMethod]
    public void StretchLargerThanTheSlotStartsAtTheLeadingEdge()
        => Assert.AreEqual(new Rect(0, 0, 400, 300), Place(new Leaf { MinWidth = 400, MinHeight = 300 }, new Rect(0, 0, 300, 200)));

    [TestMethod]
    public void ExplicitAlignmentsKeepTheirPlacement()
    {
        Assert.AreEqual(new Rect(0, 0, 100, 40), Place(new Leaf { Width = 100, Height = 40, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }, new Rect(0, 0, 300, 200)));
        Assert.AreEqual(new Rect(200, 160, 100, 40), Place(new Leaf { Width = 100, Height = 40, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom }, new Rect(0, 0, 300, 200)));
        Assert.AreEqual(new Rect(100, 80, 100, 40), Place(new Leaf { Width = 100, Height = 40, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, new Rect(0, 0, 300, 200)));
    }

    [TestMethod]
    public void StretchWithoutASizeStillFillsTheSlot()
        => Assert.AreEqual(new Rect(5, 5, 300, 200), Place(new Leaf(), new Rect(5, 5, 300, 200)));
}
