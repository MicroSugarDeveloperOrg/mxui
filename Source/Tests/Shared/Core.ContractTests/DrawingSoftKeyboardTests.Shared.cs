using System.Collections.ObjectModel;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;


public sealed partial class DrawingSoftKeyboardTests
{
    private IMxuiApplication? _previousApplication;
    private UiDispatcher _dispatcher = null!;
    [TestInitialize]
    public void Initialize()
    {
        _previousApplication = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        TestAppContext.EnsureInitialized().AttachDispatcherProvider(_dispatcher = new());
    }
    [TestCleanup]
    public void Cleanup() { _dispatcher.Dispose(); MxuiApplication.SharedApplication = _previousApplication!; }
    private sealed class UiDispatcher : MxuiDispatcherBase, IDisposable
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();
        private readonly object _gate = new(); private bool _closed;
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        protected override void Post(Action action) { lock (_gate) if (!_closed) _queue.Enqueue(action); }
        internal void Drain() { Assert.IsFalse(IsInvokeRequired); while (_queue.TryDequeue(out var work)) work(); }
        public void Dispose() { lock (_gate) { _closed = true; _queue.Clear(); } }
    }
    private sealed class Method : ISoftKeyboardInputMethod
    {
        public Task<SoftKeyboardCandidatePage> GetCandidatesAsync(string text, int page, int count, CancellationToken token)
            => Task.FromResult(new SoftKeyboardCandidatePage(Enumerable.Range(page * count, count).Select(i => new SoftKeyboardCandidate("候选" + i, text.Length)), page < 2));
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingTextBox Editor = new() { Text = "before old after", Height = 44, UseSystemSoftKeyboard = false };
        internal readonly DrawingTextBox Second = new() { Height = 44, UseSystemSoftKeyboard = false };
        internal readonly DrawingSoftKeyboard Keyboard;
        internal Fixture()
        {
            TestAppContext.EnsureInitialized(); Keyboard = new() { Target = Editor, InputMethod = new Method(), Mode = SoftKeyboardMode.Pinyin,
                Template = new DrawingControlTemplate(_ => new DrawingSoftKeyboardPresenter(), context => context.RegisterName("PART_KeyboardPresenter", context.Root)) };
            var form = new DrawingStack { Spacing = 8 }; form.Children.Add(Editor); form.Children.Add(Second); form.Children.Add(Keyboard); Scene.Content = form;
            Scene.OnLoaded(); Scene.Measure(1000, 700); Scene.Arrange(new Rect(0, 0, 1000, 700)); Scene.UpdateLayout(); Scene.OnGotFocus(EventArgs.Empty); Editor.Focus();
            Editor.Selection = new TextSelection(7, 3);
        }
        public void Dispose() { Scene.Dispose(); }
    }
    private static void Type(DrawingSoftKeyboard keyboard, string text)
    { foreach (var c in text) keyboard.PressKeyCommand.Execute(new SoftKeyboardKey(c.ToString())); }
    private static void Press(DrawingSoftKeyboard keyboard, SoftKeyboardKeyKind kind)
        => keyboard.PressKeyCommand.Execute(new SoftKeyboardKey(kind.ToString(), kind: kind));
    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement element)
    {
        yield return element;
        if (element is IDrawingContainer container) foreach (var child in container.Children)
            foreach (var node in Descendants(child)) yield return node;
    }
}
