using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed partial class HarmonyOSSoftKeyboardTests
{
    private sealed class App : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class Handlers : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }

    /// <summary>A drawn editor publishes its caret when it paints.</summary>
    private sealed class PaintContext : ITextLayoutContext
    {
        public TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) { }
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new TextLayoutMetrics(new Size(request.Text.Length * 8, 16), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
    }

    private sealed class Surface : IDisposable { public void Dispose() { } }

    private static DrawingControlTemplate Template() => new(_ => new DrawingTextBoxPresenter(),
        context => context.RegisterName("PART_TextPresenter", context.Root));

    private readonly HarmonyOSInputContractTests.FakeImeOps _ime = new();
    private OhosRenderSurfaceHost _host = null!;

    [TestInitialize]
    public void Start()
    {
        _host = new OhosRenderSurfaceHost(0, _ => new Surface(), _ => { }, () => { }, imeOps: _ime);
        var handlers = new Handlers();
        handlers.RegisterDrawingContentViews(() => _host);
        _ = ApplicationBuilder.UseMxuiApp<App>().UseHarmonyOS().UseViewHandler(() => handlers).Build();
        _host.OnSurfaceCreated(42, 800, 600, 1);
    }

    [TestCleanup]
    public void Stop() => _host.Dispose();

    private int Count(string entry) => _ime.Log.Count(x => x == entry);
    private static readonly Rect Caret = new(10, 20, 1, 10);

    [TestMethod]
    public void HideKeepsTheSessionAndOutlastsCaretUpdatesFocusRequestsAndANewSurface()
    {
        var input = _host.Input;
        Assert.AreEqual(SoftKeyboardCapabilities.Show | SoftKeyboardCapabilities.HideKeepingFocus, input.SoftKeyboardCapabilities);
        Assert.AreEqual(SoftKeyboardResult.NoFocusedEditor, input.SetSoftKeyboardVisible(false));
        input.SetInputEnabled(true, true);
        input.SetCaretBounds(Caret);
        Assert.IsTrue(_host.InputMethod.IsKeyboardVisible);

        Assert.AreEqual(SoftKeyboardResult.Submitted, input.SetSoftKeyboardVisible(false));
        Assert.AreEqual(1, Count("hide"));
        Assert.IsTrue(_host.InputMethod.IsAttached);
        input.SetCaretBounds(new Rect(12, 20, 1, 10));
        Assert.IsTrue(input.RequestFocus());
        Assert.AreEqual(0, Count("show"));

        // The session ends with the surface. The next one must not bring the keyboard back.
        input.SetCaretBounds(null);
        input.SetCaretBounds(Caret);
        Assert.AreEqual(1, Count("attach:False"));
        Assert.IsFalse(_host.InputMethod.IsKeyboardVisible);

        Assert.AreEqual(SoftKeyboardResult.Submitted, input.SetSoftKeyboardVisible(true));
        Assert.IsTrue(_host.InputMethod.IsKeyboardVisible);
        Assert.AreEqual(1, Count("show"));

        input.SetSoftKeyboardVisible(false);
        input.ResetSoftKeyboardPolicy();
        Assert.IsTrue(input.RequestFocus());
        Assert.IsTrue(_host.InputMethod.IsKeyboardVisible);
        _host.Dispose();
        Assert.AreEqual(SoftKeyboardCapabilities.None, input.SoftKeyboardCapabilities);
        Assert.AreEqual(SoftKeyboardResult.Unsupported, input.SetSoftKeyboardVisible(true));
    }

    [TestMethod]
    public void EditorWithoutTheSystemKeyboardIsNeverAttachedAndLeavesNoHidePolicyBehind()
    {
        var input = _host.Input;
        input.SetTextInputKeyboardOptions(TextInputReturnKey.Default, false);
        input.SetCaretBounds(Caret);
        Assert.AreEqual(SoftKeyboardResult.Submitted, input.SetSoftKeyboardVisible(false));
        Assert.AreEqual(SoftKeyboardResult.Rejected, input.SetSoftKeyboardVisible(true));
        Assert.IsFalse(_host.InputMethod.IsAttached);
        input.SetTextInputKeyboardOptions(TextInputReturnKey.Default, true);
        input.SetCaretBounds(new Rect(12, 20, 1, 10));
        Assert.AreEqual(1, Count("attach:True"));
    }

    [TestMethod]
    public void DoneHidesTheKeyboardOfADrawnEditorUntilItIsTappedOrAnotherEditorIsFocused()
    {
        using var window = new Window();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var first = new DrawingTextBox { Text = "a", Height = 40, ReturnKey = TextInputReturnKey.Done, Template = Template() };
        using var second = new DrawingTextBox { Text = "b", Height = 40, Template = Template() };
        var stack = new DrawingStack();
        stack.Children.Add(first);
        stack.Children.Add(second);
        scene.Content = stack;
        using var view = new DrawingContentView(scene);
        window.Content = view;
        Assert.IsNotNull(view.Handler);
        view.Measure(800, 600);
        view.Arrange(new Rect(0, 0, 800, 600));
        view.OnLoaded();
        void Paint(DrawingTextBox editor)
        {
            scene.UpdateLayout();
            editor.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new PaintContext());
            scene.UpdateLayout();
        }
        view.Focus();
        first.Focus();
        Paint(first);
        Assert.IsTrue(_host.InputMethod.IsKeyboardVisible, string.Join(",", _ime.Log));
        var keyboard = SoftKeyboard.For(window);
        Assert.AreNotEqual(SoftKeyboardCapabilities.None, keyboard.Capabilities);

        Assert.IsTrue(_host.Input.InvokeReturnKeyAction());
        Assert.IsFalse(_host.InputMethod.IsKeyboardVisible);
        Assert.IsTrue(_host.InputMethod.IsAttached);
        Assert.IsTrue(first.IsFocused);

        void Tap(double y)
        {
            _host.Input.DispatchRawPointer(new(OhosTouchEventType.Down, OhosTouchToolType.Finger, 0, 20, y, 1));
            _host.Input.DispatchRawPointer(new(OhosTouchEventType.Up, OhosTouchToolType.Finger, 0, 20, y, 1));
            Paint(first);
        }
        Tap(20);
        Assert.IsTrue(_host.InputMethod.IsKeyboardVisible);

        Assert.AreEqual(SoftKeyboardResult.Submitted, keyboard.Hide());
        Assert.IsFalse(_host.InputMethod.IsKeyboardVisible);
        second.Focus();
        Paint(second);
        Assert.IsTrue(_host.InputMethod.IsKeyboardVisible);
        Assert.IsFalse(_host.Input.SoftKeyboardHidden);
        view.OnLostFocus(EventArgs.Empty);
    }
}
