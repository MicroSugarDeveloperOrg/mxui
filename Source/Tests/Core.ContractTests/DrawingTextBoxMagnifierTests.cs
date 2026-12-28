using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextBoxMagnifierTests
{
    [TestMethod, DataRow(false, 1d, 1d), DataRow(true, 2d, 1.5d)]
    public void ReadOnlyAndRichEditorsReuseThePreparedLayoutWithoutTakingFocus(bool readOnly, double dpi, double scale)
    {
        TestSnapshots.Capture((int)(400 * dpi), (int)(400 * dpi), drawing =>
        {
            using var fixture = new Fixture(drawing, "hello שלום 😀 e\u0301\nsecond line", dpi);
            fixture.Box.IsReadOnly = readOnly;
            fixture.Box.RichText = new RichTextDocument([new RichTextRun("hello ", new TextRunStyle(Color: Colors.Red)), new RichTextRun("שלום 😀 e\u0301\nsecond line")]);
            fixture.Box.RenderTransform = DrawingTransform.Scaling(scale, scale);
            fixture.BeginDrag(); var lens = fixture.Lens!;
            Assert.IsNotNull(lens); Assert.IsTrue(lens.IsOpen); Assert.AreSame(fixture.Box, fixture.Scene.FocusedElement);
            Assert.AreSame(fixture.Box, fixture.Scene.GetCapturedElement(9));
            Assert.AreEqual(5, fixture.Box.Selection.End, "Grabbing the handle must preserve its caret rather than jump down a line.");
            var layouts = fixture.Context.LayoutCreations; var layout = fixture.Context.LastLayout; var origin = fixture.Context.LastOrigin;
            var draws = fixture.Context.Draws; var editorState = fixture.Box.EditingState;
            lens.ZoomFactor = 2; fixture.Presenter.Draw(fixture.Context);
            Assert.AreEqual(layouts, fixture.Context.LayoutCreations); Assert.AreEqual(draws + 1, fixture.Context.Draws);
            Assert.AreSame(layout, fixture.Context.LastLayout); Assert.AreEqual(origin, fixture.Context.LastOrigin);
            Assert.IsNotNull(layout!.Request.RichText);
            Assert.AreEqual(2 * scale, fixture.Context.LastTransform.M11, 0.00001);
            Assert.AreEqual(0, fixture.Context.SaveDepth);
            Assert.AreEqual(editorState!.Selection, fixture.Box.EditingState!.Selection);
            Assert.AreSame(fixture.Box, fixture.Scene.FocusedElement);
            fixture.Pointer(PointerPhase.Released, fixture.HandleContact);
            Assert.IsFalse(lens.IsOpen);
        }, dpi);
    }

    [TestMethod]
    public void InternalAutoScrollUpdatesTheSampleWithoutMovingAStationaryLens()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, string.Join("\n", Enumerable.Range(0, 30).Select(i => $"line {i} hello world")));
            fixture.BeginDrag(); fixture.Pointer(PointerPhase.Moved, new Point(25, 130)); fixture.Draw();
            var lens = fixture.Lens!; fixture.Scene.HitTest(Point.Zero);
            var bounds = lens.LayoutRect; var origin = fixture.Context.LastOrigin; var end = fixture.Box.Selection.End;
            for (var i = 0; i < 8; i++) { fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(30)); fixture.Draw(); }
            fixture.Scene.HitTest(Point.Zero);
            Assert.IsTrue(fixture.Context.LastOrigin.Y < origin.Y, "The text scrolls inside the editor.");
            Assert.IsTrue(fixture.Box.Selection.End > end); Assert.AreEqual(bounds, lens.LayoutRect);
            var nativeOrigin = fixture.Context.LastOrigin; fixture.Presenter.Draw(fixture.Context);
            Assert.AreEqual(nativeOrigin, fixture.Context.LastOrigin, "Replay uses the final scrolled text origin.");
            Assert.AreSame(fixture.Box, fixture.Scene.GetCapturedElement(9));
        });
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2), DataRow(3), DataRow(4), DataRow(5), DataRow(6), DataRow(7), DataRow(8), DataRow(9), DataRow(10)]
    public void GestureAndOwnerRetirementCloseTheLensAndRejectOldFrames(int reason)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world\nsecond line"); fixture.BeginDrag();
            var lens = fixture.Lens!; var presenter = fixture.Presenter; Assert.IsTrue(lens.IsOpen);
            switch (reason)
            {
                case 0: fixture.Box.IsSelectionMagnifierEnabled = false; break;
                case 1: fixture.Pointer(PointerPhase.Cancelled, fixture.HandleContact); break;
                case 2: fixture.Scene.OnLostFocus(EventArgs.Empty); break;
                case 3: fixture.Box.IsEnabled = false; break;
                case 4: fixture.Box.IsVisible = false; break;
                case 5: fixture.Scene.Children.Remove(fixture.Box); break;
                case 6: fixture.Box.Text = "new text"; break;
                case 7: fixture.Box.Dispose(); break;
                case 8: fixture.Box.Template = new DrawingControlTemplate(_ => new DrawingPanel()); break;
                case 9: fixture.Box.ReleaseDrawingResources(); break;
                case 10: fixture.Box.OnTextComposition(new TextCompositionEventArgs("中")); break;
            }
            fixture.Scene.HitTest(Point.Zero);
            Assert.IsFalse(lens.IsOpen);
            Assert.IsFalse(fixture.Box.TryDrawMagnifiedText(fixture.Context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 2, out _));
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void MaskedAndRevealedPasswordsCannotBeReplayed(bool revealed)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "secret text"); fixture.BeginDrag(); var lens = fixture.Lens!; var presenter = fixture.Presenter;
            fixture.Box.IsPassword = true; fixture.Box.IsPasswordRevealed = revealed; fixture.Draw();
            Assert.IsFalse(lens.IsOpen); Assert.IsFalse(fixture.Box.AreSelectionHandlesVisible);
            Assert.IsFalse(fixture.Box.TryDrawMagnifiedText(fixture.Context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 2, out _));
        });
    }

    [TestMethod]
    public void AChangedFontCannotReplayTheOldLayoutBeforeRepaint()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world"); fixture.BeginDrag(); var presenter = fixture.Presenter;
            var invalidations = 0; fixture.Lens!.Invalidated += (_, _) => invalidations++;
            fixture.Box.FontSize = 22;
            Assert.IsTrue(invalidations > 0, "The separately mounted popup also needs damage when its source font changes.");
            Assert.IsFalse(fixture.Box.TryDrawMagnifiedText(fixture.Context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 2, out _));
            fixture.Draw();
            Assert.IsTrue(fixture.Box.TryDrawMagnifiedText(fixture.Context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 2, out _));
            Assert.AreEqual(22d, fixture.Context.LastLayout!.Request.Style.FontSize);
        });
    }

    [TestMethod]
    public void LocalOptOutMouseAndOrdinaryTouchDoNotOpenTheLens()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world"); fixture.Box.IsSelectionMagnifierEnabled = false;
            fixture.BeginDrag(); Assert.IsNull(fixture.Lens);
            fixture.Pointer(PointerPhase.Cancelled, fixture.HandleContact); fixture.Box.IsSelectionMagnifierEnabled = true;
            fixture.Pointer(PointerPhase.Pressed, new Point(20, 20)); fixture.Draw(); Assert.IsNull(fixture.Lens);
            fixture.Pointer(PointerPhase.Released, new Point(20, 20));
            fixture.Pointer(PointerPhase.Pressed, new Point(20, 20), PointerDeviceType.Mouse);
            fixture.Pointer(PointerPhase.Moved, new Point(90, 20), PointerDeviceType.Mouse); fixture.Draw(); Assert.IsNull(fixture.Lens);
        });
    }

    [TestMethod]
    public void ATranslatedTemplatePresenterKeepsReplayInEditorCoordinates()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world\nsecond line");
            var part = new DrawingTextBoxPresenter { RenderTransform = DrawingTransform.Scaling(0.8, 0.8) };
            fixture.Box.Template = new DrawingControlTemplate(_ => new DrawingBorder { Padding = new Thickness(18), Child = part },
                names => names.RegisterName("PART_TextPresenter", part));
            fixture.BeginDrag(); var origin = fixture.Context.LastOrigin; var layout = fixture.Context.LastLayout;
            fixture.Presenter.Draw(fixture.Context);
            Assert.AreEqual(origin, fixture.Context.LastOrigin); Assert.AreSame(layout, fixture.Context.LastLayout);
            Assert.AreEqual(1.8d, fixture.Context.LastTransform.M11, 0.00001, "The presenter offset/scale was undone before preparing editor geometry.");
            Assert.AreEqual(0, fixture.Context.SaveDepth);
        });
    }

    internal sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new();
        internal readonly DrawingTextBox Box;
        internal readonly DrawingTextBlockTouchTests.MagnifierContext Context;
        private readonly IDrawingContext _drawing;
        private readonly IDisposable _theme;
        internal Point HandleContact;
        internal DrawingTextMagnifier? Lens => Box.LogicalChildren.OfType<DrawingTextMagnifier>().SingleOrDefault();
        internal DrawingTextMagnifierPresenter Presenter => Lens!.TemplateNameScope!.Get<DrawingTextMagnifierPresenter>("PART_MagnifierPresenter");
        internal Fixture(IDrawingContext drawing, string text, double dpi = 1)
        {
            _drawing = drawing;
            Context = new((IMultilineTextGeometryContext)_drawing);
            Box = new DrawingTextBox { Text = text, Width = 240, Height = 90, AcceptsReturn = true, Wrapping = TextLayoutWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top };
            Scene.Children.Add(Box); _theme = AntDesignStyles.Attach(Scene);
            Scene.Arrange(new Rect(0, 0, 400, 400)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            Box.Arrange(new Rect(20, 120, 240, 90)); Draw();
        }
        internal void Draw() => Box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(Context);
        internal void BeginDrag()
        {
            Pointer(PointerPhase.Pressed, new Point(15, 12)); Draw(); Pointer(PointerPhase.Released, new Point(15, 12)); Draw();
            Box.Selection = new TextSelection(0, 5); Context.Ellipses.Clear(); Draw();
            Assert.IsTrue(Box.AreSelectionHandlesVisible);
            var handle = Context.Ellipses.Last(); HandleContact = new Point(handle.X + handle.Width / 2, handle.Y + handle.Height / 2);
            Pointer(PointerPhase.Pressed, HandleContact); Draw(); Scene.HitTest(Point.Zero);
        }
        internal void Pointer(PointerPhase phase, Point local, PointerDeviceType device = PointerDeviceType.Touch)
        {
            var visual = DrawingPresentation.GetTransform(Box).TransformPoint(local);
            var args = new PointerEventArgs(phase, device) { PointerId = 9, Button = MouseButton.Left, X = Box.LayoutRect.X + visual.X, Y = Box.LayoutRect.Y + visual.Y };
            switch (phase)
            {
                case PointerPhase.Pressed: Scene.OnPointerPressed(args); break;
                case PointerPhase.Moved: Scene.OnPointerMoved(args); break;
                case PointerPhase.Released: Scene.OnPointerReleased(args); break;
                case PointerPhase.Cancelled: Scene.OnPointerCancelled(args); break;
            }
        }
        public void Dispose() { _theme.Dispose(); Scene.Dispose(); Box.Dispose(); }
    }
}
