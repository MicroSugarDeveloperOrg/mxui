using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    [TestMethod]
    public void CompactKeyboardUsesFullSceneInsteadOfItsExampleCardAndRetainsPointerFocus()
    {
        using var f = new ViewportFixture(360, 760);
        var popup = f.Popup!;
        Assert.IsNotNull(popup); Assert.AreEqual(360d, popup.LayoutRect.Width); Assert.AreEqual(760d, popup.LayoutRect.Bottom);
        Assert.AreEqual(160d, f.Card.Width); Assert.AreEqual(SoftKeyboardPresentationMode.ViewportBottom, f.Host.ActualPresentationMode);
        Assert.AreSame(Brushes.Green, ((DrawingBorder)f.Host.Child!).Background, "Transport must retain the third-party template's appearance.");
        var keys = Descendants(f.Host.Child!).OfType<DrawingButton>().Where(button => button.CommandParameter is SoftKeyboardKey).ToArray();
        Assert.HasCount(f.Keyboard.Rows.Sum(row => row.Keys.Count), keys);
        foreach (var key in keys) { Assert.IsGreaterThan(0d, key.LayoutRect.Width); Assert.AreEqual(44d, key.LayoutRect.Height); }
        var q = keys.Single(button => button.CommandParameter is SoftKeyboardKey { Text: "q", Kind: SoftKeyboardKeyKind.Text });
        var point = new Point(q.LayoutRect.Width / 2, q.LayoutRect.Height / 2);
        for (IDrawingElement? node = q; node is not null && !ReferenceEquals(node, f.Scene); node = node.VisualParent)
            point = new(point.X + node.LayoutRect.X, point.Y + node.LayoutRect.Y);
        f.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 11 });
        f.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 11 });
        Assert.AreEqual("q", f.Keyboard.Preedit); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void HorizontalHalfFoldDocksTheKeyboardBelowTheHingeAndRetainsItsInputTarget()
    {
        using var f = new ViewportFixture(390, 780);
        using var window = new Window();
        var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
        f.Scene.Window = window;
        f.Scene.NativeContentOrigin = Point.Zero;
        var bounds = new Rect(0, 0, 390, 780);
        var hinge = new WindowLayoutFeature(new Rect(0, 380, 390, 20), WindowDivisionAxis.Horizontal, true, WindowFoldPosture.Flat);
        var snapshot = new WindowEnvironmentSnapshot(bounds, bounds);
        environment.Publish(snapshot.WithLayoutFeatures([hinge]));
        f.Resize(390, 780);
        Assert.AreEqual(380d, f.Popup!.LayoutRect.Bottom);
        Type(f.Keyboard, "ni");
        var editor = f.Editor.EditingState!.EditorToken;

        environment.Publish(snapshot.WithLayoutFeatures([hinge with { Posture = WindowFoldPosture.HalfOpened }]));
        f.Resize(390, 780);
        Assert.IsTrue(f.Popup!.LayoutRect is { Top: >= 400, Bottom: 780 });
        Assert.AreEqual(f.Popup.LayoutRect, f.Scene.DrawingInputPaneRegions.Single());
        Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        Assert.AreSame(editor, f.Editor.EditingState!.EditorToken);
        Assert.AreEqual("ni", f.Keyboard.Preedit);
    }

    [TestMethod]
    public void PresentationSwitchKeepsPreeditCandidatesEditorTokenAndTheSameKeys()
    {
        using var f = new ViewportFixture();
        Assert.AreEqual(SoftKeyboardPresentationMode.Inline, f.Host.ActualPresentationMode); Assert.IsNull(f.Popup);
        Type(f.Keyboard, "ni");
        var rows = f.Keyboard.Rows; var candidates = f.Keyboard.Candidates; var token = f.Editor.EditingState!.EditorToken;
        var presenter = Descendants(f.Host.Child!).OfType<DrawingSoftKeyboardPresenter>().Single();
        var key = Descendants(f.Host.Child!).OfType<DrawingButton>().First(button => button.CommandParameter is SoftKeyboardKey);
        f.Resize(390, 780);
        Assert.IsNotNull(f.Popup); Assert.AreEqual("ni", f.Keyboard.Preedit);
        Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreSame(candidates, f.Keyboard.Candidates); Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
        Assert.AreSame(key, Descendants(f.Host.Child!).OfType<DrawingButton>().First(button => button.CommandParameter is SoftKeyboardKey));
        f.Resize(1000, 700);
        Assert.IsNull(f.Popup); Assert.AreSame(f.Host, f.Host.Child!.VisualParent);
        Assert.AreSame(presenter, Descendants(f.Host.Child!).OfType<DrawingSoftKeyboardPresenter>().Single());
        Adaptive.SetIdiom(f.Form, AdaptiveIdiom.Phone); f.Scene.UpdateLayout(); Assert.IsNotNull(f.Popup);
        f.Host.PresentationMode = SoftKeyboardPresentationMode.Inline; f.Scene.UpdateLayout();
        Assert.IsNull(f.Popup); Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void KeyboardViewportRetiresWithItsTemplateOrPageAndCanBeReattached()
    {
        using var f = new ViewportFixture(390, 780); Type(f.Keyboard, "ni");
        var previous = f.Host;
        f.Keyboard.Template = ViewportFixture.Template(); f.Scene.UpdateLayout();
        Assert.IsTrue(previous.IsDisposed); Assert.AreEqual("ni", f.Keyboard.Preedit);
        Assert.IsNotNull(f.Popup); Assert.AreEqual(1, Descendants(f.Scene).OfType<IDrawingViewportPopupPresentation>().Count());
        f.Form.Children.Remove(f.Card); f.Scene.UpdateLayout();
        Assert.HasCount(0, Descendants(f.Scene).OfType<IDrawingViewportPopupPresentation>().ToArray());
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        f.Form.Children.Add(f.Card); f.Scene.UpdateLayout(); f.Editor.Focus();
        Assert.IsNotNull(f.Popup); Type(f.Keyboard, "hao"); Assert.AreEqual("hao", f.Keyboard.Preedit);
        f.Keyboard.IsOpen = false; f.Scene.UpdateLayout(); Assert.IsNull(f.Popup);
        f.Keyboard.IsOpen = true; f.Scene.UpdateLayout(); Assert.IsNotNull(f.Popup);
    }

    [TestMethod]
    public void DefaultThemeUsesAdaptiveHostAndKeepsTheExistingInlineTemplateOption()
    {
        using var f = new ViewportFixture(390, 780, styled: true);
        Assert.AreEqual(SoftKeyboardPresentationMode.Adaptive, f.Host.PresentationMode);
        Assert.IsNotNull(f.Popup); Assert.AreEqual(390d, f.Popup!.LayoutRect.Width);
        f.Keyboard.Template = new DrawingControlTemplate(_ => new DrawingSoftKeyboardPresenter(),
            context => context.RegisterName("PART_KeyboardPresenter", context.Root));
        f.Scene.UpdateLayout();
        Assert.IsInstanceOfType<DrawingSoftKeyboardPresenter>(f.Keyboard.TemplateRoot);
        Assert.HasCount(0, Descendants(f.Scene).OfType<IDrawingViewportPopupPresentation>().ToArray());
    }

    [TestMethod]
    public void ViewportKeyboardSafeAreaIsAppliedOnceAndObservedNativeImeDoesNotStack()
    {
        using var f = new ViewportFixture(360, 800);
        using var window = new Window();
        var handler = new KeyboardEnvironmentHandler(window)
        { Snapshot = new(windowBounds: new Rect(0, 0, 360, 800), contentBounds: new Rect(0, 0, 360, 800), safeAreaInsets: new Thickness(0, 0, 0, 20), isInputPaneVisible: false) };
        f.Scene.Window = window; f.Scene.NativeContentOrigin = Point.Zero; f.Resize(360, 800);
        var content = f.Host.Child!;
        Assert.AreEqual(content.LayoutRect.Height + 20, f.Popup!.LayoutRect.Height);
        handler.Snapshot = new(windowBounds: new Rect(0, 0, 360, 800), contentBounds: new Rect(0, 0, 360, 780), safeAreaInsets: new Thickness(0, 0, 0, 20), isInputPaneVisible: false);
        handler.Invalidated!(); f.Resize(360, 780);
        Assert.AreEqual(content.LayoutRect.Height, f.Popup!.LayoutRect.Height);
        var token = f.Editor.EditingState!.EditorToken;
        handler.Snapshot = new(contentBounds: new Rect(0, 0, 360, 520), inputPaneOcclusion: new Rect(0, 520, 360, 280), isInputPaneVisible: true);
        handler.Invalidated!(); f.Resize(360, 520);
        Assert.IsNull(f.Popup); Assert.IsTrue(f.Keyboard.IsOpen); Assert.IsNull(content.VisualParent);
        Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
        handler.Snapshot = new(contentBounds: new Rect(0, 0, 360, 780), isInputPaneVisible: false);
        handler.Invalidated!(); f.Resize(360, 780);
        Assert.IsNotNull(f.Popup); Assert.AreSame(content, f.Host.Child);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void ViewportProjectionTransitionsDoNotRecreateKeysAndStayWithinBudget()
    {
        using var f = new ViewportFixture(); var rows = f.Keyboard.Rows;
        var key = Descendants(f.Host.Child!).OfType<DrawingButton>().First(button => button.CommandParameter is SoftKeyboardKey);
        f.Resize(390, 780); f.Resize(1000, 700);
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 40; i++) { f.Resize(390, 780); f.Resize(1000, 700); }
        watch.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreSame(key, Descendants(f.Host.Child!).OfType<DrawingButton>().First(button => button.CommandParameter is SoftKeyboardKey));
        Assert.AreEqual(new Rect(0, 0, 1000, 700), f.Scene.LayoutRect);
        Console.WriteLine($"80 keyboard viewport transitions, 390x780 / 1000x700 logical scenes, neutral template, no native rendering: {watch.Elapsed.TotalMilliseconds:F3} ms; {allocated} B");
        Assert.IsLessThan(10000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(128L * 1024 * 1024, allocated);
    }

    [TestMethod]
    public void DrawingKeyboardPaneUsesExistingCaretAvoidanceForShortFormsAndRotation()
    {
        using var f = new ViewportFixture(avoid: true);
        f.Form.Children.Insert(0, new DrawingBorder { Height = 560 });
        f.Editor.Text = "Bottom editor"; f.Editor.Selection = new TextSelection(f.Editor.Text.Length, 0);
        f.Resize(1000, 700); f.Editor.Focus();
        TestSnapshots.Capture(1000, 700, drawing =>
        {
            f.Editor.DrawTemplateContent(drawing);
            var token = f.Editor.EditingState!.EditorToken;
            Adaptive.SetIdiom(f.Scene, AdaptiveIdiom.Phone); f.Scene.UpdateLayout();
            f.Editor.DrawTemplateContent(drawing); f.Scene.UpdateLayout();
            Assert.IsNotNull(f.Popup); Assert.AreEqual(1, f.Scene.DrawingInputPaneRegions.Count);
            Assert.IsGreaterThan(0d, f.Viewport!.VerticalOffset);
            Assert.IsNotNull(f.Scene.CaretBounds, $"Focused={f.Scene.FocusedElement}; editorFocused={f.Editor.IsFocused}; localCaret={f.Editor.CaretBounds}; editor={f.Editor.LayoutRect}; offset={f.Viewport.VerticalOffset}");
            Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= f.Popup!.LayoutRect.Top + 0.01,
                $"Caret {f.Scene.CaretBounds} must be above the actual keyboard {f.Popup.LayoutRect}.");
            Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
            f.Resize(390, 780);
            f.Editor.DrawTemplateContent(drawing); f.Scene.UpdateLayout();
            Assert.AreEqual(390d, f.Popup!.LayoutRect.Width); Assert.AreEqual(780d, f.Popup.LayoutRect.Bottom);
            Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= f.Popup.LayoutRect.Top + 0.01);
            f.Resize(800, 250);
            f.Editor.DrawTemplateContent(drawing); f.Scene.UpdateLayout();
            Assert.AreEqual(new Rect(0, 100, 800, 150), f.Popup!.LayoutRect);
            Assert.IsGreaterThan(0d, f.Viewport.ViewportHeight);
            Assert.IsNotNull(f.Scene.CaretBounds);
            Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= f.Popup.LayoutRect.Top + 0.01);
            Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
            f.Keyboard.IsOpen = false; f.Scene.UpdateLayout();
            Assert.AreEqual(0, f.Scene.DrawingInputPaneRegions.Count); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
            Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
            f.Keyboard.IsOpen = true; f.Scene.UpdateLayout(); Assert.AreEqual(1, f.Scene.DrawingInputPaneRegions.Count);
        });
    }

    [TestMethod]
    public void ModalBlockingWithdrawsTheBackgroundKeyboardPaneAndRestoresItOnClose()
    {
        using var f = new ViewportFixture(390, 780, avoid: true);
        Assert.AreEqual(1, f.Scene.DrawingInputPaneRegions.Count);
        using var modal = new DrawingDrawer
        {
            IsModal = true, Content = new DrawingTextBox { UseSystemSoftKeyboard = true },
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.RegisterName("PART_ContentPresenter", context.Root))
        };
        Assert.IsTrue(modal.Show(f.Editor)); f.Scene.UpdateLayout();
        Assert.AreEqual(0, f.Scene.DrawingInputPaneRegions.Count); Assert.IsNull(f.Popup);
        modal.CloseImmediately(); f.Editor.Focus(); f.Scene.UpdateLayout();
        Assert.AreEqual(1, f.Scene.DrawingInputPaneRegions.Count); Assert.IsNotNull(f.Popup);
        f.Form.Children.Remove(f.Card); f.Scene.UpdateLayout(); Assert.AreEqual(0, f.Scene.DrawingInputPaneRegions.Count);
    }

    [TestMethod]
    public void TabletUsesViewportPresentationAtWideWidthWithoutChangingTheSession()
    {
        using var f = new ViewportFixture(1024, 768); Type(f.Keyboard, "ni");
        var token = f.Editor.EditingState!.EditorToken; var rows = f.Keyboard.Rows;
        Adaptive.SetIdiom(f.Scene, AdaptiveIdiom.Tablet); f.Resize(1024, 768);
        Assert.AreEqual(SoftKeyboardPresentationMode.ViewportBottom, f.Host.ActualPresentationMode);
        Assert.AreEqual(1024d, f.Popup!.LayoutRect.Width); Assert.AreEqual(768d, f.Popup.LayoutRect.Bottom);
        Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
        f.Host.PresentationMode = SoftKeyboardPresentationMode.Inline; f.Resize(1024, 768); Assert.IsNull(f.Popup);
    }

    [TestMethod]
    public void ShortLandscapeViewportKeepsEveryKeyReachableAndCanCloseAfterTouchScrolling()
    {
        using var f = new ViewportFixture(800, 250, avoid: true);
        Adaptive.SetIdiom(f.Scene, AdaptiveIdiom.Phone); f.Resize(800, 250);
        var popup = f.Popup!; Assert.AreEqual(new Rect(0, 100, 800, 150), popup.LayoutRect);
        Assert.AreEqual(100d, f.Viewport!.ViewportHeight);
        TestSnapshots.Capture(800, 250, drawing =>
        {
            f.Editor.DrawTemplateContent(drawing); f.Scene.UpdateLayout();
            Assert.IsNotNull(f.Scene.CaretBounds);
            Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= popup.LayoutRect.Top);
            var viewport = Descendants(popup).OfType<DrawingScrollViewer>().Single();
            Assert.IsGreaterThan(0d, viewport.ScrollableExtent);
            var token = f.Editor.EditingState!.EditorToken;
            f.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 400, Y = 220, PointerId = 22 });
            f.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = 400, Y = 110, PointerId = 22 });
            f.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = 400, Y = 110, PointerId = 22 });
            Assert.IsGreaterThan(0d, viewport.VerticalOffset);
            // Cancel/raw-confirm are intentionally disabled without a composition.
            // Exercise every row key in the state where those operations are valid.
            Type(f.Keyboard, "ni");
            var keys = Descendants(f.Host.Child!).OfType<DrawingButton>().Where(button => button.CommandParameter is SoftKeyboardKey).ToArray();
            foreach (var key in keys)
            {
                viewport.BringIntoView(key); f.Scene.UpdateLayout();
                Assert.AreEqual(44d, key.LayoutRect.Height);
                Assert.IsTrue(DrawingInputOwnership.BelongsTo(f.Scene.HitTest(KeyboardKeyCenter(f.Scene, key)), key),
                    $"Key '{key.Content}' must be reachable without reducing the requested KeyHeight.");
            }
            var close = keys.Single(button => button.CommandParameter is SoftKeyboardKey { Kind: SoftKeyboardKeyKind.Close });
            viewport.BringIntoView(close); f.Scene.UpdateLayout();
            var point = KeyboardKeyCenter(f.Scene, close);
            f.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 23 });
            f.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 23 });
            Assert.IsFalse(f.Keyboard.IsOpen); Assert.IsNull(f.Popup); Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
            Assert.AreEqual(new Rect(0, 0, 800, 250), f.Scene.LayoutRect);
        });
    }

    [TestMethod]
    public void RotatedKeyboardRestoresOnSurfaceFocusWithoutAnotherPointerOrLayoutRequest()
    {
        TestSnapshots.Capture(800, 780, drawing =>
        {
            using var f = new ViewportFixture(390, 780, avoid: true);
            f.Keyboard.AutoHideOnFocusLost = false; Assert.IsFalse(f.Keyboard.AutoHideOnFocusLost);
            Adaptive.SetIdiom(f.Scene, AdaptiveIdiom.Phone); Type(f.Keyboard, "ni");
            var rows = f.Keyboard.Rows; var candidates = f.Keyboard.Candidates; var token = f.Editor.EditingState!.EditorToken;
            var renderer = f.Scene.CreateRenderer(); var surface = new KeyboardFrameSurface(drawing);
            renderer.Attach(surface); renderer.Resize(surface.Info);
            try
            {
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                Adaptive.SetViewportWidth(f.Scene, 800); f.Scene.Measure(800, 250);
                surface.Info = new(new Size(800, 250), 800, 250, 1, 2); renderer.Resize(surface.Info);
                renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
                f.Scene.OnLostFocus(EventArgs.Empty);
                renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
                Assert.IsNull(f.Popup, "An ordinary frame must not immediately undo the host's focus-loss popup dismissal.");
                Assert.AreEqual(0, f.Scene.DrawingInputPaneRegions.Count); Assert.AreEqual("ni", f.Keyboard.Preedit);
                f.Scene.OnGotFocus(EventArgs.Empty);
                renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
                Assert.IsNotNull(f.Popup, "Restored surface focus must remount the keyboard without a later pointer event.");
                Assert.AreEqual(new Rect(0, 100, 800, 150), f.Popup!.LayoutRect);
                Assert.AreEqual(1, f.Scene.DrawingInputPaneRegions.Count);
                Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreSame(candidates, f.Keyboard.Candidates);
                Assert.AreSame(token, f.Editor.EditingState!.EditorToken); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
            }
            finally { renderer.Detach(); }
        });
    }

    /// <summary>Draws every frame with the same drawing context, as a surface keeps its render host from frame to frame.</summary>
    private sealed class KeyboardFrameSurface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(390, 780), 390, 780, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Frame(drawing);
        private sealed class Frame(IDrawingContext drawing) : IDrawingSession
        {
            public IDrawingContext Context => drawing;
            public void Dispose() { }
        }
    }

    [TestMethod]
    public void SoftKeyboardRenderSurfaceReattachmentRestoresProjectionWithoutAnotherInput()
    {
        TestSnapshots.Capture(800, 780, drawing =>
        {
            using var f = new ViewportFixture(390, 780, avoid: true);
            Adaptive.SetIdiom(f.Scene, AdaptiveIdiom.Phone); Type(f.Keyboard, "ni");
            var rows = f.Keyboard.Rows; var candidates = f.Keyboard.Candidates; var token = f.Editor.EditingState!.EditorToken;
            var renderer = f.Scene.CreateRenderer(); var surface = new KeyboardFrameSurface(drawing);
            renderer.Attach(surface); renderer.Resize(surface.Info);
            try
            {
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                renderer.Detach();
                Assert.IsNull(f.Popup); Assert.AreEqual(0, f.Scene.DrawingInputPaneRegions.Count);
                Assert.AreSame(f.Editor, f.Scene.FocusedElement); Assert.AreEqual("ni", f.Keyboard.Preedit);
                Adaptive.SetViewportWidth(f.Scene, 800); f.Scene.Measure(800, 250);
                surface.Info = new(new Size(800, 250), 800, 250, 1, 2);
                renderer.Attach(surface); renderer.Resize(surface.Info);
                renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
                Assert.IsNotNull(f.Popup, "A recreated surface must restore the active keyboard without a pointer or focus transition.");
                Assert.AreEqual(new Rect(0, 100, 800, 150), f.Popup!.LayoutRect);
                Assert.AreEqual(1, f.Scene.DrawingInputPaneRegions.Count);
                Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreSame(candidates, f.Keyboard.Candidates);
                Assert.AreSame(token, f.Editor.EditingState!.EditorToken); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
            }
            finally { renderer.Detach(); }
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SoftKeyboardRotationRevealsTheEditorAfterColdParagraphReflowUnlessTheUserScrolls(bool userScroll)
    {
        TestSnapshots.Capture(800, 780, drawing =>
        {
            using var f = new ViewportFixture(390, 780, styled: true, avoid: true);
            Adaptive.SetIdiom(f.Scene, AdaptiveIdiom.Phone);
            f.Form.Children.Insert(0, new DrawingTextBlock
            {
                Theme = null, Text = string.Concat(Enumerable.Repeat("Wrapped text before focused editor. ", 40)),
                Wrapping = TextLayoutWrapping.Wrap, TextStyle = new FontDescriptor(fontSize: 16), Foreground = Brushes.Black
            });
            f.Form.Children.Add(new DrawingBorder { Height = 1000 });
            var renderer = f.Scene.CreateRenderer(); var surface = new KeyboardFrameSurface(drawing);
            renderer.Attach(surface); renderer.Resize(surface.Info);
            try
            {
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                f.Editor.Focus(); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
                Type(f.Keyboard, "ni"); renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
                Assert.IsNotNull(f.Scene.CaretBounds); Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= f.Popup!.LayoutRect.Top);
                var token = f.Editor.EditingState!.EditorToken;
                renderer.Detach(); Assert.IsNull(f.Editor.CaretBounds, "A real surface transition releases backend caret geometry.");
                Adaptive.SetViewportWidth(f.Scene, 731); f.Scene.Measure(731, 307); f.Scene.Arrange(new Rect(0, 0, 731, 307)); f.Scene.UpdateLayout();
                surface.Info = new(new Size(731, 307), 731, 307, 1, 2); renderer.Attach(surface); renderer.Resize(surface.Info);
                if (userScroll) f.Viewport!.ScrollTo(0);
                renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
                renderer.Render(new(5, TimeSpan.Zero, TimeSpan.Zero));
                Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
                Assert.IsTrue(f.Scene.IsFocused); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
                if (userScroll) Assert.AreEqual(0d, f.Viewport!.VerticalOffset, "A newer explicit scroll request cancels deferred focus revealing.");
                else
                {
                    Assert.IsNotNull(f.Scene.CaretBounds, "The focused editor must be visible and prepare a caret after paragraph metrics reflow.");
                    Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= f.Popup!.LayoutRect.Top + 0.01,
                        $"The focused caret {f.Scene.CaretBounds} must stay above the keyboard {f.Popup!.LayoutRect} after cold text reflow.");
                }
                Assert.AreEqual(new Rect(0, 0, 731, 307), f.Scene.LayoutRect);
            }
            finally { renderer.Detach(); }
        });
    }

    [TestMethod]
    [DataRow(SoftKeyboardPresentationMode.Inline, false)]
    [DataRow(SoftKeyboardPresentationMode.Inline, true)]
    [DataRow(SoftKeyboardPresentationMode.ViewportBottom, false)]
    [DataRow(SoftKeyboardPresentationMode.ViewportBottom, true)]
    public void SoftKeyboardEscapeCancelsCompositionThenClosesWithoutLosingFocusOrLeakingHeldKeys(SoftKeyboardPresentationMode mode, bool preedit)
    {
        using var f = new ViewportFixture(mode == SoftKeyboardPresentationMode.Inline ? 1000 : 390, 780);
        f.Host.PresentationMode = mode; f.Scene.UpdateLayout();
        var business = 0;
        f.Scene.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = new Command(() => business++) });
        var token = f.Editor.EditingState!.EditorToken;
        if (preedit)
        {
            Type(f.Keyboard, "ni");
            var cancel = new KeyEventArgs(Key.Escape); f.Scene.OnKeyDown(cancel);
            Assert.IsTrue(cancel.Handled); Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.IsTrue(f.Keyboard.IsOpen);
            foreach (var repeat in new[] { new KeyEventArgs(Key.Escape, isRepeat: true), new KeyEventArgs(Key.Escape) })
            { f.Scene.OnKeyDown(repeat); Assert.IsTrue(repeat.Handled); Assert.IsTrue(f.Keyboard.IsOpen); }
            f.Scene.OnKeyUp(new(Key.Escape));
        }
        var close = new KeyEventArgs(Key.Escape); f.Scene.OnKeyDown(close);
        Assert.IsTrue(close.Handled); Assert.IsFalse(f.Keyboard.IsOpen); Assert.IsNull(f.Popup);
        Assert.AreSame(f.Editor, f.Scene.FocusedElement); Assert.IsTrue(f.Editor.IsFocused); Assert.AreSame(token, f.Editor.EditingState!.EditorToken);
        foreach (var repeat in new[] { new KeyEventArgs(Key.Escape, isRepeat: true), new KeyEventArgs(Key.Escape) })
        { f.Scene.OnKeyDown(repeat); Assert.IsTrue(repeat.Handled); }
        Assert.AreEqual(0, business, "The dismissal key and its held repeats must not execute an application Escape command.");
        f.Scene.OnKeyUp(new(Key.Escape));
        var later = new KeyEventArgs(Key.Escape); f.Scene.OnKeyDown(later);
        Assert.IsFalse(later.Handled, "A later Escape must not be intercepted once the keyboard is closed.");
        f.Scene.OnKeyUp(new(Key.Escape));
    }

    [TestMethod]
    [DataRow(SoftKeyboardPresentationMode.Inline)]
    [DataRow(SoftKeyboardPresentationMode.ViewportBottom)]
    public void SoftKeyboardEscapeLeavesNativeCompositionAndModifiedKeysAlone(SoftKeyboardPresentationMode mode)
    {
        using var f = new ViewportFixture(390, 780); f.Host.PresentationMode = mode; f.Scene.UpdateLayout();
        foreach (var key in new[] { new KeyEventArgs(Key.Escape) { IsComposing = true }, new KeyEventArgs(Key.Escape, ModifierKeys.Ctrl), new KeyEventArgs(Key.Escape) { Handled = true } })
        { f.Scene.OnKeyDown(key); Assert.IsTrue(f.Keyboard.IsOpen); }
        var repeat = new KeyEventArgs(Key.Escape, isRepeat: true); f.Scene.OnKeyDown(repeat);
        Assert.IsTrue(repeat.Handled); Assert.IsTrue(f.Keyboard.IsOpen); f.Scene.OnKeyUp(new(Key.Escape));
    }

    [TestMethod]
    [DataRow(SoftKeyboardPresentationMode.Inline, false)]
    [DataRow(SoftKeyboardPresentationMode.Inline, true)]
    [DataRow(SoftKeyboardPresentationMode.ViewportBottom, false)]
    [DataRow(SoftKeyboardPresentationMode.ViewportBottom, true)]
    public void SoftKeyboardNativeTargetEscapeSharesDismissalAndRetiresWindowRoutesOnUnload(SoftKeyboardPresentationMode mode, bool preedit)
    {
        using var f = new ViewportFixture(1000, 780); using var window = new Window(); using var editor = new TextBox { Text = "native", UseSystemSoftKeyboard = false };
        var native = new NativeHandler(editor) { Start = 2, End = 4 }; editor.Handler = native; window.Content = editor; f.Scene.Window = window;
        f.Keyboard.Target = null; f.Host.PresentationMode = mode; editor.Focus(); f.Scene.UpdateLayout();
        native.IsComposing = true; var ime = new KeyEventArgs(Key.Escape); window.OnKeyDown(ime);
        Assert.IsFalse(ime.Handled); Assert.IsTrue(f.Keyboard.IsOpen); native.IsComposing = false;
        var modified = new KeyEventArgs(Key.Escape, ModifierKeys.Ctrl); window.OnKeyDown(modified);
        Assert.IsFalse(modified.Handled); Assert.IsTrue(f.Keyboard.IsOpen);
        if (preedit)
        {
            Type(f.Keyboard, "ni"); var cancel = new KeyEventArgs(Key.Escape); window.OnKeyDown(cancel);
            Assert.IsTrue(cancel.Handled); Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.IsTrue(f.Keyboard.IsOpen);
            var repeat = new KeyEventArgs(Key.Escape, isRepeat: true); window.OnKeyDown(repeat); Assert.IsTrue(repeat.Handled); Assert.IsTrue(f.Keyboard.IsOpen);
            window.OnKeyUp(new(Key.Escape));
        }
        var close = new KeyEventArgs(Key.Escape); window.OnKeyDown(close); Assert.IsTrue(close.Handled); Assert.IsFalse(f.Keyboard.IsOpen);
        Assert.IsTrue(editor.IsFocused); Assert.AreSame(editor, window.FocusedView); Assert.AreEqual("native", editor.Text);
        Assert.AreEqual(2, native.Start); Assert.AreEqual(4, native.End);
        foreach (var repeat in new[] { new KeyEventArgs(Key.Escape, isRepeat: true), new KeyEventArgs(Key.Escape) })
        { window.OnKeyDown(repeat); Assert.IsTrue(repeat.Handled); }
        window.OnKeyUp(new(Key.Escape)); var later = new KeyEventArgs(Key.Escape); window.OnKeyDown(later); Assert.IsFalse(later.Handled);
        f.Keyboard.IsOpen = true; f.Form.Children.Remove(f.Card); f.Scene.UpdateLayout();
        var unloaded = new KeyEventArgs(Key.Escape); window.OnKeyDown(unloaded);
        Assert.IsFalse(unloaded.Handled); Assert.IsTrue(f.Keyboard.IsOpen, "An unloaded keyboard must no longer intercept this window's keys.");
    }

    private static Point KeyboardKeyCenter(DrawingScene scene, IDrawingElement key)
    {
        var transform = DrawingTransform.Identity;
        for (IDrawingElement? node = key; node is not null && !ReferenceEquals(node, scene); node = node.VisualParent)
            transform = DrawingTransform.Translation(node.LayoutRect.X, node.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(node)).Concat(transform);
        return transform.TransformPoint(new Point(key.LayoutRect.Width / 2, key.LayoutRect.Height / 2));
    }

    private sealed class KeyboardEnvironmentHandler : IViewHandler
    {
        internal KeyboardEnvironmentHandler(Window window) { VirtualView = window; window.Handler = this; }
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        internal WindowEnvironmentSnapshot Snapshot;
        internal Action? Invalidated;
        public void SetVirtualView(IVirtualView view) { VirtualView = view; view.Handler = this; }
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (command != WindowEnvironmentRequest.Command || args is not WindowEnvironmentRequest request) return false;
            if (request.Invalidated is { } invalidated) { Invalidated = invalidated; request.Observation = new Observation(() => Invalidated = null); }
            request.SetResult(Snapshot); return true;
        }
        private sealed class Observation(Action dispose) : IDisposable { public void Dispose() => dispose(); }
    }
}
