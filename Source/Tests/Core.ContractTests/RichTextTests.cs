using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RichTextTests
{
    private static readonly TextRunStyle Red = new(Color: Colors.Red);
    private static readonly TextRunStyle Blue = new(Color: Colors.Blue);
    [TestMethod, DataRow("ab", false), DataRow("", false), DataRow("ab", true)]
    public void ImmediateInputAndHistoryPublishCoherentEditingSnapshotsBeforeFirstDraw(string initial, bool typingStyleOnly)
    {
        using var scene = new DrawingScene();
        using var box = typingStyleOnly
            ? new DrawingTextBox { Text = initial, CaretIndex = initial.Length, TypingStyle = Blue }
            : new DrawingTextBox { RichText = RichTextDocument.FromText(initial, Red), CaretIndex = initial.Length };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 250, 60)); scene.OnGotFocus(EventArgs.Empty);
        var snapshots = new List<TextEditingState>();
        box.Invalidated += (_, _) =>
        {
            if (box.EditingState is { } state) snapshots.Add(state);
            var semantic = box.SemanticTextState;
            Assert.IsTrue(semantic.Selection.End <= semantic.Text.Length);
        };
        scene.OnTextInput(new TextInputEventArgs("中文")); // No drawing or pointer placement after focus.
        Assert.AreEqual(initial + "中文", box.Text);
        Assert.IsTrue(snapshots.Any(state => state.Text == initial + "中文" && state.Caret == initial.Length + 2));
        Assert.IsTrue(box.Undo()); Assert.AreEqual(initial, box.Text);
        Assert.IsTrue(box.Redo()); Assert.AreEqual(initial + "中文", box.Text);
        box.Text = "x"; Assert.AreEqual("x", box.EditingState!.Text);
        box.RichText = RichTextDocument.FromText("", Blue);
        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        scene.OnTextInput(new TextInputEventArgs("字"));
        Assert.AreEqual("字", box.EditingState!.Text);
        Assert.AreEqual(1, box.EditingState.Caret);
        Assert.IsTrue(snapshots.Count > 0);
    }
    private sealed class HtmlClipboard : ITextClipboard, IClipboardCapabilitiesProvider, IClipboardDataProvider
    {
        public bool IsTextSupported => true;
        public ClipboardCapabilities Capabilities => ClipboardCapabilities.WriteRichTextAsHtml;
        public bool AcceptWrites { get; set; }
        public DataTransferPackage? Data { get; private set; }
        public Task<bool> SetTextAsync(string? text) => throw new InvalidOperationException("Expected an HTML package.");
        public Task<string?> GetTextAsync() => Task.FromResult(Data?.GetText());
        public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
        {
            if (AcceptWrites) Data = data;
            return Task.FromResult(AcceptWrites);
        }
        public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
            => Task.FromResult(Data?.Select(formats));
    }

    [TestMethod]
    public async Task HtmlClipboardNegotiationRetainsBothFormatsAndCommitsCutOnlyOnSuccess()
    {
        var clipboard = new HtmlClipboard();
        using var scene = new DrawingScene { TextClipboard = clipboard };
        var document = RichTextDocument.FromText("styled", Blue);
        using var box = new DrawingTextBox { RichText = document };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 250, 60)); scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 3);

        Assert.IsFalse(await box.CutAsync());
        Assert.AreSame(document, box.RichText);
        Assert.AreEqual(new TextSelection(1, 3), box.Selection);
        Assert.IsFalse(box.CanUndo);

        clipboard.AcceptWrites = true;
        Assert.IsTrue(await box.CopyAsync());
        Assert.IsNotNull(clipboard.Data);
        CollectionAssert.AreEquivalent(new[] { DataTransferPackage.Text, DataTransferPackage.Html }, clipboard.Data.Formats.ToArray());
        Assert.AreEqual("tyl", clipboard.Data.GetText());
        Assert.AreEqual(Blue.Color, RichTextTransfer.Import(clipboard.Data)!.StyleAt(0).Color);
        Assert.AreEqual(4, box.CreateTransferData().Formats.Count, "Drag retains all exported representations.");

        Assert.IsTrue(await box.CutAsync());
        Assert.AreEqual("sed", box.Text);
        Assert.IsTrue(box.Undo()); Assert.AreSame(document, box.RichText);
        Assert.IsTrue(box.Redo()); Assert.AreEqual("sed", box.Text);
        Assert.IsTrue(await box.PasteAsync());
        Assert.AreEqual("styled", box.Text);
    }

    [TestMethod]
    public void NativeRichClipboardAuthorizationHonorsCancellationAndDoesNotDeleteText()
    {
        using var scene = new DrawingScene();
        var document = RichTextDocument.FromText("styled", Red);
        using var box = new DrawingTextBox { RichText = document };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 250, 60)); scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 3);
        Assert.IsTrue(box.AuthorizeNativeRichClipboard(cut: true));
        Assert.AreSame(document, box.RichText);
        Assert.IsFalse(box.CanUndo);

        box.CuttingToClipboard += (_, args) => args.Handled = true;
        Assert.IsFalse(box.AuthorizeNativeRichClipboard(cut: true));
        box.CopyingToClipboard += (_, _) => box.Selection = new TextSelection(0, 2);
        Assert.IsFalse(box.AuthorizeNativeRichClipboard(cut: false), "The browser must use the approved selection.");
        Assert.AreSame(document, box.RichText);
    }

    [TestMethod]
    public void CompositionPreviewDoesNotCommitFormattingAndUndoRestoresDocument()
    {
        using var scene = new DrawingScene();
        var original = RichTextDocument.FromText("ab", Red);
        using var box = new DrawingTextBox { RichText = original, CaretIndex = 2 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 250, 60)); scene.OnGotFocus(EventArgs.Empty);
        box.TypingStyle = Blue;
        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        Assert.AreSame(original, box.RichText);
        Assert.IsFalse(box.CanUndo);
        scene.OnTextInput(new TextInputEventArgs("中文"));
        Assert.AreEqual("ab中文", box.RichText!.Text);
        Assert.AreEqual(Red, box.RichText.StyleAt(0));
        Assert.AreEqual(Blue, box.RichText.StyleAt(2));
        Assert.IsTrue(box.Undo()); Assert.AreSame(original, box.RichText);
        Assert.IsTrue(box.Redo()); Assert.AreEqual("ab中文", box.RichText!.Text);
    }
    [TestMethod]
    public void DirectTypingStyleAppliesToInsertionAndBudgetFailureRollsBack()
    {
        using var box = new DrawingTextBox { Text = "ab", TypingStyle = Blue };
        box.ReplaceSemanticTextRange(2, 0, "x");
        Assert.AreEqual(Blue, box.RichText!.StyleAt(2));
        var before = box.RichText;
        Assert.ThrowsExactly<ArgumentException>(() => box.ReplaceSemanticTextRange(3, 0, new string('z', RichTextDocument.MaximumTextLength)));
        Assert.AreEqual("abx", box.Text); Assert.AreSame(before, box.RichText);
        box.Text = new string('z', RichTextDocument.MaximumTextLength + 1); // Bindable validation rejects without publishing.
        Assert.AreEqual("abx", box.Text); Assert.AreSame(before, box.RichText);
        Assert.IsTrue(box.Undo()); Assert.AreEqual("ab", box.Text); Assert.IsNull(box.RichText);
    }
    [TestMethod]
    public void FormattingCannotSplitTextElementsButInsertionCanJoinThem()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new RichTextDocument(new[] { new RichTextRun("e", Red), new RichTextRun("\u0301", Blue) }));
        var document = RichTextDocument.FromText("eB", Red).ApplyStyle(1, 1, Blue);
        var result = document.Replace(1, 0, "\u0301", Blue);
        Assert.AreEqual("e\u0301B", result.Text);
        Assert.AreEqual(Red, result.StyleAt(0));
        Assert.AreEqual(Blue, result.StyleAt(2));
        Assert.ThrowsExactly<ArgumentException>(() => result.ApplyStyle(1, 1, Blue));
        var line = RichTextDocument.FromText("\r", Red).Replace(1, 0, "\n", Blue);
        Assert.AreEqual(1, line.Runs.Count);
        Assert.AreEqual(Red, line.Runs[0].Style);
    }
    [TestMethod]
    public void FormattingAndReplacementRestoreTogetherThroughHistory()
    {
        using var box = new DrawingTextBox { Text = "abc" };
        box.Selection = new(0, 2);
        Assert.IsTrue(box.ApplySelectionStyle(Red));
        Assert.IsTrue(box.CanUndo);
        Assert.AreEqual(Red, box.RichText!.StyleAt(0));
        Assert.IsTrue(box.ReplaceSemanticTextRange(1, 1, "XYZ"));
        Assert.AreEqual("aXYZc", box.RichText.Text);
        Assert.AreEqual(Red, box.RichText.StyleAt(2));
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("abc", box.Text);
        Assert.AreEqual(Red, box.RichText!.StyleAt(1));
        Assert.IsTrue(box.Undo());
        Assert.IsNull(box.RichText);
        Assert.IsTrue(box.Redo());
        Assert.AreEqual(Red, box.RichText!.StyleAt(1));
        Assert.IsTrue(box.Redo());
        Assert.AreEqual("aXYZc", box.RichText!.Text);
    }
    [TestMethod]
    public void TypingStyleEnablesRichEditingAndCombiningInputKeepsBaseStyle()
    {
        using var box = new DrawingTextBox { Text = "eB" };
        box.Selection = new(0, 1); box.ApplySelectionStyle(Red);
        box.Selection = new(1, 0); box.ApplySelectionStyle(Blue);
        box.ReplaceSemanticTextRange(1, 0, "\u0301");
        Assert.AreEqual("e\u0301B", box.Text);
        Assert.AreEqual(Red, box.RichText!.StyleAt(0));
        box.ReplaceSemanticTextRange(2, 0, "x");
        Assert.AreEqual(Blue, box.RichText!.StyleAt(2));
    }
    [TestMethod]
    public void ExternalReplacementClearsHistoryAndPasswordDoesNotRetainFormatting()
    {
        using var box = new DrawingTextBox { RichText = RichTextDocument.FromText("hello", Red) };
        Assert.AreEqual("hello", box.Text);
        box.ReplaceSemanticTextRange(0, 1, "H");
        Assert.IsTrue(box.CanUndo);
        box.Text = "other";
        Assert.AreEqual("other", box.RichText!.Text);
        Assert.IsFalse(box.CanUndo);
        box.IsPassword = true;
        Assert.IsNull(box.RichText);
        Assert.IsFalse(box.ApplySelectionStyle(Blue));
    }
    [TestMethod]
    public void DictionaryBreaksAreLanguageScopedAndOwnTheirSnapshot()
    {
        var positions = new[] { 3, 6 };
        var provider = new DictionaryTextLineBreakProvider(new[] { ("en", "typography", (IReadOnlyList<int>)positions) });
        positions[0] = 1;
        CollectionAssert.AreEqual(new[] { new TextBreakOpportunity(4, true), new TextBreakOpportunity(7, true) }, provider.GetBreaks(" typography ", "EN").ToArray());
        Assert.AreEqual(0, provider.GetBreaks("typography", "de").Count);
        Assert.ThrowsExactly<ArgumentException>(() => new DictionaryTextLineBreakProvider(new[] { ("en", "e\u0301x", (IReadOnlyList<int>)new[] { 1 }) }));
    }
}
