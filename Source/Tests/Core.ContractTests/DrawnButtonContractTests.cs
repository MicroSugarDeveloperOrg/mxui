﻿﻿using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public partial class DrawingButtonContractTests
{
    [TestMethod]
    public void ProviderRegistersOnlyHostAndBindsDuringConstruction()
    {
        using var fixture = new Fixture();
        using var native = new Button();
        Assert.IsFalse(native.Handler is DrawingContentViewHandler);
        Assert.IsInstanceOfType<DrawingContentViewHandler>(fixture.Adapter.Handler);
        Assert.AreEqual(1, fixture.Host.BindCount);
        Assert.IsTrue(fixture.Host.Enabled);
        Assert.IsTrue(fixture.Host.Focusable);
        fixture.Adapter.Handler!.SetVirtualView(fixture.Adapter);
        Assert.AreEqual(1, fixture.Host.BindCount);
    }

    [TestMethod]
    public void PointerClickExecutesCommandOnceAndRejectsUnknownCoordinates()
    {
        using var fixture = new Fixture();
        var button = fixture.Button;
        var command = new Command();
        button.Command = command;
        var clicks = 0;
        button.Click += (_, _) => clicks++;
        Press(button); Release(button); Release(button);
        Assert.AreEqual(1, clicks); Assert.AreEqual(1, command.Count);
        Press(button);
        button.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { Button = MouseButton.Left });
        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void DisableAndCanExecuteChangeCancelPendingActivation()
    {
        using var fixture = new Fixture();
        var button = fixture.Button;
        var command = new Command(); button.Command = command;
        Press(button); button.IsEnabled = false; button.IsEnabled = true; Release(button);
        Assert.AreEqual(0, command.Count);
        Press(button); command.SetEnabled(false);
        Assert.IsFalse(button.IsEnabledEffective); // Scene stays enabled for sibling controls.
        command.SetEnabled(true); Release(button);
        Assert.AreEqual(0, command.Count);
        Press(button); Release(button); Assert.AreEqual(1, command.Count);
    }

    [TestMethod]
    public void KeyboardFocusRepeatAndCancellationRespectButtonSemantics()
    {
        using var fixture = new Fixture();
        var button = fixture.Button;
        var clicks = 0; button.Click += (_, e) => { Assert.IsTrue(e.IsKeyboardOriginated); clicks++; };
        button.OnGotFocus(EventArgs.Empty);
        button.OnKeyDown(new(Key.Space)); button.OnKeyDown(new(Key.Space, isRepeat: true));
        button.OnKeyUp(new(Key.Space)); button.OnKeyUp(new(Key.Space));
        Assert.AreEqual(1, clicks);
        button.OnKeyDown(new(Key.Return)); button.OnKeyDown(new(Key.Return, isRepeat: true));
        button.OnKeyUp(new(Key.Return)); Assert.AreEqual(2, clicks);
        button.OnKeyDown(new(Key.Space)); button.OnLostFocus(EventArgs.Empty);
        button.OnGotFocus(EventArgs.Empty); button.OnKeyUp(new(Key.Space)); Assert.AreEqual(2, clicks);
    }

    [TestMethod]
    public void DisconnectReleasesLeaseHostAndPendingPressOnce()
    {
        using var fixture = new Fixture();
        Press(fixture.Button);
        fixture.Scene.Dispose(); fixture.Scene.Dispose();
        Assert.AreEqual(1, fixture.Host.LeaseDisposals);
        Assert.AreEqual(1, fixture.Host.Disposals);
        Assert.IsFalse(fixture.Button.Interaction.Pressed);
        Assert.IsNull(fixture.Adapter.Handler);
    }

    [TestMethod]
    public void DrawingButtonNeedsNoApplicationControlsAssemblyOrNativeViewContract()
    {
        var previous = MxuiApplication.SharedApplication;
        try
        {
            MxuiApplication.SharedApplication = null!;
            using IDrawingButton button = new DrawingButton { Content = "Standalone" };
            button.Arrange(new Rect(0, 0, 120, 36));
            Assert.IsFalse(typeof(IVirtualView).IsAssignableFrom(button.GetType()));
            Assert.IsFalse(typeof(IButton).IsAssignableFrom(button.GetType()));
            Assert.IsFalse(typeof(IViewHandler).IsAssignableFrom(typeof(IDrawingButton)));
            Assert.IsNull(button.GetType().GetProperty("Handler"));
            Assert.IsFalse(typeof(DrawingButton).Assembly.GetReferencedAssemblies().Any(a => a.Name == "Mxui.Controls"));
            Assert.IsFalse(typeof(DrawingButton).Assembly.GetTypes().Any(t => typeof(IViewHandler).IsAssignableFrom(t)));
            // Sole sanctioned bridge: DrawingNativeViewHost implements IVirtualView explicitly
            // so hosted native content keeps layout bubbling and its native parent chain. It never has a handler.
            CollectionAssert.AreEqual(new[] { typeof(DrawingNativeViewHost) },
                typeof(DrawingButton).Assembly.GetTypes().Where(t => typeof(IVirtualView).IsAssignableFrom(t)).ToArray());
            using (var host = new DrawingNativeViewHost()) Assert.IsNull(((IVirtualView)host).Handler);
            var clicks = 0; button.Click += (_, _) => clicks++;
            button.OnPointerPressed(Pointer(PointerPhase.Pressed));
            button.OnPointerReleased(Pointer(PointerPhase.Released));
            Assert.AreEqual(1, clicks);
        }
        finally { MxuiApplication.SharedApplication = previous; }
    }

    [TestMethod]
    public void HostBorrowsButtonAndRoutesKeyboardWithoutGivingItAHandler()
    {
        using var fixture = new Fixture();
        var clicks = 0; fixture.Button.Click += (_, _) => clicks++;
        fixture.Adapter.OnGotFocus(EventArgs.Empty);
        fixture.Adapter.OnKeyDown(new(Key.Space));
        fixture.Adapter.OnKeyUp(new(Key.Space));
        Assert.AreEqual(1, clicks);
        fixture.Adapter.Dispose();
        Assert.IsFalse(fixture.Button.IsDisposed);
        Assert.IsFalse(fixture.Button.IsFocused);
        Press(fixture.Button); Release(fixture.Button);
        Assert.AreEqual(2, clicks);
    }

    [TestMethod]
    public void StandaloneDisableCancelsPressAndDisposeUnsubscribesCommand()
    {
        using var button = new DrawingButton();
        button.Arrange(new Rect(0, 0, 120, 36));
        var command = new Command(); button.Command = command;
        Assert.AreEqual(1, command.Subscribers);
        Press(button); command.SetEnabled(false); command.SetEnabled(true); Release(button);
        Assert.AreEqual(0, command.Count);
        button.Dispose(); Assert.AreEqual(0, command.Subscribers);
        Press(button); Release(button); button.OnClick(); Assert.AreEqual(0, command.Count);
    }

    private static void Press(DrawingButton button) => button.OnPointerPressed(Pointer(PointerPhase.Pressed));
    private static void Release(DrawingButton button) => button.OnPointerReleased(Pointer(PointerPhase.Released));
    private static PointerEventArgs Pointer(PointerPhase phase) => new(phase, PointerDeviceType.Mouse)
    { X = 10, Y = 10, PointerId = 0, Button = MouseButton.Left };

    private sealed class Fixture : IDisposable
    {
        private readonly IDisposable _provider;
        public Host Host { get; } = new();
        public DrawingButton Button { get; }
        public DrawingScene Scene { get; }
        public DrawingContentView Adapter { get; }
        public Fixture(bool provideDefaultRenderer = false,
            Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? rendererDecorator = null)
        {
            Host.ProvideDefaultRenderer = provideDefaultRenderer;
            // 换上"只认识 DrawingContentView"的容器替身：旧容器被自动挂在它后面兜底，
            // 所以 DrawingButton / DrawingScene 照旧解析得出 Host（见 TestAppContext.OverrideProvider）。
            //
            // ⚠️ 这里曾经漏了"换上去"这一步（只 new 出来传给 RegisterDrawingContentViews 就丢了），
            // 于是 Adapter 解析到的是前面某个用例遗留在链上的旧 Host —— 全量跑能过、单跑必红。
            // 用 OverrideProvider 之后"换上去"是它唯一做的事，漏不掉。
            _provider = TestAppContext.OverrideProvider(_ =>
            {
                var provider = new Provider();
                provider.RegisterDrawingContentViews(() => Host);
                return provider;
            });
            Button = new DrawingButton(); Button.Arrange(new Rect(0, 0, 120, 36));
            Scene = new DrawingScene(); Scene.Children.Add(Button);
            Adapter = new DrawingContentView(Scene, rendererDecorator); Adapter.Arrange(new Rect(0, 0, 120, 36));
        }

        // 拆视图在前、还容器在后：拆的过程中若还要解析 handler，落到的必须仍是"认识 DrawingContentView"
        // 的那一个。顺序反了就会在 Adapter.Dispose 里抛 No IViewHandler registered for DrawingContentView。
        public void Dispose() { try { try { Adapter.Dispose(); } finally { Scene.Dispose(); Button.Dispose(); } } finally { _provider.Dispose(); } }
    }

    /// <summary>
    /// "只认识 <see cref="DrawingContentView"/>"的容器替身：该类型由
    /// <c>RegisterDrawingContentViews</c> 登记进它的登记表，其余一律返回 <c>null</c>
    /// —— 不认识的那些由挂在它后面的旧容器接管。
    /// </summary>
    private sealed class Provider : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }

    private sealed class Command : ICommand
    {
        private bool _enabled = true;
        public int Count;
        private event EventHandler? Changed;
        public int Subscribers;
        public event EventHandler? CanExecuteChanged
        { add { Changed += value; Subscribers++; } remove { Changed -= value; Subscribers--; } }
        public bool CanExecute(object? parameter) => _enabled;
        public void Execute(object? parameter) => Count++;
        public void SetEnabled(bool enabled) { _enabled = enabled; Changed?.Invoke(this, EventArgs.Empty); }
    }

    // Unavailable surface deliberately exercises input/lifetime without a graphics backend.
    private sealed class Host : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceDamageHost, IRenderSurfaceInputFeature, IRenderSurfaceCursorFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceDefaultRendererFeature, IPlatformView, IKeyboardCompositionSource
    {
        public bool IsComposing { get; set; }
        public bool ProvideDefaultRenderer;
        public int DefaultRendererDecorations;
        public IRenderSurfaceRenderer DecorateRenderer(IRenderSurfaceRenderer renderer)
        { DefaultRendererDecorations++; return renderer; }
        public IDrawingContent? SemanticRoot;
        public void SetSemanticRoot(IDrawingContent? content) => SemanticRoot = content;
        public int BindCount, LeaseDisposals, Disposals;
        public bool Enabled, Focusable, Available;
        public bool? VisibleOverride;
        public Rect? LastDamage;
        public void SetDamage(Rect? logicalBounds) => LastDamage = logicalBounds;
        public bool SupportsCursor = true;
        public CursorShape Cursor;
        public void SetCursor(CursorShape shape) => Cursor = shape;
        public IPointerTarget? Target;
        public Exception? BindFailure, LeaseFailure, DisposeFailure;
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView => this;
        public bool IsVisible => VisibleOverride ?? Available;
        public bool IsAvailable => Available;
        public RenderSurfaceInfo Info { get; private set; } = new(new Size(120, 36), 120, 36, 1, 0);
        internal Func<Rect, RenderSurfaceInfo>? NormalizeFrame;
        public event EventHandler? StateChanged;
        public void NotifyStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
        public bool NativeDisposed;
        public void SimulateNativeDisposal()
        { NativeDisposed = true; StateChanged?.Invoke(this, EventArgs.Empty); }
        public event EventHandler? Frame;
        public void EmitFrame() => Frame?.Invoke(this, EventArgs.Empty);
        public void SetFrame(Rect rect)
        { if (NormalizeFrame is { } normalize) { Info = normalize(rect); NotifyStateChanged(); } }
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void Dispose() { Disposals++; if (DisposeFailure != null) throw DisposeFailure; }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature =>
            (typeof(T) == typeof(IRenderSurfaceCursorFeature) && !SupportsCursor) ||
            (typeof(T) == typeof(IRenderSurfaceDefaultRendererFeature) && !ProvideDefaultRenderer) ? null : this as T;
        public IDisposable BindInput(IView view, IPointerTarget target)
        { BindCount++; if (BindFailure != null) throw BindFailure; Target = target; return new Lease(this); }
        public void SetInputEnabled(bool enabled, bool focusable) { Enabled = enabled; Focusable = focusable; }
        internal Action? NativeFocusRequested;
        public bool RequestFocus() { NativeFocusRequested?.Invoke(); return true; }
        public void ReleasePointer() { }
        public nint Handle => 0;
        public object? View => null;
        public bool IsDisposed => NativeDisposed || Disposals > 0;
        private sealed class Lease(Host host) : IDisposable
        { public void Dispose() { host.LeaseDisposals++; if (host.LeaseFailure != null) throw host.LeaseFailure; } }
    }
}
