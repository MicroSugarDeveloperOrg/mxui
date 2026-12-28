using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingMenuHoverRetirementTests
{
    private sealed class Mounted : IDisposable
    {
        internal readonly DrawingScene Scene = new() { AnimationsEnabled = false };
        internal readonly DrawingMenu Menu = new() { SubMenuTrigger = DrawingMenuOpenTrigger.Hover };
        internal readonly DrawingMenuItem File = new() { Header = "File", MinWidth = 90 };
        internal readonly DrawingMenuItem Action = new() { Header = "Run" };
        private readonly IDisposable _styles;
        internal Mounted()
        {
            File.Items.Add(Action); Menu.Items.Add(File); Scene.Children.Add(Menu);
            _styles = AntDesignStyles.Attach(Scene);
            Scene.Arrange(new Rect(0, 0, 480, 360)); Menu.Arrange(new Rect(0, 0, 400, 40));
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
        }
        internal void Move(double x, double y) => Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = x, Y = y });
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); Menu.Dispose(); File.Dispose(); Action.Dispose(); }
    }

    [TestMethod]
    public void FocusRetirementDoesNotRequireTwoMouseEntriesToReopenMenu()
    {
        using var view = new Mounted();
        view.Move(20, 20); Assert.IsTrue(view.File.IsSubMenuOpen);
        view.Scene.OnLostFocus(EventArgs.Empty); Assert.IsFalse(view.File.IsSubMenuOpen);
        view.Scene.OnGotFocus(EventArgs.Empty);
        view.Move(20, 20);
        Assert.IsTrue(view.File.IsSubMenuOpen, "Retiring mouse presence must also retire the old hover suppression.");
    }

    [TestMethod]
    [DataRow(PointerDeviceType.Mouse)]
    [DataRow(PointerDeviceType.Unknown)]
    public void RetiredHoverEpisodeAllowsTheNextMouseEntry(PointerDeviceType exitDevice)
    {
        using var view = new Mounted(); view.Move(20, 20);
        view.Menu.InputSession.Cancel(); Assert.IsFalse(view.File.IsSubMenuOpen);
        view.File.OnPointerExited(new(PointerPhase.Exited, exitDevice));
        view.File.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse));
        Assert.IsTrue(view.File.IsSubMenuOpen);
    }

    [TestMethod]
    public void EscapeKeepsMenuClosedUntilTheMouseActuallyLeaves()
    {
        using var view = new Mounted(); view.Move(20, 20);
        view.Scene.OnKeyDown(new(Key.Escape)); view.Scene.OnKeyUp(new(Key.Escape));
        Assert.IsFalse(view.File.IsSubMenuOpen);
        view.Move(21, 20); Assert.IsFalse(view.File.IsSubMenuOpen);
        view.Move(450, 200); view.Move(20, 20); Assert.IsTrue(view.File.IsSubMenuOpen);
    }

    [TestMethod]
    public void CommandAfterMouseLeftTheHeaderCanReopenOnTheFirstReturn()
    {
        using var view = new Mounted(); var executions = 0;
        view.Action.Click += (_, _) => executions++;
        for (var cycle = 0; cycle < 3; cycle++)
        {
            view.Move(20, 20); Assert.IsTrue(view.File.IsSubMenuOpen);
            // Moving onto a popup or outside the owner surface ends header hover
            // before its command closes the menu. There is no later exit to wait for.
            view.Move(450, 200); Assert.IsFalse(view.Scene.IsMouseOver(view.File));
            view.Action.OnClick(new ClickEventArgs(isKeyboardOriginated: false)); Assert.IsFalse(view.File.IsSubMenuOpen);
            Assert.AreEqual(cycle + 1, executions);
        }
        view.Move(20, 20); Assert.IsTrue(view.File.IsSubMenuOpen);
    }

    [TestMethod]
    public void KeyboardOnlyCloseIgnoresSyntheticEntryUntilMouseExit()
    {
        using var view = new Mounted();
        view.File.OpenSubMenu(); Assert.IsTrue(view.File.IsSubMenuOpen);
        view.Menu.Close(); Assert.IsFalse(view.File.IsSubMenuOpen);
        view.File.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse));
        Assert.IsFalse(view.File.IsSubMenuOpen);
        view.File.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        view.Move(20, 20); Assert.IsTrue(view.File.IsSubMenuOpen);
    }

    [TestMethod]
    public void FocusLossAfterMouseLeftDoesNotSuppressItsReturn()
    {
        using var view = new Mounted(); view.Move(20, 20); view.Move(450, 200);
        view.Scene.OnLostFocus(EventArgs.Empty); Assert.IsFalse(view.File.IsSubMenuOpen);
        view.Scene.OnGotFocus(EventArgs.Empty); view.Move(20, 20);
        Assert.IsTrue(view.File.IsSubMenuOpen);
    }

    [TestMethod]
    public void AnUnrelatedTouchExitDoesNotReleaseMouseSuppression()
    {
        using var view = new Mounted(); view.Move(20, 20); view.Menu.Close();
        view.File.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Touch));
        view.File.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse));
        Assert.IsFalse(view.File.IsSubMenuOpen);
        view.File.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        view.File.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse));
        Assert.IsTrue(view.File.IsSubMenuOpen);
    }
}
