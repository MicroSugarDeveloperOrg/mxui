using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextBoxTests
{
    [TestMethod]
    public void VisualBrushAndSnapshotsPaintEditorInkWithoutPublishingAnotherNativeEditor()
    {
        using var scene = new DrawingScene();
        using var editor = new DrawingTextBox { Width = 80, Height = 30, Text = "copy 中文", Foreground = Brushes.Red, Template = EditorTemplate() };
        using var mirror = new DrawingBorder { Width = 160, Height = 30, Background = new DrawingVisualBrush(editor) { Stretch = ImageStretch.Fill } };
        scene.Children.Add(editor); scene.Children.Add(mirror);
        editor.Arrange(new Rect(0, 0, 80, 30)); mirror.Arrange(new Rect(0, 0, 160, 30));
        scene.OnLoaded();
        var context = new NativeTextContext(true);
        var surface = new TextSurface(context);
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, context.Calls, "Only the live editor may publish native presentation.");
            Assert.IsTrue(context.InkColors.Contains(Colors.Red), "The visual brush must paint its own text copy.");
            var ink = context.InkColors.Count;
            scene.PaintSubtreeSnapshot(context, editor, new Rect(0, 0, 80, 30));
            Assert.AreEqual(1, context.Calls);
            Assert.IsGreaterThan(ink, context.InkColors.Count);
            editor.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
            Assert.AreEqual(2, context.Calls, "Drawing-only scope must end after the copy.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void PreeditBeforeDeferredPointerHitTestingNeverSelectsPreviewOffsetsInCommittedText()
    {
        using var box = new DrawingTextBox(); box.Arrange(new Rect(0, 0, 240, 44)); box.OnGotFocus(EventArgs.Empty);
        box.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 100, Y = 10, Button = MouseButton.Left });
        box.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = 100, Y = 10, Button = MouseButton.Left });
        var drawing = new HitTextContext();
        box.OnTextComposition(new("ni")); box.DrawTemplateContent(drawing);
        box.OnTextComposition(new("n")); box.DrawTemplateContent(drawing);
        Assert.AreEqual(string.Empty, box.Text); Assert.AreEqual("n", box.EditingState!.Text);
        Assert.AreEqual(1, box.EditingState.Caret); Assert.AreEqual(new TextSelection(0, 0), box.Selection);
        Assert.AreEqual(0, drawing.HitCalls, "Composition supersedes the stale pointer request.");
    }
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void NativePresentationMayReplaceOnlyEditorInkAndCanDecline(bool accepts)
    {
        using var box = new DrawingTextBox { Text = "Native / 中文", Foreground = new SolidColorBrush(Color.FromRgb(20, 30, 40)), Template = EditorTemplate() };
        box.Arrange(new Rect(0, 0, 240, 40));
        var context = new NativeTextContext(accepts);
        var part = box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter");
        part.Draw(context);
        Assert.AreEqual(1, context.Calls);
        Assert.AreSame(part, context.Part);
        Assert.AreEqual(accepts ? 0 : 1, context.InkColors.Count);
        Assert.AreEqual("Native / 中文", box.Text);
    }
    [TestMethod]
    public void TextLayoutsSurviveVisualOnlyFramesAndReleaseOnReplacementOrDetach()
    {
        using var box = new DrawingTextBox { Text = "abc" };
        box.Arrange(new Rect(0, 0, 200, 40));
        var context = new HitTextContext();
        box.DrawTemplateContent(context);
        var created = context.Layouts.Count;
        Assert.AreEqual(2, created);
        box.InvalidateVisual(); box.DrawTemplateContent(context);
        Assert.AreEqual(created, context.Layouts.Count);
        var oldText = context.Layouts.Single(layout => layout.Request.Text == "abc");
        box.Text = "abcd"; box.DrawTemplateContent(context);
        Assert.AreEqual(created + 1, context.Layouts.Count);
        Assert.IsTrue(oldText.IsDisposed);
        box.ReleaseDrawingResources();
        Assert.IsTrue(context.Layouts.All(layout => layout.IsDisposed));
        box.DrawTemplateContent(context);
        Assert.AreEqual(created + 3, context.Layouts.Count);
    }
    [TestMethod]
    public void RepeatedEmptyPreeditDoesNotReenterCaretSynchronization()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        scene.OnGotFocus(EventArgs.Empty);
        var invalidations = 0;
        box.Invalidated += (_, _) => invalidations++;
        scene.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        Assert.AreEqual(0, invalidations);
        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        scene.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        Assert.AreEqual(2, invalidations);
        scene.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        Assert.AreEqual(2, invalidations);
    }

    [TestMethod]
    public void SharedEditorMovesAndDeletesByTextElement()
    {
        var editor = new TextEditBuffer { Text = "A😀e\u0301B" };
        editor.MoveEnd();
        editor.MoveLeft();
        Assert.AreEqual(5, editor.Caret);
        Assert.IsTrue(editor.DeleteBackward());
        Assert.AreEqual("A😀B", editor.Text);
        Assert.AreEqual(3, editor.Caret);
        Assert.IsTrue(editor.DeleteBackward());
        Assert.AreEqual("AB", editor.Text);
        Assert.AreEqual(1, editor.Caret);
        editor.Select(0, 2);
        Assert.IsTrue(editor.ReplaceSelection("中文"));
        Assert.AreEqual("中文", editor.Text);
        Assert.AreEqual(new TextSelection(2, 0), editor.Selection);
    }

    [TestMethod]
    public void AccessibilitySelectionNavigationUsesWholeTextElements()
    {
        var navigation = new TextEditBuffer { Text = "A😀e\u0301B" };
        navigation.Select(1, 1);
        navigation.MoveRight(true);
        Assert.AreEqual(new TextSelection(1, 2), navigation.Selection);
        Assert.AreEqual(3, navigation.Caret);
        navigation.MoveRight(true);
        Assert.AreEqual(new TextSelection(1, 4), navigation.Selection);
        navigation.MoveLeft(true);
        Assert.AreEqual(new TextSelection(1, 2), navigation.Selection);
        navigation.MoveLeft();
        Assert.AreEqual(new TextSelection(1, 0), navigation.Selection);
    }

    [TestMethod]
    public void ScalarOffsetsRoundTripSupplementaryTextWithoutSplittingPairs()
    {
        const string value = "A😀e\u0301中";
        Assert.AreEqual(5, TextScalarOffsets.Count(value));
        CollectionAssert.AreEqual(new[] { 0, 1, 3, 4, 5, 6 },
            Enumerable.Range(0, 6).Select(offset => TextScalarOffsets.ToUtf16(value, offset)).ToArray());
        Assert.AreEqual(2, TextScalarOffsets.FromUtf16(value, 3));
        Assert.AreEqual(1, TextScalarOffsets.FromUtf16(value, 2));
        Assert.AreEqual(5, TextScalarOffsets.FromUtf16(value, value.Length));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextScalarOffsets.ToUtf16(value, -1));
    }

    [TestMethod]
    public void SharedEditHistoryRetainsOnlyTheMostRecentHundredTransactions()
    {
        var history = new TextEditHistory();
        for (var i = 0; i < 101; i++)
            history.Record(new TextEditSnapshot(i.ToString(), 0, 0),
                new TextEditSnapshot((i + 1).ToString(), 0, 0));
        for (var i = 100; i >= 1; i--)
        {
            Assert.IsTrue(history.TryUndo(out var snapshot));
            Assert.AreEqual(i.ToString(), snapshot.Text);
        }
        Assert.IsFalse(history.TryUndo(out _));
    }

    [TestMethod]
    public void CompositionPreviewIsNotCommittedAndFocusRoutesToTextBox()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "before", CaretIndex = 6 };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(box, scene.FocusedElement);
        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        Assert.AreEqual("before", box.Text);
        Assert.AreEqual("拼", box.CompositionText);
        scene.OnTextInput(new TextInputEventArgs("中文"));
        Assert.AreEqual("before中文", box.Text);
        Assert.AreEqual(string.Empty, box.CompositionText);
        scene.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        Assert.AreEqual("before中文", box.Text);
    }

    [TestMethod]
    public void KeyboardSelectionAndEditingAreSeparateFromCharacterKeys()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "hello" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        scene.OnGotFocus(EventArgs.Empty);
        var letter = new KeyEventArgs(Key.A);
        scene.OnKeyDown(letter);
        Assert.IsFalse(letter.Handled);
        Assert.AreEqual("hello", box.Text);
        scene.OnKeyDown(new KeyEventArgs(Key.A, ModifierKeys.Ctrl));
        Assert.AreEqual(new TextSelection(0, 5), box.Selection);
        var committed = new TextInputEventArgs("世界");
        scene.OnTextInput(committed);
        Assert.IsTrue(committed.Handled);
        Assert.AreEqual("世界", box.Text);
        scene.OnKeyDown(new KeyEventArgs(Key.Back));
        Assert.AreEqual("世", box.Text);
        box.IsReadOnly = true;
        scene.OnTextInput(new TextInputEventArgs("X"));
        Assert.AreEqual("世", box.Text);
    }

    [TestMethod]
    public void TextServiceDeletionWorksWithoutPhysicalKeyEvents()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B", CaretIndex = 4 };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        scene.OnGotFocus(EventArgs.Empty);
        var backward = new TextInputEventArgs(TextInputAction.DeleteBackward);
        scene.OnTextInput(backward);
        Assert.IsTrue(backward.Handled);
        Assert.AreEqual("A😀", box.Text);
        box.Selection = new TextSelection(1, 0);
        scene.OnTextInput(new TextInputEventArgs(TextInputAction.DeleteForward));
        Assert.AreEqual("A", box.Text);
        box.IsReadOnly = true;
        scene.OnTextInput(new TextInputEventArgs(TextInputAction.DeleteBackward));
        Assert.AreEqual("A", box.Text);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new TextInputEventArgs(TextInputAction.Insert));
    }

    [TestMethod]
    public void SurroundingDeletionPreservesSelectionAndUnicodeElements()
    {
        var editor = new TextEditBuffer { Text = "abXYcd" };
        editor.Select(2, 4);
        Assert.IsTrue(editor.DeleteSurrounding(2, 1));
        Assert.AreEqual("XYd", editor.Text);
        Assert.AreEqual(new TextSelection(0, 2), editor.Selection);
        Assert.AreEqual(2, editor.Caret);

        editor.Text = "A😀e\u0301B";
        editor.Select(5, 5);
        Assert.IsTrue(editor.DeleteSurrounding(1, 0, codePoints: true));
        Assert.AreEqual("A😀B", editor.Text);
        Assert.AreEqual(3, editor.Caret);
        Assert.IsTrue(editor.DeleteSurrounding(1, 0, codePoints: true));
        Assert.AreEqual("AB", editor.Text);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.DeleteSurrounding(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextInputEventArgs(0, -1, false));
    }

    [TestMethod]
    public void EditingSnapshotIncludesSelectionAndVisibleComposition()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abXYcd" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        Assert.IsNull(scene.EditingState);
        scene.OnGotFocus(EventArgs.Empty);
        box.SelectText(2, 4);
        var state = scene.EditingState!;
        Assert.AreEqual("abXYcd", state.Text);
        Assert.AreEqual(new TextSelection(2, 2), state.Selection);
        Assert.AreEqual(4, state.Caret);
        Assert.AreSame(box, state.EditorToken);
        scene.OnTextComposition(new TextCompositionEventArgs("中"));
        state = scene.EditingState!;
        Assert.AreEqual("ab中cd", state.Text);
        Assert.AreEqual(new TextSelection(3, 0), state.Selection);
        Assert.AreEqual(new TextSelection(2, 1), state.Composition);
        Assert.AreEqual("abXYcd", box.Text);
        scene.SelectText(0, 0); // IME selection is in visible-text coordinates.
        Assert.AreEqual(new TextSelection(0, 0), scene.EditingState!.Selection);
        Assert.AreEqual(new TextSelection(2, 1), scene.EditingState!.Composition);
        Assert.AreEqual(new TextSelection(2, 2), box.Selection);
        scene.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        scene.SelectText(1, 1);
        Assert.AreEqual(new TextSelection(1, 0), scene.EditingState!.Selection);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new TextEditingState("a", new TextSelection(0, 2), 0));
    }

    [TestMethod]
    public void CompositionCaretAndSelectionUseVisibleTextCoordinates()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abXYcd" };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        box.Arrange(new Rect(0, 0, 160, 35));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(2, 2);
        scene.OnTextComposition(new TextCompositionEventArgs("中文", caretOffset: 0));
        Assert.AreEqual("ab中文cd", scene.EditingState!.Text);
        Assert.AreEqual(new TextSelection(2, 2), scene.EditingState.Composition);
        Assert.AreEqual(2, scene.EditingState.Caret);
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.AreEqual(22d, box.CaretBounds!.Value.X, 0.001);
        scene.SelectText(3, 4);
        Assert.AreEqual(new TextSelection(3, 1), scene.EditingState!.Selection);
        Assert.AreEqual(4, scene.EditingState.Caret);
        Assert.AreEqual("abXYcd", box.Text);
        scene.OnTextComposition(new TextCompositionEventArgs("文", caretOffset: -9));
        Assert.AreEqual(0, scene.EditingState!.Caret);
        scene.OnTextComposition(new TextCompositionEventArgs("中文", caretOffset: 99));
        Assert.AreEqual(6, scene.EditingState!.Caret);
    }

    [TestMethod]
    public void EmptyImeCommitDeletesSelectionWithoutPhysicalKey()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abXYcd" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(2, 2);
        scene.OnTextComposition(new TextCompositionEventArgs("中"));
        scene.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        var delete = new TextInputEventArgs(TextInputAction.DeleteSelection);
        scene.OnTextInput(delete);
        Assert.IsTrue(delete.Handled);
        Assert.AreEqual("abcd", box.Text);
        Assert.AreEqual(new TextSelection(2, 0), box.Selection);
    }

    [TestMethod]
    public void MarkingExistingCompositionPreservesSelectionAndReplacesMarkedRange()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abXYcd" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 0);
        Assert.IsTrue(scene.SetCompositionRegion(4, 2));
        Assert.AreEqual("abXYcd", box.Text);
        Assert.AreEqual(new TextSelection(1, 0), scene.EditingState!.Selection);
        Assert.AreEqual(new TextSelection(2, 2), scene.EditingState.Composition);
        scene.OnTextComposition(new TextCompositionEventArgs("中"));
        Assert.AreEqual("ab中cd", scene.EditingState!.Text);
        Assert.AreEqual("abXYcd", box.Text);
        scene.OnTextInput(new TextInputEventArgs("国"));
        Assert.AreEqual("ab国cd", box.Text);
        Assert.IsNull(scene.EditingState!.Composition);
        Assert.AreEqual(new TextSelection(3, 0), box.Selection);
        Assert.IsTrue(scene.SetCompositionRegion(3, 3));
        Assert.IsNull(scene.EditingState.Composition);
        box.IsReadOnly = true;
        Assert.IsFalse(scene.SetCompositionRegion(0, 2));
    }

    [TestMethod]
    public void SurroundingDeletionDuringCompositionUsesVisibleSelection()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abXYcd" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 240, 40));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(scene.SetCompositionRegion(2, 4));
        scene.SelectText(3, 3);
        scene.OnTextInput(new TextInputEventArgs(1, 0, false));
        Assert.AreEqual("abXYcd", box.Text);
        Assert.AreEqual("abYcd", scene.EditingState!.Text);
        Assert.AreEqual(new TextSelection(2, 1), scene.EditingState.Composition);
        Assert.AreEqual(new TextSelection(2, 0), scene.EditingState.Selection);
        scene.OnTextInput(new TextInputEventArgs("Y"));
        Assert.AreEqual("abYcd", box.Text);
        Assert.IsNull(scene.EditingState!.Composition);

        box.Text = "abXYcd";
        Assert.IsTrue(scene.SetCompositionRegion(2, 4));
        scene.SelectText(3, 3);
        scene.OnTextInput(new TextInputEventArgs(2, 0, false));
        Assert.AreEqual("aXYcd", box.Text); // Only the non-composing prefix is committed.
        Assert.AreEqual("aYcd", scene.EditingState!.Text);
        Assert.AreEqual(new TextSelection(1, 1), scene.EditingState.Composition);
        scene.OnTextInput(new TextInputEventArgs("Y"));
        Assert.AreEqual("aYcd", box.Text);

        box.Text = "abXYcd";
        Assert.IsTrue(scene.SetCompositionRegion(2, 4));
        scene.SelectText(4, 4);
        scene.OnTextInput(new TextInputEventArgs(0, 1, false));
        Assert.AreEqual("abXYd", box.Text);
        Assert.AreEqual("abXYd", scene.EditingState!.Text);
        Assert.AreEqual(new TextSelection(2, 2), scene.EditingState.Composition);
        scene.OnTextInput(new TextInputEventArgs("中"));
        Assert.AreEqual("ab中d", box.Text);

        box.Text = "A😀B";
        Assert.IsTrue(scene.SetCompositionRegion(1, 2)); // A partial surrogate range expands to the element.
        Assert.AreEqual(new TextSelection(1, 2), scene.EditingState!.Composition);
        scene.SelectText(3, 3);
        scene.OnTextInput(new TextInputEventArgs(1, 0, false));
        Assert.AreEqual("AB", box.Text); // UTF-16 request must not split a surrogate pair.
    }

    [TestMethod]
    public void DrawingUsesBackendLayoutAndExposesSceneCaret()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abc", CaretIndex = 3 };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 200, 35));
        box.Arrange(new Rect(20, 0, 160, 35));
        scene.OnLoaded(); // Pointer routing requires a mounted root, unlike direct text edits.
        scene.OnGotFocus(EventArgs.Empty);
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.IsNotNull(scene.CaretBounds);
        Assert.AreEqual(50d, scene.CaretBounds.Value.X, 0.001);
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 34, Y = 10, Button = MouseButton.Left, PointerId = 0 });
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.AreEqual(new TextSelection(1, 0), box.Selection);
        Assert.AreEqual(34d, scene.CaretBounds.Value.X, 0.001);
        scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse)
        { X = 34, Y = 10, Button = MouseButton.Left, PointerId = 0 });
    }

    [TestMethod]
    public void CoreContractsDoNotDependOnDrawingImplementation()
    {
        Assert.AreSame(typeof(IView).Assembly, typeof(TextSelection).Assembly);
        Assert.AreSame(typeof(IView).Assembly, typeof(TextEditBuffer).Assembly);
        Assert.AreSame(typeof(IView).Assembly, typeof(IDrawingTextBox).Assembly);
        Assert.AreSame(typeof(IView).Assembly, typeof(ITextClipboard).Assembly);
    }

    [TestMethod]
    public void DrawingTextBoxPrefersBackendHitTestingWhenAvailable()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abc", CaretIndex = 3 };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 200, 35));
        box.Arrange(new Rect(0, 0, 160, 35));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        var context = new HitTextContext();
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.AreEqual(36d, box.CaretBounds!.Value.X, 0.001);
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 15, Y = 10, Button = MouseButton.Left, PointerId = 0 });
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.AreEqual(new TextSelection(2, 0), box.Selection);
        Assert.IsTrue(context.HitCalls > 0);
    }

    [TestMethod]
    public void LegacySingleLineBackendKeepsImmediateLogicalKeysBeforeTyping()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abc", CaretIndex = 3 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 200, 35)); box.Arrange(new Rect(0, 0, 160, 35));
        scene.OnGotFocus(EventArgs.Empty);
        box.DrawTemplateContent(new HitTextContext());
        scene.OnKeyDown(new KeyEventArgs(Key.Left));
        Assert.AreEqual(2, box.CaretPosition.TextPosition);
        scene.OnTextInput(new TextInputEventArgs("X"));
        Assert.AreEqual("abXc", box.Text);
    }

    [TestMethod]
    public void PointerDragSelectsTextAndKeepsAnchorOutsideBounds()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abcdef" };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 35));
        box.Arrange(new Rect(0, 0, 120, 35));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 14, 7));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 38, 7));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.AreEqual(new TextSelection(1, 3), box.Selection);
        Assert.AreEqual(4, scene.EditingState!.Caret);

        scene.OnPointerMoved(Pointer(PointerPhase.Moved, -20, 7));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.AreEqual(new TextSelection(0, 1), box.Selection);
        Assert.AreEqual(0, scene.EditingState!.Caret);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, -20, 7));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.AreEqual(new TextSelection(0, 1), box.Selection);
    }

    [TestMethod]
    public void DragOutsideViewportKeepsScrollingWithoutFurtherPointerMovesAndStopsOnRelease()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = new string('x', 40) };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 200, 35));
        box.Arrange(new Rect(0, 0, 60, 35));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(0, 0);
        var surface = new TextSurface();
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 14, 7));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 100, 7));
        renderer.Render(new RenderFrame(2, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16)));
        var firstEnd = box.Selection.End;
        Assert.IsTrue(firstEnd < box.Text.Length);

        var invalidations = 0;
        scene.Invalidated += (_, _) => invalidations++;
        for (var frame = 0; frame < 3; frame++)
            renderer.Render(new RenderFrame(3 + frame, TimeSpan.FromMilliseconds(50),
                TimeSpan.FromMilliseconds(66 + frame * 50)));
        Assert.IsTrue(box.Selection.End > firstEnd);
        Assert.IsTrue(invalidations > 0);

        scene.OnPointerReleased(Pointer(PointerPhase.Released, 100, 7));
        renderer.Render(new RenderFrame(6, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(216)));
        var released = box.Selection;
        renderer.Render(new RenderFrame(7, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(266)));
        Assert.AreEqual(released, box.Selection);
        renderer.Detach();
    }

    [TestMethod]
    public void DragOutsideLeftEdgeScrollsBackAndStopsAtBeginning()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = new string('x', 40), CaretIndex = 40 };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 200, 35));
        box.Arrange(new Rect(0, 0, 60, 35));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        var context = new TextContext();
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context); // The caret at the end scrolls the viewport right.

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 45, 7));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, -20, 7));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        var firstCaret = scene.EditingState!.Caret;
        Assert.IsTrue(firstCaret > 0);
        for (var frame = 0; frame < 60; frame++)
        {
            scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(50));
            box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        }
        Assert.IsTrue(scene.EditingState!.Caret < firstCaret);
        Assert.AreEqual(0, scene.EditingState.Caret);
        Assert.IsFalse(box.AdvancePointerAutoScroll(TimeSpan.FromMilliseconds(50)));

        scene.OnLostFocus(EventArgs.Empty);
        var stopped = box.Selection;
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(50));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.AreEqual(stopped, box.Selection);
    }

    [TestMethod]
    public void ShiftClickExtendsExistingSelectionWithoutLosingAnchor()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abcdef" };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 35));
        box.Arrange(new Rect(0, 0, 120, 35));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(2, 0);

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 38, 8, ModifierKeys.Shift));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 38, 8, ModifierKeys.Shift));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.AreEqual(new TextSelection(2, 2), box.Selection);

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 14, 8, ModifierKeys.Shift));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 14, 8, ModifierKeys.Shift));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new TextContext());
        Assert.AreEqual(new TextSelection(1, 1), box.Selection);
        Assert.AreEqual(1, scene.EditingState!.Caret);
    }

    [TestMethod]
    public void SelectionPaintUsesBackendRangeRectangles()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abcd", SelectionBrush = Colors.LightBlue };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 35));
        box.Arrange(new Rect(0, 0, 120, 35));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 2);
        var context = new HitTextContext();
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.IsTrue(context.RangeCalls >= 1);
        Assert.IsTrue(context.Filled.Contains(new Rect(16, 9.5, 8, 16)));
        Assert.IsTrue(context.Filled.Contains(new Rect(36, 9.5, 8, 16)));
    }

    [TestMethod]
    public void BrushAppearanceDoesNotRequireGradientOrImageTextCapabilities()
    {
        var gradient = new LinearGradientBrush(Colors.Red, Colors.Blue);
        var image = new DrawingImageBrush(DrawingImage.FromRgba32(1, 1,
            new byte[] { 12, 34, 56, 255 }));
        using var box = new DrawingTextBox
        {
            Placeholder = "Hint", PlaceholderBrush = gradient,
            Foreground = gradient, SelectionBrush = gradient, CaretBrush = image
        };
        box.Template = EditorTemplate();
        box.Arrange(new Rect(0, 0, 120, 35));
        var context = new TextContext();
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        CollectionAssert.Contains(context.InkColors, Colors.Red);

        box.Text = "abcd";
        box.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 2);
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        CollectionAssert.Contains(context.FillColors, Colors.Red);
        CollectionAssert.Contains(context.FillColors, Color.FromArgb(255, 12, 34, 56));
    }

    [TestMethod]
    public void TextGeometrySnapshotIsRetainedUntilInvalidationAndNeverKeepsTheLayout()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B" };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 35));
        box.Arrange(new Rect(0, 0, 160, 35));
        Assert.IsFalse(box.TryGetSemanticTextGeometry(out _));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());
        Assert.IsTrue(box.TryGetSemanticTextGeometry(out var first));
        CollectionAssert.AreEqual(new[] { 0, 1, 3, 4 }, first.Boundaries.ToArray());
        Assert.IsTrue(first.TryGetCaretBounds(3, out _));
        Assert.IsFalse(first.TryGetCaretBounds(2, out _));
        box.Text = "new";
        Assert.IsFalse(box.TryGetSemanticTextGeometry(out _));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());
        Assert.IsTrue(box.TryGetSemanticTextGeometry(out var second));
        Assert.IsTrue(second.Version > first.Version);
        box.ReleaseDrawingResources();
        Assert.IsFalse(box.TryGetSemanticTextGeometry(out _));
        box.Text = new string('x', 4097);
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());
        Assert.IsFalse(box.TryGetSemanticTextGeometry(out _));
        Assert.AreEqual(4097, box.SemanticTextState.Text.Length);
    }

    [TestMethod]
    public void EditingGeometryTracksVisibleImePreviewWithoutChangingCommittedSemantics()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B" };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 35));
        box.Arrange(new Rect(0, 0, 160, 35));
        using var bridge = new DrawingSemanticBridge(() => { });
        bridge.SetRoot(scene);
        var id = bridge.Snapshot().Single().Id;
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(box.Focus());
        box.Selection = new TextSelection(1, 2);
        scene.OnTextComposition(new TextCompositionEventArgs("中文", caretOffset: 1));
        box.SelectText(1, 3); // UIKit marked-text selectedRange can cover part of the preview.
        Assert.AreEqual(new TextSelection(1, 2), box.EditingState!.Selection);
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());

        Assert.AreEqual("A😀B", box.SemanticTextState.Text);
        Assert.IsFalse(bridge.TryGetTextGeometry(id, out _));
        Assert.IsTrue(bridge.TryGetTextEditingGeometry(id, out var preview));
        Assert.AreEqual("A中文B", preview.Text);
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, preview.Boundaries.ToArray());
        Assert.IsTrue(preview.TryGetCaretBounds(2, out _));

        scene.OnTextInput(new TextInputEventArgs("中文"));
        Assert.IsFalse(bridge.TryGetTextEditingGeometry(id, out _));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());
        Assert.IsTrue(bridge.TryGetTextGeometry(id, out var committed));
        Assert.IsTrue(bridge.TryGetTextEditingGeometry(id, out var live));
        Assert.AreSame(committed, live);
        Assert.AreEqual("A中文B", box.Text);
    }

    [TestMethod]
    public void TextGeometrySnapshotClipsRangesAndCopiesInputArrays()
    {
        var boundaries = new[] { 0, 1, 3 };
        var carets = new[] { new Rect(0, 0, 1, 10), new Rect(10, 0, 1, 10),
            new Rect(30, 0, 1, 10) };
        IReadOnlyList<Rect>[] glyphs =
        [
            new[] { new Rect(0, 0, 10, 10) },
            new[] { new Rect(10, 0, 20, 10) }
        ];
        var snapshot = new DrawingSemanticTextGeometry(3, "A😀", new Rect(5, 0, 20, 10),
            boundaries, carets, glyphs);
        boundaries[1] = 2;
        carets[1] = Rect.Zero;
        Assert.AreEqual(1, snapshot.Boundaries[1]);
        Assert.IsTrue(snapshot.TryGetCaretBounds(1, out var caret));
        Assert.AreEqual(10d, caret.X);
        CollectionAssert.AreEqual(new[] { new Rect(5, 0, 5, 10), new Rect(10, 0, 15, 10) },
            snapshot.GetVisibleRangeBounds(0, 3).ToArray());
        Assert.IsTrue(snapshot.TryGetVisibleTextRange(out var first, out var last));
        Assert.AreEqual(0, first);
        Assert.AreEqual(3, last);
        Assert.AreEqual(1, snapshot.HitTest(new Point(13, 4)));
    }

    [TestMethod]
    public void SemanticScrollCanRevealAnOffscreenTextRangeWithoutMovingTheSelection()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = new string('x', 30) };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 120, 35));
        box.Arrange(new Rect(0, 0, 120, 35));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());
        var selection = box.Selection;
        Assert.IsTrue(box.ScrollSemanticTextRangeIntoView(20, 20));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());
        Assert.AreEqual(selection, box.Selection);
        Assert.IsTrue(box.TryGetSemanticTextGeometry(out var geometry));
        Assert.IsTrue(geometry.TryGetCaretBounds(20, out var caret));
        Assert.IsTrue(caret.X >= geometry.ClipBounds.Left && caret.X <= geometry.ClipBounds.Right);
        Assert.IsFalse(box.ScrollSemanticTextRangeIntoView(-1, 0));
    }

    [TestMethod]
    public void CompositionBoundaryIsSnappedBeforeBackendGeometryQuery()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "e" };
        box.Template = EditorTemplate();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 35));
        box.Arrange(new Rect(0, 0, 160, 35));
        scene.OnGotFocus(EventArgs.Empty);
        scene.OnTextComposition(new TextCompositionEventArgs("\u0301"));
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new HitTextContext());
        Assert.AreEqual("e", box.Text);
    }

    [TestMethod]
    public async Task ClipboardShortcutsCopyCutAndPasteUnicodeSelection()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀e\u0301B" };
        var clipboard = new TextClipboard { ReadText = "中\r\n文" };
        scene.TextClipboard = clipboard;
        scene.TextClipboardDispatcher = new InlineDispatcher();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 180, 35));
        scene.OnGotFocus(EventArgs.Empty);

        box.Selection = new TextSelection(1, 4);
        var copy = new KeyEventArgs(Key.C, ModifierKeys.Ctrl);
        scene.OnKeyDown(copy);
        Assert.IsTrue(copy.Handled);
        CollectionAssert.AreEqual(new[] { "😀e\u0301" }, clipboard.Writes);
        Assert.AreEqual("A😀e\u0301B", box.Text);

        var cut = new KeyEventArgs(Key.X, ModifierKeys.Cmd);
        scene.OnKeyDown(cut);
        Assert.IsTrue(cut.Handled);
        Assert.AreEqual("AB", box.Text);
        Assert.AreEqual(new TextSelection(1, 0), box.Selection);

        var paste = new KeyEventArgs(Key.V, ModifierKeys.Ctrl);
        scene.OnKeyDown(paste);
        Assert.IsTrue(paste.Handled);
        Assert.AreEqual("A中文B", box.Text);
        Assert.AreEqual(new TextSelection(3, 0), box.Selection);
        Assert.IsFalse(await box.CopyAsync()); // No selection is a no-op.
    }

    [TestMethod]
    public async Task NativeTextEditMenuUsesLiveSelectionAndRejectsStaleCommands()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B" };
        var clipboard = new TextClipboard { ReadText = "中" };
        scene.TextClipboard = clipboard;
        scene.TextClipboardDispatcher = new InlineDispatcher();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 200, 40));
        box.Arrange(new Rect(0, 0, 160, 35));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 2);

        Assert.IsFalse(scene.TryGetTextEditMenu(new Point(190, 10), out _));
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(20, 10), out var menu));
        Assert.IsNotNull(menu);
        CollectionAssert.AreEqual(new[] { TextEditMenuAction.SelectAll, TextEditMenuAction.Copy,
            TextEditMenuAction.Cut, TextEditMenuAction.Paste }, menu.Actions.ToArray());
        Assert.IsTrue(await menu.ExecuteAsync(TextEditMenuAction.Copy));
        CollectionAssert.AreEqual(new[] { "😀" }, clipboard.Writes);
        Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.Redo)); // Not offered.
        box.Selection = new TextSelection(0, 0);
        Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.Cut)); // Stale selection.
        Assert.AreEqual("A😀B", box.Text);

        box.Selection = new TextSelection(1, 2);
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(20, 10), out menu));
        Assert.IsTrue(await menu!.ExecuteAsync(TextEditMenuAction.Cut));
        Assert.AreEqual("AB", box.Text);
        Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.Paste)); // Stale menu.
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(20, 10), out menu));
        Assert.IsTrue(await menu!.ExecuteAsync(TextEditMenuAction.Undo));
        Assert.AreEqual("A😀B", box.Text);
        box.IsReadOnly = true;
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(20, 10), out menu));
        Assert.IsFalse(menu!.Actions.Contains(TextEditMenuAction.Cut));
        Assert.IsFalse(menu.Actions.Contains(TextEditMenuAction.Paste));
    }

    [TestMethod]
    public Task ClipboardFailureReadOnlyAndStaleAsyncCompletionDoNotEdit()
        => DrawingUiThreadTest.Run(async dispatcher =>
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "hello" };
        var clipboard = new TextClipboard { WriteSucceeds = false, ReadText = "X" };
        scene.TextClipboard = clipboard;
        scene.TextClipboardDispatcher = dispatcher;
        var ownerThread = Environment.CurrentManagedThreadId;
        var editThreads = new List<int>();
        box.TextChanged += (_, _) => editThreads.Add(Environment.CurrentManagedThreadId);
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 180, 35));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 3);

        Assert.IsFalse(await box.CutAsync());
        Assert.AreEqual("hello", box.Text);
        clipboard.WriteSucceeds = true;
        box.IsReadOnly = true;
        Assert.IsTrue(await box.CopyAsync());
        Assert.IsFalse(await box.CutAsync());
        Assert.IsFalse(await box.PasteAsync());
        Assert.AreEqual("hello", box.Text);
        box.IsReadOnly = false;

        var read = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        clipboard.PendingRead = read.Task;
        var pendingPaste = box.PasteAsync();
        box.Selection = new TextSelection(0, 0);
        read.SetResult("stale");
        Assert.IsFalse(await pendingPaste);
        Assert.AreEqual("hello", box.Text);

        clipboard.PendingRead = null;
        var nextRead = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        clipboard.PendingRead = nextRead.Task;
        var validPaste = box.PasteAsync();
        nextRead.SetResult("Z");
        Assert.IsTrue(await validPaste);
        Assert.AreEqual("Zhello", box.Text);

        clipboard.PendingRead = null;
        var write = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        clipboard.PendingWrite = write.Task;
        box.Selection = new TextSelection(1, 3);
        var pendingCut = box.CutAsync();
        scene.OnLostFocus(EventArgs.Empty);
        write.SetResult(true);
        Assert.IsFalse(await pendingCut);
        Assert.AreEqual("Zhello", box.Text);
        CollectionAssert.AreEqual(new[] { ownerThread }, editThreads);
    });

    [TestMethod]
    [DoNotParallelize]
    public void UndoRedoRestoresUnicodeTextAndSelectionAndInvalidatesRedoOnNewEdit()
    {
        using var standard = new StandardKeyboardScope();
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 180, 35));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 2);

        scene.OnTextInput(new TextInputEventArgs("中"));
        scene.OnKeyDown(new KeyEventArgs(Key.Back));
        Assert.AreEqual("AB", box.Text);
        Assert.IsTrue(box.CanUndo);
        Assert.IsFalse(box.CanRedo);

        var undo = new KeyEventArgs(Key.Z, ModifierKeys.Ctrl);
        scene.OnKeyDown(undo);
        Assert.IsTrue(undo.Handled);
        Assert.AreEqual("A中B", box.Text);
        Assert.AreEqual(new TextSelection(2, 0), box.Selection);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("A😀B", box.Text);
        Assert.AreEqual(new TextSelection(1, 2), box.Selection);
        Assert.IsFalse(box.CanUndo);

        scene.OnKeyDown(new KeyEventArgs(Key.Z, ModifierKeys.Cmd | ModifierKeys.Shift));
        Assert.AreEqual("A中B", box.Text);
        scene.OnKeyDown(new KeyEventArgs(Key.Y, ModifierKeys.Ctrl));
        Assert.AreEqual("AB", box.Text);
        Assert.IsFalse(box.CanRedo);
        Assert.IsTrue(box.Undo());
        scene.OnTextInput(new TextInputEventArgs("文"));
        Assert.AreEqual("A中文B", box.Text);
        Assert.IsFalse(box.CanRedo);
    }

    [TestMethod]
    public void CompositionPreviewIsNotHistoryAndCommitIsSingleUndoStep()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "ab", CaretIndex = 2 };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 180, 35));
        scene.OnGotFocus(EventArgs.Empty);

        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        scene.OnTextComposition(new TextCompositionEventArgs("拼音"));
        Assert.IsFalse(box.CanUndo);
        Assert.IsFalse(box.Undo());
        scene.OnTextInput(new TextInputEventArgs("中"));
        Assert.AreEqual("ab中", box.Text);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("ab", box.Text);
        Assert.IsFalse(box.CanUndo);
        Assert.IsTrue(box.Redo());
        Assert.AreEqual("ab中", box.Text);
    }

    [TestMethod]
    public void SurroundingDeletionOutsideCompositionAndFinalCommitAreSeparateHistorySteps()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "abXYcd" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 180, 35));
        scene.OnGotFocus(EventArgs.Empty);

        Assert.IsTrue(scene.SetCompositionRegion(2, 4));
        scene.SelectText(3, 3);
        scene.OnTextInput(new TextInputEventArgs(2, 0, false));
        Assert.AreEqual("aXYcd", box.Text);
        Assert.IsFalse(box.CanUndo); // An active composition must finish before history navigation.
        scene.OnTextInput(new TextInputEventArgs("Y"));
        Assert.AreEqual("aYcd", box.Text);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("aXYcd", box.Text);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("abXYcd", box.Text);
    }

    [TestMethod]
    public async Task ClipboardEditsJoinHistoryWhileExternalTextAndReadOnlyGuardIt()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B" };
        scene.TextClipboard = new TextClipboard { ReadText = "中文" };
        scene.TextClipboardDispatcher = new InlineDispatcher();
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 180, 35));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 2);

        Assert.IsTrue(await box.CutAsync());
        Assert.AreEqual("AB", box.Text);
        Assert.IsTrue(await box.PasteAsync());
        Assert.AreEqual("A中文B", box.Text);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("AB", box.Text);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("A😀B", box.Text);
        Assert.AreEqual(new TextSelection(1, 2), box.Selection);

        box.IsReadOnly = true;
        Assert.IsFalse(box.CanRedo);
        Assert.IsFalse(box.Redo());
        box.IsReadOnly = false;
        Assert.IsTrue(box.CanRedo);
        box.Text = "external";
        Assert.IsFalse(box.CanUndo);
        Assert.IsFalse(box.CanRedo);
        Assert.IsFalse(box.Redo());
    }

    [TestMethod]
    public void ContentAlignmentMovesTextPointerCoordinatesCaretAndSemanticGeometryTogether()
    {
        using var box = new DrawingTextBox { Width = 120, Height = 60, Text = "ABCD", Foreground = Brushes.Red,
            Padding = new Thickness(10, 8, 20, 12), HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Bottom, Template = EditorTemplate() };
        box.Arrange(new Rect(0, 0, 120, 60)); box.OnGotFocus(EventArgs.Empty);
        var context = new HitTextContext(); box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.AreEqual(new Point(39, 32), context.Origins.Last());
        box.OnPointerPressed(Pointer(PointerPhase.Pressed, 60, 34)); box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.AreEqual(new Point(21, 0), context.LastHit);
        Assert.IsTrue(box.TryGetSemanticTextGeometry(out var first));
        Assert.AreEqual(new Rect(10, 8, 90, 40), first.ClipBounds);
        Assert.IsTrue(first.TryGetCaretBounds(2, out var caret)); Assert.AreEqual(new Rect(59, 32, 1, 16), caret);
        box.Padding = new Thickness(4); box.HorizontalContentAlignment = HorizontalAlignment.Right;
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.AreEqual(new Point(84, 40), context.Origins.Last());
        Assert.IsTrue(box.TryGetSemanticTextGeometry(out var second)); Assert.IsTrue(second.Version > first.Version);
        Assert.AreEqual(new Rect(4, 4, 112, 52), second.ClipBounds);
        box.BorderThickness = 2;
        box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(context);
        Assert.AreEqual(new Point(82, 38), context.Origins.Last());
        Assert.IsTrue(box.TryGetSemanticTextGeometry(out var bordered));
        Assert.AreEqual(new Rect(6, 6, 108, 48), bordered.ClipBounds);
    }

    // Geometry tests use a neutral presenter: Ant Design's spacing, adorners and
    // line-height policy are covered by the theme integration tests, not fixed here.
    private static DrawingControlTemplate EditorTemplate() => new(_ => new DrawingTextBoxPresenter(),
        context => context.RegisterName("PART_TextPresenter", context.Root));

    [TestMethod]
    [DataRow(Key.Return, "abc\n\ndef")]
    [DataRow(Key.Tab, "abc\t\ndef")]
    [DataRow(Key.Back, "ab\ndef")]
    [DataRow(Key.Delete, "abcdef")]
    public void PendingEndBeforeFirstLayoutUsesLogicalLine(Key edit, string expected)
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Wrapping = TextLayoutWrapping.Wrap, AcceptsReturn = true,
            AcceptsTab = true, NewLine = "\n", Text = "abc\ndef" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 140, 60));
        scene.OnGotFocus(EventArgs.Empty);
        scene.OnKeyDown(LineNavigation.End());
        scene.OnKeyDown(new KeyEventArgs(edit));
        Assert.AreEqual(expected, box.Text);
        scene.OnKeyDown(LineNavigation.Start());
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("abc\ndef", box.Text);
        Assert.AreEqual(3, box.CaretIndex);
        scene.OnKeyDown(new KeyEventArgs(Key.Down));
        Assert.IsTrue(box.Redo());
        Assert.AreEqual(expected, box.Text);
    }

    [TestMethod]
    public async Task ClipboardCompositionAndPartialSelectionRespectPendingNavigation()
    {
        using var scene = new DrawingScene();
        scene.SetDetachedTextBackend(TestSnapshots.Create());
        var clipboard = new TextClipboard { ReadText = "X" };
        scene.TextClipboard = clipboard;
        scene.TextClipboardDispatcher = new InlineDispatcher();
        using var box = new DrawingTextBox { Wrapping = TextLayoutWrapping.Wrap, Text = "abc\ndef" };
        scene.Children.Add(box);
        var bounds = new Rect(0, 0, 140, 60);
        scene.Arrange(bounds); box.Arrange(bounds); scene.OnGotFocus(EventArgs.Empty);
        scene.OnKeyDown(LineNavigation.End(extend: true));
        Assert.IsTrue(await box.CutAsync());
        Assert.AreEqual("\ndef", box.Text);
        Assert.AreEqual("abc", clipboard.Writes.Single());
        box.CaretIndex = 1;
        scene.OnKeyDown(LineNavigation.End());
        Assert.IsTrue(await box.PasteAsync());
        Assert.AreEqual("\ndefX", box.Text);
        scene.OnKeyDown(LineNavigation.Start());
        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        scene.OnTextInput(new TextInputEventArgs("字"));
        Assert.AreEqual("\n字defX", box.Text);
        scene.OnKeyDown(LineNavigation.End(extend: true));
        box.SelectionStart = 1;
        Assert.AreEqual("字defX", box.SelectedText);
    }

    private sealed class TextClipboard : ITextClipboard
    {
        public bool IsTextSupported => true;
        public bool WriteSucceeds = true;
        public string? ReadText;
        public Task<bool>? PendingWrite;
        public Task<string?>? PendingRead;
        public List<string?> Writes { get; } = new();
        public Task<bool> SetTextAsync(string? text)
        { Writes.Add(text); return PendingWrite ?? Task.FromResult(WriteSucceeds); }
        public Task<string?> GetTextAsync() => PendingRead ?? Task.FromResult(ReadText);
    }
    private sealed class InlineDispatcher : IMxuiDispatcher
    {
        public bool IsInvokeRequired => false;
        public void Invoke(Action action) => action();
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
        { action(); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
            => Task.FromResult(action());
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
            => action();
    }

    private class TextContext : ITextLayoutContext
    {
        public List<Rect> Filled { get; } = new();
        public List<Color> FillColors { get; } = new();
        public List<Color> InkColors { get; } = new();
        public List<Point> Origins { get; } = new();
        public List<TextLayout> Layouts { get; } = new();
        public TextLayout CreateTextLayout(TextLayoutRequest request)
        { var layout = new Layout(request); Layouts.Add(layout); return layout; }
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) { InkColors.Add(color); Origins.Add(origin); }
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { Filled.Add(bounds); FillColors.Add(color); }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new TextLayoutMetrics(new Size(request.Text.Length * 8, 16), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
    }
    private sealed class NativeTextContext(bool accepts) : TextContext, IDrawingNativeTextPresentationContext
    {
        internal int Calls;
        internal IDrawingElement? Part;
        public bool TryPresentText(IDrawingElement part, IDrawingTextBoxPresentationFrame frame)
        { Calls++; Part = part; return accepts; }
    }
    private sealed class HitTextContext : TextContext, ITextRangeGeometryContext
    {
        public int HitCalls;
        public int RangeCalls;
        public Point LastHit;
        public Rect GetCaretBounds(TextLayout layout, int textPosition)
        {
            if (textPosition != layout.Request.Text.Length && textPosition != 0 &&
                Array.BinarySearch(System.Globalization.StringInfo.ParseCombiningCharacters(layout.Request.Text),
                    textPosition) < 0)
                throw new ArgumentOutOfRangeException(nameof(textPosition));
            return new Rect(textPosition * 10, 0, 1, 16);
        }
        public int HitTestTextPosition(TextLayout layout, Point point) { HitCalls++; LastHit = point; return 2; }
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
        {
            RangeCalls++;
            return new[] { new Rect(10, 0, 8, 16), new Rect(30, 0, 8, 16) };
        }
    }

    private sealed class TextSurface : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly TextContext _context;
        internal TextSurface(TextContext? context = null) => _context = context ?? new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(200, 35), 200, 35, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(_context);
        private sealed class Session(TextContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() { }
        }
    }

    private static PointerEventArgs Pointer(PointerPhase phase, double x, double y,
        ModifierKeys modifiers = ModifierKeys.None) =>
        new(phase, PointerDeviceType.Mouse)
        {
            X = x, Y = y, Button = MouseButton.Left, PointerId = 0, Modifiers = modifiers
        };
}
