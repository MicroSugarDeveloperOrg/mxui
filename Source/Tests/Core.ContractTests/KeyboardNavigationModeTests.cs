using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard KeyboardNavigation.TabNavigation on drawing containers.</summary>
[TestClass]
public sealed class KeyboardNavigationModeTests
{
    private sealed class Layout : IDisposable
    {
        public readonly DrawingScene Scene = new(null);
        public readonly DrawingButton Before, After, First, Second, Third;
        public readonly DrawingStack Group = new();
        public Layout(KeyboardNavigationMode mode)
        {
            var root = new DrawingStack(); Scene.Children.Add(root);
            Before = Add(root); DrawingKeyboardNavigation.SetTabNavigation(Group, mode); root.Children.Add(Group);
            First = Add(Group); Second = Add(Group); Third = Add(Group); After = Add(root);
            Scene.Arrange(new Rect(0, 0, 400, 400)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
        }
        private static DrawingButton Add(DrawingStack parent)
        { var button = new DrawingButton { Theme = null, Width = 100, Height = 30 }; parent.Children.Add(button); button.Arrange(new Rect(0, 0, 100, 30)); return button; }
        public IDrawingElement? Tab(bool back = false)
        { Scene.OnKeyDown(new KeyEventArgs(Key.Tab, back ? ModifierKeys.Shift : ModifierKeys.None)); return Scene.FocusedElement; }
        public void Dispose() => Scene.Dispose();
    }

    [TestMethod]
    public void ContinueTraversesThroughTheContainer()
    {
        using var l = new Layout(KeyboardNavigationMode.Continue); l.Third.Focus();
        Assert.AreSame(l.After, l.Tab());
    }

    [TestMethod]
    public void CycleWrapsInsideTheContainer()
    {
        using var l = new Layout(KeyboardNavigationMode.Cycle); l.Third.Focus();
        Assert.AreSame(l.First, l.Tab(), "Tab from the last descendant wraps to the first.");
        Assert.AreSame(l.Third, l.Tab(back: true), "Shift+Tab from the first wraps to the last.");
    }

    [TestMethod]
    public void ContainedStopsAtTheEdges()
    {
        using var l = new Layout(KeyboardNavigationMode.Contained); l.Third.Focus();
        Assert.AreSame(l.Third, l.Tab(), "Tab stays on the last descendant.");
        l.First.Focus(); Assert.AreSame(l.First, l.Tab(back: true));
    }

    [TestMethod]
    public void OnceIsASingleStopReturningToTheLastFocused()
    {
        using var l = new Layout(KeyboardNavigationMode.Once); l.Before.Focus();
        Assert.AreSame(l.First, l.Tab(), "Entering lands on the first descendant.");
        Assert.AreSame(l.After, l.Tab(), "The next Tab leaves the container.");
        l.Second.Focus(); l.Before.Focus();
        Assert.AreSame(l.Second, l.Tab(), "Re-entering returns to the last focused descendant.");
    }

    [TestMethod]
    public void NoneSkipsTheDescendants()
    {
        using var l = new Layout(KeyboardNavigationMode.None); l.Before.Focus();
        Assert.AreSame(l.After, l.Tab());
    }
}
