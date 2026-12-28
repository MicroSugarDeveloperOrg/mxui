using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextBoxTouchTests
{
    [TestMethod, DataRow(false, 1d), DataRow(true, 2d)]
    public void LongPressSelectsRichTextAndCopyRetainsEditorFocus(bool readOnly, double dpi)
    {
        TestSnapshots.Capture((int)(400 * dpi), (int)(400 * dpi), drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world\nשלום", dpi);
            fixture.Box.IsReadOnly = readOnly;
            fixture.Box.RichText = new RichTextDocument([new RichTextRun("hello ", new TextRunStyle(Color: Colors.Red)), new RichTextRun("world\nשלום")]);
            var clipboard = new Clipboard(); fixture.Scene.TextClipboard = clipboard; fixture.Draw();
            LongPress(fixture, 2); Assert.AreEqual("hello", Selected(fixture));
            var toolbar = Toolbar(fixture); Assert.IsTrue(toolbar.IsOpen); Assert.IsTrue(fixture.Box.AreSelectionHandlesVisible);
            Assert.AreEqual(!readOnly, toolbar.CanCut); Assert.AreEqual(!readOnly, toolbar.CanPaste);
            Assert.AreEqual(!readOnly, toolbar.TemplateNameScope!.Get<DrawingButton>("PART_CutButton").IsVisible);
            var copy = toolbar.TemplateNameScope.Get<DrawingButton>("PART_CopyButton"); Assert.IsFalse(copy.Focusable);
            Click(fixture.Scene, copy);
            Assert.AreEqual("hello", clipboard.Value); Assert.IsFalse(toolbar.IsOpen);
            Assert.AreSame(fixture.Box, fixture.Scene.FocusedElement); Assert.IsFalse(fixture.Box.AreSelectionHandlesVisible);
            Assert.AreEqual("hello world\nשלום", fixture.Box.Text);
        }, dpi);
    }

    [TestMethod, DataRow("A😀B", 1, "😀"), DataRow("a e\u0301 z", 2, "e\u0301"),
        DataRow("a 👩‍👩‍👧‍👦 z", 2, "👩‍👩‍👧‍👦"), DataRow("中文文本", 1, "文"), DataRow("abc אבג xyz", 5, "אבג")]
    public void SharedWordRulesPreserveClustersAndMixedDirection(string text, int offset, string expected)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, text); LongPress(fixture, offset);
            Assert.AreEqual(expected, Selected(fixture)); Assert.IsTrue(Toolbar(fixture).IsOpen);
        });
    }

    [TestMethod]
    public void SelectAllRefreshesItsMenuAndHandleReleaseRestoresTheToolbar()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world\nsecond line"); fixture.Scene.TextClipboard = new Clipboard();
            LongPress(fixture, 2); var toolbar = Toolbar(fixture);
            Click(fixture.Scene, toolbar.TemplateNameScope!.Get<DrawingButton>("PART_SelectAllButton")); fixture.Draw();
            Assert.AreEqual(fixture.Box.Text, Selected(fixture)); Assert.IsTrue(toolbar.IsOpen);
            Assert.IsFalse(toolbar.TemplateNameScope.Get<DrawingButton>("PART_SelectAllButton").IsEnabled);
            LongPress(fixture, 2);
            var handle = fixture.Context.Ellipses.Last(); var point = new Point(handle.X + 5, handle.Y + 5);
            fixture.Pointer(PointerPhase.Pressed, point); fixture.Draw();
            Assert.IsTrue(fixture.Scene.IsTouchSelectionDragging); Assert.IsFalse(toolbar.IsOpen); Assert.IsTrue(fixture.Lens!.IsOpen);
            Assert.IsTrue(fixture.Scene.TryBeginTouchSelection(new Point(30, 135)), "A held handle suppresses another word-selection request.");
            fixture.Pointer(PointerPhase.Moved, new Point(point.X + 25, point.Y)); fixture.Draw();
            fixture.Pointer(PointerPhase.Released, new Point(point.X + 25, point.Y)); fixture.Draw();
            Assert.IsFalse(fixture.Lens.IsOpen); Assert.IsTrue(toolbar.IsOpen); Assert.AreSame(fixture.Box, fixture.Scene.FocusedElement);
        });
    }

    [TestMethod]
    public void CutPasteKeepRichFormattingAndRemainUndoable()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            fixture.Box.RichText = RichTextDocument.FromText("hello world", new TextRunStyle(Color: Colors.Red));
            var clipboard = new Clipboard(); fixture.Scene.TextClipboard = clipboard; fixture.Draw(); LongPress(fixture, 2);
            Click(fixture.Scene, Toolbar(fixture).TemplateNameScope!.Get<DrawingButton>("PART_CutButton"));
            Assert.AreEqual("hello", clipboard.Value); Assert.AreEqual(" world", fixture.Box.Text); Assert.IsTrue(fixture.Box.Undo()); fixture.Draw();
            LongPress(fixture, 2); clipboard.Value = "替换";
            Click(fixture.Scene, Toolbar(fixture).TemplateNameScope!.Get<DrawingButton>("PART_PasteButton"));
            Assert.AreEqual("替换 world", fixture.Box.Text); Assert.AreEqual(Colors.Red, fixture.Box.RichText!.StyleAt(0).Color);
            Assert.IsTrue(fixture.Box.Undo()); Assert.AreEqual("hello world", fixture.Box.Text);
            Assert.AreSame(fixture.Box, fixture.Scene.FocusedElement);
        });
    }

    [TestMethod]
    public async Task RetiredMenuAndAsynchronousClipboardCannotEditAReplacementDocument()
    {
        // Only the synchronous setup paints. Clipboard completion does not use the context.
        Task? completion = null;
        TestSnapshots.Capture(400, 400, drawing => completion = VerifyAsync(drawing));
        await completion!;

        async Task VerifyAsync(MicroSugar.Mxui.Rendering.IDrawingContext drawing)
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            var clipboard = new Clipboard { PendingRead = new TaskCompletionSource<string?>() }; fixture.Scene.TextClipboard = clipboard;
            fixture.Scene.TextClipboardDispatcher = new InlineDispatcher();
            LongPress(fixture, 2); Assert.IsTrue(fixture.Box.TryGetTextEditMenu(Point.Zero, out var menu));
            var paste = menu!.ExecuteAsync(TextEditMenuAction.Paste);
            fixture.Box.Text = "replacement"; clipboard.PendingRead.SetResult("late");
            Assert.IsFalse(await paste); Assert.AreEqual("replacement", fixture.Box.Text);
            Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.Cut)); Assert.IsFalse(Toolbar(fixture).IsOpen);
        }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void PlainPasteUsesTypingStyleEvenWhenAFormattedRepresentationIsInvalid(bool invalidRich)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            fixture.Box.RichText = RichTextDocument.FromText("hello world", new TextRunStyle(Color: Colors.Red));
            fixture.Box.TypingStyle = new TextRunStyle(Color: Colors.Blue);
            fixture.Box.Selection = new TextSelection(0, 5);
            var data = DataTransferPackage.Empty.WithText("new");
            if (invalidRich) data = data.WithText("invalid rich data", RichTextTransfer.Format);
            Assert.IsTrue(fixture.Box.InsertTransferData(data));
            Assert.AreEqual("new world", fixture.Box.Text);
            Assert.AreEqual(Colors.Blue, fixture.Box.RichText!.StyleAt(0).Color);
            Assert.AreEqual(Colors.Red, fixture.Box.RichText.StyleAt(4).Color);
            Assert.IsTrue(fixture.Box.Undo());
            Assert.AreEqual("hello world", fixture.Box.Text);
            Assert.AreEqual(Colors.Red, fixture.Box.RichText!.StyleAt(0).Color);
        });
    }

    [TestMethod]
    public void FormattedPasteKeepsTheFragmentStyleInsteadOfTheTypingStyle()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            fixture.Box.RichText = RichTextDocument.FromText("hello world", new TextRunStyle(Color: Colors.Red));
            fixture.Box.TypingStyle = new TextRunStyle(Color: Colors.Red);
            fixture.Box.Selection = new TextSelection(0, 5);
            var fragment = RichTextDocument.FromText("new", new TextRunStyle(Color: Colors.Blue));
            Assert.IsTrue(fixture.Box.InsertTransferData(RichTextTransfer.Export(fragment)));
            Assert.AreEqual("new world", fixture.Box.Text);
            Assert.AreEqual(Colors.Blue, fixture.Box.RichText!.StyleAt(0).Color);
            Assert.IsTrue(fixture.Box.Undo());
            Assert.AreEqual("hello world", fixture.Box.Text);
            Assert.AreEqual(Colors.Red, fixture.Box.RichText!.StyleAt(0).Color);
        });
    }

    [TestMethod]
    public async Task AsynchronousPasteCanCompleteAfterTheToolbarCloses()
    {
        // Only the synchronous setup paints. Clipboard completion does not use the context.
        Task? completion = null;
        TestSnapshots.Capture(400, 400, drawing => completion = VerifyAsync(drawing));
        await completion!;

        async Task VerifyAsync(MicroSugar.Mxui.Rendering.IDrawingContext drawing)
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            var clipboard = new Clipboard { PendingRead = new TaskCompletionSource<string?>() };
            fixture.Scene.TextClipboard = clipboard; fixture.Scene.TextClipboardDispatcher = new InlineDispatcher();
            LongPress(fixture, 2); Assert.IsTrue(fixture.Box.TryGetTextEditMenu(Point.Zero, out var menu));
            var paste = menu!.ExecuteAsync(TextEditMenuAction.Paste);
            Toolbar(fixture).CloseImmediately(); clipboard.PendingRead.SetResult("async");
            Assert.IsTrue(await paste); Assert.AreEqual("async world", fixture.Box.Text);
            Assert.AreSame(fixture.Box, fixture.Scene.FocusedElement);
        }
    }

    [TestMethod]
    public void ThirdPartyCopyOnlyTemplateRetiresItsOldEditingButtons()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            var clipboard = new Clipboard { Value = "replace" }; fixture.Scene.TextClipboard = clipboard;
            LongPress(fixture, 2); var toolbar = Toolbar(fixture); var paste = toolbar.TemplateNameScope!.Get<DrawingButton>("PART_PasteButton");
            var copy = new DrawingTextSelectionButton { Content = "custom copy" };
            var all = new DrawingTextSelectionButton { Content = "custom all" };
            toolbar.Template = new DrawingControlTemplate(_ => { var stack = new DrawingStack { Orientation = Orientation.Horizontal }; stack.Children.Add(copy); stack.Children.Add(all); return stack; },
                names => { names.RegisterName("PART_CopyButton", copy); names.RegisterName("PART_SelectAllButton", all); });
            paste.OnClick(new ClickEventArgs()); Assert.AreEqual("hello world", fixture.Box.Text);
            Assert.IsTrue(toolbar.IsOpen); copy.OnClick(new ClickEventArgs());
            Assert.AreEqual("hello", clipboard.Value); Assert.IsFalse(toolbar.IsOpen);
        });
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2), DataRow(3), DataRow(4), DataRow(5), DataRow(6), DataRow(7)]
    public void OwnerRetirementClosesPresentationAndInvalidatesItsMenu(int reason)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world"); fixture.Scene.TextClipboard = new Clipboard();
            LongPress(fixture, 2); var toolbar = Toolbar(fixture);
            switch (reason)
            {
                case 0: fixture.Scene.OnLostFocus(EventArgs.Empty); break;
                case 1: fixture.Box.IsEnabled = false; break;
                case 2: fixture.Box.IsVisible = false; break;
                case 3: fixture.Scene.Children.Remove(fixture.Box); break;
                case 4: fixture.Box.Template = new DrawingControlTemplate(_ => new DrawingPanel()); break;
                case 5: fixture.Box.ReleaseDrawingResources(); break;
                case 6: fixture.Box.OnTextComposition(new TextCompositionEventArgs("中")); break;
                case 7: fixture.Box.Dispose(); break;
            }
            Assert.IsFalse(toolbar.IsOpen); Assert.IsFalse(fixture.Box.AreSelectionHandlesVisible);
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void PasswordsAndCompositionDoNotStartSceneSelection(bool revealed)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "secret word");
            fixture.Box.IsPassword = true; fixture.Box.IsPasswordRevealed = revealed; fixture.Draw();
            Assert.IsFalse(fixture.Scene.TryBeginTouchSelection(new Point(35, 135)));
            fixture.Box.IsPassword = false; fixture.Box.OnTextComposition(new TextCompositionEventArgs("中"));
            Assert.IsFalse(fixture.Scene.TryBeginTouchSelection(new Point(35, 135)));
            Assert.IsFalse(fixture.Box.TryBeginTouchSelection(new Point(double.NaN, 0)));
        });
    }

    [TestMethod]
    public void AScrolledMultilineEditorResolvesWordsAtTheVisibleTextOrigin()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, string.Join("\n", Enumerable.Range(0, 12).Select(i => $"row{i} hello world")));
            fixture.Box.Selection = new TextSelection(fixture.Box.Text.Length - 5, 5); fixture.Draw();
            Assert.IsTrue(fixture.Context.LastOrigin.Y < 0);
            LongPress(fixture, fixture.Box.Text.Length - 3); Assert.AreEqual("world", Selected(fixture));
        });
    }

    [TestMethod]
    public void APlainTapDoesNotOpenSelectionActionsAndReadOnlyChangesRefreshCapabilities()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world"); fixture.Scene.TextClipboard = new Clipboard();
            fixture.Pointer(PointerPhase.Pressed, new Point(15, 12)); fixture.Draw();
            fixture.Pointer(PointerPhase.Released, new Point(15, 12)); fixture.Draw();
            Assert.IsFalse(fixture.Box.LogicalChildren.OfType<DrawingTextSelectionToolbar>().Any(toolbar => toolbar.IsOpen));
            LongPress(fixture, 2); var toolbar = Toolbar(fixture); Assert.IsTrue(toolbar.CanPaste);
            fixture.Box.IsReadOnly = true; fixture.Draw();
            Assert.IsTrue(toolbar.IsOpen); Assert.IsFalse(toolbar.CanCut); Assert.IsFalse(toolbar.CanPaste);
            Assert.IsTrue(toolbar.TemplateNameScope!.Get<DrawingButton>("PART_CopyButton").IsEnabled);
        });
    }

    [TestMethod]
    public void ARealHeldTouchCanBecomeLongPressSelectionWithoutSuppressingTheNativeGesture()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            fixture.Pointer(PointerPhase.Pressed, new Point(20, 12)); fixture.Draw();
            Assert.AreSame(fixture.Box, fixture.Scene.GetCapturedElement(9));
            Assert.IsFalse(fixture.Scene.IsTouchSelectionDragging, "A normal held touch must not suppress Android/iOS long-press recognition.");
            LongPress(fixture, 2);
            Assert.AreEqual("hello", Selected(fixture)); Assert.AreEqual(0, fixture.Scene.CaptureCount);
            fixture.Pointer(PointerPhase.Released, new Point(20, 12)); fixture.Draw();
            Assert.AreEqual("hello", Selected(fixture)); Assert.IsTrue(Toolbar(fixture).IsOpen);
        });
    }

    [TestMethod]
    public void HandleDraggingSuppressesLongPressEvenWithTheMagnifierDisabled()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world");
            fixture.Box.IsSelectionMagnifierEnabled = false; LongPress(fixture, 2);
            var handle = fixture.Context.Ellipses.Last(); fixture.Pointer(PointerPhase.Pressed, new Point(handle.X + 5, handle.Y + 5)); fixture.Draw();
            Assert.IsTrue(fixture.Scene.IsTouchSelectionDragging);
            Assert.IsTrue(fixture.Scene.TryBeginTouchSelection(new Point(30, 135)));
            Assert.AreEqual("hello", Selected(fixture)); Assert.AreSame(fixture.Box, fixture.Scene.GetCapturedElement(9));
            fixture.Pointer(PointerPhase.Cancelled, Point.Zero); Assert.IsFalse(fixture.Scene.IsTouchSelectionDragging);
        });
    }

    [TestMethod]
    public void EditingActionsWrapWithinANarrowMobileViewport()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, "hello world"); fixture.Scene.TextClipboard = new Clipboard();
            fixture.Scene.Arrange(new Rect(0, 0, 220, 400)); LongPress(fixture, 2); var toolbar = Toolbar(fixture);
            foreach (var name in new[] { "PART_CopyButton", "PART_CutButton", "PART_PasteButton", "PART_SelectAllButton" })
            {
                var button = toolbar.TemplateNameScope!.Get<DrawingButton>(name);
                var start = InScene(fixture.Scene, button, Point.Zero);
                var end = InScene(fixture.Scene, button, new Point(button.LayoutRect.Width, button.LayoutRect.Height));
                Assert.IsTrue(button.IsVisible); Assert.IsTrue(start.X >= 0 && end.X <= 220.001, name);
                Assert.IsTrue(start.Y >= 0 && end.Y <= 400.001, name);
            }
            Assert.IsTrue(toolbar.LayoutRect.Height > 60, "Four actions wrap into multiple rows on a narrow screen.");
        });
    }

    private static string Selected(DrawingTextBoxMagnifierTests.Fixture fixture) => fixture.Box.Text.Substring(fixture.Box.Selection.Start, fixture.Box.Selection.Length);
    private static DrawingTextSelectionToolbar Toolbar(DrawingTextBoxMagnifierTests.Fixture fixture) => fixture.Box.LogicalChildren.OfType<DrawingTextSelectionToolbar>().Single();
    private static void LongPress(DrawingTextBoxMagnifierTests.Fixture fixture, int offset)
    {
        fixture.Draw(); var layout = fixture.Context.LastLayout!;
        var length = System.Globalization.StringInfo.GetNextTextElement(fixture.Box.Text, offset).Length;
        var bounds = fixture.Context.GetTextRangeBounds(layout, offset, length).First(); var origin = fixture.Context.LastOrigin;
        var local = new Point(origin.X + bounds.X + bounds.Width / 2, origin.Y + bounds.Y + bounds.Height / 2);
        var point = DrawingPresentation.GetTransform(fixture.Box).TransformPoint(local);
        Assert.IsTrue(fixture.Scene.TryBeginTouchSelection(new Point(fixture.Box.LayoutRect.X + point.X, fixture.Box.LayoutRect.Y + point.Y)));
        fixture.Draw(); fixture.Scene.HitTest(Point.Zero);
    }
    private static void Click(DrawingScene scene, DrawingButton button)
    {
        scene.HitTest(Point.Zero); var local = InScene(scene, button, new Point(button.LayoutRect.Width / 2, button.LayoutRect.Height / 2));
        var args = new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Touch) { PointerId = 15, X = local.X, Y = local.Y, Button = MouseButton.Left };
        scene.OnPointerPressed(args);
        scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Touch) { PointerId = 15, X = local.X, Y = local.Y, Button = MouseButton.Left });
    }
    private static Point InScene(DrawingScene scene, IDrawingElement element, Point local)
    {
        for (IDrawingElement? node = element; node is not null && !ReferenceEquals(node, scene); node = node.VisualParent)
        { local = DrawingPresentation.GetTransform(node).TransformPoint(local); local = new Point(local.X + node.LayoutRect.X, local.Y + node.LayoutRect.Y); }
        return local;
    }
    private sealed class Clipboard : ITextClipboard
    {
        internal string? Value;
        internal TaskCompletionSource<string?>? PendingRead;
        public bool IsTextSupported => true;
        public Task<string?> GetTextAsync() => PendingRead?.Task ?? Task.FromResult(Value);
        public Task<bool> SetTextAsync(string? text) { Value = text; return Task.FromResult(true); }
    }
    private sealed class InlineDispatcher : IMxuiDispatcher
    {
        public bool IsInvokeRequired => false;
        public void Invoke(Action action) => action();
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default) { action(); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) => Task.FromResult(action());
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) => action();
    }
}
