using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    private sealed class CompositionMethod : ISoftKeyboardInputMethod
    {
        public Task<SoftKeyboardCandidatePage> GetCandidatesAsync(string text, int page, int count, CancellationToken token)
            => Task.FromResult(new SoftKeyboardCandidatePage(new[] { new SoftKeyboardCandidate("你", text.Length), new SoftKeyboardCandidate("呢", text.Length) }));
    }
    [TestMethod]
    public void WindowDispatchesOwnedCompositionKeysThroughTheRenderHostWhileRealImeKeepsPriority()
    {
        using var f = new Fixture(); using var window = new Window();
        var input = new DrawingTextBox { UseSystemSoftKeyboard = false };
        var keyboard = new DrawingSoftKeyboard { InputMethod = new CompositionMethod(), Mode = SoftKeyboardMode.Pinyin };
        var content = new DrawingStack(); content.Children.Add(input); content.Children.Add(keyboard); f.Scene.Content = content;
        window.Content = f.Adapter; f.Scene.Window = window;
        f.Scene.OnLoaded(); f.Scene.Arrange(new Rect(0, 0, 1000, 700)); f.Adapter.Focus(); f.Scene.OnGotFocus(EventArgs.Empty); input.Focus();
        keyboard.PressKeyCommand.Execute(new SoftKeyboardKey("n"));
        Assert.IsTrue(((IKeyboardCompositionSource)f.Adapter.Handler!).IsComposing);
        var right = new KeyEventArgs(Key.Right); window.OnKeyDown(right); window.OnKeyUp(new(Key.Right));
        Assert.IsTrue(right.Handled); Assert.AreEqual(1, keyboard.SelectedCandidateIndex);
        f.Host.IsComposing = true; var native = new KeyEventArgs(Key.Escape); window.OnKeyDown(native);
        Assert.IsFalse(native.Handled); Assert.AreEqual(string.Empty, keyboard.Preedit); f.Host.IsComposing = false;
        keyboard.PressKeyCommand.Execute(new SoftKeyboardKey("n"));
        window.OnKeyDown(new(Key.Right)); window.OnKeyUp(new(Key.Right));
        var enter = new KeyEventArgs(Key.Return); window.OnKeyDown(enter); window.OnKeyUp(new(Key.Return));
        Assert.IsTrue(enter.Handled); Assert.AreEqual("呢", input.Text); Assert.AreEqual(string.Empty, keyboard.Preedit);
    }
}
