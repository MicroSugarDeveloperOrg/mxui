using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed class HarmonyOSInputContractTests
{
    private sealed class TestApp : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    internal sealed class TestView : View { }

    internal sealed class TestViewHandler : ViewHandler<TestView, PlatformView<object>>
    {
        public TestViewHandler() : base(new PropertyMapper<TestView, TestViewHandler>(), new CommandMapper<TestView, TestViewHandler>()) { }
        protected override PlatformView<object> CreatePlatformElement() => new(new object(), 0, static () => { });
        protected override void ConnectHandler(TestView virtualView, PlatformView<object> platformView) { }
        protected override void DisconnectHandler(TestView virtualView, PlatformView<object> platformView) { }
    }

    internal sealed class TestViewHandlerProvider : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type)
            => type == typeof(TestView) ? new TestViewHandler() : null;
    }

    private sealed class RecordingPointerTarget : IPointerTarget
    {
        public readonly List<(string Kind, PointerEventArgs Args)> Events = new();

        public event EventHandler<PointerEventArgs>? PointerPressed { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerMoved { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerReleased { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerEntered { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerExited { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerWheelChanged { add { } remove { } }

        public void OnPointerPressed(PointerEventArgs? e = null) { if (e is not null) Events.Add(("Down", e)); }
        public void OnPointerMoved(PointerEventArgs? e = null) { if (e is not null) Events.Add(("Move", e)); }
        public void OnPointerReleased(PointerEventArgs? e = null) { if (e is not null) Events.Add(("Up", e)); }
        public void OnPointerCancelled(PointerEventArgs? e = null) { if (e is not null) Events.Add(("Cancel", e)); }
        public void OnPointerEntered(PointerEventArgs? e = null) { if (e is not null) Events.Add(("Enter", e)); }
        public void OnPointerExited(PointerEventArgs? e = null) { if (e is not null) Events.Add(("Leave", e)); }
        public void OnPointerWheelChanged(PointerEventArgs? e = null) { if (e is not null) Events.Add(("Wheel", e)); }
    }

    [TestMethod]
    public void MultimodalPointerNormalizationHonorsDensityToolTypeAndEnableGate()
    {
        _ = ApplicationBuilder.UseMxuiApp<TestApp>()
            .UseHarmonyOS()
            .UseViewHandler(() => new TestViewHandlerProvider())
            .Build();
        var input = new OhosSurfaceInput();
        var target = new RecordingPointerTarget();
        using var host = new OhosRenderSurfaceHost();

        using (var lease = input.BindInput(new TestView(), target))
        {
            Assert.IsTrue(input.DispatchRawPointer(new OhosRawPointerSample(
                OhosTouchEventType.Down, OhosTouchToolType.Finger, 1, 300, 600, 3.0, Pressure: 0.7f)));
            Assert.IsTrue(input.DispatchRawPointer(new OhosRawPointerSample(
                OhosTouchEventType.Move, OhosTouchToolType.Pen, 2, 150, 300, 3.0, TiltX: 12f, TiltY: -5f)));
            Assert.IsTrue(input.DispatchRawPointer(new OhosRawPointerSample(
                OhosTouchEventType.Up, OhosTouchToolType.Mouse, 0, 90, 120, 3.0, Button: MouseButton.Right)));

            Assert.AreEqual(3, target.Events.Count);
            Assert.AreEqual(100.0, target.Events[0].Args.X!.Value, 1e-6);
            Assert.AreEqual(200.0, target.Events[0].Args.Y!.Value, 1e-6);
            Assert.AreEqual(PointerDeviceType.Touch, target.Events[0].Args.Device);
            Assert.AreEqual(PointerDeviceType.Pen, target.Events[1].Args.Device);
            Assert.AreEqual(PointerDeviceType.Mouse, target.Events[2].Args.Device);
            Assert.AreEqual(MouseButton.Right, target.Events[2].Args.Button);

            // Disable input -> events must be ignored and focus denied.
            input.SetInputEnabled(false, focusable: true);
            Assert.IsFalse(input.RequestFocus());
            Assert.IsFalse(input.DispatchRawPointer(new OhosRawPointerSample(
                OhosTouchEventType.Down, OhosTouchToolType.Finger, 3, 30, 30, 1.0)));
            Assert.AreEqual(4, target.Events.Count);
            Assert.AreEqual(("Cancel", 1), (target.Events[^1].Kind, target.Events[^1].Args.PointerId!.Value));
            Assert.AreEqual(0, input.CaptureCount);

            // Re-enable with focusable -> focus succeeds.
            input.SetInputEnabled(true, focusable: true);
            Assert.IsTrue(input.RequestFocus());
        }

        // After lease disposal, events no longer route to target.
        Assert.IsFalse(input.DispatchRawPointer(new OhosRawPointerSample(
            OhosTouchEventType.Down, OhosTouchToolType.Finger, 4, 10, 10, 1.0)));
    }

    [TestMethod]
    public void ImeCompositionCommitCancelDeleteAndCaretUpdateWorkEndToEnd()
    {
        var committed = new List<TextInputEventArgs>();
        var composing = new List<TextCompositionEventArgs>();
        Rect? lastCaret = null;
        var input = new OhosSurfaceInput(rect => lastCaret = rect);

        using (input.BindTextInput(committed.Add, composing.Add))
        {
            input.ImeSetPreviewText("ni", caretOffset: 2);
            Assert.IsTrue(input.IsComposing);
            Assert.AreEqual("ni", composing[^1].Text);
            Assert.AreEqual(2, composing[^1].CaretOffset);

            input.ImeSetPreviewText("你好", caretOffset: 2);
            input.ImeFinishTextPreview();
            Assert.IsFalse(input.IsComposing);
            Assert.AreEqual(string.Empty, composing[^1].Text);
            Assert.AreEqual("你好", committed[^1].Text);

            input.ImeSetPreviewText("abc");
            input.ImeSetPreviewText(string.Empty);
            Assert.IsFalse(input.IsComposing);

            input.ImeDeleteBackward();
            Assert.AreEqual(TextInputAction.DeleteBackward, committed[^1].Action);
            input.ImeDeleteForward();
            Assert.AreEqual(TextInputAction.DeleteForward, committed[^1].Action);

            var caret = new Rect(12, 34, 2, 18);
            input.SetCaretBounds(caret);
            Assert.AreEqual(caret, lastCaret);
        }
    }

    [TestMethod]
    public void OpenGlesHostForwardsInputImeKeyboardAndSemanticFeatures()
    {
        using var glesHost = new OhosOpenGlesRenderSurfaceHost();
        Assert.IsNotNull(glesHost.GetFeature<IRenderSurfaceInputFeature>());
        Assert.IsNotNull(glesHost.GetFeature<IRenderSurfaceTextInputFeature>());
        Assert.IsNotNull(glesHost.GetFeature<IRenderSurfaceTextEditingFeature>());
        Assert.IsNotNull(glesHost.GetFeature<IRenderSurfaceTextInputKeyboardFeature>());
        Assert.IsNotNull(glesHost.GetFeature<IRenderSurfaceSemanticFeature>());
        Assert.IsNotNull(glesHost.GetFeature<IRenderSurfaceFrameClockFeature>());

        var keyboard = glesHost.GetFeature<IRenderSurfaceTextInputKeyboardFeature>()!;
        int invoked = 0;
        using (keyboard.BindTextInputAction(() => { invoked++; return true; }))
        {
            var input = (OhosSurfaceInput)glesHost.GetFeature<IRenderSurfaceInputFeature>()!;
            keyboard.SetTextInputKeyboardOptions(TextInputReturnKey.Return, true);
            Assert.IsFalse(input.InvokeReturnKeyAction());

            keyboard.SetTextInputKeyboardOptions(TextInputReturnKey.Search, true);
            Assert.IsTrue(input.InvokeReturnKeyAction());
            Assert.AreEqual(1, invoked);
        }
    }

    internal sealed class FakeImeOps : IOhosInputMethodOps
    {
        public readonly List<string> Log = [];
        public (string Text, int Start, int End) Selection;
        public void NotifySelectionChange(nint proxy, string text, int start, int end) => Selection = (text, start, end);
        public nint NextEditor = 0xE001;
        public nint NextIme = 0xA001;
        public (double L, double T, double W, double H)? LastCursor;

        public nint CreateEditorProxy() { Log.Add("create-editor"); return NextEditor++; }
        public void DestroyEditorProxy(nint editorProxy) => Log.Add($"destroy-editor:{editorProxy:x}");
        public bool Attach(nint editorProxy, bool showKeyboard, out nint inputMethodProxy)
        {
            inputMethodProxy = NextIme++;
            Log.Add($"attach:{showKeyboard}");
            return true;
        }
        public bool ShowKeyboardReturnsTrue { get; set; } = true;
        public void Detach(nint inputMethodProxy) => Log.Add("detach");
        public bool ShowKeyboard(nint inputMethodProxy) { Log.Add("show"); return ShowKeyboardReturnsTrue; }
        public void HideKeyboard(nint inputMethodProxy) => Log.Add("hide");
        public void NotifyCursorUpdate(nint inputMethodProxy, double leftPx, double topPx, double widthPx, double heightPx)
        {
            LastCursor = (leftPx, topPx, widthPx, heightPx);
            Log.Add("cursor");
        }
    }

    [TestMethod]
    public unsafe void InputMethodClientHandlesAttachCursorCallbacksAndDispose()
    {
        var committed = new List<TextInputEventArgs>();
        var composing = new List<TextCompositionEventArgs>();
        var ops = new FakeImeOps();
        var input = new OhosSurfaceInput();
        using var client = new OhosInputMethodClient(input, getDensity: () => 3.0, dispatch: a => a(), ops: ops);

        using (input.BindTextInput(committed.Add, composing.Add))
        {
            Assert.IsTrue(client.Attach(showKeyboard: true));
            Assert.IsTrue(client.IsAttached);

            client.NotifyCursorUpdate(new Rect(10, 20, 2, 18));
            Assert.IsNotNull(ops.LastCursor);
            Assert.AreEqual(30.0, ops.LastCursor.Value.L, 1e-6);
            Assert.AreEqual(60.0, ops.LastCursor.Value.T, 1e-6);
            Assert.AreEqual(6.0, ops.LastCursor.Value.W, 1e-6);
            Assert.AreEqual(54.0, ops.LastCursor.Value.H, 1e-6);

            // Simulate native C-ABI preview -> finish -> insert -> delete callbacks via unmanaged function pointers.
            nint editorProxy = 0xE001;
            delegate* unmanaged[Cdecl]<nint, nint, ulong, int, int, int> setPreview = &OhosInputMethodClient.OnSetPreviewText;
            delegate* unmanaged[Cdecl]<nint, void> finishPreview = &OhosInputMethodClient.OnFinishTextPreview;
            delegate* unmanaged[Cdecl]<nint, nint, ulong, void> insertText = &OhosInputMethodClient.OnInsertText;
            delegate* unmanaged[Cdecl]<nint, int, void> deleteBackward = &OhosInputMethodClient.OnDeleteBackward;
            delegate* unmanaged[Cdecl]<nint, int, void> keyboardStatus = &OhosInputMethodClient.OnSendKeyboardStatus;

            fixed (char* py = "pinyin")
            {
                Assert.AreEqual(0, setPreview(editorProxy, (nint)py, 6, 0, 6));
            }
            Assert.IsTrue(input.IsComposing);
            Assert.AreEqual("pinyin", composing[^1].Text);

            finishPreview(editorProxy);
            Assert.IsFalse(input.IsComposing);
            Assert.AreEqual("pinyin", committed[^1].Text);

            fixed (char* zh = "鸿蒙")
            {
                insertText(editorProxy, (nint)zh, 2);
            }
            Assert.AreEqual("鸿蒙", committed[^1].Text);

            deleteBackward(editorProxy, 2);
            Assert.AreEqual(2, committed.Count(e => e.Action == TextInputAction.DeleteBackward));

            keyboardStatus(editorProxy, 2);
            Assert.IsTrue(client.IsKeyboardVisible);
            keyboardStatus(editorProxy, 1);
            Assert.IsFalse(client.IsKeyboardVisible);

            // Re-showing after dismiss must call ShowKeyboard and mark visible again.
            client.ShowKeyboard();
            Assert.IsTrue(client.IsKeyboardVisible);
            CollectionAssert.Contains(ops.Log, "show");

            // If ShowKeyboard fails (stale/detached proxy), must detach and re-attach cleanly.
            ops.Log.Clear();
            ops.ShowKeyboardReturnsTrue = false;
            client.ShowKeyboard();
            Assert.IsTrue(client.IsAttached);
            Assert.IsTrue(client.IsKeyboardVisible);
            CollectionAssert.Contains(ops.Log, "detach");
            CollectionAssert.Contains(ops.Log, "attach:True");
        }

        Assert.AreEqual(6, OhosInputMethodClient.MapEnterKeyType(TextInputReturnKey.Done));
        Assert.AreEqual(3, OhosInputMethodClient.MapEnterKeyType(TextInputReturnKey.Search));

        client.Dispose();
        Assert.IsFalse(client.IsAttached);
        CollectionAssert.Contains(ops.Log, "detach");
        CollectionAssert.Contains(ops.Log, "destroy-editor:e001");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnUiThread() => 1;

    // The system calls without a synchronization context, so an await in the application would leave the UI thread.
    [TestMethod]
    public unsafe void InputMethodCallbacksRunInTheUiSynchronizationContext()
    {
        var previous = SynchronizationContext.Current;
        var ui = new SynchronizationContext();
        SynchronizationContext? text = null, delete = null;
        var input = new OhosSurfaceInput();
        using var client = new OhosInputMethodClient(input, ops: new FakeImeOps());
        HarmonyOSContext.ResetForTests();
        try
        {
            HarmonyOSContext.SetHostApi(new MxuiOhosHostApiV1
            {
                AbiVersion = HarmonyOSAbiConstants.AbiVersion, StructSize = (uint)sizeof(MxuiOhosHostApiV1), IsUiThread = &OnUiThread
            });
            HarmonyOSContext.SetUiSynchronizationContext(ui);
            using var binding = input.BindTextInput(e =>
            {
                if (e.Action == TextInputAction.DeleteBackward) delete = SynchronizationContext.Current;
                else text = SynchronizationContext.Current;
            }, _ => { });
            Assert.IsTrue(client.Attach(showKeyboard: true));
            SynchronizationContext.SetSynchronizationContext(null);

            delegate* unmanaged[Cdecl]<nint, nint, ulong, void> insert = &OhosInputMethodClient.OnInsertText;
            delegate* unmanaged[Cdecl]<nint, int, void> backspace = &OhosInputMethodClient.OnDeleteBackward;
            fixed (char* value = "a") insert(0xE001, (nint)value, 1);
            backspace(0xE001, 1);

            Assert.AreSame(ui, text);
            Assert.AreSame(ui, delete);
            Assert.IsNull(SynchronizationContext.Current);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            HarmonyOSContext.ResetForTests();
        }
    }

    [TestMethod]
    public unsafe void NativeSnapshotQueriesRespectUtf16SelectionPrivacyAndSessionLifetime()
    {
        var input = new OhosSurfaceInput();
        var ops = new FakeImeOps();
        var token = new object();
        input.SetEditingState(new TextEditingState("a😀选区🙂b", new(3, 2), 3, editorToken: token));
        using var client = new OhosInputMethodClient(input, () => 2, ops: ops) { SurfaceFrame = () => new Rect(7, 8, 320, 180) };
        nint proxy = ops.NextEditor;
        Assert.IsTrue(client.Attach());
        client.NotifyCursorUpdate(new Rect(1, 2, 0, 12));
        Assert.AreEqual((16d, 20d, 1d, 24d), ops.LastCursor!.Value);
        Assert.AreEqual(("a😀选区🙂b", 3, 5), ops.Selection);
        delegate* unmanaged[Cdecl]<nint, int> index = &OhosInputMethodClient.OnGetTextIndexAtCursor;
        delegate* unmanaged[Cdecl]<nint, int, nint, nint, void> left = &OhosInputMethodClient.OnGetLeftTextOfCursor;
        delegate* unmanaged[Cdecl]<nint, int, nint, nint, void> right = &OhosInputMethodClient.OnGetRightTextOfCursor;
        delegate* unmanaged[Cdecl]<nint, int, int, void> select = &OhosInputMethodClient.OnHandleSetSelection;
        char* buffer = stackalloc char[4];
        nuint length = 0;
        Assert.AreEqual(3, index(proxy));
        left(proxy, 2, (nint)buffer, (nint)(&length));
        Assert.AreEqual("😀", new string(buffer, 0, (int)length));
        right(proxy, int.MaxValue, (nint)buffer, (nint)(&length));
        Assert.AreEqual("🙂b", new string(buffer, 0, (int)length));
        right(proxy, 1, (nint)buffer, (nint)(&length));
        Assert.AreEqual((nuint)0, length);
        (int, int) selection = default;
        using var lease = input.BindSelection((a, b) => selection = (a, b));
        select(proxy, 5, 1);
        select(proxy, 2, 1);
        select(proxy, -1, 40);
        Assert.AreEqual((5, 1), selection);
        nint secret = ops.NextEditor;
        input.SetEditingState(new TextEditingState("secret", new(2, 0), 2, editorToken: token) { IsPassword = true });
        Assert.AreEqual(("••••••", 2, 2), ops.Selection);
        Assert.AreEqual(0, index(proxy));
        Assert.AreEqual(2, index(secret));
        left(secret, 2, (nint)buffer, (nint)(&length));
        Assert.AreEqual((nuint)0, length);
        right(secret, 2, (nint)buffer, (nint)(&length));
        Assert.AreEqual((nuint)0, length);
        input.SetEditingState(null);
        Assert.IsFalse(client.IsAttached);
        Assert.AreEqual(0, index(secret));
    }

    [TestMethod]
    public unsafe void NativePreviewReplacesMarkedTextWithoutChangingCommittedTextUntilFinish()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        var editor = new DrawingTextBox { Text = "ab旧词cd" };
        scene.Content = editor;
        scene.Measure(800, 600);
        scene.Arrange(new Rect(0, 0, 800, 600));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        editor.Focus();
        editor.Selection = new(0, 0);
        var input = new OhosSurfaceInput();
        void Refresh() => input.SetEditingState(editor.EditingState);
        using var text = input.BindTextInput(e => { editor.OnTextInput(e); Refresh(); },
            e => { editor.OnTextComposition(e); Refresh(); });
        using var select = input.BindSelection(editor.SelectText);
        using var region = input.BindCompositionRegion(editor.SetCompositionRegion);
        Refresh();
        var ops = new FakeImeOps();
        using var client = new OhosInputMethodClient(input, ops: ops);
        nint proxy = ops.NextEditor;
        Assert.IsTrue(client.Attach());
        delegate* unmanaged[Cdecl]<nint, nint, ulong, int, int, int> preview = &OhosInputMethodClient.OnSetPreviewText;
        delegate* unmanaged[Cdecl]<nint, void> finish = &OhosInputMethodClient.OnFinishTextPreview;
        fixed (char* value = "pin") Assert.AreEqual(0, preview(proxy, (nint)value, 3, 2, 4));
        Assert.AreEqual("ab旧词cd", editor.Text);
        Assert.AreEqual(("abpincd", 5, 5), ops.Selection);
        fixed (char* value = "an") Assert.AreEqual(0, preview(proxy, (nint)value, 2, 3, 5));
        Assert.AreEqual("abpancd", editor.EditingState!.Text);
        fixed (char* value = "错") Assert.AreNotEqual(0, preview(proxy, (nint)value, 1, 0, 2));
        fixed (char* value = "盘") Assert.AreEqual(0, preview(proxy, (nint)value, 1, -1, -1));
        finish(proxy);
        finish(proxy);
        Assert.AreEqual("ab盘cd", editor.Text);
        Assert.IsNull(editor.EditingState!.Composition);
        Assert.IsFalse(input.IsComposing);
        Assert.AreEqual(("ab盘cd", 3, 3), ops.Selection);
        scene.Content = null;
        editor.Dispose();
    }

    [TestMethod]
    public unsafe void ImeKeysUseNormalRoutingAndDelayedEditsCannotCrossEditorSessions()
    {
        _ = ApplicationBuilder.UseMxuiApp<TestApp>().UseHarmonyOS()
            .UseViewHandler(() => new TestViewHandlerProvider()).Build();
        var view = new TestView();
        var keys = new List<(Key, ModifierKeys)>();
        int released = 0;
        view.KeyDown += (_, e) => keys.Add((e.Key, e.Modifiers));
        view.KeyUp += (_, _) => released++;
        var input = new OhosSurfaceInput();
        using var binding = input.BindInput(view, new RecordingPointerTarget());
        var ops = new FakeImeOps();
        var queue = new Queue<Action>();
        using var client = new OhosInputMethodClient(input, dispatch: queue.Enqueue, ops: ops);
        input.SetEditingState(new TextEditingState("old", new(1, 0), 1, editorToken: new object()));
        nint proxy = ops.NextEditor;
        Assert.IsTrue(client.Attach());
        delegate* unmanaged[Cdecl]<nint, int, void> move = &OhosInputMethodClient.OnMoveCursor;
        delegate* unmanaged[Cdecl]<nint, int, void> action = &OhosInputMethodClient.OnHandleExtendAction;
        delegate* unmanaged[Cdecl]<nint, int, void> enter = &OhosInputMethodClient.OnSendEnterKey;
        for (int i = 1; i <= 4; i++) move(proxy, i);
        action(proxy, 0);
        action(proxy, 4);
        enter(proxy, 8);
        while (queue.TryDequeue(out var next)) next();
        CollectionAssert.AreEqual(new[] { Key.Up, Key.Down, Key.Left, Key.Right, Key.A, Key.C, Key.Enter },
            keys.Select(k => k.Item1).ToArray());
        Assert.AreEqual(ModifierKeys.Ctrl, keys[5].Item2);
        Assert.AreEqual(keys.Count, released);
        move(proxy, 4);
        ops.NextEditor = proxy; // Simulate native allocator reusing the old address.
        input.SetEditingState(new TextEditingState("new", new(0, 0), 0, editorToken: new object()));
        queue.Dequeue()();
        Assert.AreEqual(7, keys.Count);
        Assert.AreEqual(("new", 0, 0), ops.Selection);
    }

    [TestMethod]
    public unsafe void ContextReadsDoNotAllocatePerCall()
    {
        var input = new OhosSurfaceInput();
        var ops = new FakeImeOps();
        using var client = new OhosInputMethodClient(input, ops: ops);
        input.SetEditingState(new TextEditingState(new string('文', 4096), new(2048, 0), 2048));
        nint proxy = ops.NextEditor;
        Assert.IsTrue(client.Attach());
        delegate* unmanaged[Cdecl]<nint, int, nint, nint, void> left = &OhosInputMethodClient.OnGetLeftTextOfCursor;
        char* buffer = stackalloc char[64];
        nuint length = 0;
        for (int i = 0; i < 1000; i++) left(proxy, 64, (nint)buffer, (nint)(&length));
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) left(proxy, 64, (nint)buffer, (nint)(&length));
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        Console.WriteLine($"10,000 UTF-16 context reads: {elapsed.TotalMilliseconds:F3} ms, {bytes} bytes");
        Assert.AreEqual((nuint)64, length);
        Assert.AreEqual(0L, bytes);
    }

    private static TestView InputView()
    {
        _ = ApplicationBuilder.UseMxuiApp<TestApp>().UseHarmonyOS()
            .UseViewHandler(() => new TestViewHandlerProvider()).Build();
        return new TestView();
    }

    [TestMethod]
    public unsafe void NativeMultiTouchUsesChangedIdAndKeepsIndependentCapture()
    {
        Assert.AreEqual(56, sizeof(OhosRenderSurfaceHost.TouchPoint));
        Assert.AreEqual(624, sizeof(OhosRenderSurfaceHost.TouchEvent));
        Assert.AreEqual(32, sizeof(OhosRenderSurfaceHost.MouseEvent));
        using var host = new OhosRenderSurfaceHost();
        var target = new RecordingPointerTarget();
        using var lease = host.Input.BindInput(InputView(), target);
        host.OnSurfaceChanged(1280, 960, 2);
        var data = new OhosRenderSurfaceHost.TouchEvent { Id = 7, Count = 1, Time = 1234000000 };
        data.Points[0] = new() { Id = 7, X = 60, Y = 120, Pressed = 1, Force = 0 };
        host.DispatchTouch(0, in data);
        var stale = target.Events[0].Args.ReleaseNativeCapture!;
        Assert.AreEqual(30d, target.Events[0].Args.X);
        Assert.AreEqual(1234d, target.Events[0].Args.Timestamp);
        Assert.AreEqual(0d, target.Events[0].Args.Pressure);
        data.Count = 2;
        data.Id = 12;
        data.Points[1] = new() { Id = 12, X = 100, Y = 80, Pressed = 1 };
        host.DispatchTouch(0, in data);
        Assert.AreEqual(2, host.Input.CaptureCount);
        data.Type = OhosTouchEventType.Move;
        host.DispatchTouch(0, in data);
        CollectionAssert.AreEqual(new[] { 7, 12, 7, 12 }, target.Events.Select(x => x.Args.PointerId!.Value).ToArray());
        data.Type = OhosTouchEventType.Up;
        data.Count = 1;
        host.DispatchTouch(0, in data);
        Assert.AreEqual(12, target.Events[^1].Args.PointerId);
        Assert.AreEqual(1, host.Input.CaptureCount);
        stale();
        Assert.AreEqual(0, host.Input.CaptureCount);
        data.Type = OhosTouchEventType.Down;
        data.Id = 7;
        host.DispatchTouch(0, in data);
        stale();
        Assert.AreEqual(1, host.Input.CaptureCount);
        data.Type = OhosTouchEventType.Cancel;
        host.DispatchTouch(0, in data);
        Assert.AreEqual("Cancel", target.Events[^1].Kind);
        Assert.AreEqual(0, host.Input.CaptureCount);
    }

    [TestMethod]
    public void MouseButtonsWheelHoverAndPenMaintainDeviceSpecificData()
    {
        using var host = new OhosRenderSurfaceHost();
        var target = new RecordingPointerTarget();
        var input = host.Input;
        using var binding = input.BindInput(InputView(), target);
        host.OnSurfaceChanged(1280, 960, 2);
        var hover = new OhosRawPointerSample(OhosTouchEventType.Enter, OhosTouchToolType.Mouse, 0, 30, 20, 2,
            Button: MouseButton.None, Modifiers: ModifierKeys.Shift);
        input.DispatchRawPointer(hover);
        Assert.AreEqual("Enter", target.Events[^1].Kind);
        foreach (var (code, button) in new[] { (1, MouseButton.Left), (2, MouseButton.Right),
            (4, MouseButton.Middle), (8, MouseButton.X1), (16, MouseButton.X2) })
        {
            host.DispatchMouse(new() { Action = 1, Button = code }, ModifierKeys.Ctrl);
            host.DispatchMouse(new() { Action = 3, X = -40 }, ModifierKeys.Ctrl);
            Assert.AreEqual(-20d, target.Events[^1].Args.X);
            Assert.AreEqual(button, target.Events[^1].Args.Button);
            Assert.AreEqual(ModifierKeys.Ctrl, target.Events[^1].Args.Modifiers);
            Assert.IsNull(target.Events[^1].Args.Pressure);
            host.DispatchMouse(new() { Action = 2, Button = code }, ModifierKeys.None);
            Assert.AreEqual(0, input.CaptureCount);
        }
        input.DispatchRawPointer(hover with { EventType = OhosTouchEventType.Wheel, DeltaX = 2.5, DeltaY = -120 });
        var wheel = target.Events[^1].Args;
        Assert.AreEqual(PointerPhase.WheelChanged, wheel.Phase);
        Assert.AreEqual(2.5, wheel.DeltaX);
        Assert.AreEqual(-120d, wheel.DeltaY);
        Assert.AreEqual(ModifierKeys.Shift, wheel.Modifiers);
        input.DispatchRawPointer(hover with { EventType = OhosTouchEventType.Leave });
        Assert.AreEqual("Leave", target.Events[^1].Kind);
        input.DispatchRawPointer(new(OhosTouchEventType.Down, OhosTouchToolType.Rubber, 9, 16, 18, 2,
            .75f, -42, 36, MouseButton.None));
        var pen = target.Events[^1].Args;
        Assert.AreEqual(PointerDeviceType.Pen, pen.Device);
        Assert.AreEqual(.75, pen.Pressure);
        Assert.AreEqual(-42d, pen.TiltX);
        Assert.AreEqual(36d, pen.TiltY);
        host.DispatchMouse(new() { Action = 1, Button = 1 }, ModifierKeys.None);
        host.DispatchMouse(new() { Action = 4 }, ModifierKeys.None);
        Assert.AreEqual(1, input.CaptureCount);
        host.SetVisible(false);
        Assert.AreEqual(0, input.CaptureCount);
        Assert.AreEqual(9, target.Events[^1].Args.PointerId);
    }

    [TestMethod]
    public void HardwareKeyPairsPreserveSideRepeatHandledAndResetOnBlur()
    {
        var input = new OhosSurfaceInput();
        var view = InputView();
        var events = new List<KeyEventArgs>();
        view.KeyDown += (_, e) => { events.Add(e); e.Handled = e.Key == Key.C; };
        view.KeyUp += (_, e) => events.Add(e);
        using var binding = input.BindInput(view, new RecordingPointerTarget());
        input.SetInputEnabled(true, true);
        input.DispatchKey(2072, true);
        input.DispatchKey(2073, true);
        input.DispatchKey(2072, false);
        Assert.AreEqual(ModifierKeys.Ctrl, input.Modifiers);
        Assert.IsTrue(input.DispatchKey(2019, true));
        Assert.IsFalse(events[^1].IsRepeat);
        input.DispatchKey(2019, true);
        Assert.IsTrue(events[^1].IsRepeat);
        input.DispatchKey(2019, false);
        input.DispatchKey(2073, false);
        Assert.AreEqual(ModifierKeys.None, input.Modifiers);
        Assert.AreEqual(ModifierKeys.Ctrl | ModifierKeys.Alt, OhosKeyMap.FromNative(13));
        input.DispatchKey(2076, true);
        input.DispatchKey(2048, true);
        Assert.AreEqual(ModifierKeys.Cmd | ModifierKeys.Shift, input.Modifiers);
        input.NativeFocusChanged(false);
        Assert.AreEqual(ModifierKeys.None, input.Modifiers);
        input.DispatchKey(2048, true);
        Assert.IsFalse(events[^1].IsRepeat);
        Assert.IsFalse(input.DispatchKey(-1, true));
        Assert.AreEqual(Key.F12, OhosKeyMap.Translate(2101));
        Assert.AreEqual(Key.NumPad9, OhosKeyMap.Translate(2112));
        input.SetInputEnabled(false, true);
        Assert.IsFalse(input.DispatchKey(2019, true));
    }

    [TestMethod]
    public void PenMotionKeepsOneCaptureDuringContinuousDispatch()
    {
        var input = new OhosSurfaceInput();
        var target = new RecordingPointerTarget();
        using var lease = input.BindInput(InputView(), target);
        var sample = new OhosRawPointerSample(OhosTouchEventType.Down, OhosTouchToolType.Pen, 5, 16, 20, 2, .4f);
        input.DispatchRawPointer(sample);
        sample = sample with { EventType = OhosTouchEventType.Move };
        for (int i = 0; i < 1000; i++) { input.DispatchRawPointer(sample); target.Events.Clear(); }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        {
            input.DispatchRawPointer(sample with { XPx = i % 1280, YPx = i % 960 });
            target.Events.Clear();
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        Console.WriteLine($"10,000 pen moves: {elapsed.TotalMilliseconds:F3} ms, {bytes} bytes");
        Assert.AreEqual(1, input.CaptureCount);
        input.ReleasePointer();
        Assert.AreEqual("Cancel", target.Events.Single().Kind);
        Assert.AreEqual(0, input.CaptureCount);
    }

    [TestMethod]
    public void HardwareTextUsesLayoutUnicodeAndRespectsHandledShortcutsAndComposition()
    {
        var input = new OhosSurfaceInput();
        var view = InputView();
        var text = new List<string>();
        using var binding = input.BindInput(view, new RecordingPointerTarget());
        using var editor = input.BindTextInput(e => { text.Add(e.Text); e.Handled = true; }, _ => { });
        input.SetInputEnabled(true, true);
        input.SetEditingState(new TextEditingState("", new(0, 0), 0, editorToken: view));
        view.KeyDown += (_, e) => e.Handled = e.Key == Key.B;
        Assert.IsTrue(input.DispatchKey(2017, true, null, 'é'));
        input.DispatchKey(2017, false, null, 'é');
        input.DispatchKey(2018, true, null, 'b');
        input.DispatchKey(2019, true, ModifierKeys.Ctrl, 'c');
        input.DispatchKey(2020, true, null, 0xd800);
        input.DispatchKey(2021, true, null, 0x1f600);
        input.ImeSetPreviewText("ni");
        input.DispatchKey(2022, true, null, 'f');
        CollectionAssert.AreEqual(new[] { "é", "😀" }, text);
    }

    [TestMethod]
    public void HeldShiftExtendsDrawingEditorSelectionUntilReleased()
    {
        var view = InputView();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var editor = new DrawingTextBox { Text = "abc" };
        scene.Content = editor;
        scene.Measure(800, 600);
        scene.Arrange(new Rect(0, 0, 800, 600));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        editor.Focus();
        editor.Selection = new(3, 0);
        view.KeyDown += (_, e) => scene.OnKeyDown(e);
        view.KeyUp += (_, e) => scene.OnKeyUp(e);
        var input = new OhosSurfaceInput();
        using var binding = input.BindInput(view, scene);
        input.SetInputEnabled(true, true);
        input.DispatchKey(2047, true);
        input.DispatchKey(2072, true);
        Assert.IsTrue(input.DispatchKey(2081, true)); // Ctrl+Shift+Home
        Assert.AreEqual(new TextSelection(0, 3), editor.Selection);
        input.DispatchKey(2081, false);
        input.DispatchKey(2047, false);
        Assert.IsTrue(input.DispatchKey(2082, true)); // Ctrl+End
        Assert.AreEqual(new TextSelection(3, 0), editor.Selection);
        scene.Content = null;
    }

    [TestMethod]
    public void ContactsAndKeysTellWhereTheUserActed()
    {
        var input = new OhosSurfaceInput();
        var points = new List<Point?>();
        input.UserInput = points.Add;
        using var binding = input.BindInput(InputView(), new RecordingPointerTarget());
        input.SetInputEnabled(true, focusable: true);

        input.DispatchRawPointer(new(OhosTouchEventType.Down, OhosTouchToolType.Finger, 1, 30, 40, 2));
        input.DispatchRawPointer(new(OhosTouchEventType.Move, OhosTouchToolType.Finger, 1, 50, 60, 2));
        input.DispatchRawPointer(new(OhosTouchEventType.Up, OhosTouchToolType.Finger, 1, 34, 44, 2));
        CollectionAssert.AreEqual(new Point?[] { new(15, 20), new(17, 22) }, points);

        points.Clear();
        const int KeyA = 2017;
        input.DispatchKey(KeyA, down: true);
        input.DispatchKey(KeyA, down: false);
        input.SetCaretBounds(new Rect(8, 10, 1, 16));
        input.DispatchKey(KeyA, down: true);
        CollectionAssert.AreEqual(new Point?[] { null, new(8, 26) }, points);
    }

    [TestMethod]
    public void RequestFocusAndNativeFocusChangedRaiseGotAndLostFocusWithoutDuplicates()
    {
        var input = new OhosSurfaceInput();
        var view = InputView();
        int gotFocus = 0;
        int lostFocus = 0;
        view.GotFocus += (_, _) => gotFocus++;
        view.LostFocus += (_, _) => lostFocus++;

        using var binding = input.BindInput(view, new RecordingPointerTarget());
        input.SetInputEnabled(true, focusable: true);

        Assert.IsTrue(input.RequestFocus());
        Assert.AreEqual(1, gotFocus);
        Assert.AreEqual(0, lostFocus);

        // Repeat RequestFocus and native echo must not double-fire GotFocus.
        Assert.IsTrue(input.RequestFocus());
        input.NativeFocusChanged(true);
        Assert.AreEqual(1, gotFocus);
        Assert.AreEqual(0, lostFocus);

        input.NativeFocusChanged(false);
        Assert.AreEqual(1, gotFocus);
        Assert.AreEqual(1, lostFocus);

        // Repeat focus-loss echo must not double-fire LostFocus.
        input.NativeFocusChanged(false);
        Assert.AreEqual(1, lostFocus);

        // Re-acquiring focus via native callback raises GotFocus again.
        input.NativeFocusChanged(true);
        Assert.AreEqual(2, gotFocus);
        Assert.IsTrue(input.HasFocus);

        // If a sibling view stole Core focus before XComponent EvFocus arrived, NativeFocusChanged(true)
        // must reconcile Core focus even while HasFocus is already true.
        view.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(view.IsFocused);
        Assert.IsTrue(input.HasFocus);
        input.NativeFocusChanged(true);
        Assert.IsTrue(view.IsFocused);
        Assert.AreEqual(3, gotFocus);

        // The window can report its loss first and reset the input. The scene must still hear about it, once.
        int lost = lostFocus;
        input.ResetInput();
        Assert.IsFalse(input.HasFocus);
        input.NativeFocusChanged(false);
        input.NativeFocusChanged(false);
        Assert.IsFalse(view.IsFocused);
        Assert.AreEqual(lost + 1, lostFocus);
    }
}
