using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    private sealed class PendingRichClipboard : ITextClipboard, IClipboardDataProvider
    {
        internal readonly TaskCompletionSource<DataTransferPackage?> Read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsTextSupported => true;
        public Task<bool> SetTextAsync(string? text) => Task.FromResult(true);
        public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
        public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken token = default) => Task.FromResult(true);
        public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken token = default) => Read.Task;
    }
    private bool CompletePaste(Task<bool> task, PendingRichClipboard clipboard, DataTransferPackage? data)
    {
        clipboard.Read.SetResult(data);
        var watch = Stopwatch.StartNew();
        while (!task.IsCompleted && watch.ElapsedMilliseconds < 5000) { _dispatcher.Drain(); Thread.Sleep(1); }
        Assert.IsTrue(task.IsCompleted, "Paste must return through the UI dispatcher.");
        return task.GetAwaiter().GetResult();
    }
    private static RichTextDocument RedFragment() => new(new[] { new RichTextRun("中文😀", new(Color: Colors.Red)) });

    [TestMethod]
    public void AsyncRichPasteDuringPreeditPreservesStyleSelectionAndSingleUndo()
    {
        using var f = new Fixture(); f.Editor.RichText = RichTextDocument.FromText("before old after");
        f.Editor.Selection = new(7, 3); var original = f.Editor.RichText;
        var clipboard = new PendingRichClipboard(); f.Scene.TextClipboard = clipboard;
        Type(f.Keyboard, "ni"); var paste = f.Editor.PasteAsync();
        Assert.IsFalse(paste.IsCompleted); Assert.AreEqual("ni", f.Keyboard.Preedit);
        Assert.IsTrue(CompletePaste(paste, clipboard, RichTextTransfer.Export(RedFragment())));
        Assert.AreEqual("before 中文😀 after", f.Editor.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Assert.AreEqual(Colors.Red, f.Editor.RichText!.StyleAt(7).Color);
        Assert.AreEqual(Colors.Red, f.Editor.RichText.StyleAt(9).Color);
        Assert.IsTrue(f.Editor.Undo()); Assert.AreEqual(original, f.Editor.RichText);
        Assert.AreEqual(new TextSelection(7, 3), f.Editor.Selection); Assert.IsFalse(f.Editor.Undo());
        Assert.IsTrue(f.Editor.Redo()); Assert.AreEqual("before 中文😀 after", f.Editor.Text);
        Assert.AreEqual(Colors.Red, f.Editor.RichText!.StyleAt(7).Color);
    }

    [TestMethod]
    [DataRow(0), DataRow(1), DataRow(2), DataRow(3), DataRow(4), DataRow(5), DataRow(6), DataRow(7), DataRow(8), DataRow(9), DataRow(10)]
    public void LateRichPasteCannotOverwriteChangedEditingSession(int change)
    {
        using var f = new Fixture(); f.Editor.RichText = RichTextDocument.FromText("before old after"); f.Editor.Selection = new(7, 3);
        var clipboard = new PendingRichClipboard(); f.Scene.TextClipboard = clipboard;
        Type(f.Keyboard, "n"); var paste = f.Editor.PasteAsync();
        switch (change)
        {
            case 0: f.Editor.OnTextInput(new("i")); break;
            case 1: f.Editor.Selection = new(0, 2); break;
            case 2: f.Second.Focus(); break;
            case 3: f.Editor.Text = "VM replacement"; break;
            case 4: f.Editor.RichText = new(new[] { new RichTextRun(f.Editor.Text, new(Color: Colors.Blue)) }); break;
            case 5: f.Editor.IsReadOnly = true; break;
            case 6: f.Editor.IsEnabled = false; break;
            case 7: f.Scene.TextClipboard = new PreeditClipboard(); break;
            case 8: f.Editor.OnTextComposition(new("系统")); break;
            case 9: f.Keyboard.IsOpen = false; break;
            case 10: f.Second.Focus(); f.Editor.Focus(); break;
        }
        var text = f.Editor.Text; var document = f.Editor.RichText; var selection = f.Editor.Selection;
        var preedit = f.Keyboard.Preedit;
        Assert.IsFalse(CompletePaste(paste, clipboard, RichTextTransfer.Export(RedFragment())));
        Assert.AreEqual(text, f.Editor.Text); Assert.AreSame(document, f.Editor.RichText);
        Assert.AreEqual(selection, f.Editor.Selection); Assert.AreEqual(preedit, f.Keyboard.Preedit);
    }

    [TestMethod]
    public void SameTextRichDocumentReplacementCancelsOldCandidateSession()
    {
        using var f = new Fixture(); f.Editor.RichText = RichTextDocument.FromText(f.Editor.Text);
        Type(f.Keyboard, "ni");
        f.Editor.RichText = new(new[] { new RichTextRun(f.Editor.Text, new(Color: Colors.Red)) });
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.HasCount(0, f.Keyboard.Candidates);
        Assert.IsNull(f.Editor.EditingState?.Composition);
        Assert.AreEqual(Colors.Red, f.Editor.RichText.StyleAt(0).Color);
    }

    [TestMethod]
    public void EmptyAsyncClipboardDoesNotDestroyPreeditOrCreateUndo()
    {
        using var f = new Fixture(); var clipboard = new PendingRichClipboard(); f.Scene.TextClipboard = clipboard;
        Type(f.Keyboard, "ni"); var paste = f.Editor.PasteAsync();
        Assert.IsFalse(CompletePaste(paste, clipboard, DataTransferPackage.Empty));
        Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreEqual("before old after", f.Editor.Text);
        Assert.IsFalse(f.Editor.Undo());
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RichPreeditPasteAndUndoHasBoundedCostAtNormalViewport()
    {
        using var f = new Fixture(); f.Editor.RichText = RichTextDocument.FromText(f.Editor.Text); f.Editor.Selection = new(7, 3);
        var clipboard = new PendingRichClipboard(); clipboard.Read.SetResult(RichTextTransfer.Export(RedFragment())); f.Scene.TextClipboard = clipboard;
        var allocation = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++)
        {
            Type(f.Keyboard, "ni"); Assert.IsTrue(f.Editor.PasteAsync().GetAwaiter().GetResult()); Assert.IsTrue(f.Editor.Undo());
        }
        watch.Stop(); allocation = GC.GetAllocatedBytesForCurrentThread() - allocation;
        Console.WriteLine($"1000x700, 100 rich preedit/paste/undo transactions: {watch.Elapsed.TotalMilliseconds:F2} ms, {allocation} bytes (input microbenchmark).");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, allocation);
        Assert.AreEqual("before old after", f.Editor.Text);
    }
}
