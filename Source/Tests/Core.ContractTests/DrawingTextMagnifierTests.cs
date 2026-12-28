using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingTextBlockTouchTests
{
    [TestMethod, DataRow(1d, 1d), DataRow(2d, 1.5d)]
    public void MagnifierReplaysTheBorrowedLayoutAtItsActualScaleWithoutRemeasuring(double dpi, double scale)
    {
        TestSnapshots.Capture((int)(400 * dpi), (int)(400 * dpi), drawing =>
        {
            using var fixture = new Fixture(drawing, "hello שלום 😀 e\u0301\nsecond line", dpi);
            fixture.Block.RenderTransform = DrawingTransform.Scaling(scale, scale);
            var spy = new MagnifierContext((IMultilineTextGeometryContext)fixture.Context);
            fixture.Draw(spy); BeginHandleDrag(fixture); fixture.Draw(spy);
            var lens = FindMagnifier(fixture.Scene)!;
            Assert.IsNotNull(lens); Assert.IsTrue(lens.IsOpen); Assert.IsFalse(lens.IsHitTestVisible);
            Assert.AreSame(fixture.Block, fixture.Scene.FocusedElement);
            Assert.AreSame(fixture.Block, lens.LogicalParent);
            var before = spy.LayoutCreations; var beforeDraws = spy.Draws; var layout = spy.LastLayout;
            lens.ZoomFactor = 2;
            var presenter = lens.TemplateNameScope!.Get<DrawingTextMagnifierPresenter>("PART_MagnifierPresenter");
            presenter.Draw(spy);
            Assert.AreEqual(before, spy.LayoutCreations, "The lens borrows the prepared layout rather than reshaping text.");
            Assert.AreEqual(beforeDraws + 1, spy.Draws); Assert.AreSame(layout, spy.LastLayout);
            Assert.AreEqual(2 * scale, spy.LastTransform.M11, 0.00001);
            Assert.AreEqual(2 * scale, spy.LastTransform.M22, 0.00001);
            Assert.AreEqual(0, spy.SaveDepth, "Text replay must restore the drawing state.");
            var invalidations = 0; lens.Invalidated += (_, _) => invalidations++;
            fixture.Block.Foreground = Brushes.Red;
            Assert.IsTrue(invalidations > 0, "The lens is outside the source's visual damage rectangle.");
            fixture.Draw(spy); presenter.Draw(spy);
            Assert.AreEqual(Colors.Red, spy.LastColor);
            Assert.IsNull(fixture.Scene.CaretBounds); Assert.IsNull(fixture.Scene.EditingState);
            Assert.AreSame(fixture.Block, fixture.Scene.GetCapturedElement(7));
            fixture.Scene.OnPointerReleased(Touch(PointerPhase.Released, SelectionScenePoint(fixture.Block, new Point(40, 20))));
            Assert.IsFalse(lens.IsOpen);
        }, dpi);
    }

    [TestMethod]
    public void MagnifierFollowsAStationaryContactWhileItsTextViewportScrolls()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, LongSelectionText); using var scroll = SelectionViewport(fixture);
            BeginHandleDrag(fixture);
            var edge = SelectionScenePoint(scroll, new Point(55, 95));
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, edge)); fixture.Draw();
            var lens = FindMagnifier(fixture.Scene)!;
            fixture.Scene.HitTest(Point.Zero); var beforeBounds = lens.LayoutRect; var end = fixture.Block.Selection.End;
            for (var i = 0; i < 6; i++) { fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20)); fixture.Draw(); }
            fixture.Scene.HitTest(Point.Zero);
            Assert.IsTrue(scroll.VerticalOffset > 0); Assert.IsTrue(fixture.Block.Selection.End > end);
            Assert.AreEqual(beforeBounds, lens.LayoutRect, "The lens follows the physical finger, not the scrolling text origin.");
            lens.TemplateNameScope!.Get<DrawingTextMagnifierPresenter>("PART_MagnifierPresenter").Draw(fixture.Context);
            Assert.AreSame(fixture.Block, fixture.Scene.GetCapturedElement(7));
        });
    }

    [TestMethod]
    public void MagnifierPlacementFlipsBelowTopContactsAndClampsAtViewportEdges()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world");
            fixture.Block.Arrange(new Rect(0, 0, 300, 120)); fixture.Draw(); BeginHandleDrag(fixture); fixture.Draw();
            var lens = FindMagnifier(fixture.Scene)!; fixture.Scene.HitTest(Point.Zero);
            Assert.IsTrue(lens.LayoutRect.Y >= 20, "There is no room above a top-edge finger.");
            Assert.IsTrue(lens.LayoutRect.X >= 0 && lens.LayoutRect.Right <= fixture.Scene.LayoutRect.Width);
            Assert.IsTrue(lens.LayoutRect.Bottom <= fixture.Scene.LayoutRect.Height);
            Assert.IsFalse(lens.IsHitTestVisible); Assert.IsFalse(lens.IsLightDismissEnabled);
            Assert.IsFalse(lens.DismissFromKey(new KeyEventArgs(Key.Escape)));
        });
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2), DataRow(3), DataRow(4), DataRow(5), DataRow(6), DataRow(7)]
    public void MagnifierClosesOnDisabledPolicyOrOwnerRetirement(int reason)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world"); BeginHandleDrag(fixture); fixture.Draw();
            var lens = FindMagnifier(fixture.Scene)!; Assert.IsTrue(lens.IsOpen);
            if (reason == 0) fixture.Block.IsSelectionMagnifierEnabled = false;
            if (reason == 1) fixture.Scene.OnPointerCancelled(Touch(PointerPhase.Cancelled, Point.Zero));
            if (reason == 2) fixture.Scene.OnLostFocus(EventArgs.Empty);
            if (reason == 3) fixture.Block.IsEnabled = false;
            if (reason == 4) fixture.Block.IsVisible = false;
            if (reason == 5) fixture.Scene.Children.Remove(fixture.Block);
            if (reason == 6) { fixture.Block.Text = "replacement"; fixture.Draw(); }
            if (reason == 7) fixture.Block.Dispose();
            fixture.Scene.HitTest(Point.Zero);
            Assert.IsFalse(lens.IsOpen); Assert.IsNull(lens.VisualParent);
        });
    }

    [TestMethod]
    public void LocalOptOutAndMouseSelectionDoNotCreateAMagnifier()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world"); fixture.Block.IsSelectionMagnifierEnabled = false;
            BeginHandleDrag(fixture); fixture.Draw(); Assert.IsNull(FindMagnifier(fixture.Scene));
            fixture.Scene.OnPointerCancelled(Touch(PointerPhase.Cancelled, Point.Zero));
            fixture.Block.IsSelectionMagnifierEnabled = true;
            fixture.Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 40, Y = 110, Button = MouseButton.Left });
            fixture.Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 100, Y = 110, Button = MouseButton.Left });
            fixture.Draw(); Assert.IsNull(FindMagnifier(fixture.Scene));
        });
    }

    [TestMethod]
    public void ThirdPartyPresenterAndStyleOverridesRetireTheirOldPresentationContext()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world"); BeginHandleDrag(fixture); fixture.Draw();
            var lens = FindMagnifier(fixture.Scene)!;
            lens.Width = 180; lens.ZoomFactor = 2.25;
            var first = new ProbeMagnifierPresenter();
            lens.Template = new DrawingControlTemplate(_ => first, context => context.RegisterName("PART_MagnifierPresenter", first));
            var old = first.Context!; Assert.IsTrue(old.IsActive);
            var next = new ProbeMagnifierPresenter();
            lens.Template = new DrawingControlTemplate(_ => next, context => context.RegisterName("PART_MagnifierPresenter", next));
            Assert.IsFalse(old.IsActive); Assert.AreEqual(1, first.Detaches);
            Assert.IsFalse(old.TryDraw(fixture.Context, next, new Rect(0, 0, 100, 40), out _));
            Assert.IsTrue(next.Context!.TryDraw(fixture.Context, next, new Rect(0, 0, 100, 40), out _));
            fixture.Draw(); Assert.AreEqual(180d, lens.Width); Assert.AreEqual(2.25, lens.ZoomFactor);
            fixture.Block.Dispose(); Assert.AreEqual(1, next.Detaches); Assert.IsFalse(next.Context.IsActive);
        });
    }

    [TestMethod]
    public void ReleasedOrStaleSourceLayoutsAreNotUsedByTheLens()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world"); BeginHandleDrag(fixture); fixture.Draw();
            var lens = FindMagnifier(fixture.Scene)!;
            var presenter = lens.TemplateNameScope!.Get<DrawingTextMagnifierPresenter>("PART_MagnifierPresenter");
            fixture.Block.ReleaseDrawingResources();
            Assert.IsFalse(fixture.Block.TryDrawMagnifiedText(fixture.Context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 2, out _));
            fixture.Draw();
            Assert.IsTrue(fixture.Block.TryDrawMagnifiedText(fixture.Context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 2, out _));
            fixture.Block.Text = "changed before paint";
            Assert.IsFalse(fixture.Block.TryDrawMagnifiedText(fixture.Context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 2, out _));
        });
    }

    private static DrawingTextMagnifier? FindMagnifier(IDrawingElement element)
    {
        if (element is DrawingTextMagnifier lens) return lens;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children) if (FindMagnifier(child) is { } found) return found;
        return null;
    }
    private sealed class ProbeMagnifierPresenter : DrawingElement, IDrawingTextMagnifierPresenter
    {
        internal IDrawingTextMagnifierPresentationContext? Context;
        internal int Detaches;
        public IDisposable Attach(IDrawingTextMagnifierPresentationContext context) { Context = context; return new Lease(this); }
        private sealed class Lease(ProbeMagnifierPresenter owner) : IDisposable
        { private bool _done; public void Dispose() { if (!_done) { _done = true; owner.Detaches++; } } }
    }
    internal sealed class MagnifierContext(IMultilineTextGeometryContext inner) : IMultilineTextGeometryContext, IBrushDrawingContext
    {
        internal int LayoutCreations, Draws, SaveDepth;
        internal TextLayout? LastLayout;
        internal Color LastColor;
        internal DrawingTransform LastTransform;
        internal Point LastOrigin;
        internal readonly List<Rect> Ellipses = new();
        internal readonly List<Color> EllipseColors = new();
        internal readonly List<Brush> PathBrushes = new();
        public TextLayout CreateTextLayout(TextLayoutRequest request) { LayoutCreations++; return inner.CreateTextLayout(request); }
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) { Draws++; LastLayout = layout; LastColor = color; LastOrigin = origin; inner.DrawTextLayout(layout, origin, color); }
        public Rect GetCaretBounds(TextLayout layout, int position) => inner.GetCaretBounds(layout, position);
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => inner.GetCaretBounds(layout, position);
        public int HitTestTextPosition(TextLayout layout, Point point) => inner.HitTestTextPosition(layout, point);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => inner.HitTestText(layout, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => inner.GetTextRangeBounds(layout, start, length);
        public IDrawingState Save() { SaveDepth++; return new State(this, inner.Save()); }
        public void ConcatTransform(DrawingTransform transform) { LastTransform = transform; inner.ConcatTransform(transform); }
        public void ClipRectangle(Rect bounds) => inner.ClipRectangle(bounds);
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => inner.FillPath(path, color, fillRule);
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => inner.StrokePath(path, color, width);
        public void FillRectangle(Rect bounds, Color color) => inner.FillRectangle(bounds, color);
        public void FillEllipse(Rect bounds, Color color) { Ellipses.Add(bounds); EllipseColors.Add(color); inner.FillEllipse(bounds, color); }
        public void FillRectangle(Rect bounds, Brush brush) => ((IBrushDrawingContext)inner).FillRectangle(bounds, brush);
        public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        { PathBrushes.Add(brush); ((IBrushDrawingContext)inner).FillPath(path, bounds, brush, fillRule); }
        public void DrawLine(Point start, Point end, Color color, double width = 1) => inner.DrawLine(start, end, color, width);
        private sealed class State(MagnifierContext owner, IDrawingState native) : IDrawingState
        { private bool _done; public void Dispose() { if (!_done) { native.Dispose(); _done = true; owner.SaveDepth--; } } }
    }
}
