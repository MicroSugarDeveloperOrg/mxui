using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class DrawingNativeHostKeyboardTests
{
    private sealed class Handler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView { get; } = new PlatformView("native", 0, () => { });
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }
    private sealed class Overlay(IView owner) : IDrawingNativeOverlayHost
    {
        internal readonly List<bool> Visibility = new();
        public IView OwnerView => owner;
        public INativeOverlaySlot CreateSlot() => new Slot(Visibility);
        private sealed class Slot(List<bool> visibility) : INativeOverlaySlot
        {
            public bool Mount(object view, bool fill) => true;
            public void Unmount() { }
            public void Update(Rect bounds, Rect clip, bool visible) => visibility.Add(visible);
            public void SetOrder(int order) { }
            public void Dispose() { }
        }
    }
    private sealed class FocusScopeOwner : Panel, INativeFocusScope
    {
        internal Func<bool>? Query;
        internal Func<bool, bool>? Enter;
        public bool HasNativeFocus => Query?.Invoke() == true;
        public bool TryEnterFocus(bool reverse) => Enter?.Invoke(reverse) == true;
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly Panel Owner;
        internal readonly Window Window;
        internal readonly DrawingScene Scene;
        internal readonly DrawingButton Before = new() { Content = "Before" }, After = new() { Content = "After" };
        internal readonly TextBox Input = new();
        internal readonly Button Submit = new() { Content = "Submit" }, Disabled = new() { IsEnabled = false };
        internal readonly DrawingNativeViewHost Host;
        internal readonly Overlay NativeOverlay;
        internal Fixture(DrawingNativeViewHost? factory = null)
        {
            TestAppContext.EnsureInitialized();
            Owner = new FocusScopeOwner { Focusable = true }; Window = new Window { Content = Owner };
            Scene = new DrawingScene(null) { Window = Window };
            ((FocusScopeOwner)Owner).Query = () => ((INativeFocusScope)Scene).HasNativeFocus;
            ((FocusScopeOwner)Owner).Enter = reverse => ((INativeFocusScope)Scene).TryEnterFocus(reverse);
            var content = new StackPanel { Handler = new Handler() };
            content.Children.Add(Input); content.Children.Add(Disabled); content.Children.Add(Submit);
            Host = factory ?? new DrawingNativeViewHost { Content = content, Height = 120 };
            var stack = new DrawingStack(); stack.Children.Add(Before); stack.Children.Add(Host); stack.Children.Add(After);
            NativeOverlay = new Overlay(Owner);
            Scene.Content = stack; Scene.SetNativeOverlayHost(NativeOverlay); Scene.OnLoaded();
            Owner.GotFocus += (_, e) => Scene.OnGotFocus(e); Owner.LostFocus += (_, e) => Scene.OnLostFocus(e);
            Owner.KeyDown += (_, e) => Scene.OnKeyDown(e);
            Scene.FocusRequested += (sender, _) => { if (ReferenceEquals(sender, Scene)) Owner.Focus(); };
            Scene.Arrange(new Rect(0, 0, 800, 600)); Scene.UpdateLayout();
        }
        internal KeyEventArgs Tab(bool reverse = false)
        {
            var e = new KeyEventArgs(Key.Tab, reverse ? ModifierKeys.Shift : ModifierKeys.None);
            Window.OnKeyDown(e); return e;
        }
        public void Dispose()
        {
            // The fake native handler does not report focus loss during teardown.
            Window.FocusedView?.OnLostFocus(EventArgs.Empty);
            Owner.Dispose();
            Scene.Dispose();
            Window.Dispose();
        }
    }
    private static Fixture Create() { TestAppContext.EnsureInitialized(); return new Fixture(); }

    [TestMethod]
    public void TabEntersNativeChildrenAndReturnsToDrawingInBothDirections()
    {
        using var f = Create();
        f.Before.Focus(); Assert.AreSame(f.Before, f.Scene.FocusedElement);
        Assert.IsTrue(f.Tab().Handled); Assert.AreSame(f.Input, f.Window.FocusedView);
        Assert.IsTrue(f.Tab().Handled); Assert.AreSame(f.Submit, f.Window.FocusedView);
        Assert.IsTrue(f.Tab().Handled); Assert.AreSame(f.After, f.Scene.FocusedElement);
        Assert.AreSame(f.Owner, f.Window.FocusedView);
        Assert.IsTrue(f.Tab(true).Handled); Assert.AreSame(f.Submit, f.Window.FocusedView);
        Assert.IsTrue(f.Tab(true).Handled); Assert.AreSame(f.Input, f.Window.FocusedView);
        Assert.IsTrue(f.Tab(true).Handled); Assert.AreSame(f.Before, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void NativeHandlersAndEditorReservedKeysRemainAuthoritative()
    {
        using var f = Create(); var windowKeys = 0;
        f.Window.KeyDown += (_, _) => windowKeys++;
        f.Input.Focus();
        f.Input.KeyDown += (_, e) => { if (e.Key == Key.Tab) e.Handled = true; };
        Assert.IsTrue(f.Tab().Handled); Assert.AreSame(f.Input, f.Window.FocusedView);
        // Ctrl+C is the text box's default Copy binding, implemented by the native control; like WPF, the key stops
        // there (no window KeyDown), unhandled so the platform copies. Other keys still reach the window.
        var copy = new KeyEventArgs(Key.C, ModifierKeys.Ctrl); f.Window.OnKeyDown(copy);
        Assert.AreEqual(0, windowKeys); Assert.IsFalse(copy.Handled); Assert.IsTrue(copy.IsLeftToPlatform);
        var shortcut = new KeyEventArgs(Key.F6); f.Window.OnKeyDown(shortcut);
        Assert.AreEqual(1, windowKeys);
        var composed = new KeyEventArgs(Key.Tab) { IsComposing = true }; f.Window.OnKeyDown(composed);
        Assert.AreSame(f.Input, f.Window.FocusedView);
    }

    [TestMethod]
    public void UnmountedOrDisabledHostCannotTakeSequentialFocus()
    {
        using var f = Create(); f.Host.IsEnabled = false; f.Before.Focus();
        f.Tab(); Assert.AreSame(f.After, f.Scene.FocusedElement);
        f.Host.IsEnabled = true; f.Scene.SetNativeOverlayHost(null); f.Before.Focus();
        f.Tab(); Assert.AreSame(f.After, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void NativeBoundaryContinuesPastItsOwningSurfaceInTheWindow()
    {
        using var f = Create();
        var stack = (DrawingStack)f.Host.VisualParent!;
        stack.Children.Remove(f.Before); stack.Children.Remove(f.After);
        f.Window.Content = null;
        var outer = new StackPanel();
        var leading = new Panel { Focusable = true }; var trailing = new Panel { Focusable = true };
        outer.Children.Add(leading); outer.Children.Add(f.Owner); outer.Children.Add(trailing);
        f.Window.Content = outer;
        f.Submit.Focus(); Assert.IsTrue(f.Tab().Handled); Assert.AreSame(trailing, f.Window.FocusedView);
        f.Input.Focus(); Assert.IsTrue(f.Tab(true).Handled); Assert.AreSame(leading, f.Window.FocusedView);
    }


    private sealed class FactoryFocus : IDrawingNativeFocusNavigation, IDrawingNativeFocusRestoration
    {
        internal Action? Changed;
        internal Func<KeyEventArgs, bool>? Leave;
        internal Action? Entered;
        internal bool Reverse;
        internal int Bound, Released;
        internal bool ThrowOnBind, ThrowOnRelease;
        internal Action? Binding;
        internal Func<Func<bool>?>? Capture;
        public Func<bool>? CaptureFocusRestore() => Capture?.Invoke();
        public bool IsFocusWithin { get; internal set; }
        public bool TryFocus(bool reverse) { Reverse = reverse; IsFocusWithin = true; Entered?.Invoke(); Changed?.Invoke(); return true; }
        public IDisposable Bind(Action changed, Func<KeyEventArgs, bool> leave)
        {
            if (ThrowOnBind) throw new InvalidOperationException("focus binding failed");
            Bound++; Changed = changed; Leave = leave; Binding?.Invoke(); return new Lease(this);
        }
        private sealed class Lease(FactoryFocus owner) : IDisposable
        {
            private bool _disposed;
            public void Dispose() { if (_disposed) return; _disposed = true; owner.Released++; owner.IsFocusWithin = false; if (owner.ThrowOnRelease) throw new InvalidOperationException("focus release failed"); }
        }
    }
    private sealed class FactoryHost : DrawingNativeViewHost
    {
        internal readonly FactoryFocus Navigation = new();
        internal int Destroyed;
        internal FactoryHost() { Width = 320; Height = 120; }
        protected override object CreateNativeViewCore() => "factory view";
        protected override IDrawingNativeFocusNavigation CreateNativeFocusNavigationCore(object view) => Navigation;
        protected override void DestroyNativeViewCore(object view) => Destroyed++;
    }

    [TestMethod]
    public void FactoryNavigationEntersInBothDirectionsAndExitsOnlyAtNativeBoundary()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        f.Before.Focus(); f.Tab(); Assert.IsTrue(host.Navigation.IsFocusWithin); Assert.IsFalse(host.Navigation.Reverse);
        Assert.IsTrue(host.HasFactoryNativeFocus);
        Assert.IsTrue(f.Scene.TryGetNativeFocus(out var actual, out var bounds)); Assert.AreSame(host, actual); Assert.AreEqual(120d, bounds.Height);
        var leave = new KeyEventArgs(Key.Tab); Assert.IsTrue(host.Navigation.Leave!(leave)); Assert.IsTrue(leave.Handled);
        Assert.AreSame(f.After, f.Scene.FocusedElement);
        f.Tab(true); Assert.IsTrue(host.Navigation.Reverse); Assert.IsTrue(host.Navigation.IsFocusWithin);
        host.IsTabStop = false; // Removing a tab stop must not trap existing native focus.
        Assert.IsTrue(host.Navigation.Leave!(new KeyEventArgs(Key.Tab, ModifierKeys.Shift)));
        Assert.AreSame(f.Before, f.Scene.FocusedElement);
        f.Tab(); Assert.AreSame(f.After, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void FactoryBoundaryPreservesNativeHandledCompositionAndModifierKeys()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        host.Navigation.TryFocus(false);
        foreach (var key in new[] { new KeyEventArgs(Key.Tab) { Handled = true }, new KeyEventArgs(Key.Tab) { IsComposing = true },
            new KeyEventArgs(Key.Tab) { IsTextInputReserved = true }, new KeyEventArgs(Key.Tab, isRepeat: true),
            new KeyEventArgs(Key.Tab, ModifierKeys.Ctrl), new KeyEventArgs(Key.Enter) })
            Assert.IsFalse(host.Navigation.Leave!(key));
        host.IsEnabled = false; Assert.IsFalse(host.Navigation.Leave!(new KeyEventArgs(Key.Tab)));
        host.IsEnabled = true; host.Navigation.IsFocusWithin = false;
        Assert.IsFalse(host.Navigation.Leave!(new KeyEventArgs(Key.Tab)));
    }

    [TestMethod]
    public void FactoryLeaseRejectsCallbacksFromUnmountedAndPreviousMounts()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        host.Navigation.TryFocus(false); var stale = host.Navigation.Leave!;
        f.Scene.SetNativeOverlayHost(null);
        Assert.AreEqual(1, host.Navigation.Released); Assert.AreEqual(1, host.Destroyed);
        Assert.IsFalse(stale(new KeyEventArgs(Key.Tab)));
        f.Scene.SetNativeOverlayHost(new Overlay(f.Owner)); host.Navigation.TryFocus(false);
        Assert.AreEqual(2, host.Navigation.Bound);
        Assert.IsFalse(stale(new KeyEventArgs(Key.Tab)), "Reusing the same adapter must not revive an old mount callback.");
        f.Host.Content = new Panel { Handler = new Handler() };
        Assert.AreEqual(2, host.Navigation.Released); Assert.AreEqual(2, host.Destroyed);
        Assert.IsFalse(stale(new KeyEventArgs(Key.Tab)));
    }

    [TestMethod]
    public void FailedFactoryBindingRollsBackNativeMountAndFactoryObject()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); host.Navigation.ThrowOnBind = true;
        using var scene = new DrawingScene(null); scene.Children.Add(host); scene.OnLoaded();
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.SetNativeOverlayHost(new Overlay(new Panel())));
        Assert.IsFalse(host.IsNativeMounted); Assert.AreEqual(1, host.Destroyed);
        host.Navigation.ThrowOnBind = false; scene.SetNativeOverlayHost(null); scene.SetNativeOverlayHost(new Overlay(new Panel()));
        Assert.IsTrue(host.IsNativeMounted); Assert.AreEqual(1, host.Navigation.Bound);
    }

    [TestMethod]
    public void WindowLeavesInternalFactoryTabToNativeAndBoundaryContinuesToWindowSiblings()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        f.Before.Focus(); f.Tab(); Assert.IsNull(f.Window.FocusedView);
        var nativeTab = f.Tab(); Assert.IsFalse(nativeTab.Handled); Assert.IsTrue(host.Navigation.IsFocusWithin);
        var nativeReverse = f.Tab(true); Assert.IsFalse(nativeReverse.Handled); Assert.IsTrue(host.Navigation.IsFocusWithin);
        var stack = (DrawingStack)host.VisualParent!; stack.Children.Remove(f.Before); stack.Children.Remove(f.After);
        f.Window.Content = null;
        var outer = new StackPanel(); var leading = new Panel { Focusable = true }; var trailing = new Panel { Focusable = true };
        outer.Children.Add(leading); outer.Children.Add(f.Owner); outer.Children.Add(trailing); f.Window.Content = outer;
        leading.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        trailing.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        Assert.IsTrue(host.Navigation.Leave!(new KeyEventArgs(Key.Tab))); Assert.AreSame(trailing, f.Window.FocusedView);
        host.Navigation.TryFocus(true); trailing.OnLostFocus(EventArgs.Empty);
        Assert.IsTrue(host.Navigation.Leave!(new KeyEventArgs(Key.Tab, ModifierKeys.Shift))); Assert.AreSame(leading, f.Window.FocusedView);
        f.Window.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.IsTrue(host.Navigation.IsFocusWithin); Assert.IsFalse(host.Navigation.Reverse);
        Assert.IsTrue(host.Navigation.Leave!(new KeyEventArgs(Key.Tab))); Assert.AreSame(trailing, f.Window.FocusedView);
        f.Window.OnKeyDown(new KeyEventArgs(Key.Tab, ModifierKeys.Shift));
        Assert.IsTrue(host.Navigation.IsFocusWithin); Assert.IsTrue(host.Navigation.Reverse);
        var other = new Panel { Focusable = true };
        Assert.IsFalse(((IWindowFocusNavigation)f.Window).TryMoveFocusFrom(other, false));
    }

    [TestMethod]
    public void SurfaceEntryDoesNotBypassAnExistingModalOwner()
    {
        using var f = Create();
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(f.Scene);
        using var body = new DrawingButton();
        using var drawer = new DrawingDrawer { Content = body, IsModal = true };
        f.Before.Focus(); Assert.IsTrue(drawer.Show(f.Before)); body.Focus();
        Assert.IsFalse(((INativeFocusScope)f.Scene).TryEnterFocus(false));
        Assert.AreSame(body, f.Scene.FocusedElement);
        drawer.Close();
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void FactoryFocusReturnsAfterModalAndCannotEnterBehindIt(bool tryBackground)
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        f.Scene.AnimationsEnabled = false;
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(f.Scene);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        f.Before.Focus(); f.Tab(); Assert.IsTrue(host.HasFactoryNativeFocus);
        f.Scene.SyncNativeHosts(); Assert.IsTrue(f.NativeOverlay.Visibility.Last());
        using var body = new DrawingTextBox { AutomationName = "Modal editor" };
        using var modal = new DrawingDrawer { Content = body };
        Assert.IsTrue(modal.Show(host)); body.Focus();
        Assert.IsFalse(host.HasFactoryNativeFocus);
        Assert.IsFalse(f.NativeOverlay.Visibility.Last(), "Modal airspace must hide background native controls.");
        if (tryBackground)
            Assert.IsFalse(host.TryEnterNativeFocus(false), "Background native factories cannot bypass the active modal.");
        Assert.AreSame(body, f.Scene.FocusedElement);
        modal.Close();
        Assert.IsTrue(f.NativeOverlay.Visibility.Last(), "Restore visibility before asking the native factory to focus.");
        Assert.IsTrue(host.HasFactoryNativeFocus, "Closing the modal must restore the factory focus owner.");
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void FactoryPopupRestoresCapturedLeafAndRejectsPreviousMount(bool remount)
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        f.Scene.AnimationsEnabled = false;
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(f.Scene);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        var restored = 0;
        host.Navigation.Capture = () => () => { restored++; return host.Navigation.TryFocus(false); };
        f.Before.Focus(); f.Tab();
        using var body = new DrawingTextBox();
        using var popup = new DrawingPopup { Content = body, PlacementTarget = host, PresentationMode = DrawingPopupPresentationMode.Scene };
        popup.IsOpen = true; body.Focus();
        if (remount) { f.Scene.SetNativeOverlayHost(null); f.Scene.SetNativeOverlayHost(f.NativeOverlay); }
        popup.Close();
        Assert.AreEqual(remount ? 0 : 1, restored, "Exact return is scoped to the original factory mount.");
        Assert.AreEqual(!remount, host.HasFactoryNativeFocus);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void FactoryModalReturnRejectsDisabledAndHiddenAncestors(bool hide)
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        f.Scene.AnimationsEnabled = false;
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(f.Scene);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        var restored = 0;
        host.Navigation.Capture = () => () => { restored++; return host.Navigation.TryFocus(false); };
        f.Before.Focus(); f.Tab();
        using var body = new DrawingTextBox(); using var modal = new DrawingDrawer { Content = body };
        Assert.IsTrue(modal.Show(host)); body.Focus();
        if (hide) ((DrawingElement)host.VisualParent!).IsVisible = false; else host.IsEnabled = false;
        modal.Close(); Assert.AreEqual(0, restored); Assert.IsFalse(host.HasFactoryNativeFocus);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void FactoryInsideModalKeepsItsOwnerAndReturnsBoundaryTabToModal(bool reverse)
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        f.Scene.AnimationsEnabled = false;
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(f.Scene);
        using var inside = new FactoryHost();
        inside.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => inside.Navigation.IsFocusWithin = false;
        f.Before.Focus();
        using var modal = new DrawingDrawer { Content = inside };
        Assert.IsTrue(modal.Show(f.Before)); f.Scene.UpdateLayout();
        Assert.IsTrue(inside.IsNativeMounted, $"Native modal content parent={inside.VisualParent?.GetType().Name}, root={inside.VisualRoot?.GetType().Name}, visible={inside.IsVisible}, enabled={inside.IsInputEnabled}.");
        var requested = inside.Focus();
        Assert.IsTrue(modal.IsOpen, "Moving into an owned native subtree must not close its modal.");
        Assert.IsTrue(inside.HasFactoryNativeFocus, $"requested={requested}, bound={inside.Navigation.Bound}, focused={inside.Navigation.IsFocusWithin}, focusable={inside.Focusable}, visible={inside.IsVisible}, enabled={inside.IsInputEnabled}, sceneFocus={f.Scene.FocusedElement?.GetType().Name}.");
        Assert.IsTrue(inside.Navigation.Leave!(new KeyEventArgs(Key.Tab,
            reverse ? ModifierKeys.Shift : ModifierKeys.None)));
        Assert.IsTrue(modal.IsOpen);
        Assert.IsFalse(inside.HasFactoryNativeFocus);
        Assert.IsTrue(DrawingInputOwnership.IsWithinIncludingPopups(f.Scene.FocusedElement, modal));
        // Reverse from the first drawing stop enters the last native stop.
        f.Tab(true); Assert.IsTrue(inside.HasFactoryNativeFocus); Assert.IsTrue(inside.Navigation.Reverse);
        Assert.IsFalse(inside.Navigation.Leave!(new KeyEventArgs(Key.Escape) { IsComposing = true }));
        Assert.IsFalse(inside.Navigation.Leave!(new KeyEventArgs(Key.Escape) { IsTextInputReserved = true }));
        Assert.IsTrue(modal.IsOpen);
        Assert.IsTrue(inside.Navigation.Leave!(new KeyEventArgs(Key.Escape)));
        Assert.IsFalse(modal.IsOpen); Assert.AreSame(f.Before, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void FactoryPopupClosedHandlerCanRedirectToAnotherFactoryWithoutBeingOverridden()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        f.Scene.AnimationsEnabled = false;
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(f.Scene);
        using var other = new FactoryHost(); ((DrawingStack)host.VisualParent!).Children.Add(other);
        host.Navigation.Entered = other.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => { host.Navigation.IsFocusWithin = false; other.Navigation.IsFocusWithin = false; };
        var restored = 0;
        host.Navigation.Capture = () => () => { restored++; return host.Navigation.TryFocus(false); };
        f.Before.Focus(); f.Tab();
        using var body = new DrawingTextBox(); using var modal = new DrawingDrawer { Content = body };
        Assert.IsTrue(modal.Show(host)); body.Focus();
        modal.Closed += (_, _) => { f.Scene.UpdateLayout(); other.Focus(); };
        modal.Close();
        Assert.IsTrue(other.HasFactoryNativeFocus, $"bound={other.Navigation.Bound}, focused={other.Navigation.IsFocusWithin}, focusable={other.Focusable}, modalOpen={modal.IsOpen}, restored={restored}."); Assert.AreEqual(0, restored);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void FactoryReturnDistinguishesNativeFallbackFromExplicitFocusIntent(bool explicitRequest)
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        f.Scene.AnimationsEnabled = false;
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(f.Scene);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        var restored = 0;
        host.Navigation.Capture = () => () => { restored++; return host.Navigation.TryFocus(false); };
        var destination = new Panel { Focusable = true }; f.Owner.Children.Add(destination);
        f.Before.Focus(); f.Tab();
        using var body = new DrawingTextBox(); using var modal = new DrawingDrawer { Content = body };
        Assert.IsTrue(modal.Show(host)); body.Focus();
        modal.Closed += (_, _) =>
        { if (explicitRequest) destination.Focus(); else destination.OnGotFocus(EventArgs.Empty); };
        modal.Close(); Assert.AreEqual(explicitRequest ? 0 : 1, restored);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void WindowEntryRespectsFocusRedirectAndSurfaceRemoval(bool remove)
    {
        using var f = Create(); f.Window.Content = null;
        var outer = new StackPanel(); var leading = new Panel { Focusable = true }; var trailing = new Panel { Focusable = true };
        outer.Children.Add(leading); outer.Children.Add(f.Owner); outer.Children.Add(trailing); f.Window.Content = outer;
        leading.Focus();
        ((FocusScopeOwner)f.Owner).Enter = _ =>
        {
            if (remove) outer.Children.Remove(f.Owner); else trailing.Focus();
            return false;
        };
        var key = f.Tab(); Assert.AreEqual(!remove, key.Handled);
        Assert.AreSame(remove ? leading : trailing, f.Window.FocusedView);
        Assert.IsFalse(f.Owner.IsFocused);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void FactoryWindowBoundaryHasBoundedDispatchCost()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        var stack = (DrawingStack)host.VisualParent!; stack.Children.Remove(f.Before); stack.Children.Remove(f.After);
        f.Window.Content = null;
        var outer = new StackPanel(); var leading = new Panel { Focusable = true }; var trailing = new Panel { Focusable = true };
        outer.Children.Add(leading); outer.Children.Add(f.Owner); outer.Children.Add(trailing); f.Window.Content = outer;
        leading.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        trailing.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++)
        {
            leading.Focus(); f.Tab(); Assert.IsFalse(f.Tab().Handled);
            Assert.IsTrue(host.Navigation.Leave!(new KeyEventArgs(Key.Tab)));
            f.Tab(true); Assert.IsTrue(host.Navigation.Leave!(new KeyEventArgs(Key.Tab, ModifierKeys.Shift)));
        }
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreSame(leading, f.Window.FocusedView);
        Console.WriteLine($"Factory/window boundary: 400 transitions + 100 native-owned Tabs, 800x600, {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B; headless, no rendering.");
        Assert.IsLessThan(5000d, clock.Elapsed.TotalMilliseconds); Assert.IsLessThan(64L * 1024 * 1024, allocated);
    }

    [TestMethod]
    public void ReentrantFactoryBindingDisposesReturnedLeaseAfterRemoval()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost();
        using var scene = new DrawingScene(null); scene.Content = host; scene.OnLoaded();
        host.Navigation.Binding = () => scene.Content = null;
        scene.SetNativeOverlayHost(new Overlay(new Panel()));
        Assert.IsNull(scene.Content); Assert.IsFalse(host.IsNativeMounted);
        Assert.AreEqual(1, host.Navigation.Released); Assert.AreEqual(1, host.Destroyed);
        Assert.IsFalse(host.Navigation.Leave!(new KeyEventArgs(Key.Tab)));
    }

    [TestMethod]
    public void FailedFactoryLeaseReleaseStillUnmountsAndDestroysView()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        host.Navigation.ThrowOnRelease = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => f.Scene.SetNativeOverlayHost(null));
        Assert.IsFalse(host.IsNativeMounted); Assert.AreEqual(1, host.Destroyed);
        Assert.IsFalse(host.Navigation.Leave!(new KeyEventArgs(Key.Tab)));
    }

    [TestMethod]
    public void ExplicitIsTabStopIsRespectedByContentHost()
    {
        using var f = Create(); f.Host.IsTabStop = false; f.Before.Focus(); f.Tab();
        Assert.AreSame(f.After, f.Scene.FocusedElement);
        f.Input.Focus(); Assert.IsTrue(f.Tab(true).Handled); Assert.AreSame(f.Before, f.Scene.FocusedElement);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void FactoryBoundaryHasBoundedDispatchCost()
    {
        TestAppContext.EnsureInitialized(); var host = new FactoryHost(); using var f = new Fixture(host);
        host.Navigation.Entered = () => f.Owner.OnLostFocus(EventArgs.Empty);
        f.Owner.GotFocus += (_, _) => host.Navigation.IsFocusWithin = false;
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++) { f.Before.Focus(); f.Tab(); host.Navigation.Leave!(new KeyEventArgs(Key.Tab)); }
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreSame(f.After, f.Scene.FocusedElement);
        Console.WriteLine($"Factory/Drawing focus: 200 transitions, 800x600, {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B; headless, no rendering.");
        Assert.IsLessThan(5000d, clock.Elapsed.TotalMilliseconds); Assert.IsLessThan(64L * 1024 * 1024, allocated);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void SequentialHandoffHasBoundedDispatchCost()
    {
        using var f = Create(); var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++) { f.Before.Focus(); f.Tab(); f.Tab(); f.Tab(); }
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreSame(f.After, f.Scene.FocusedElement);
        Console.WriteLine($"Native/Drawing Tab: 300 transitions, 800x600 layout, {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B; headless, no rendering.");
        Assert.IsLessThan(5000d, clock.Elapsed.TotalMilliseconds);
        Assert.IsLessThan(64L * 1024 * 1024, allocated);
    }
}
