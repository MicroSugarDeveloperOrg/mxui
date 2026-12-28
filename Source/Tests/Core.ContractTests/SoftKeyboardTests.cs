using System.Diagnostics;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class SoftKeyboardTests
{
    [TestInitialize]
    public void Initialize() { View.CurrentlyFocusedView?.OnLostFocus(EventArgs.Empty); TestAppContext.EnsureInitialized(); }
    [TestCleanup]
    public void Cleanup() => View.CurrentlyFocusedView?.OnLostFocus(EventArgs.Empty);
    private sealed class KeyboardHandler : IViewHandler, ISoftKeyboardController
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public int Requests; public bool? Last;
        public SoftKeyboardResult Result = SoftKeyboardResult.Submitted;
        public SoftKeyboardCapabilities SoftKeyboardCapabilities => SoftKeyboardCapabilities.Show | SoftKeyboardCapabilities.HideKeepingFocus;
        public SoftKeyboardResult SetSoftKeyboardVisible(bool visible) { Requests++; Last = visible; return Result; }
        public void ResetSoftKeyboardPolicy() { }
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() => VirtualView = null;
    }
    [TestMethod]
    public void RequestsUseOnlyThisWindowsCurrentEditorAndNeverChangeFocus()
    {
        using var left = new Window(); using var right = new Window(); using var editor = new TextBox();
        left.Content = editor; var handler = new KeyboardHandler(); handler.SetVirtualView(editor); editor.Handler = handler;
        var keyboard = SoftKeyboard.For(left); Assert.AreSame(keyboard, SoftKeyboard.For(left));
        Assert.AreEqual(SoftKeyboardResult.NoFocusedEditor, keyboard.Show()); editor.Focus();
        Assert.AreEqual(SoftKeyboardResult.NoFocusedEditor, SoftKeyboard.For(right).Hide());
        Assert.AreEqual(SoftKeyboardResult.Submitted, keyboard.Hide()); Assert.AreSame(editor, left.FocusedView); Assert.AreEqual(false, handler.Last);
        handler.Result = SoftKeyboardResult.Rejected; Assert.AreEqual(SoftKeyboardResult.Rejected, keyboard.Show()); Assert.AreEqual(true, handler.Last);
        Assert.IsTrue((keyboard.Capabilities & SoftKeyboardCapabilities.HideKeepingFocus) != 0);
        Assert.AreEqual(2, handler.Requests);
    }
    [TestMethod]
    public void UnsupportedAndDisposedHostsDoNotPretendToSubmit()
    {
        using var window = new Window(); using var editor = new TextBox(); window.Content = editor; editor.Handler = null; editor.Focus();
        var keyboard = SoftKeyboard.For(window); Assert.AreEqual(SoftKeyboardCapabilities.None, keyboard.Capabilities); Assert.AreEqual(SoftKeyboardResult.Unsupported, keyboard.Hide());
        editor.OnLostFocus(EventArgs.Empty); Assert.AreEqual(SoftKeyboardResult.NoFocusedEditor, keyboard.Hide());
        window.Dispose(); Assert.AreEqual(SoftKeyboardResult.NoFocusedEditor, keyboard.Show()); Assert.IsNull(keyboard.IsVisible);
    }
    [TestMethod]
    public void NativeReturnCommandsRespectGatingMoveFocusAndDoneHidesWithoutBlur()
    {
        using var window = new Window(); using var first = new TextBox { ReturnKey = TextInputReturnKey.Next };
        using var second = new TextBox { ReturnKey = TextInputReturnKey.Done }; using var panel = new StackPanel();
        panel.Children.Add(first); panel.Children.Add(second); window.Content = panel;
        var handler = new KeyboardHandler(); handler.SetVirtualView(second); second.Handler = handler;
        var enabled = false; var calls = 0; first.ReturnCommand = new Command(() => calls++, () => enabled);
        first.Focus(); Assert.IsFalse(first.PerformTextInputAction(TextInputReturnKey.Default)); Assert.AreSame(first, window.FocusedView);
        enabled = true; Assert.IsTrue(first.PerformTextInputAction(TextInputReturnKey.Default)); Assert.AreEqual(1, calls); Assert.AreSame(second, window.FocusedView);
        Assert.IsTrue(second.PerformTextInputAction(TextInputReturnKey.Default)); Assert.AreSame(second, window.FocusedView); Assert.AreEqual(false, handler.Last);
        second.OnTextComposition(new("ni")); Assert.IsFalse(second.PerformTextInputAction(TextInputReturnKey.Done));
        first.Focus(); second.Focus(); // Clicking a native keyboard surface may temporarily move native focus.
        Assert.IsFalse(second.PerformTextInputAction(TextInputReturnKey.Done));
        second.OnTextComposition(new(string.Empty)); Assert.IsTrue(second.PerformTextInputAction(TextInputReturnKey.Previous)); Assert.AreSame(first, window.FocusedView);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void WindowRequestBudget()
    {
        using var window = new Window(); using var editor = new TextBox(); window.Content = editor;
        var handler = new KeyboardHandler(); handler.SetVirtualView(editor); editor.Handler = handler; editor.Focus(); var keyboard = SoftKeyboard.For(window);
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++) { keyboard.Hide(); keyboard.Show(); }
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"SoftKeyboard 2000 window requests, native test adapter, no drawing: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.AreEqual(2000, handler.Requests); Assert.IsLessThan(1000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(1024L * 1024, bytes);
    }
}
