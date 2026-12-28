using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextBlockSelectionTests
{
    public TestContext TestContext { get; set; } = null!;
    [TestMethod]
    public void SelectedRunColorsCannotBleedThroughSelectionForeground()
    {
        byte[] Paint(Color keyword, Color type)
        {
            using var scene = new DrawingScene();
            var font = new FontDescriptor("Consolas", 20);
            using var block = new DrawingSelectableTextBlock
            {
                Width = 320, Height = 80, Foreground = Brushes.Black,
                SelectionBrush = Brushes.Blue, SelectionForegroundBrush = Brushes.White,
                IsInactiveSelectionHighlightEnabled = true,
                RichText = new RichTextDocument(new[] {
                    new RichTextRun("public ", new(font, keyword)),
                    new RichTextRun("int", new(font, type)) })
            };
            scene.Children.Add(block);
            scene.Arrange(new Rect(0, 0, 320, 80)); scene.OnLoaded();
            block.Arrange(new Rect(0, 0, 320, 80));
            block.SelectText(0, 10);
            return TestSnapshots.Capture(320, 80, c => block.Draw(c)).CopyRgba32Pixels();
        }

        var first = Paint(Colors.Red, Colors.Green);
        var second = Paint(Colors.Green, Colors.Red);
        Assert.IsTrue(first.AsSpan().SequenceEqual(second),
            "Changing only the hidden run colors must not affect selected glyphs, including their antialiased edges.");
    }

    [TestMethod]
    public void SelectionHasNoCrackBetweenCharacters()
    {
        foreach (var size in new[] { 12d, 13, 15, 18, 20 })
        foreach (var scale in new[] { 1, 1.25, 1.5 })
        foreach (var runs in new[] { new[] { "public int x" }, ["public ", "int", " x"] })
        {
            using var scene = new DrawingScene(); var font = new FontDescriptor("Consolas", size);
            using var block = new DrawingSelectableTextBlock
            {
                Width = 320, Height = 60, Foreground = Brushes.Black, SelectionBrush = Brushes.Blue, IsInactiveSelectionHighlightEnabled = true,
                RichText = new RichTextDocument(runs.Select(run => new RichTextRun(run, new(font))))
            };
            scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 320, 60)); scene.OnLoaded();
            block.Arrange(new Rect(0, 0, 320, 60)); block.SelectText(0, 10);
            var pixels = TestSnapshots.Capture(480, 90, context =>
            {
                context.FillRectangle(new Rect(0, 0, 480, 90), Colors.White);
                context.ConcatTransform(new DrawingTransform(scale, 0, 0, scale, 0, 0)); block.Draw(context);
            }).CopyRgba32Pixels();
            // The top row of the line is above the glyphs.
            var blue = Enumerable.Range(0, 480).Where(x => pixels[x * 4] < 128).ToArray();
            Assert.IsTrue(blue.Length > size * 4, $"size={size}, runs={runs.Length}, scale={scale}");
            for (var x = blue[0] + 1; x < blue[^1]; x++) Assert.AreEqual(0, pixels[x * 4], $"size={size}, runs={runs.Length}, scale={scale}, x={x}");
        }
    }

    [TestMethod]
    public async Task InactiveSelectionOptInOnlyChangesPaint()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingSelectableTextBlock { Text = "selected", Width = 180, Height = 60,
            Foreground = Brushes.Black, SelectionBrush = Brushes.Blue };
        using var other = new DrawingButton();
        scene.Children.Add(block); scene.Children.Add(other);
        scene.Arrange(new Rect(0, 0, 320, 80)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 180, 60));
        Assert.IsTrue(block.Focus()); block.SelectText(0, 8);
        // Keep the cached layout on a single render host across the four paints.
        Task<bool>? copy = null;
        var pixels = TestSnapshots.Capture(180, 4 * 60, context =>
        {
            void Paint(int band)
            {
                using var save = context.Save();
                context.ConcatTransform(DrawingTransform.Translation(0, band * 60));
                context.ClipRectangle(new Rect(0, 0, 180, 60));
                context.FillRectangle(new Rect(0, 0, 180, 60), Colors.Black);
                block.Draw(context);
            }
            Assert.IsFalse(block.IsInactiveSelectionHighlightEnabled);
            Paint(0);
            Assert.IsTrue(other.Focus());
            Paint(1);
            block.IsInactiveSelectionHighlightEnabled = true;
            Paint(2);
            Assert.IsTrue(other.IsFocused);
            copy = block.CopyAsync();
            block.IsInactiveSelectionHighlightEnabled = false;
            Paint(3);
        }).CopyRgba32Pixels();
        int Highlight(int band) => Enumerable.Range(band * 180 * 60, 180 * 60)
            .Count(i => pixels[4*i+2] > 220 && pixels[4*i+3] == 255);
        var focused = Highlight(0);
        Assert.IsTrue(focused > 0);
        Assert.AreEqual(0, Highlight(1));
        Assert.AreEqual(focused, Highlight(2));
        Assert.IsFalse(await copy!);
        Assert.AreEqual(0, Highlight(3));
        Assert.AreEqual("selected", block.SelectedText);
    }

    [TestMethod]
    public void SelectedRichInkOverridesRunColorsOnlyInsideSelection()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingSelectableTextBlock
        {
            Width = 320, Height = 80, Foreground = Brushes.Black, SelectionBrush = Brushes.Blue, SelectionForegroundBrush = Brushes.White,
            RichText = new RichTextDocument(new[] {
                new RichTextRun("HH", new(new FontDescriptor(fontSize: 28), Colors.Red)),
                new RichTextRun("HH", new(new FontDescriptor(fontSize: 28), Colors.Green)) })
        };
        scene.Children.Add(block);
        scene.Arrange(new Rect(0, 0, 320, 80)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 320, 80));
        Assert.IsTrue(block.Focus());
        block.SelectText(0, 3);
        var pixels = TestSnapshots.Capture(320, 80, c => block.Draw(c)).CopyRgba32Pixels();
        int white = 0, green = 0, red = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i+3] < 240) continue;
            if (pixels[i] > 230 && pixels[i+1] > 230 && pixels[i+2] > 230) white++;
            if (pixels[i+1] > 90 && pixels[i] < 40 && pixels[i+2] < 40) green++;
            if (pixels[i] > 230 && pixels[i+1] < 30) red++;
        }
        TestContext.WriteLine($"white={white}, green={green}, red={red}");
        Assert.IsTrue(white > 20 && green > 5 && red == 0, $"white={white}, green={green}, red={red}");
    }

    [TestMethod]
    public void AdjacentRichFragmentsShareOneSelectionBackground()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingSelectableTextBlock
        {
            Width = 320, Height = 80, Foreground = Brushes.Black, SelectionBrush = Brushes.Blue,
            RichText = new RichTextDocument(Enumerable.Range(0, 10).Select(i =>
                new RichTextRun("W", new(new FontDescriptor(fontSize: 17 + i % 2), Colors.Red))))
        };
        scene.Children.Add(block);
        scene.Arrange(new Rect(0, 0, 320, 80)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 320, 80));
        Assert.IsTrue(block.Focus()); block.SelectText(0, 10);
        var pixels = TestSnapshots.Capture(480, 120, c => block.Draw(c), 1.5).CopyRgba32Pixels();
        var covered = Enumerable.Range(0, 480).Where(x => pixels[(480 + x)*4+3] == 255).ToArray();
        Assert.IsTrue(covered.Length > 50);
        for (var x = covered.First(); x <= covered.Last(); x++)
            Assert.AreEqual(255, (int)pixels[(480 + x)*4+3], $"selection seam at {x}");
    }

    [TestMethod]
    public async Task SelectableDisplayTextCopiesGraphemesAndNeverOffersEditing()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingTextBlock { IsSelectable = true, Text = "A😀e\u0301中文", Width = 300, Height = 60 };
        var clipboard = new Clipboard(); scene.TextClipboard = clipboard;
        scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 300, 60)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 300, 60));
        Assert.IsTrue(block.Focus());
        block.SelectText(1, 5);
        Assert.AreEqual("😀e\u0301", block.SelectedText);
        Assert.IsTrue(await block.CopyAsync());
        CollectionAssert.AreEqual(new[] { "😀e\u0301" }, clipboard.Writes);
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(10, 10), out var menu));
        CollectionAssert.AreEqual(new[] { TextEditMenuAction.SelectAll, TextEditMenuAction.Copy }, menu!.Actions.ToArray());
        Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.Cut));
        Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.Paste));
        scene.OnKeyDown(new KeyEventArgs(Key.V, ModifierKeys.Ctrl));
        scene.OnKeyDown(new KeyEventArgs(Key.X, ModifierKeys.Cmd));
        Assert.AreEqual(0, clipboard.Reads); Assert.AreEqual("A😀e\u0301中文", block.Text);
        Assert.IsTrue(block.SemanticTextState.IsReadOnly); Assert.IsFalse(block.SetSemanticText("changed"));
        block.SelectAll(); Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.Copy), "A changed selection invalidates the native menu.");
        scene.OnKeyDown(new KeyEventArgs(Key.C, ModifierKeys.Cmd));
        Assert.AreEqual(block.Text, clipboard.Writes.Last());
        block.IsSelectable = false;
        Assert.IsFalse(block.Focusable); Assert.IsNull(block.Cursor); Assert.AreEqual(0, block.Selection.Length);
        Assert.IsFalse(await block.CopyAsync()); Assert.IsFalse(scene.TryGetTextEditMenu(new Point(10, 10), out _));
    }

    [TestMethod]
    public async Task RichDisplayTextCopiesTheDocumentAndClampsSelectionWhenItChanges()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingTextBlock { IsSelectable = true, Width = 300, Height = 80,
            Text = "not the displayed text", RichText = new RichTextDocument(new[] {
                new RichTextRun("中文", new(new FontDescriptor(fontSize: 24), Colors.Red)), new RichTextRun(" 😀 e\u0301") }) };
        var clipboard = new Clipboard(); scene.TextClipboard = clipboard;
        scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 300, 80)); scene.OnGotFocus(EventArgs.Empty); block.Focus();
        block.Arrange(new Rect(0, 0, 300, 80));
        scene.OnKeyDown(new KeyEventArgs(Key.A, ModifierKeys.Ctrl));
        Assert.IsTrue(await block.CopyAsync()); Assert.AreEqual("中文 😀 e\u0301", clipboard.Writes.Single());
        Assert.IsTrue(block.TryPublishRichClipboardSelection((text, html) =>
            text == "中文 😀 e\u0301" && RichTextTransfer.FromHtml(html).Runs[0].Style.Font?.FontSize == 24));
        block.CopyingToClipboard += (_, args) => args.Handled = true;
        Assert.IsFalse(block.TryPublishRichClipboardSelection((_, _) =>
            throw new InvalidOperationException("A handled copy must not publish clipboard formats.")));
        block.RichText = new RichTextDocument(new[] { new RichTextRun("新") });
        Assert.IsTrue(block.Selection.End <= 1); Assert.IsTrue(block.SemanticTextState.Caret <= 1);
        block.IsEnabled = false; Assert.IsFalse(await block.CopyAsync());
        Assert.IsFalse(block.SetSemanticSelection(0, 1));
    }

    [TestMethod]
    public void PointerSelectionUsesThePaintedMultilineGeometryAndSurvivesLayoutRelease()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingTextBlock { IsSelectable = true, Text = "A😀e\u0301 中文\nsecond line", Width = 300, Height = 120,
            Wrapping = TextLayoutWrapping.Wrap, Foreground = Brushes.Black, SelectionBrush = Brushes.Blue };
        scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 300, 120)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 300, 120));
        TestSnapshots.Capture(300, 120, drawing =>
        {
            var geometry = (IMultilineTextGeometryContext)drawing;
            block.Draw(geometry);
            using var layout = geometry.CreateTextLayout(new TextLayoutRequest(block.Text!, block.TextStyle,
                new Size(300, double.PositiveInfinity), wrapping: TextLayoutWrapping.Wrap));
            var first = geometry.GetCaretBounds(layout, new TextCaretPosition(1));
            var last = geometry.GetCaretBounds(layout, new TextCaretPosition(5, TextCaretAffinity.Upstream));
            var start = new Point(first.X, first.Y + first.Height / 2);
            var end = new Point(last.X, last.Y + last.Height / 2);
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, start));
            scene.OnPointerMoved(Pointer(PointerPhase.Moved, end));
            scene.OnPointerReleased(Pointer(PointerPhase.Released, end));
            block.Draw(geometry);
            Assert.AreEqual("😀e\u0301", block.SelectedText);
            block.ReleaseDrawingResources();
            Assert.AreEqual("😀e\u0301", block.SelectedText);
            block.Draw(geometry);
            block.Selection = new TextSelection(0, 0);
            scene.OnKeyDown(new KeyEventArgs(Key.Down, ModifierKeys.Shift)); block.Draw(geometry);
            Assert.IsTrue(block.Selection.End >= block.Text!.IndexOf('\n') + 1, "Down must navigate to the next visual line.");
        });
    }

    [TestMethod]
    public void MixedDirectionKeyboardSelectionUsesVisualEdges()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingTextBlock { IsSelectable = true, Text = "abc אבג xyz", Width = 300, Height = 80,
            Foreground = Brushes.Black, SelectionBrush = Brushes.Blue };
        scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 300, 80)); scene.OnGotFocus(EventArgs.Empty); block.Focus();
        block.Arrange(new Rect(0, 0, 300, 80));
        TestSnapshots.Capture(300, 80, drawing =>
        {
            var geometry = (IMultilineTextGeometryContext)drawing;
            block.Draw(geometry);
            block.SelectText(5, 5);
            scene.OnKeyDown(new KeyEventArgs(Key.Right, ModifierKeys.Shift)); block.Draw(geometry);
            Assert.AreEqual(new TextSelection(4, 1), block.Selection, "Visual right inside Hebrew moves to the preceding logical boundary.");
            Assert.AreEqual("א", block.SelectedText);
            scene.OnKeyDown(new KeyEventArgs(Key.Right)); block.Draw(geometry);
            Assert.AreEqual(new TextSelection(4, 0), block.Selection);
        });
    }

    [TestMethod]
    public void SelectionDefaultsRespectOverridesAndPassiveButtonLabelsKeepClickRouting()
    {
        using var scene = new DrawingScene(); using var label = new DrawingTextBlock { Text = "passive", Width = 100, Height = 30 };
        using var button = new DrawingButton { Content = label, Width = 120, Height = 40 };
        scene.Children.Add(button); using var theme = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 300, 100)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        button.Arrange(new Rect(0, 0, 120, 40)); label.Arrange(new Rect(0, 0, 100, 30));
        var clicks = 0; button.Click += (_, _) => clicks++;
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, new Point(10, 10)));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, new Point(10, 10)));
        Assert.AreEqual(1, clicks); Assert.IsFalse(label.IsSemanticVisible);
        label.Focusable = false; label.Cursor = CursorShape.Hand; label.SelectionBrush = Brushes.Green;
        label.IsSelectable = true; Assert.IsFalse(label.Focusable); Assert.AreEqual(CursorShape.Hand, label.Cursor);
        Assert.AreSame(Brushes.Green, label.SelectionBrush);
        label.IsSelectable = false; Assert.AreEqual(CursorShape.Hand, label.Cursor); Assert.IsFalse(label.Focusable);
    }

    [TestMethod]
    public async Task ReadOnlyTextBoxSupportsPointerSelectionCopyAndCopyOnlyMenu()
    {
        using var scene = new DrawingScene(); using var box = new DrawingTextBox { IsReadOnly = true, Text = "read only", Width = 240, Height = 44 };
        var clipboard = new Clipboard(); scene.TextClipboard = clipboard;
        scene.Children.Add(box); using var theme = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 300, 100)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        box.Arrange(new Rect(0, 0, 240, 44));
        TestSnapshots.Capture(300, 100, drawing =>
        {
            var presenter = box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter");
            presenter.Draw(drawing);
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, new Point(7, 20)));
            TestContext.WriteLine($"Pressed: focus={box.IsFocused}, target={scene.GetCapturedElement(1)?.GetType().Name}, layout={box.LayoutRect}");
            scene.OnPointerMoved(Pointer(PointerPhase.Moved, new Point(130, 20)));
            scene.OnPointerReleased(Pointer(PointerPhase.Released, new Point(130, 20)));
            presenter.Draw(drawing);
        });
        Assert.IsTrue(box.Selection.Length > 0, $"selection={box.Selection}, focused={box.IsFocused}, template={box.TemplateRoot?.LayoutRect}, presenter={box.TemplateNameScope?.Find<DrawingTextBoxPresenter>("PART_TextPresenter")?.LayoutRect}"); Assert.IsTrue(await box.CopyAsync());
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(20, 20), out var menu));
        Assert.IsTrue(menu!.Actions.Contains(TextEditMenuAction.Copy));
        Assert.IsFalse(menu.Actions.Contains(TextEditMenuAction.Cut)); Assert.IsFalse(menu.Actions.Contains(TextEditMenuAction.Paste));
        Assert.IsFalse(await box.PasteAsync()); Assert.AreEqual("read only", box.Text);
    }

    [TestMethod]
    public void PassiveTextDecorationsDoNotBlockAContainingEditorsMenu()
    {
        using var scene = new DrawingScene(); using var box = new DrawingTextBox { Text = "readonly", IsReadOnly = true };
        using var label = new DrawingTextBlock { Text = "decoration" };
        box.Template = new DrawingControlTemplate(_ => label);
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 240, 40)); box.Arrange(new Rect(0, 0, 240, 40));
        label.Arrange(new Rect(0, 0, 100, 30)); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(10, 10), out var menu));
        Assert.IsTrue(menu!.Actions.Contains(TextEditMenuAction.SelectAll));
    }

    private static PointerEventArgs Pointer(PointerPhase phase, Point point) => new(phase, PointerDeviceType.Mouse)
    { X = point.X, Y = point.Y, Button = MouseButton.Left, PointerId = 1 };
    private sealed class Clipboard : ITextClipboard
    {
        public bool IsTextSupported => true;
        internal readonly List<string?> Writes = new(); internal int Reads;
        public Task<bool> SetTextAsync(string? text) { Writes.Add(text); return Task.FromResult(true); }
        public Task<string?> GetTextAsync() { Reads++; return Task.FromResult<string?>("do not paste"); }
    }
}

