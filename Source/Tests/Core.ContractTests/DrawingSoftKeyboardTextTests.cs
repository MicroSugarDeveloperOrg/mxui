using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    [TestMethod]
    public void PhysicalTextContinuesDrawingPreeditAndLiteralTextTakesOver()
    {
        using var f = new Fixture(); Type(f.Keyboard, "n");
        var text = new TextInputEventArgs("I'"); f.Editor.OnTextInput(text);
        Assert.IsTrue(text.Handled); Assert.AreEqual("ni'", f.Keyboard.Preedit);
        Assert.AreEqual("before old after", f.Editor.Text);
        f.Editor.OnTextComposition(new(string.Empty));
        Assert.AreEqual("ni'", f.Keyboard.Preedit);
        f.Editor.OnTextInput(new("中文"));
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Assert.AreEqual("before 中文 after", f.Editor.Text);
    }

    private static void NativeLetter(TextBox editor, NativeHandler handler, Key key, string text)
    {
        editor.OnKeyDown(new(key));
        var start = Math.Min(handler.Start, handler.End); var end = Math.Max(handler.Start, handler.End);
        handler.Text = handler.Text[..start] + text + handler.Text[end..];
        handler.Start = handler.End = start + text.Length;
        editor.OnTextChanged(new(handler.Text)); editor.OnKeyUp(new(key));
    }

    [TestMethod]
    public void NativePhysicalTextRestoresSelectionWithoutPublishingTemporaryLatinText()
    {
        using var editor = new TextBox { Text = "before old after", UseSystemSoftKeyboard = false };
        var handler = new NativeHandler(editor) { Start = 7, End = 10, PublishNative = true };
        editor.Handler = handler; editor.Focus();
        using var keyboard = new DrawingSoftKeyboard { Target = editor, Mode = SoftKeyboardMode.Pinyin, InputMethod = new Method() };
        var changed = 0; editor.TextChanged += (_, _) => changed++;
        Type(keyboard, "n"); NativeLetter(editor, handler, Key.I, "I");
        Assert.AreEqual("ni", keyboard.Preedit); Assert.AreEqual("before old after", editor.Text);
        Assert.AreEqual(editor.Text, handler.Text); Assert.AreEqual(7, handler.Start); Assert.AreEqual(10, handler.End);
        Assert.AreEqual(0, changed);
        editor.OnKeyDown(new(Key.Return)); editor.OnKeyUp(new(Key.Return));
        Assert.AreEqual("before 候选0 after", editor.Text); Assert.AreEqual(1, changed);
    }

    [TestMethod]
    public void NativeEqualReplacementAndNullTextCanContinuePreedit()
    {
        foreach (var original in new string?[] { null, "i" })
        {
            using var editor = new TextBox { Text = original, UseSystemSoftKeyboard = false };
            var handler = new NativeHandler(editor) { End = original?.Length ?? 0, PublishNative = true };
            editor.Handler = handler; editor.Focus();
            using var keyboard = new DrawingSoftKeyboard { Target = editor, Mode = SoftKeyboardMode.Pinyin, InputMethod = new Method() };
            Type(keyboard, "n"); NativeLetter(editor, handler, Key.I, "i");
            Assert.AreEqual("ni", keyboard.Preedit); Assert.AreEqual(original, editor.Text);
            Assert.AreEqual(original ?? string.Empty, handler.Text);
        }
    }

    [TestMethod]
    public void NativeExternalEditAndPasteCancelOwnedCandidates()
    {
        using var editor = new TextBox { Text = "old", UseSystemSoftKeyboard = false };
        var handler = new NativeHandler(editor); editor.Handler = handler; editor.Focus();
        using var keyboard = new DrawingSoftKeyboard { Target = editor, Mode = SoftKeyboardMode.Pinyin, InputMethod = new Method() };
        Type(keyboard, "n"); handler.Text = "literal paste"; editor.OnTextChanged(new(handler.Text));
        Assert.AreEqual(string.Empty, keyboard.Preedit); Assert.AreEqual("literal paste", editor.Text);
        Type(keyboard, "n"); var paste = new KeyEventArgs(Key.V, ModifierKeys.Ctrl); editor.OnKeyDown(paste);
        Assert.IsFalse(paste.Handled); Assert.AreEqual(string.Empty, keyboard.Preedit); editor.OnKeyUp(new(Key.V));
        Type(keyboard, "n"); editor.Text = "VM update";
        Assert.AreEqual(string.Empty, keyboard.Preedit);
    }

    [TestMethod]
    public void NativeImeAndDrawingImeInvalidateOwnedCandidates()
    {
        using var f = new Fixture(); Type(f.Keyboard, "n"); f.Editor.OnTextComposition(new("系统"));
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        f.Editor.OnTextInput(new("系统")); Assert.AreEqual("before 系统 after", f.Editor.Text);
        using var editor = new TextBox { UseSystemSoftKeyboard = false };
        var handler = new NativeHandler(editor); editor.Handler = handler; editor.Focus();
        using var keyboard = new DrawingSoftKeyboard { Target = editor, Mode = SoftKeyboardMode.Pinyin, InputMethod = new Method() };
        Type(keyboard, "n"); handler.IsComposing = true; editor.OnKeyDown(new(Key.I));
        Assert.AreEqual(string.Empty, keyboard.Preedit);
    }

    private sealed class PrefixMethod : ISoftKeyboardInputMethod
    {
        public Task<SoftKeyboardCandidatePage> GetCandidatesAsync(string text, int page, int count, CancellationToken token)
            => Task.FromResult(new SoftKeyboardCandidatePage(new[] { new SoftKeyboardCandidate("ok", 1) }));
    }

    private sealed class PreeditClipboard : ITextClipboard
    {
        public bool IsTextSupported => true;
        public Task<bool> SetTextAsync(string? text) => Task.FromResult(true);
        public Task<string?> GetTextAsync() => Task.FromResult<string?>("literal paste");
    }

    [TestMethod]
    public void PasteDuringOwnedPreeditInsertsLiteralTextAndKeepsSingleUndo()
    {
        using var f = new Fixture(); f.Scene.TextClipboard = new PreeditClipboard();
        Type(f.Keyboard, "ni");
        Assert.IsTrue(f.Editor.PasteAsync().GetAwaiter().GetResult());
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.AreEqual("before literal paste after", f.Editor.Text);
        Assert.IsTrue(f.Editor.Undo()); Assert.AreEqual("before old after", f.Editor.Text);
        Assert.IsFalse(f.Editor.Undo());
    }

    [TestMethod]
    public void OwnAsciiCandidateOutputIsNotCapturedAsPhysicalContinuation()
    {
        using var f = new Fixture(); f.Keyboard.InputMethod = new PrefixMethod(); Type(f.Keyboard, "ni");
        Stroke(f.Scene, Key.Return);
        Assert.AreEqual("before ok after", f.Editor.Text); Assert.AreEqual("i", f.Keyboard.Preedit);
        Stroke(f.Scene, Key.Return);
        Assert.AreEqual("before okok after", f.Editor.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void MixedPhysicalContinuationHasBoundedInputCostAtNormalViewport()
    {
        using var f = new Fixture();
        Type(f.Keyboard, "n"); f.Editor.OnTextInput(new("i")); Stroke(f.Scene, Key.Escape);
        var allocation = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 500; i++)
        { Type(f.Keyboard, "n"); f.Editor.OnTextInput(new("i")); Stroke(f.Scene, Key.Escape); }
        watch.Stop(); allocation = GC.GetAllocatedBytesForCurrentThread() - allocation;
        Console.WriteLine($"1000x700, 500 mixed preedit sessions: {watch.Elapsed.TotalMilliseconds:F2} ms, {allocation} bytes (input microbenchmark).");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, allocation);
    }
}
