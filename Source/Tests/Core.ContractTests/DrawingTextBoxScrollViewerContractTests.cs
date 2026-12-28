using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// TextBox with the standard template shape &lt;ScrollViewer x:Name="PART_ScrollViewer"&gt;&lt;TextPresenter x:Name="PART_TextPresenter"/&gt;:
/// the viewer shows the editor's own text extent and drives the editor's own offsets; caret reveal is pushed back.
/// </summary>
[TestClass]
public sealed class DrawingTextBoxScrollViewerContractTests
{
    private static DrawingControlTemplate Hosted(bool wrapPresenter = false) => new(_ =>
    {
        var viewer = new DrawingScrollViewer();
        var presenter = new DrawingTextBoxPresenter();
        if (wrapPresenter) { var stack = new DrawingStack(); stack.Children.Add(presenter); viewer.Content = stack; }
        else viewer.Content = presenter;
        return viewer;
    }, context =>
    {
        var viewer = (DrawingScrollViewer)context.Root;
        context.RegisterName("PART_ScrollViewer", viewer);
        context.RegisterName("PART_TextPresenter", viewer.Content is DrawingStack stack ? stack.Children[0] : viewer.Content!);
    });

    private sealed class Fixture : IDisposable
    {
        public readonly DrawingScene Scene = new();
        public readonly DrawingTextBox Box;
        private readonly IDrawingContext _drawing;
        public Fixture(IDrawingContext drawing, int rows = 20)
        {
            _drawing = drawing;
            Box = new DrawingTextBox { AcceptsReturn = true, Template = Hosted(), LineHeight = 24,
                Text = string.Join("\n", Enumerable.Range(0, rows).Select(index => $"row{index:00}")) };
            Scene.Children.Add(Box); Scene.Arrange(new Rect(0, 0, 160, 120)); Box.Arrange(new Rect(0, 0, 160, 120));
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Box.UpdateLayout(); Paint();
        }
        public DrawingScrollViewer Viewer => Box.ScrollViewer!;
        public void Paint() { Box.DrawTemplateContent(_drawing); Box.UpdateLayout(); }
        public void Dispose() { Scene.Children.Remove(Box); Box.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void TheViewerShowsTheEditorTextExtentAndDrivesItsOffsets()
    {
        TestSnapshots.Capture(160, 120, drawing =>
        {
            using var f = new Fixture(drawing);
            Assert.IsNotNull(f.Box.ScrollViewer, "PART_ScrollViewer hosting PART_TextPresenter is recognized.");
            Assert.AreEqual(20 * 24d, f.Viewer.ExtentHeight, 1, "The viewer's extent is the editor's text height.");
            Assert.IsTrue(f.Viewer.ScrollableExtent > 0);

            f.Box.Selection = new TextSelection(0, 0); f.Paint();
            var top = f.Box.CaretBounds!.Value.Y;
            f.Viewer.ScrollTo(0, 100); f.Paint();
            Assert.AreEqual(100d, f.Viewer.VerticalOffset, 1e-9);
            Assert.AreEqual(top - 100, f.Box.CaretBounds!.Value.Y, 1, "The viewer's offset is the editor's own scroll offset.");
        });
    }

    [TestMethod]
    public void CaretRevealIsPushedBackToTheViewer()
    {
        TestSnapshots.Capture(160, 120, drawing =>
        {
            using var f = new Fixture(drawing);
            f.Box.Focus();
            f.Box.Selection = new TextSelection(f.Box.Text.Length, 0); f.Paint(); f.Paint();
            Assert.IsTrue(f.Viewer.VerticalOffset > 0, "Moving the caret to the end scrolls the viewer.");
            Assert.AreEqual(f.Viewer.ScrollableExtent, f.Viewer.VerticalOffset, 1);
            var caret = f.Box.CaretBounds!.Value;
            Assert.IsTrue(caret.Bottom <= 120 + 1, "The caret is visible inside the text viewport.");
        });
    }

    [TestMethod]
    public void TheViewerOwnsTheWheelAndMousePressesStillEditText()
    {
        TestSnapshots.Capture(160, 120, drawing =>
        {
            using var f = new Fixture(drawing);
            f.Scene.OnPointerWheelChanged(new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 40, Y = 40, DeltaY = -48 });
            f.Paint();
            Assert.IsTrue(f.Viewer.VerticalOffset > 0, "The wheel scrolls through the viewer.");
            var offset = f.Viewer.VerticalOffset;

            static PointerEventArgs Mouse(PointerPhase phase, double y) => new(phase, PointerDeviceType.Mouse) { X = 10, Y = y, Button = MouseButton.Left, PointerId = 3 };
            f.Scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 40)); f.Paint();
            f.Scene.OnPointerReleased(Mouse(PointerPhase.Released, 40)); f.Paint();
            Assert.IsTrue(f.Box.IsFocused, "Pressing the text area focuses the editor.");
            var line = (int)((40 + offset) / 24);
            var expected = f.Box.Text.IndexOf($"row{line:00}", StringComparison.Ordinal);
            Assert.IsTrue(f.Box.Selection.Start >= expected && f.Box.Selection.Start <= expected + 5,
                $"A press over the scrolled text places the caret on the line under the pointer (line {line}, caret {f.Box.Selection.Start}).");
            Assert.AreEqual(offset, f.Viewer.VerticalOffset, 1e-9, "Clicking does not scroll.");
        });
    }

    [TestMethod]
    public void TemplatesWithoutTheViewerKeepInternalScrollingAndAWrappedPresenterIsRejected()
    {
        using var plain = new DrawingTextBox { AcceptsReturn = true };
        plain.Arrange(new Rect(0, 0, 100, 60)); plain.UpdateLayout();
        Assert.IsNull(plain.ScrollViewer);

        using var wrapped = new DrawingTextBox { AcceptsReturn = true };
        Assert.Throws<InvalidOperationException>(() => { wrapped.Template = Hosted(wrapPresenter: true); wrapped.Arrange(new Rect(0, 0, 100, 60)); wrapped.UpdateLayout(); });
    }
}
