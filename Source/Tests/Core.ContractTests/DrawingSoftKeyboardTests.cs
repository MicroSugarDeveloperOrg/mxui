using System.Collections.ObjectModel;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed partial class DrawingSoftKeyboardTests
{
    private sealed class PendingMethod : ISoftKeyboardInputMethod
    {
        internal readonly List<TaskCompletionSource<SoftKeyboardCandidatePage>> Requests = new();
        public Task<SoftKeyboardCandidatePage> GetCandidatesAsync(string text, int page, int count, CancellationToken token)
        { var request = new TaskCompletionSource<SoftKeyboardCandidatePage>(TaskCreationOptions.RunContinuationsAsynchronously); Requests.Add(request); return request.Task; }
    }
    private sealed class Target : ITextInputTarget
    { public void OnTextInput(TextInputEventArgs e) => e.Handled = true; public void OnTextComposition(TextCompositionEventArgs e) { } }
    private static KeyEventArgs Stroke(DrawingScene scene, Key key)
    { var args = new KeyEventArgs(key); scene.OnKeyDown(args); scene.OnKeyUp(new(key)); return args; }

    [TestMethod]
    public void PhysicalCandidateNavigationAndCommitKeepBusinessActionsForTheNextPress()
    {
        using var f = new Fixture(); var calls = 0;
        f.Editor.ReturnKey = TextInputReturnKey.Search; f.Editor.ReturnCommand = new Command(() => calls++);
        Type(f.Keyboard, "ni"); Assert.AreEqual(0, f.Keyboard.SelectedCandidateIndex);
        Assert.IsTrue(Stroke(f.Scene, Key.Right).Handled); Assert.AreEqual(1, f.Keyboard.SelectedCandidateIndex);
        Stroke(f.Scene, Key.Down); Assert.AreEqual(5, f.Keyboard.SelectedCandidateIndex);
        Stroke(f.Scene, Key.Left); Assert.AreEqual(4, f.Keyboard.SelectedCandidateIndex);
        Stroke(f.Scene, Key.Up); Assert.AreEqual(0, f.Keyboard.SelectedCandidateIndex);
        Stroke(f.Scene, Key.End); Assert.AreEqual(7, f.Keyboard.SelectedCandidateIndex);
        Stroke(f.Scene, Key.PageDown); Assert.AreEqual("候选8", f.Keyboard.Candidates[0].Text); Assert.AreEqual(0, f.Keyboard.SelectedCandidateIndex);
        Stroke(f.Scene, Key.Right);
        var enter = new KeyEventArgs(Key.Return); f.Scene.OnKeyDown(enter);
        Assert.IsTrue(enter.Handled); Assert.AreEqual("before 候选9 after", f.Editor.Text); Assert.AreEqual(0, calls);
        var repeat = new KeyEventArgs(Key.Return, isRepeat: true); f.Scene.OnKeyDown(repeat);
        var duplicate = new KeyEventArgs(Key.Return); f.Scene.OnKeyDown(duplicate);
        Assert.IsTrue(repeat.Handled); Assert.IsTrue(duplicate.Handled); Assert.AreEqual(0, calls);
        f.Scene.OnKeyUp(new(Key.Return)); Stroke(f.Scene, Key.Return); Assert.AreEqual(1, calls);
    }
    [TestMethod]
    public void EscapeCancelsPreeditBeforeModalDismissalAndWaitsForRelease()
    {
        using var f = new Fixture(); using var styles = AntDesignStyles.Attach(f.Scene);
        var input = new DrawingTextBox(); var keyboard = new DrawingSoftKeyboard { Mode = SoftKeyboardMode.Pinyin, InputMethod = new Method() };
        var form = new DrawingStack(); form.Children.Add(input); form.Children.Add(keyboard);
        using var drawer = new DrawingDrawer { Content = form }; Assert.IsTrue(drawer.Show(f.Editor)); input.Focus(); Type(keyboard, "ni");
        var escape = new KeyEventArgs(Key.Escape); f.Scene.OnKeyDown(escape);
        Assert.IsTrue(escape.Handled); Assert.IsTrue(drawer.IsOpen); Assert.AreEqual(string.Empty, keyboard.Preedit); Assert.IsNull(input.EditingState?.Composition);
        f.Scene.OnKeyDown(new(Key.Escape, isRepeat: true)); f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsTrue(drawer.IsOpen);
        f.Scene.OnKeyUp(new(Key.Escape)); f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsTrue(drawer.IsOpen); Assert.IsFalse(keyboard.IsOpen); Assert.AreSame(input, f.Scene.FocusedElement);
        f.Scene.OnKeyDown(new(Key.Escape, isRepeat: true)); f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsTrue(drawer.IsOpen);
        f.Scene.OnKeyUp(new(Key.Escape)); f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(drawer.IsOpen);
        f.Scene.OnKeyUp(new(Key.Escape));
    }
    [TestMethod]
    public void PendingCandidatesModifiersAndNativeImeCannotTriggerAnAccidentalCommit()
    {
        using var f = new Fixture(); var method = new PendingMethod(); f.Keyboard.InputMethod = method; Type(f.Keyboard, "ni");
        Assert.IsTrue(Stroke(f.Scene, Key.Return).Handled); Assert.AreEqual("before old after", f.Editor.Text);
        Assert.AreEqual(-1, f.Keyboard.SelectedCandidateIndex);
        var modified = new KeyEventArgs(Key.Right, ModifierKeys.Ctrl); f.Scene.OnKeyDown(modified);
        Assert.IsFalse(modified.Handled); Assert.AreEqual("ni", f.Keyboard.Preedit);
        var ime = new KeyEventArgs(Key.Escape) { IsComposing = true }; f.Scene.OnKeyDown(ime);
        var processed = new KeyEventArgs(Key.ImeProcessed); f.Scene.OnKeyDown(processed);
        Assert.IsFalse(ime.Handled); Assert.IsFalse(processed.Handled); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Type(f.Keyboard, "ni");
        Stroke(f.Scene, Key.Backspace); Assert.AreEqual("n", f.Keyboard.Preedit);
        Stroke(f.Scene, Key.Escape); Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.IsFalse(f.Keyboard.IsBusy);
        method.Requests[^1].SetResult(new(new[] { new SoftKeyboardCandidate("旧候选", 1) }));
        var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < 40) { _dispatcher.Drain(); Thread.Sleep(1); }
        Assert.HasCount(0, f.Keyboard.Candidates);
    }
    [TestMethod]
    public void NativePhysicalKeysUseTheSameCursorAndRespectRealImeAndWindowIsolation()
    {
        using var f = new Fixture(); using var window = new Window(); using var otherWindow = new Window();
        using var editor = new TextBox { UseSystemSoftKeyboard = false }; var handler = new NativeHandler(editor); editor.Handler = handler;
        window.Content = editor; f.Scene.Window = window; f.Keyboard.Target = null; editor.Focus(); Type(f.Keyboard, "ni");
        var right = new KeyEventArgs(Key.Right); window.OnKeyDown(right); window.OnKeyUp(new(Key.Right));
        Assert.IsTrue(right.Handled); Assert.AreEqual(1, f.Keyboard.SelectedCandidateIndex);
        handler.IsComposing = true; var ime = new KeyEventArgs(Key.Escape); window.OnKeyDown(ime);
        Assert.IsFalse(ime.Handled); Assert.AreEqual(string.Empty, f.Keyboard.Preedit); handler.IsComposing = false;
        Type(f.Keyboard, "ni"); window.OnKeyDown(new(Key.Right)); window.OnKeyUp(new(Key.Right));
        var enter = new KeyEventArgs(Key.Return); window.OnKeyDown(enter); Assert.IsTrue(enter.Handled); Assert.AreEqual("候选1", editor.Text);
        handler.IsComposing = true; var imeAfterCommit = new KeyEventArgs(Key.Return); window.OnKeyDown(imeAfterCommit);
        Assert.IsFalse(imeAfterCommit.Handled); handler.IsComposing = false;
        var other = new KeyEventArgs(Key.Return); otherWindow.OnKeyDown(other); Assert.IsFalse(other.Handled);
        otherWindow.OnKeyUp(new(Key.Return)); var repeat = new KeyEventArgs(Key.Return, isRepeat: true); window.OnKeyDown(repeat); Assert.IsTrue(repeat.Handled);
        window.OnKeyUp(new(Key.Return));
    }
    [TestMethod]
    public void NewKeyboardPreeditRetiresThePreviousOwnerWithoutSharingItsKeySession()
    {
        using var f = new Fixture(); var second = new DrawingSoftKeyboard { Target = f.Editor, InputMethod = new Method(), Mode = SoftKeyboardMode.Pinyin };
        ((DrawingStack)f.Scene.Content!).Children.Add(second); Type(f.Keyboard, "n"); Type(second, "ni");
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.AreEqual("ni", second.Preedit);
        Stroke(f.Scene, Key.Escape); Assert.AreEqual(string.Empty, second.Preedit);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void PhysicalCandidateCursorBudgetKeepsTheExistingRowsAtRegularViewport()
    {
        using var f = new Fixture(); Type(f.Keyboard, "ni"); var rows = f.Keyboard.Rows;
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 500; i++) { Stroke(f.Scene, Key.Right); Stroke(f.Scene, Key.Left); }
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreEqual(0, f.Keyboard.SelectedCandidateIndex);
        Assert.AreEqual(1000d, f.Scene.LayoutRect.Width); Assert.AreEqual(700d, f.Scene.LayoutRect.Height);
        Console.WriteLine($"1000 physical candidate moves, 1000x700 scene, neutral presenter, no native window/drawing: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
    [TestMethod]
    public void HeldCommitSurvivesTargetChangeUntilReleaseAndDeactivationClearsTheGuard()
    {
        using var f = new Fixture(); using var window = new Window(); f.Scene.Window = window;
        f.Keyboard.Target = null; var calls = 0; f.Second.ReturnKey = TextInputReturnKey.Search; f.Second.ReturnCommand = new Command(() => calls++);
        Type(f.Keyboard, "ni"); f.Scene.OnKeyDown(new(Key.Return)); f.Second.Focus();
        var repeated = new KeyEventArgs(Key.Return, isRepeat: true); f.Scene.OnKeyDown(repeated); Assert.IsTrue(repeated.Handled); Assert.AreEqual(0, calls);
        f.Scene.OnKeyUp(new(Key.Return)); Stroke(f.Scene, Key.Return); Assert.AreEqual(1, calls);
        f.Editor.Focus(); Type(f.Keyboard, "ni"); f.Scene.OnKeyDown(new(Key.Return));
        window.OnDeactivated(EventArgs.Empty); f.Second.Focus(); Stroke(f.Scene, Key.Return); Assert.AreEqual(2, calls);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference UnreferencedCompositionKeyboard(Target target)
    {
        var keyboard = new DrawingSoftKeyboard { Target = target, InputMethod = new Method(), Mode = SoftKeyboardMode.Pinyin };
        Type(keyboard, "n"); TextCompositionKeys.KeyDown(target, new(Key.Right)); return new(keyboard);
    }
    [TestMethod]
    public void LiveTextTargetAndHeldKeyDoNotRetainTheKeyboard()
    {
        var target = new Target(); var weak = UnreferencedCompositionKeyboard(target);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); TextCompositionKeys.KeyUp(new(Key.Right), null); GC.KeepAlive(target);
    }
    [TestMethod]
    public void PreeditIsUncommittedCandidatesReplaceSelectionAndUndoUsesTheOrdinaryEditor()
    {
        using var f = new Fixture(); Type(f.Keyboard, "ni");
        Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreEqual("before old after", f.Editor.Text); Assert.AreEqual("before ni after", f.Editor.EditingState!.Text);
        Press(f.Keyboard, SoftKeyboardKeyKind.Space);
        Assert.AreEqual("before 候选0 after", f.Editor.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        Assert.IsTrue(f.Editor.Undo()); Assert.AreEqual("before old after", f.Editor.Text);
    }
    [TestMethod]
    public void OnlyASystemInputMethodCountsAsSystemCompositionAndOnlySoftKeyboardPreeditCanBeCancelled()
    {
        using var f = new Fixture(); Assert.IsFalse(f.Editor.HasSystemComposition);
        Type(f.Keyboard, "ni");
        Assert.AreEqual("ni", f.Editor.CompositionText); Assert.IsFalse(f.Editor.HasSystemComposition);
        f.Editor.CancelSoftKeyboardComposition();
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.AreEqual(string.Empty, f.Editor.CompositionText);
        Assert.AreEqual("before old after", f.Editor.Text);
        f.Scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        Assert.IsTrue(f.Editor.HasSystemComposition);
        f.Editor.CancelSoftKeyboardComposition();
        Assert.AreEqual("拼", f.Editor.CompositionText); Assert.IsTrue(f.Editor.HasSystemComposition);
    }
    [TestMethod]
    public void CandidatePagesHaveNoSkippedItemsAndRetiredCandidatesCannotCommit()
    {
        using var f = new Fixture(); Type(f.Keyboard, "n"); var old = f.Keyboard.Candidates[0];
        Assert.AreEqual("候选7", f.Keyboard.Candidates[^1].Text); f.Keyboard.NextCandidatesCommand.Execute(null);
        Assert.AreEqual("候选8", f.Keyboard.Candidates[0].Text); Assert.IsFalse(f.Keyboard.SelectCandidateCommand.CanExecute(old));
        f.Keyboard.SelectCandidateCommand.Execute(old); Assert.AreEqual("before old after", f.Editor.Text);
        f.Keyboard.PreviousCandidatesCommand.Execute(null); Assert.AreEqual("候选0", f.Keyboard.Candidates[0].Text);
    }
    [TestMethod]
    public void BackspaceEditsPreeditFirstAndRawConfirmationCommitsOnlyOnRequest()
    {
        using var f = new Fixture(); Type(f.Keyboard, "abc"); Press(f.Keyboard, SoftKeyboardKeyKind.Backspace);
        Assert.AreEqual("ab", f.Keyboard.Preedit); Assert.AreEqual("before old after", f.Editor.Text);
        Press(f.Keyboard, SoftKeyboardKeyKind.CommitRaw); Assert.AreEqual("before ab after", f.Editor.Text);
        Press(f.Keyboard, SoftKeyboardKeyKind.Backspace); Assert.AreEqual("before a after", f.Editor.Text);
    }
    [TestMethod]
    public void TargetReadonlyPasswordAndCloseCancelPreeditWithoutChangingCommittedText()
    {
        using var f = new Fixture(); Type(f.Keyboard, "ni"); f.Keyboard.Target = f.Second;
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.IsNull(f.Editor.EditingState?.Composition); Assert.AreEqual("before old after", f.Editor.Text);
        f.Keyboard.Target = f.Editor; Type(f.Keyboard, "ni"); f.Editor.IsReadOnly = true;
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.IsNull(f.Editor.EditingState?.Composition);
        Assert.IsFalse(f.Keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("a")));
        f.Editor.IsReadOnly = false; f.Editor.IsPassword = true; Type(f.Keyboard, "abc");
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.AreEqual(0, f.Keyboard.Candidates.Count); Assert.AreEqual("before abc after", f.Editor.Text);
        f.Editor.IsPassword = false; Type(f.Keyboard, "n"); f.Keyboard.IsOpen = false; Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
    }
    [TestMethod]
    public void ActionKeysRespectCanExecuteCompositionAndSequentialFocus()
    {
        using var f = new Fixture(); f.Keyboard.Target = null; var permitted = false; var calls = 0;
        f.Editor.ReturnKey = TextInputReturnKey.Next; f.Editor.ReturnCommand = new Command(() => calls++, () => permitted);
        Press(f.Keyboard, SoftKeyboardKeyKind.Action); Assert.AreEqual(0, calls); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        permitted = true; Press(f.Keyboard, SoftKeyboardKeyKind.Action); Assert.AreEqual(1, calls); Assert.AreSame(f.Second, f.Scene.FocusedElement);
        f.Second.ReturnKey = TextInputReturnKey.Search; f.Second.ReturnCommand = new Command(() => calls++);
        Type(f.Keyboard, "n"); Press(f.Keyboard, SoftKeyboardKeyKind.Action); Assert.AreEqual(1, calls); Assert.AreEqual("候选0", f.Second.Text);
        Press(f.Keyboard, SoftKeyboardKeyKind.Action); Assert.AreEqual(2, calls); Assert.IsTrue(f.Keyboard.IsOpen);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Return, isRepeat: true)); Assert.AreEqual(2, calls);
        f.Second.ReturnKey = TextInputReturnKey.Done; Press(f.Keyboard, SoftKeyboardKeyKind.Action); Assert.AreEqual(3, calls); Assert.IsFalse(f.Keyboard.IsOpen);
    }
    private sealed class NativeHandler(TextBox editor) : IViewHandler, IKeyboardCompositionSource
    {
        internal string Text = editor.Text ?? string.Empty;
        internal int Start, End;
        internal bool PublishNative;
        public bool IsComposing { get; set; }
        public IVirtualView? VirtualView => editor;
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) { }
        public void UpdateValue(string property) { if (property == nameof(ITextBox.Text)) Text = editor.Text ?? string.Empty; }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (args is not SoftwareTextInputRequest request) return true;
            request.Apply(editor, Text, Start, End, (value, start, end) =>
            { Text = value; if (PublishNative) editor.OnTextChanged(new(value)); if (Text == value) { Start = start; End = end; } });
            return true;
        }
    }
    [TestMethod]
    public void NativeInputReplacesTheActualSelectionAndProtectsUnicodeAndViewModelReentry()
    {
        TestAppContext.EnsureInitialized(); using var editor = new TextBox { Text = "abc😀d", UseSystemSoftKeyboard = false };
        var handler = new NativeHandler(editor) { Start = 3, End = 5 }; editor.Handler = handler; editor.Focus();
        using var keyboard = new DrawingSoftKeyboard { Target = editor }; Type(keyboard, "中"); Assert.AreEqual("abc中d", editor.Text);
        Press(keyboard, SoftKeyboardKeyKind.Backspace); Assert.AreEqual("abcd", editor.Text);
        editor.Text = "e\u0301Z"; handler.Start = handler.End = 2; Press(keyboard, SoftKeyboardKeyKind.Backspace); Assert.AreEqual("Z", editor.Text);
        handler.PublishNative = true; editor.TextChanged += (_, _) => editor.Text = "VM replacement";
        Type(keyboard, "a"); Assert.AreEqual("VM replacement", editor.Text); Assert.AreEqual(editor.Text, handler.Text);
        Assert.AreEqual(3, SoftwareTextInputRequest.Utf16Offset("A😀B", 2)); Assert.AreEqual(2, SoftwareTextInputRequest.CodePointOffset("A😀B", 3));
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference BorrowedRows(ObservableCollection<SoftKeyboardRow> rows) => new(new DrawingSoftKeyboard { ItemsSource = rows });
    [TestMethod]
    public void LongLivedLayoutCollectionDoesNotRetainAnUnreferencedKeyboard()
    {
        var rows = new ObservableCollection<SoftKeyboardRow> { new(new[] { new SoftKeyboardKey("a") }) }; var weak = BorrowedRows(rows);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); rows.Add(new(new[] { new SoftKeyboardKey("b") })); GC.KeepAlive(rows);
    }
    [TestMethod]
    public void RetiredAsyncQueriesCannotReplaceTheCurrentCandidatesOrCommitToANewTarget()
    {
        using var f = new Fixture(); var method = new PendingMethod(); f.Keyboard.InputMethod = method;
        Type(f.Keyboard, "ni"); Assert.AreEqual(2, method.Requests.Count); Assert.IsTrue(f.Keyboard.IsBusy);
        method.Requests[1].SetResult(new(new[] { new SoftKeyboardCandidate("你", 2) }));
        var wait = Stopwatch.StartNew(); while (f.Keyboard.IsBusy && wait.ElapsedMilliseconds < 2000) { _dispatcher.Drain(); Thread.Sleep(1); }
        Assert.IsFalse(f.Keyboard.IsBusy); Assert.AreEqual("你", f.Keyboard.Candidates[0].Text);
        method.Requests[0].SetResult(new(new[] { new SoftKeyboardCandidate("旧结果", 1) }));
        wait.Restart(); while (wait.ElapsedMilliseconds < 30) { _dispatcher.Drain(); Thread.Sleep(1); }
        Assert.AreEqual("你", f.Keyboard.Candidates[0].Text);
        f.Keyboard.Target = f.Second; Assert.AreEqual(0, f.Keyboard.Candidates.Count); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Assert.AreEqual("before old after", f.Editor.Text); Assert.AreEqual(string.Empty, f.Second.Text);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference UnreferencedPendingKeyboard(PendingMethod method)
    {
        var keyboard = new DrawingSoftKeyboard { Target = new Target(), InputMethod = method, Mode = SoftKeyboardMode.Pinyin };
        Type(keyboard, "n"); return new(keyboard);
    }
    [TestMethod]
    public void AProviderIgnoringCancellationDoesNotRetainAnUnreferencedKeyboard()
    {
        TestAppContext.EnsureInitialized(); var method = new PendingMethod(); var weak = UnreferencedPendingKeyboard(method);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); GC.KeepAlive(method);
    }
    [TestMethod]
    public void CandidateAnnouncementsCoalesceAndNeverExposePasswordsOrRetiredTargets()
    {
        using var f = new Fixture(); var spoken = new List<string>();
        using var bridge = new MicroSugar.Mxui.Rendering.DrawingSemanticBridge(() => { }, false, spoken.Add);
        bridge.SetRoot(f.Scene);
        Type(f.Keyboard, "ni"); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(299)); Assert.HasCount(0, spoken);
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(1)); Assert.HasCount(1, spoken); StringAssert.Contains(spoken[0], "候选0");
        f.Keyboard.NextCandidatesCommand.Execute(null); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(300));
        StringAssert.Contains(spoken[1], "第 2 页"); StringAssert.Contains(spoken[1], "候选8");
        Type(f.Keyboard, "a"); f.Keyboard.Target = f.Second; f.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); Assert.HasCount(2, spoken);
        f.Keyboard.Target = f.Editor; f.Editor.IsPassword = true; Type(f.Keyboard, "secret"); f.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); Assert.HasCount(2, spoken);
        f.Editor.IsPassword = false; Type(f.Keyboard, "n"); f.Keyboard.AreCandidateAnnouncementsEnabled = false;
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); Assert.HasCount(2, spoken);
        bridge.SetRoot(null); Assert.IsTrue(f.Scene.Announce(f.Keyboard, "detached listener")); Assert.HasCount(2, spoken);
        f.Scene.OnUnloaded(); Assert.IsFalse(f.Scene.Announce(f.Keyboard, "unloaded"));
    }
    [TestMethod]
    public void NativeTargetKeepsHeldBackspaceAcrossTheKeyboardSurfacesFocusLoss()
    {
        using var f = new Fixture(); using var editor = new TextBox { Text = "A😀BC", UseSystemSoftKeyboard = false };
        var handler = new NativeHandler(editor) { Start = 5, End = 5 }; editor.Handler = handler;
        f.Keyboard.Target = editor; editor.Focus(); f.Scene.UpdateLayout();
        var key = Descendants(f.Keyboard).OfType<DrawingRepeatButton>().Single();
        key.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 1, Y = 1, PointerId = 1 }); Assert.AreEqual("A😀B", editor.Text);
        f.Scene.OnLostFocus(EventArgs.Empty);
        key.AdvanceRepeat(TimeSpan.FromMilliseconds(key.Delay)); Assert.AreEqual("A😀", editor.Text);
        key.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Touch) { PointerId = 1 });
        key.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual("A😀", editor.Text);
    }
    [TestMethod]
    public void AutomaticNativeTargetFollowsNextAndPreviousAndExplicitTargetWins()
    {
        using var f = new Fixture(); using var window = new Window(); using var panel = new StackPanel();
        using var first = new TextBox { ReturnKey = TextInputReturnKey.Next, UseSystemSoftKeyboard = false };
        using var second = new TextBox { ReturnKey = TextInputReturnKey.Previous, UseSystemSoftKeyboard = false };
        first.Handler = new NativeHandler(first); second.Handler = new NativeHandler(second);
        panel.Children.Add(first); panel.Children.Add(second); window.Content = panel; f.Scene.Window = window;
        f.Keyboard.Target = null; f.Keyboard.Mode = SoftKeyboardMode.Latin;
        first.Focus(); Type(f.Keyboard, "a"); Assert.AreEqual("a", first.Text);
        Press(f.Keyboard, SoftKeyboardKeyKind.Action); Assert.IsTrue(second.IsFocused);
        Type(f.Keyboard, "b"); Assert.AreEqual("b", second.Text); Assert.AreEqual("a", first.Text);
        Press(f.Keyboard, SoftKeyboardKeyKind.Action); Assert.IsTrue(first.IsFocused);
        f.Keyboard.Target = f.Editor; second.Focus(); Type(f.Keyboard, "X"); Assert.AreEqual("b", second.Text); StringAssert.Contains(f.Editor.Text, "X");
    }
    [TestMethod]
    public void NativeTargetChangesCancelPreeditAndRemovalOrOrdinaryFocusCannotReuseAnOldEditor()
    {
        using var f = new Fixture(); using var window = new Window(); using var panel = new StackPanel();
        using var first = new TextBox(); using var second = new TextBox(); using var other = new Button();
        first.Handler = new NativeHandler(first); second.Handler = new NativeHandler(second);
        panel.Children.Add(first); panel.Children.Add(second); panel.Children.Add(other); window.Content = panel; f.Scene.Window = window;
        f.Keyboard.Target = null; first.Focus(); Type(f.Keyboard, "ni"); Assert.AreEqual("ni", f.Keyboard.Preedit);
        second.Focus(); Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.AreEqual(0, f.Keyboard.Candidates.Count);
        second.IsPassword = true; Type(f.Keyboard, "s"); Assert.AreEqual("s", second.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        other.Focus(); Assert.IsFalse(f.Keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("a")));
        first.Focus(); panel.Children.Remove(first); Assert.IsFalse(f.Keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("a")));
        Assert.IsNull(WindowTextInputFocus.For(window).Target);
    }
    [TestMethod]
    public void AutomaticNativeTargetIsWindowScopedAndSurfaceFocusRestorationDoesNotOverrideIt()
    {
        using var f = new Fixture(); using var left = new Window(); using var right = new Window();
        using var a = new TextBox(); using var b = new TextBox();
        a.Handler = new NativeHandler(a); b.Handler = new NativeHandler(b); left.Content = a; right.Content = b;
        f.Keyboard.Target = null; f.Keyboard.Mode = SoftKeyboardMode.Latin; f.Scene.Window = left;
        a.Focus(); b.Focus(); Type(f.Keyboard, "L"); Assert.AreEqual("L", a.Text); Assert.IsNull(b.Text);
        f.Scene.OnLostFocus(EventArgs.Empty); f.Scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(a, WindowTextInputFocus.For(left).Target, "Automatic drawing focus restoration cannot replace the native editor.");
        f.Editor.Focus(); Assert.IsNull(WindowTextInputFocus.For(left).Target);
        Type(f.Keyboard, "D"); StringAssert.Contains(f.Editor.Text, "D"); Assert.AreEqual("L", a.Text);
        f.Scene.Window = right; Type(f.Keyboard, "R"); Assert.AreEqual("R", b.Text); Assert.AreEqual("L", a.Text);
        right.OnClosed(EventArgs.Empty); Assert.IsNull(WindowTextInputFocus.For(right).Target);
    }
    private sealed class KeyboardSurface : Button, IPreservesTextInputFocus { }
    [TestMethod, DataRow(false), DataRow(true)]
    public void ModalBoundaryBlocksFixedAndAutomaticBackgroundTargetsAndRestoresInput(bool modal)
    {
        using var f = new Fixture(); using var styles = AntDesignStyles.Attach(f.Scene);
        Type(f.Keyboard, "ni");
        using var input = new DrawingTextBox { UseSystemSoftKeyboard = false };
        using DrawingOverlayPopup popup = modal ? new DrawingOverlayMessageBox() : new DrawingDrawer();
        popup.Content = input; Assert.IsTrue(popup.Show(f.Editor)); input.Focus();
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.IsNull(f.Editor.EditingState?.Composition);
        Assert.IsFalse(f.Keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("a")), "A keyboard behind the mask cannot target even the foreground editor.");
        f.Keyboard.Target = input; Type(f.Keyboard, "a"); Assert.AreEqual(string.Empty, input.Text);
        f.Keyboard.Target = null; Assert.IsFalse(f.Keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("a")));
        popup.IsOpen = false; Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        f.Keyboard.Mode = SoftKeyboardMode.Latin; Type(f.Keyboard, "z"); StringAssert.Contains(f.Editor.Text, "z");
    }
    [TestMethod]
    public void NestedModalKeyboardCancelsPreeditAndCannotEscapeToFixedOrNativeTargets()
    {
        using var f = new Fixture(); using var styles = AntDesignStyles.Attach(f.Scene); using var window = new Window();
        using var native = new TextBox(); native.Handler = new NativeHandler(native); window.Content = native; f.Scene.Window = window;
        var outerInput = new DrawingTextBox { ReturnKey = TextInputReturnKey.Next, UseSystemSoftKeyboard = false };
        var next = new DrawingTextBox { ReturnKey = TextInputReturnKey.Previous, UseSystemSoftKeyboard = false };
        var keyboard = new DrawingSoftKeyboard { Mode = SoftKeyboardMode.Pinyin, InputMethod = new Method() };
        var form = new DrawingStack(); form.Children.Add(outerInput); form.Children.Add(next); form.Children.Add(keyboard);
        using var outer = new DrawingDrawer { Content = form }; Assert.IsTrue(outer.Show(f.Editor)); outerInput.Focus();
        Type(keyboard, "ni"); Assert.AreEqual("ni", keyboard.Preedit);
        Press(keyboard, SoftKeyboardKeyKind.Space); Press(keyboard, SoftKeyboardKeyKind.Action); Assert.AreSame(next, f.Scene.FocusedElement);
        Press(keyboard, SoftKeyboardKeyKind.Action); Assert.AreSame(outerInput, f.Scene.FocusedElement);
        Type(keyboard, "hao");
        var innerInput = new DrawingTextBox { UseSystemSoftKeyboard = false };
        var innerKeyboard = new DrawingSoftKeyboard { Mode = SoftKeyboardMode.Latin };
        var innerForm = new DrawingStack(); innerForm.Children.Add(innerInput); innerForm.Children.Add(innerKeyboard);
        using var inner = new DrawingOverlayMessageBox { Content = innerForm }; Assert.IsTrue(inner.Show(outerInput)); innerInput.Focus();
        Assert.AreEqual(string.Empty, keyboard.Preedit); Assert.IsNull(outerInput.EditingState?.Composition);
        Type(innerKeyboard, "i"); Assert.AreEqual("i", innerInput.Text);
        innerKeyboard.Target = outerInput; Assert.IsFalse(innerKeyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("x")));
        innerKeyboard.Target = native; Assert.IsFalse(innerKeyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("x")));
        innerKeyboard.Target = null;
        f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(innerKeyboard.IsOpen); Assert.IsTrue(inner.IsOpen); Assert.AreSame(innerInput, f.Scene.FocusedElement);
        f.Scene.OnKeyDown(new(Key.Escape, isRepeat: true)); Assert.IsTrue(inner.IsOpen);
        f.Scene.OnKeyUp(new(Key.Escape));
        f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(inner.IsOpen); Assert.IsTrue(outer.IsOpen); Assert.AreSame(outerInput, f.Scene.FocusedElement);
        Assert.IsFalse(innerKeyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("x")), "A retained closed keyboard cannot edit the restored parent.");
        keyboard.Mode = SoftKeyboardMode.Latin; Type(keyboard, "o"); StringAssert.Contains(outerInput.Text, "o");
        f.Scene.OnKeyUp(new(Key.Escape)); f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(keyboard.IsOpen); Assert.IsTrue(outer.IsOpen); Assert.AreSame(outerInput, f.Scene.FocusedElement);
        f.Scene.OnKeyDown(new(Key.Escape, isRepeat: true)); Assert.IsTrue(outer.IsOpen);
        f.Scene.OnKeyUp(new(Key.Escape)); f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(outer.IsOpen); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        Assert.IsFalse(keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("x")));
    }
    [TestMethod]
    public void NonModalOverlayDoesNotBlockBackgroundKeyboardAndCloseMotionCannotKeepEditing()
    {
        using var f = new Fixture(); using var styles = AntDesignStyles.Attach(f.Scene);
        using var notice = new DrawingOverlayPopup { IsModal = false, Content = "notice" };
        Assert.IsTrue(notice.Show(f.Editor)); Type(f.Keyboard, "n"); Assert.AreEqual("n", f.Keyboard.Preedit); notice.Close();
        var input = new DrawingTextBox { UseSystemSoftKeyboard = false };
        var keyboard = new DrawingSoftKeyboard { Target = input, Mode = SoftKeyboardMode.Latin };
        var form = new DrawingStack(); form.Children.Add(input); form.Children.Add(keyboard);
        using var popup = new DrawingDrawer { Content = form }; Assert.IsTrue(popup.Show(f.Editor)); input.Focus(); Type(keyboard, "a");
        Assert.AreEqual("a", input.Text); popup.IsOpen = false;
        Assert.IsTrue(popup.IsClosing); Assert.IsFalse(keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("x")));
        f.Scene.Animations.Tick(TimeSpan.FromSeconds(1)); Assert.IsFalse(keyboard.PressKeyCommand.CanExecute(new SoftKeyboardKey("x")));
        Assert.IsTrue(popup.Show(f.Editor)); input.Focus(); Type(keyboard, "b"); Assert.AreEqual("ab", input.Text);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void ModalTargetQueriesStayWithinBudgetAtRegularViewport()
    {
        using var f = new Fixture(); using var styles = AntDesignStyles.Attach(f.Scene);
        var input = new DrawingTextBox { UseSystemSoftKeyboard = false };
        var keyboard = new DrawingSoftKeyboard { Mode = SoftKeyboardMode.Latin };
        var form = new DrawingStack(); form.Children.Add(input); form.Children.Add(keyboard);
        using var popup = new DrawingDrawer { Content = form }; Assert.IsTrue(popup.Show(f.Editor)); input.Focus();
        var key = new SoftKeyboardKey("a"); var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 10000; i++) Assert.IsTrue(keyboard.PressKeyCommand.CanExecute(key));
        for (var i = 0; i < 500; i++) { Type(keyboard, "a"); Press(keyboard, SoftKeyboardKeyKind.Backspace); }
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"Modal keyboard 10000 target queries + 1000 edits, 1000x700 scene, no native window/drawing: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void ModalCloseRestoresOriginalNativeInputWithoutOverridingNewNativeFocus(bool modal)
    {
        using var f = new Fixture(); using var styles = AntDesignStyles.Attach(f.Scene); using var window = new Window();
        using var form = new StackPanel(); using var native = new TextBox(); using var other = new TextBox();
        native.Handler = new NativeHandler(native); other.Handler = new NativeHandler(other);
        form.Children.Add(native); form.Children.Add(other); window.Content = form; f.Scene.Window = window; f.Keyboard.Target = null;
        native.Focus();
        using DrawingOverlayPopup popup = modal ? new DrawingOverlayMessageBox() : new DrawingDrawer();
        var input = new DrawingTextBox { UseSystemSoftKeyboard = false }; popup.Content = input;
        Assert.IsTrue(popup.Show(f.Editor)); native.OnLostFocus(EventArgs.Empty); input.Focus(); Assert.IsNull(WindowTextInputFocus.For(window).Target);
        popup.IsOpen = false; Assert.IsTrue(native.IsFocused); Assert.AreSame(native, WindowTextInputFocus.For(window).Target);
        f.Keyboard.Mode = SoftKeyboardMode.Latin; Type(f.Keyboard, "a"); Assert.AreEqual("a", native.Text);
        Assert.IsTrue(popup.Show(f.Editor)); native.OnLostFocus(EventArgs.Empty); input.Focus(); popup.Closed += (_, _) => other.Focus();
        popup.CloseImmediately(true); Assert.IsTrue(other.IsFocused); Assert.AreSame(other, WindowTextInputFocus.For(window).Target);
    }
    [TestMethod]
    public void ModalCloseCannotRestoreRemovedNativeInputAndCloseFalseDoesNotRestoreIt()
    {
        using var f = new Fixture(); using var styles = AntDesignStyles.Attach(f.Scene); using var window = new Window();
        using var native = new TextBox(); native.Handler = new NativeHandler(native); window.Content = native; f.Scene.Window = window;
        using var input = new DrawingTextBox(); using var popup = new DrawingDrawer { Content = input };
        native.Focus(); Assert.IsTrue(popup.Show(f.Editor)); native.OnLostFocus(EventArgs.Empty); input.Focus(); window.Content = null;
        popup.CloseImmediately(true); Assert.IsNull(WindowTextInputFocus.For(window).Target); Assert.IsFalse(native.IsFocused);
        window.Content = native; native.Focus(); Assert.IsTrue(popup.Show(f.Editor)); native.OnLostFocus(EventArgs.Empty); input.Focus();
        popup.CloseImmediately(false); Assert.IsNull(WindowTextInputFocus.For(window).Target); Assert.IsFalse(native.IsFocused);
    }
    [TestMethod]
    public void ReloadedKeyboardFollowsCurrentNativeFocusAndExplicitTargetIsNeverAssigned()
    {
        using var f = new Fixture(); using var window = new Window(); using var panel = new StackPanel();
        using var first = new TextBox(); using var second = new TextBox();
        first.Handler = new NativeHandler(first); second.Handler = new NativeHandler(second);
        panel.Children.Add(first); panel.Children.Add(second); window.Content = panel; f.Scene.Window = window;
        f.Keyboard.Target = null; first.Focus(); Type(f.Keyboard, "ni"); Assert.AreEqual("ni", f.Keyboard.Preedit);
        f.Scene.OnUnloaded(); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        second.Focus(); f.Scene.OnLoaded(); Type(f.Keyboard, "hao");
        Assert.AreEqual("hao", f.Keyboard.Preedit); Assert.IsNull(f.Keyboard.Target, "Following focus must not replace the Target value or binding.");
        Press(f.Keyboard, SoftKeyboardKeyKind.Space); Assert.AreEqual("候选0", second.Text); Assert.IsNull(first.Text);
    }
    [TestMethod]
    public void NativeSurfaceFocusPreservesTheEditorButRemovingItsParentClearsIt()
    {
        using var window = new Window(); using var panel = new StackPanel(); using var group = new StackPanel();
        using var editor = new TextBox(); using var surface = new KeyboardSurface();
        group.Children.Add(editor); panel.Children.Add(group); panel.Children.Add(surface); window.Content = panel;
        editor.Focus(); surface.Focus(); Assert.AreSame(editor, WindowTextInputFocus.For(window).Target);
        panel.Children.Remove(group); Assert.IsNull(WindowTextInputFocus.For(window).Target);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RetiredNativeEditor(Window window)
    {
        var panel = new StackPanel(); var editor = new TextBox(); var surface = new KeyboardSurface();
        panel.Children.Add(editor); panel.Children.Add(surface); window.Content = panel;
        editor.Focus(); surface.Focus(); panel.Children.Remove(editor); return new(editor);
    }
    [TestMethod]
    public void WindowFocusMemoryDoesNotOwnRetiredEditors()
    {
        using var window = new Window(); var weak = RetiredNativeEditor(window);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); Assert.IsNull(WindowTextInputFocus.For(window).Target); GC.KeepAlive(window);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void AutomaticTargetFocusBudgetAtRegularViewport()
    {
        using var f = new Fixture(); using var window = new Window(); using var panel = new StackPanel();
        using var a = new TextBox(); using var b = new TextBox();
        panel.Children.Add(a); panel.Children.Add(b); window.Content = panel; f.Scene.Window = window; f.Keyboard.Target = null;
        a.Focus(); var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++) { b.Focus(); a.Focus(); }
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.AreSame(a, WindowTextInputFocus.For(window).Target);
        Assert.AreEqual(1000d, f.Scene.LayoutRect.Width); Assert.AreEqual(700d, f.Scene.LayoutRect.Height);
        Console.WriteLine($"2000 native target changes, 1000x700 scene, no native window or drawing: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void RegularViewportTypingKeepsItsPresenterAndKeyRows()
    {
        using var f = new Fixture(); f.Keyboard.Mode = SoftKeyboardMode.Latin;
        var rows = f.Keyboard.Rows; var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 500; i++) { Type(f.Keyboard, "a"); Press(f.Keyboard, SoftKeyboardKeyKind.Backspace); }
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreEqual(1000d, f.Scene.LayoutRect.Width); Assert.AreEqual(700d, f.Scene.LayoutRect.Height);
        Console.WriteLine($"Keyboard 1000 edits, 1000x700 scene, custom neutral template, no native window/drawing: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
