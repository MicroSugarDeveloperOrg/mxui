using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XYFocus directional navigation.</summary>
[TestClass]
public sealed class XYFocusTests
{
    private sealed class Grid : IDisposable
    {
        public readonly DrawingScene Scene = new(null);
        public readonly DrawingPanel Root = new();
        public readonly DrawingButton A, B, C, Far;
        public Grid(XYFocusNavigationModes modes)
        {
            Scene.Children.Add(Root); DrawingXYFocus.SetNavigationModes(Root, modes);
            A = Add(0, 0); B = Add(150, 0); C = Add(0, 100); Far = Add(400, 300); // Far: down-right, overlapping neither axis
            Scene.Arrange(new Rect(0, 0, 600, 400)); Root.Arrange(new Rect(0, 0, 600, 400));
            A.Arrange(new Rect(0, 0, 100, 40)); B.Arrange(new Rect(150, 0, 100, 40)); C.Arrange(new Rect(0, 100, 100, 40)); Far.Arrange(new Rect(400, 300, 100, 40));
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
        }
        private DrawingButton Add(double x, double y) { var b = new DrawingButton { Theme = null, Width = 100, Height = 40 }; Root.Children.Add(b); return b; }
        public IDrawingElement? Press(Key key) { var e = new KeyEventArgs(key); Scene.OnKeyDown(e); return Scene.FocusedElement; }
        public void Dispose() => Scene.Dispose();
    }

    [TestMethod]
    public void ArrowsMoveToTheNearestElementInThatDirection()
    {
        using var g = new Grid(XYFocusNavigationModes.Keyboard); g.A.Focus();
        Assert.AreSame(g.B, g.Press(Key.Right));
        Assert.AreSame(g.A, g.Press(Key.Left));
        Assert.AreSame(g.C, g.Press(Key.Down));
        Assert.AreSame(g.A, g.Press(Key.Up));
        Assert.AreSame(g.A, g.Press(Key.Up), "Nothing above: focus stays.");
    }

    [TestMethod]
    public void DisabledLeavesArrowsAlone()
    {
        using var g = new Grid(XYFocusNavigationModes.Disabled); g.A.Focus();
        Assert.AreSame(g.A, g.Press(Key.Right));
    }

    [TestMethod]
    public void ExplicitTargetsWinAndProjectionIgnoresNonOverlapping()
    {
        using var g = new Grid(XYFocusNavigationModes.Enabled); g.C.Focus();
        // From C, Right has no overlapping candidate: Auto falls back to the nearest by direction distance (B), Projection finds nothing.
        Assert.AreSame(g.B, g.Press(Key.Right));
        g.C.Focus(); DrawingXYFocus.SetRightNavigationStrategy(g.C, XYFocusNavigationStrategy.Projection);
        Assert.AreSame(g.C, g.Press(Key.Right));
        DrawingXYFocus.SetRight(g.C, g.B);
        Assert.AreSame(g.B, g.Press(Key.Right), "An explicit XYFocus.Right target wins.");
    }

    [TestMethod]
    public void NavigationModesCompileFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingXYFocus.NavigationModes="Keyboard,Gamepad" DrawingXYFocus.DownNavigationStrategy="RectilinearDistance" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "XYFocusNavigationStrategy.RectilinearDistance");
    }
}
