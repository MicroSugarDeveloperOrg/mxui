using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextSelectionHandleStyleTests
{
    [TestMethod, DataRow(false, 1d), DataRow(false, 2d), DataRow(true, 1d), DataRow(true, 2d)]
    public void HandlesUseTheSameLogicalSizeAndTheirOwnBrushAcrossEditorsAndDpi(bool editor, double dpi)
    {
        TestSnapshots.Capture((int)(400 * dpi), (int)(400 * dpi), drawing =>
        {
            using var fixture = new Fixture(drawing, editor, dpi);
            fixture.Style.SelectionHandleBrush = Brushes.Red; fixture.Style.SelectionHandleSize = 18;
            fixture.Begin(); Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible);
            Assert.AreEqual(2, fixture.Context.Ellipses.Count);
            foreach (var bounds in fixture.Context.Ellipses) { Assert.AreEqual(18d, bounds.Width); Assert.AreEqual(18d, bounds.Height); }
            Assert.IsTrue(fixture.Context.EllipseColors.All(color => color == Colors.Red));
            Assert.AreEqual(0, fixture.Context.SaveDepth);
        }, dpi);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void DynamicThemeChangesAndLocalOverridesFollowNormalPropertyPriority(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor); fixture.Begin();
            fixture.Scene.Resources["antd.primary"] = Brushes.Green; fixture.Draw();
            Assert.AreSame(Brushes.Green, fixture.Style.SelectionHandleBrush);
            Assert.IsTrue(fixture.Context.EllipseColors.All(color => color == Colors.Green));
            fixture.Style.SelectionHandleBrush = Brushes.Red;
            fixture.Scene.Resources["antd.primary"] = Brushes.Blue; fixture.Draw();
            Assert.AreSame(Brushes.Red, fixture.Style.SelectionHandleBrush);
            if (editor) ((DrawingTextBox)fixture.Owner).ClearValue(DrawingTextBox.SelectionHandleBrushProperty);
            else ((DrawingTextBlock)fixture.Owner).ClearValue(DrawingTextBlock.SelectionHandleBrushProperty);
            fixture.Draw(); Assert.AreSame(Brushes.Blue, fixture.Style.SelectionHandleBrush);
            Assert.IsTrue(fixture.Context.EllipseColors.All(color => color == Colors.Blue));
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void AGradientHandleUsesTheCurrentBackendsBrushPathRatherThanACaretColor(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor);
            var gradient = new LinearGradientBrush(new Point(0, 0), new Point(1, 0), new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) });
            fixture.Style.SelectionHandleBrush = gradient; fixture.Begin();
            Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible); Assert.AreEqual(0, fixture.Context.Ellipses.Count);
            Assert.AreEqual(2, fixture.Context.PathBrushes.Count(brush => ReferenceEquals(brush, gradient)));
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void NullBrushRemovesHandlesWithoutRemovingSelectionOrClipboardCommands(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor); fixture.Begin();
            var selection = fixture.Selection;
            fixture.Style.SelectionHandleBrush = null; fixture.Draw();
            Assert.IsFalse(fixture.Style.AreSelectionHandlesVisible); Assert.AreEqual(0, fixture.Context.Ellipses.Count);
            Assert.AreEqual(selection, fixture.Selection);
            Assert.IsTrue(((ITextEditMenuSource)fixture.Owner).TryGetTextEditMenu(Point.Zero, out var menu));
            Assert.IsTrue(menu!.Actions.Contains(TextEditMenuAction.SelectAll));
        });
    }

    [TestMethod, DataRow(false, false), DataRow(false, true), DataRow(true, false), DataRow(true, true)]
    public void HitPaddingExpandsOnlyTheConfiguredSideAndKeepsTheAnchor(bool editor, bool padded)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor);
            fixture.Style.SelectionHandleHitTestPadding = new Thickness(0, padded ? 12 : 0, 0, 0); fixture.Begin();
            var end = fixture.Context.Ellipses.Last(); var selected = fixture.Selection;
            var local = new Point(end.X + end.Width / 2, end.Top - 4);
            fixture.Press(local);
            Assert.AreEqual(padded, fixture.Source.IsTouchSelectionDragging);
            if (padded) { fixture.Draw(); Assert.AreEqual(selected, fixture.Selection); }
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void VeryLargeHandlesAreClampedAndZeroSizedViewportsDoNotPublishHitTargets(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor); fixture.Style.SelectionHandleSize = 2000; fixture.Begin();
            var client = new Rect(0, 0, fixture.Owner.LayoutRect.Width, fixture.Owner.LayoutRect.Height);
            foreach (var handle in fixture.Context.Ellipses)
            {
                Assert.IsTrue(handle.Width > 0 && handle.Width <= client.Height);
                Assert.IsTrue(handle.Left >= client.Left && handle.Top >= client.Top && handle.Right <= client.Right && handle.Bottom <= client.Bottom);
            }
            if (editor) ((DrawingTextBox)fixture.Owner).Height = 1;
            else ((DrawingTextBlock)fixture.Owner).Height = double.NaN;
            fixture.Owner.Arrange(new Rect(0, 0, client.Width, 0)); fixture.Draw();
            Assert.IsFalse(fixture.Style.AreSelectionHandlesVisible); Assert.AreEqual(0, fixture.Context.Ellipses.Count);
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void SizeAndFontChangesRejectOldHandleGeometryButOrdinaryRepaintDoesNot(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor); fixture.Begin();
            fixture.Owner.InvalidateVisual(); Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible);
            fixture.Style.SelectionHandleSize = 22; Assert.IsFalse(fixture.Style.AreSelectionHandlesVisible);
            fixture.Draw(); Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible);
            fixture.Owner.FontSize = 24; Assert.IsFalse(fixture.Style.AreSelectionHandlesVisible);
            fixture.Draw(); Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible);
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void HiddenHandlePolicyCancelsAnActiveDragAndItsMagnifier(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor); fixture.Begin(); var handle = fixture.Context.Ellipses.Last();
            fixture.Press(new Point(handle.X + handle.Width / 2, handle.Y + handle.Height / 2)); fixture.Draw();
            Assert.IsTrue(fixture.Source.IsTouchSelectionDragging);
            fixture.Style.SelectionHandleBrush = null;
            Assert.IsFalse(fixture.Source.IsTouchSelectionDragging); Assert.IsFalse(fixture.Style.AreSelectionHandlesVisible);
            Assert.IsFalse(fixture.Owner.LogicalChildren.OfType<DrawingTextMagnifier>().Any(lens => lens.IsOpen));
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void InvalidDimensionsAreRejectedWithoutChangingTheCurrentPolicy(bool editor)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, editor); fixture.Style.SelectionHandleSize = 18;
            foreach (var value in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            { fixture.Style.SelectionHandleSize = value; Assert.AreEqual(18d, fixture.Style.SelectionHandleSize); }
            foreach (var value in new[] { new Thickness(-1, 0, 0, 0), new Thickness(0, double.NaN, 0, 0), new Thickness(0, 0, double.PositiveInfinity, 0) })
            { fixture.Style.SelectionHandleHitTestPadding = value; Assert.AreEqual(new Thickness(14), fixture.Style.SelectionHandleHitTestPadding); }
            Assert.AreEqual(18d, fixture.Style.SelectionHandleSize);
            Assert.AreEqual(new Thickness(14), fixture.Style.SelectionHandleHitTestPadding);
        });
    }

    [TestMethod]
    public void WheelScrollingRejectsThePreviousTextBoxHandlePositionsUntilRepaint()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, true);
            fixture.Owner.Height = 32; fixture.Owner.Arrange(new Rect(20, 120, 240, 32)); fixture.Begin();
            Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible);
            DrawingInputRoutedEvents.RaisePointer(fixture.Owner, DrawingInputRoutedEvents.PointerWheelChanged,
                new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { DeltaY = -100 });
            Assert.IsFalse(fixture.Style.AreSelectionHandlesVisible);
            fixture.Draw(); Assert.IsTrue(fixture.Style.AreSelectionHandlesVisible);
        });
    }

    internal sealed class Fixture : IDisposable
    {
        private readonly DrawingTextBoxMagnifierTests.Fixture? _box;
        private readonly DrawingTextBlockTouchTests.Fixture? _block;
        internal DrawingControl Owner { get; }
        internal IDrawingTextSelectionHandleStyle Style => (IDrawingTextSelectionHandleStyle)Owner;
        internal ITextTouchSelectionSource Source => (ITextTouchSelectionSource)Owner;
        internal DrawingScene Scene => _box?.Scene ?? _block!.Scene;
        internal DrawingTextBlockTouchTests.MagnifierContext Context { get; }
        internal TextSelection Selection => _box?.Box.Selection ?? _block!.Block.Selection;
        internal Fixture(IDrawingContext drawing, bool editor, double dpi = 1)
        {
            if (editor) { _box = new(drawing, "hello world\nsecond line", dpi); Owner = _box.Box; Context = _box.Context; }
            else { _block = new(drawing, "hello world\nsecond line", dpi); Owner = _block.Block; Context = new((IMultilineTextGeometryContext)_block.Context); }
        }
        internal void Begin() { Draw(); Assert.IsTrue(Source.TryBeginTouchSelection(new Point(20, 12))); Draw(); }
        internal void Draw()
        {
            Context.Ellipses.Clear(); Context.EllipseColors.Clear(); Context.PathBrushes.Clear();
            if (_box is not null) _box.Draw(); else _block!.Draw(Context);
        }
        internal void Press(Point local)
        {
            var point = DrawingPresentation.GetTransform(Owner).TransformPoint(local);
            Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Touch)
                { X = Owner.LayoutRect.X + point.X, Y = Owner.LayoutRect.Y + point.Y, PointerId = 17, Button = MouseButton.Left });
        }
        public void Dispose() { _box?.Dispose(); _block?.Dispose(); }
    }
}
