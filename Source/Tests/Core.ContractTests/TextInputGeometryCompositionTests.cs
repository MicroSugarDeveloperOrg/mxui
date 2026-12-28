using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class TextInputGeometryCompositionTests
{
    private sealed class Editor : DrawingButton, ITextCaretSource, ITextEditingStateSource, ITextInputActionTarget
    {
        public Rect? CaretBounds => new Rect(12, 800, 1, 18);
        public TextEditingState? EditingState { get; set; }
        public int ActionCalls;
        public bool PerformTextInputAction(TextInputReturnKey action) { ActionCalls++; return true; }
        public Editor() => EditingState = new("a拼b", new TextSelection(1, 1), 2, new TextSelection(1, 1), this, true);
    }
    private sealed class Token(Action release) : IDisposable
    {
        private Action? _release = release;
        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
    private sealed class Renderer : IRenderSurfaceRenderer
    {
        public void Attach(IRenderSurface surface) { }
        public void Resize(RenderSurfaceInfo info) { }
        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }
    private sealed class Host : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceInputFeature,
        IRenderSurfaceTextInputFeature, IRenderSurfaceTextEditingFeature, IRenderSurfaceTextInputKeyboardFeature, IRenderSurfaceInitialFocusFeature, IRenderSurfaceTextInputContentFeature
    {
        public TextInputContentType ContentType; public int ContentWrites;
        public void SetTextInputContentType(TextInputContentType contentType) { ContentWrites++; ContentType = contentType; }
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new object(), 0, () => { });
        public bool IsVisible => true;
        public bool IsAvailable => true;
        public double Scale = 1.5;
        public Point Origin;
        public Rect? Caret, NativeCaret;
        public int CaretWrites, EditingWrites, TextUnbinds;
        public TextEditingState? Editing;
        public Action? OptionsChanging;
        public Func<bool>? Action;
        public int KeyboardWrites, ActionUnbinds;
        public TextInputReturnKey ReturnKey;
        public bool AutomaticKeyboard;
        public IDisposable BindTextInputAction(Func<bool> action) { Action = action; return new Token(() => { Action = null; ActionUnbinds++; }); }
        public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
        { KeyboardWrites++; ReturnKey = key; AutomaticKeyboard = automatic; OptionsChanging?.Invoke(); }
        public RenderSurfaceInfo Info => new(new Size(1000, 700), (int)(1000 * Scale), (int)(700 * Scale), Scale, 1);
        public event EventHandler? StateChanged;
        public event EventHandler? Frame { add { } remove { } }
        public void Change() => StateChanged?.Invoke(this, EventArgs.Empty);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDisposable BindInput(IView view, IPointerTarget target) => new Token(() => { });
        public readonly List<string> InputOperations = new();
        public void SuppressInitialFocus() => InputOperations.Add("suppress");
        public void SetInputEnabled(bool enabled, bool focusable) => InputOperations.Add("input");
        public bool RequestFocus() { InputOperations.Add("focus"); return true; }
        public void ReleasePointer() { }
        public IDisposable BindTextInput(Action<TextInputEventArgs> committed, Action<TextCompositionEventArgs> composing)
            => new Token(() => { TextUnbinds++; });
        public IDisposable BindSelection(Action<int, int> select) => new Token(() => { });
        public IDisposable BindCompositionRegion(Func<int, int, bool> mark) => new Token(() => { });
        public void SetEditingState(TextEditingState? state) { Editing = state; EditingWrites++; }
        public void SetCaretBounds(Rect? bounds)
        {
            Caret = bounds; CaretWrites++;
            NativeCaret = bounds is { } r ? new Rect(Origin.X + r.X * Scale, Origin.Y + r.Y * Scale, r.Width * Scale, r.Height * Scale) : null;
        }
        public void SetFrame(Rect rect) { }
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void Dispose() { }
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly Host Host = new();
        internal readonly DrawingScene Scene = new(null);
        internal readonly Editor Editor = new() { Height = 1200, Width = 600, HorizontalAlignment = HorizontalAlignment.Left, RenderTransformOrigin = new RelativePoint(0, 0) };
        internal readonly DrawingScrollViewer Scroll;
        internal readonly DrawingContentView View;
        internal readonly DrawingContentViewHandler Handler;
        internal Fixture(bool suppressInitialFocus = false)
        {
            TestAppContext.EnsureInitialized(); Scroll = new() { Content = Editor }; Scene.Content = Scroll;
            View = new(Scene, _ => new Renderer(), suppressInitialFocus); View.Arrange(new Rect(0, 0, 1000, 700));
            Handler = new(Host); Handler.SetVirtualView(View);
            Scene.Measure(1000, 700); Scene.Arrange(new Rect(0, 0, 1000, 700)); Scene.UpdateLayout();
            Scene.OnGotFocus(EventArgs.Empty); Editor.Focus();
        }
        public void Dispose() { Handler.DisconnectHandler(); View.Dispose(); Scene.Dispose(); }
    }
    [TestMethod]
    public void PopupSurfaceSuppressesStartupFocusBeforeEnablingInputButKeepsExplicitFocus()
    {
        using var popup = new Fixture(suppressInitialFocus: true);
        CollectionAssert.AreEqual(new[] { "suppress", "input" }, popup.Host.InputOperations.Take(2).ToArray());
        popup.Handler.Invoke(nameof(IView.Focus));
        Assert.AreEqual("focus", popup.Host.InputOperations.Last());
        using var ordinary = new Fixture();
        Assert.IsFalse(ordinary.Host.InputOperations.Contains("suppress"));
    }
    [TestMethod]
    public void ContentTypeReachesTheSurfaceWithTheEditingState()
    {
        using var f = new Fixture();
        f.Editor.EditingState = new("123", new TextSelection(3, 0), 3, editorToken: f.Editor) { ContentType = TextInputContentType.Pin };
        f.Editor.InvalidateVisual();
        Assert.AreEqual(TextInputContentType.Pin, f.Host.ContentType, "Standard TextInputContentType is published to the surface.");
        var writes = f.Host.ContentWrites;
        f.Editor.EditingState = new("123", new TextSelection(3, 0), 3, editorToken: f.Editor) { ContentType = TextInputContentType.Email };
        f.Editor.InvalidateVisual();
        Assert.AreEqual(TextInputContentType.Email, f.Host.ContentType, "A content-type-only change is a new editing state.");
        Assert.AreEqual(writes + 1, f.Host.ContentWrites);
    }
    [TestMethod]
    public void KeyboardOptionsSurviveNativeReentryAndActionsKeepCompositionAndLifetimeGuards()
    {
        using var f = new Fixture();
        Assert.IsFalse(f.Host.Action!()); Assert.AreEqual(0, f.Editor.ActionCalls);
        var writes = f.Host.KeyboardWrites;
        var edits = f.Host.EditingWrites;
        f.Host.OptionsChanging = () => f.Editor.InvalidateVisual();
        f.Editor.EditingState = new("text", new TextSelection(4, 0), 4, editorToken: f.Editor)
            { ReturnKey = TextInputReturnKey.Search, UseSystemSoftKeyboard = false };
        f.Editor.InvalidateVisual();
        Assert.AreEqual(writes + 1, f.Host.KeyboardWrites); Assert.AreEqual(edits + 1, f.Host.EditingWrites);
        Assert.AreEqual(TextInputReturnKey.Search, f.Host.ReturnKey); Assert.IsFalse(f.Host.AutomaticKeyboard);
        Assert.IsTrue(f.Host.Action!()); Assert.AreEqual(1, f.Editor.ActionCalls);
        f.Handler.DisconnectHandler(); Assert.IsNull(f.Host.Action); Assert.AreEqual(1, f.Host.ActionUnbinds);
    }
    [TestMethod]
    public void HostOriginChangeReprojectsAnUnchangedLocalCaretWithoutRepublishingComposition()
    {
        using var f = new Fixture(); var caret = f.Host.Caret; var state = f.Host.Editing; var edits = f.Host.EditingWrites; var writes = f.Host.CaretWrites;
        Assert.IsNotNull(caret); Assert.IsNotNull(state?.Composition);
        f.Host.Origin = new Point(40, 80); f.Scene.NativeContentOrigin = new Point(40, 80);
        Assert.AreEqual(writes + 1, f.Host.CaretWrites); Assert.AreEqual(caret, f.Host.Caret);
        Assert.AreEqual(40 + caret.Value.X * 1.5, f.Host.NativeCaret!.Value.X);
        Assert.AreEqual(edits, f.Host.EditingWrites); Assert.AreSame(state, f.Host.Editing); Assert.AreSame(f.Editor, f.Scene.FocusedElement); Assert.AreEqual(0, f.Host.TextUnbinds);
        f.Scene.NativeContentOrigin = new Point(40, 80); Assert.AreEqual(writes + 1, f.Host.CaretWrites);
    }
    [TestMethod]
    public void ScrollingAndScalingProjectTheLocalCaretAndPreserveTheMarkedSelection()
    {
        using var f = new Fixture(); var state = f.Host.Editing;
        f.Scroll.ScrollTo(0, 400); f.Scene.UpdateLayout();
        Assert.AreEqual(f.Scene.CaretBounds, f.Host.Caret); Assert.AreEqual(400d, f.Host.Caret!.Value.Y);
        f.Editor.RenderTransform = DrawingTransform.Scaling(1.5, 2);
        Assert.AreEqual(f.Scene.CaretBounds, f.Host.Caret); Assert.AreEqual(36d, f.Host.Caret!.Value.Height);
        Assert.AreEqual(18d, f.Host.Caret.Value.X); Assert.AreSame(state, f.Host.Editing); Assert.AreEqual(new TextSelection(1, 1), f.Host.Editing!.Composition);
        Assert.AreEqual(0, f.Host.TextUnbinds);
    }
    [TestMethod]
    public void SurfaceDensityChangeReissuesTheAnchorAndDisconnectRemovesGeometryObservation()
    {
        using var f = new Fixture(); var state = f.Host.Editing; var caret = f.Host.Caret; var writes = f.Host.CaretWrites;
        f.Host.Scale = 2; f.Host.Change(); Assert.IsTrue(f.Host.CaretWrites > writes);
        Assert.AreEqual(caret, f.Host.Caret); Assert.AreEqual(caret!.Value.Height * 2, f.Host.NativeCaret!.Value.Height); Assert.AreSame(state, f.Host.Editing);
        f.Handler.DisconnectHandler(); writes = f.Host.CaretWrites;
        f.Scene.NativeContentOrigin = new Point(20, 30); f.Host.Change(); Assert.AreEqual(writes, f.Host.CaretWrites);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedNativeMovesDoNotChangeEditingStateOrRequireRendering()
    {
        using var f = new Fixture(); var edits = f.Host.EditingWrites; var writes = f.Host.CaretWrites;
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++) { f.Host.Origin = new Point(i, i); f.Scene.NativeContentOrigin = new Point(i, i); }
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.AreEqual(writes + 1000, f.Host.CaretWrites); Assert.AreEqual(edits, f.Host.EditingWrites); Assert.AreEqual(0, f.Host.TextUnbinds);
        Console.WriteLine($"IME 1000 host moves, 1000x700 scene, no drawing: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
