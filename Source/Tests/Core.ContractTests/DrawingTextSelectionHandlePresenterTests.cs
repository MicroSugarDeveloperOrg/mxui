using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextSelectionHandlePresenterTests
{
    [TestMethod, DataRow(false), DataRow(true)]
    public void CustomPresentationReceivesBothEndpointsAndExpiresAfterPainting(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextSelectionHandleStyleTests.Fixture(drawing, editor);
            var presenter = new Probe(); Set(fixture.Owner, presenter); fixture.Begin();
            Assert.AreEqual(2, presenter.Frames.Count); Assert.IsTrue(presenter.Starts[0]); Assert.IsFalse(presenter.Starts[1]);
            Assert.IsTrue(presenter.Bounds.All(rect => rect.Width == fixture.Style.SelectionHandleSize));
            Assert.AreEqual(0, fixture.Context.Ellipses.Count, "The default circle must not paint behind a custom shape.");
            foreach (var frame in presenter.Frames)
            { Assert.IsFalse(frame.IsActive); Assert.ThrowsExactly<ObjectDisposedException>(() => _ = frame.Brush); }
            Assert.AreEqual(0, fixture.Context.SaveDepth); Assert.AreSame(fixture.Owner, fixture.Scene.FocusedElement);
            Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible);
            var end = presenter.Bounds.Last(); fixture.Press(new Point(end.X + end.Width / 2, end.Y + end.Height / 2));
            Assert.IsTrue(fixture.Source.IsTouchSelectionDragging);
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void ReplacingOrClearingThePresenterDoesNotRetainOldCallbacks(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextSelectionHandleStyleTests.Fixture(drawing, editor);
            var old = new Probe(); Set(fixture.Owner, old); fixture.Begin();
            var next = new Probe(); Set(fixture.Owner, next); fixture.Draw();
            Assert.AreEqual(2, old.Frames.Count); Assert.AreEqual(2, next.Frames.Count);
            Set(fixture.Owner, null); fixture.Draw(); Assert.AreEqual(2, next.Frames.Count); Assert.AreEqual(2, fixture.Context.Ellipses.Count);
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void ReentrantOwnerRetirementInvalidatesTheFrameAndSkipsTheOtherEndpoint(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextSelectionHandleStyleTests.Fixture(drawing, editor);
            var presenter = new Probe { DuringDraw = frame => { fixture.Owner.Dispose(); Assert.IsFalse(frame.IsActive); } };
            Set(fixture.Owner, presenter); fixture.Begin();
            Assert.AreEqual(1, presenter.Frames.Count); Assert.AreEqual(0, fixture.Context.SaveDepth);
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void PresenterFailuresStillRestoreDrawingStateAndRetireTheirFrame(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextSelectionHandleStyleTests.Fixture(drawing, editor);
            fixture.Begin();
            var presenter = new Probe { DuringDraw = _ => throw new InvalidOperationException("test painter") }; Set(fixture.Owner, presenter);
            Assert.ThrowsExactly<InvalidOperationException>(() => fixture.Draw());
            Assert.IsFalse(presenter.Frames.Single().IsActive); Assert.AreEqual(0, fixture.Context.SaveDepth);
        });
    }

    [TestMethod]
    public void AStatelessPresenterCanBeSharedAcrossBothKindsOfControl()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var block = new DrawingTextSelectionHandleStyleTests.Fixture(drawing, false);
            using var box = new DrawingTextSelectionHandleStyleTests.Fixture(drawing, true);
            var presenter = new Probe(); Set(block.Owner, presenter); Set(box.Owner, presenter);
            block.Begin(); box.Begin(); Assert.AreEqual(4, presenter.Frames.Count);
            block.Owner.Dispose(); box.Draw(); Assert.AreEqual(6, presenter.Frames.Count);
            Assert.IsTrue(box.Style.AreSelectionHandlesVisible);
        });
    }
    private static void Set(DrawingControl owner, IDrawingTextSelectionHandlePresenter? presenter)
    { if (owner is DrawingTextBox box) box.SelectionHandlePresenter = presenter; else ((DrawingTextBlock)owner).SelectionHandlePresenter = presenter; }
    private sealed class Probe : IDrawingTextSelectionHandlePresenter
    {
        internal readonly List<IDrawingTextSelectionHandleFrame> Frames = new();
        internal readonly List<Rect> Bounds = new();
        internal readonly List<bool> Starts = new();
        internal Action<IDrawingTextSelectionHandleFrame>? DuringDraw;
        public void Draw(IDrawingContext context, IDrawingTextSelectionHandleFrame frame)
        {
            Assert.IsTrue(frame.IsActive); Frames.Add(frame); Bounds.Add(frame.Bounds); Starts.Add(frame.IsStartHandle);
            if (frame.Brush is SolidColorBrush solid) context.FillRectangle(frame.Bounds, solid.Color);
            DuringDraw?.Invoke(frame);
        }
    }
}
