using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCompositionFocusContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private sealed class Mounted : IDisposable
    {
        internal readonly DrawingScene Scene = new() { AnimationsEnabled = false };
        internal readonly RenderSampleInputs Page = new();
        internal readonly DrawingTextBox A, B;
        private readonly IDisposable _styles;
        internal Mounted()
        {
            _styles = AntDesignStyles.Attach(Scene); Scene.Content = Page;
            Scene.Measure(1280, 840); Scene.Arrange(new Rect(0, 0, 1280, 840)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            A = Walk(Page).OfType<DrawingTextBox>().Single(x => x.Placeholder == "Small");
            B = Walk(Page).OfType<DrawingTextBox>().Single(x => x.Placeholder == "Medium");
        }
        public void Dispose() { Scene.Content = null; Page.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    private static IEnumerable<IDrawingElement> Walk(IDrawingElement node)
    { yield return node; if (node is IDrawingContainer container) foreach (var child in container.Children) foreach (var nested in Walk(child)) yield return nested; }

    [TestMethod, DataRow(false), DataRow(true)]
    public void FocusTransferDropsPreviewAndOldEditorRejectsFurtherOutput(bool reverse)
    {
        using var m = new Mounted(); var old = reverse ? m.B : m.A; var next = reverse ? m.A : m.B;
        old.Text = "seed"; old.Focus(); old.Selection = new TextSelection(1, 2);
        m.Scene.OnTextComposition(new("ni"));
        Assert.AreEqual("seed", old.Text); Assert.AreEqual("snid", old.EditingState!.Text);
        Assert.IsNotNull(old.EditingState.Composition);
        next.Focus();
        Assert.IsNull(old.EditingState?.Composition); Assert.AreEqual("seed", old.Text);
        old.OnTextComposition(new("stale")); var late = new TextInputEventArgs("你"); old.OnTextInput(late);
        Assert.IsFalse(late.Handled); Assert.AreEqual("seed", old.Text); Assert.AreEqual("", next.Text);
        m.Scene.OnTextComposition(new("hao")); Assert.AreEqual("", next.Text);
        m.Scene.OnTextInput(new("好")); Assert.AreEqual("好", next.Text); Assert.IsNull(next.EditingState!.Composition);
        Assert.AreEqual("seed", old.Text); Assert.AreSame(next, m.Scene.FocusedElement);
    }

    [TestMethod]
    public void CancellingPreviewPreservesBoundTextSelectionAndDoesNotPublishTextChanges()
    {
        using var m = new Mounted(); var box = m.Page.Main; box.Text = "seed"; box.Focus(); box.Selection = new TextSelection(1, 2);
        var changes = 0; box.TextChanged += (_, _) => changes++;
        m.Scene.OnTextComposition(new("ni")); Assert.AreEqual("seed", m.Page.Model.Value);
        m.Scene.OnTextComposition(new(""));
        Assert.AreEqual("seed", box.Text); Assert.AreEqual("seed", m.Page.Model.Value); Assert.AreEqual(0, changes);
        Assert.AreEqual(new TextSelection(1, 2), box.Selection); Assert.IsNull(box.EditingState!.Composition);
        m.Scene.OnTextComposition(new("ni")); m.Scene.OnTextInput(new("你"));
        Assert.AreEqual("s你d", box.Text); Assert.AreEqual("s你d", m.Page.Model.Value); Assert.AreEqual(1, changes);
    }

    [TestMethod]
    public void DetachingAnActiveEditorClearsPreviewAndRetainedPageCanComposeAgain()
    {
        using var m = new Mounted(); m.A.Focus(); m.Scene.OnTextComposition(new("ni"));
        var replacement = new DrawingTextBox { Text = "replacement" };
        m.Scene.Content = replacement; replacement.Focus();
        Assert.IsFalse(m.A.IsFocused); Assert.IsNull(m.A.EditingState?.Composition); Assert.IsFalse(m.Page.IsDisposed);
        m.A.OnTextInput(new("你")); Assert.AreEqual("", m.A.Text); Assert.AreEqual("replacement", replacement.Text);
        m.Scene.Content = m.Page; m.Scene.UpdateLayout(); m.A.Focus();
        m.Scene.OnTextComposition(new("hao")); m.Scene.OnTextInput(new("好"));
        Assert.AreEqual("好", m.A.Text); Assert.IsNull(m.A.EditingState!.Composition); replacement.Dispose();
    }

    [TestMethod, TestCategory("Performance")]
    public void CompositionFocusCyclesKeepTheEditorsAndBoundedWork()
    {
        using var m = new Mounted(); var firstRoot = m.A.TemplateRoot; var secondRoot = m.B.TemplateRoot;
        void Cycle()
        {
            m.A.Focus(); m.Scene.OnTextComposition(new("ni")); m.B.Focus();
            Assert.IsNull(m.A.EditingState?.Composition); m.Scene.OnTextComposition(new("hao"));
            m.Scene.OnTextComposition(new("")); Assert.AreEqual("", m.A.Text); Assert.AreEqual("", m.B.Text);
        }
        for (var i = 0; i < 10; i++) Cycle();
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) Cycle();
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"Full Inputs page, 1280x840 DIP, 10 warmups, 50 composition/focus/cancel cycles: {watch.Elapsed.TotalMilliseconds:F2} ms, {bytes} B.");
        Assert.AreSame(firstRoot, m.A.TemplateRoot); Assert.AreSame(secondRoot, m.B.TemplateRoot);
        Assert.AreSame(m.B, m.Scene.FocusedElement); Assert.IsNull(m.B.EditingState!.Composition);
        Assert.IsTrue(watch.Elapsed.TotalSeconds < 10); Assert.IsTrue(bytes < 128L * 1024 * 1024);
    }

    [TestMethod]
    [DataRow("abcdef", 2, 2, "ab你ef")]
    [DataRow("abcdef", 0, 6, "你")]
    [DataRow("a😀e\u0301z", 1, 2, "a你e\u0301z")]
    public void SelectedCompositionCommitIsOneUndoStepRestoringOriginalTextAndSelection(string seed, int start, int length, string expected)
    {
        using var m = new Mounted(); var box = m.Page.Main; box.Text = seed; box.Focus();
        var selection = new TextSelection(start, length); box.Selection = selection;
        var changes = 0; box.TextChanged += (_, _) => changes++;
        m.Scene.OnTextComposition(new("n")); m.Scene.OnTextComposition(new("ni"));
        Assert.AreEqual(seed, box.Text); Assert.AreEqual(seed, m.Page.Model.Value); Assert.AreEqual(0, changes);
        Assert.IsFalse(box.CanUndo); Assert.IsFalse(box.Undo());
        m.Scene.OnTextInput(new("你"));
        Assert.AreEqual(expected, box.Text); Assert.AreEqual(expected, m.Page.Model.Value); Assert.AreEqual(1, changes);
        Assert.IsNull(box.EditingState!.Composition); Assert.AreEqual(new TextSelection(start + 1, 0), box.Selection);
        Assert.IsTrue(box.Undo()); Assert.AreEqual(seed, box.Text); Assert.AreEqual(seed, m.Page.Model.Value);
        Assert.AreEqual(selection, box.Selection); Assert.IsFalse(box.CanUndo); Assert.AreEqual(2, changes);
        Assert.IsTrue(box.Redo()); Assert.AreEqual(expected, box.Text); Assert.AreEqual(expected, m.Page.Model.Value);
        Assert.AreEqual(new TextSelection(start + 1, 0), box.Selection); Assert.AreEqual(3, changes);
    }

    [TestMethod]
    [DataRow("abcdef", 2, 2, "ab你ef")]
    [DataRow("abcdef", 0, 6, "你")]
    [DataRow("a😀e\u0301z", 1, 2, "a你e\u0301z")]
    public void CancellingSelectedCompositionPreservesSelectionAndAnExistingRedoStep(string seed, int start, int length, string expected)
    {
        using var m = new Mounted(); var box = m.Page.Main; box.Text = seed; box.Focus();
        var selection = new TextSelection(start, length); box.Selection = selection;
        var changes = 0; box.TextChanged += (_, _) => changes++;
        m.Scene.OnTextComposition(new("ni")); m.Scene.OnTextComposition(new(""));
        Assert.AreEqual(seed, box.Text); Assert.AreEqual(seed, m.Page.Model.Value); Assert.AreEqual(selection, box.Selection);
        Assert.IsNull(box.EditingState!.Composition); Assert.AreEqual(0, changes); Assert.IsFalse(box.CanUndo);
        m.Scene.OnTextComposition(new("ni")); m.Scene.OnTextInput(new("你")); Assert.IsTrue(box.Undo());
        Assert.IsTrue(box.CanRedo); m.Scene.OnTextComposition(new("hao")); m.Scene.OnTextComposition(new(""));
        Assert.AreEqual(seed, box.Text); Assert.AreEqual(selection, box.Selection); Assert.AreEqual(2, changes);
        Assert.IsTrue(box.Redo()); Assert.AreEqual(expected, box.Text); Assert.AreEqual(expected, m.Page.Model.Value);
        Assert.AreEqual(3, changes);
    }

    [TestMethod, TestCategory("Performance")]
    public void SelectedCompositionCommitUndoCyclesKeepBoundTextAndBoundedWork()
    {
        using var m = new Mounted(); var box = m.Page.Main; box.Text = "abcdef"; box.Focus(); var root = box.TemplateRoot;
        void Cycle()
        {
            box.Selection = new TextSelection(2, 2); m.Scene.OnTextComposition(new("ni")); m.Scene.OnTextInput(new("你"));
            Assert.AreEqual("ab你ef", m.Page.Model.Value); Assert.IsTrue(box.Undo());
            Assert.AreEqual("abcdef", m.Page.Model.Value); Assert.AreEqual(new TextSelection(2, 2), box.Selection);
        }
        for (var i = 0; i < 10; i++) Cycle();
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) Cycle();
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"Full Inputs page, 1280x840 DIP, 10 warmups, 50 selected composition/commit/undo cycles: {watch.Elapsed.TotalMilliseconds:F2} ms, {bytes} B.");
        Assert.AreSame(root, box.TemplateRoot); Assert.AreSame(box, m.Scene.FocusedElement); Assert.IsNull(box.EditingState!.Composition);
        Assert.IsTrue(watch.Elapsed.TotalSeconds < 10); Assert.IsTrue(bytes < 128L * 1024 * 1024);
    }

    [TestMethod]
    [DataRow("ab\ncd\nef", 0, 6, "你ef")]
    [DataRow("ab\r\ncd\r\nef", 0, 8, "你ef")]
    [DataRow("a😀\ne\u0301z\nend", 1, 7, "a你end")]
    public void CrossLineCompositionCancellationAndHistoryRestoreTextAndSelection(string seed, int start, int length, string expected)
    {
        using var m = new Mounted(); var box = m.Page.Area; box.Text = seed; box.Focus();
        var selection = new TextSelection(start, length); box.Selection = selection;
        var changes = 0; box.TextChanged += (_, _) => changes++;
        m.Scene.OnTextComposition(new("n")); m.Scene.OnTextComposition(new("ni"));
        Assert.AreEqual(seed, box.Text); Assert.AreEqual(seed.Remove(start, length).Insert(start, "ni"), box.EditingState!.Text);
        Assert.AreEqual(0, changes); m.Scene.OnTextComposition(new(""));
        Assert.AreEqual(seed, box.Text); Assert.AreEqual(selection, box.Selection); Assert.IsFalse(box.CanUndo);
        m.Scene.OnTextComposition(new("ni")); m.Scene.OnTextInput(new("你"));
        Assert.AreEqual(expected, box.Text); Assert.AreEqual(1, changes); Assert.IsNull(box.EditingState!.Composition);
        Assert.IsTrue(box.Undo()); Assert.AreEqual(seed, box.Text); Assert.AreEqual(selection, box.Selection);
        Assert.IsFalse(box.CanUndo); Assert.IsTrue(box.CanRedo);
        m.Scene.OnTextComposition(new("hao")); m.Scene.OnTextComposition(new(""));
        Assert.AreEqual(seed, box.Text); Assert.AreEqual(selection, box.Selection); Assert.AreEqual(2, changes);
        Assert.IsTrue(box.Redo()); Assert.AreEqual(expected, box.Text); Assert.AreEqual(new TextSelection(start + 1, 0), box.Selection);
        Assert.AreEqual(3, changes); Assert.AreSame(box, m.Scene.FocusedElement);
    }

    [TestMethod, DataRow("\n"), DataRow("\r\n")]
    public void ComposingReturnDoesNotInsertALineAndLaterReturnIsASeparateUndoStep(string newline)
    {
        using var m = new Mounted(); var box = m.Page.Area; box.Text = "ab" + newline + "cd" + newline + "ef";
        box.NewLine = newline; box.Focus(); var seed = box.Text; var selection = new TextSelection(0, seed.Length - 2); box.Selection = selection;
        m.Scene.OnTextComposition(new("ni")); m.Scene.OnKeyDown(new(Key.Return) { IsComposing = true });
        Assert.AreEqual(seed, box.Text); Assert.IsNotNull(box.EditingState!.Composition);
        m.Scene.OnTextInput(new("你")); m.Scene.OnTextComposition(new(""));
        Assert.AreEqual("你ef", box.Text); m.Scene.OnKeyDown(new(Key.Return)); Assert.AreEqual("你" + newline + "ef", box.Text);
        Assert.IsTrue(box.Undo()); Assert.AreEqual("你ef", box.Text);
        Assert.IsTrue(box.Undo()); Assert.AreEqual(seed, box.Text); Assert.AreEqual(selection, box.Selection);
    }

    [TestMethod, TestCategory("Performance")]
    public void FullTextAreaCrossLineCommitUndoKeepsBoundedWork()
    {
        using var m = new Mounted(); var box = m.Page.Area; box.Text = "ab\ncd\nef"; box.Focus(); var root = box.TemplateRoot;
        void Cycle()
        {
            box.Selection = new TextSelection(0, 6); m.Scene.OnTextComposition(new("ni")); m.Scene.OnTextInput(new("你"));
            Assert.AreEqual("你ef", box.Text); Assert.IsTrue(box.Undo());
            Assert.AreEqual("ab\ncd\nef", box.Text); Assert.AreEqual(new TextSelection(0, 6), box.Selection);
        }
        for (var i = 0; i < 10; i++) Cycle();
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) Cycle();
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"Full Inputs page, 1280x840 DIP, 10 warmups, 50 TextArea cross-line composition/commit/undo cycles: {watch.Elapsed.TotalMilliseconds:F2} ms, {bytes} B.");
        Assert.AreSame(root, box.TemplateRoot); Assert.AreSame(box, m.Scene.FocusedElement); Assert.IsNull(box.EditingState!.Composition);
        Assert.IsTrue(watch.Elapsed.TotalSeconds < 10); Assert.IsTrue(bytes < 128L * 1024 * 1024);
    }
}
