using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    [TestMethod]
    [DataRow(Key.Space)]
    [DataRow(Key.Return)]
    public void DrawingHostPreeditCaptureCommitsOnceAndRetainsTheHeldGuardUntilKeyUp(Key key)
    {
        using var f = new Fixture(); using var window = new Window();
        using var view = new DrawingContentView(f.Scene); f.Scene.Window = window;
        var capture = (ITextInputPreeditTarget)view;
        var actions = 0;
        f.Editor.ReturnKey = TextInputReturnKey.Search;
        f.Editor.ReturnCommand = new Command(() => actions++);
        Type(f.Keyboard, "ni"); Assert.IsTrue(capture.HasOwnedPreedit);
        var commit = new KeyEventArgs(key); capture.ProcessPreeditKey(commit, true);
        Assert.IsTrue(commit.Handled); Assert.AreEqual("before 候选0 after", f.Editor.Text);
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.IsFalse(capture.HasOwnedPreedit);
        var held = new KeyEventArgs(key, isRepeat: true); capture.ProcessPreeditKey(held, true);
        Assert.IsTrue(held.Handled); Assert.AreEqual("before 候选0 after", f.Editor.Text);
        var up = new KeyEventArgs(key); capture.ProcessPreeditKey(up, false); Assert.IsTrue(up.Handled);
        var ordinary = new KeyEventArgs(key); capture.ProcessPreeditKey(ordinary, true);
        Assert.IsFalse(ordinary.Handled); Assert.AreEqual(0, actions,
            "Capture must not invoke the ordinary editor or business action.");
        Stroke(f.Scene, Key.Return); Assert.AreEqual(1, actions);
    }

    [TestMethod]
    public void DrawingHostPreeditCaptureLeavesOrdinaryEditingAndHandledKeysAlone()
    {
        using var f = new Fixture(); using var view = new DrawingContentView(f.Scene);
        var capture = (ITextInputPreeditTarget)view; var original = f.Editor.Text;
        var delete = new KeyEventArgs(Key.Backspace); capture.ProcessPreeditKey(delete, true);
        Assert.IsFalse(delete.Handled); Assert.AreEqual(original, f.Editor.Text);
        Type(f.Keyboard, "ni");
        var modified = new KeyEventArgs(Key.Right, ModifierKeys.Ctrl); capture.ProcessPreeditKey(modified, true);
        Assert.IsFalse(modified.Handled); Assert.AreEqual("ni", f.Keyboard.Preedit);
        var handled = new KeyEventArgs(Key.Space) { Handled = true }; capture.ProcessPreeditKey(handled, true);
        Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreEqual(original, f.Editor.Text);
    }

    [TestMethod]
    public void DrawingHostPreeditCaptureYieldsToNativeImeAndStopsAfterDisposal()
    {
        using var f = new Fixture(); using var view = new DrawingContentView(f.Scene);
        var capture = (ITextInputPreeditTarget)view; Type(f.Keyboard, "ni");
        var ime = new KeyEventArgs(Key.Space) { IsComposing = true }; capture.ProcessPreeditKey(ime, true);
        Assert.IsFalse(ime.Handled); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Assert.AreEqual("before old after", f.Editor.Text);
        Type(f.Keyboard, "n"); view.Dispose();
        Assert.IsFalse(capture.HasOwnedPreedit);
        var stale = new KeyEventArgs(Key.Space); capture.ProcessPreeditKey(stale, true);
        Assert.IsFalse(stale.Handled); Assert.AreEqual("before old after", f.Editor.Text);
    }

    [TestMethod]
    public void DrawingHostPreeditCaptureReleasesACommitAfterTheEditorChanges()
    {
        using var f = new Fixture(); using var window = new Window();
        using var view = new DrawingContentView(f.Scene); f.Scene.Window = window;
        var capture = (ITextInputPreeditTarget)view; Type(f.Keyboard, "ni");
        capture.ProcessPreeditKey(new(Key.Return), true); f.Second.Focus();
        var up = new KeyEventArgs(Key.Return); capture.ProcessPreeditKey(up, false); Assert.IsTrue(up.Handled);
        var next = new KeyEventArgs(Key.Return); capture.ProcessPreeditKey(next, true);
        Assert.IsFalse(next.Handled); Assert.AreEqual(string.Empty, f.Second.Text);
    }
}
