using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingMenuOverflowHoverTests
{
    private sealed class Host : IDrawingPopupSurfaceHost
    {
        public event EventHandler? GeometryChanged { add { } remove { } }
        internal readonly List<Surface> Live = new();
        internal DrawingScene? Focused;
        internal void Focus(DrawingScene? scene)
        {
            if (ReferenceEquals(Focused, scene)) return;
            var old = Focused; Focused = scene;
            old?.OnLostFocus(EventArgs.Empty); scene?.OnGotFocus(EventArgs.Empty);
        }
        public IDrawingPopupSurface CreatePopup(IDrawingContent content, IDrawingPopupPresentation popup, Action closed)
        {
            var surface = new Surface(this, (DrawingScene)content, popup); Live.Add(surface); return surface;
        }
    }
    private sealed class Surface(Host host, DrawingScene scene, IDrawingPopupPresentation popup) : IDrawingPopupSurface
    {
        private bool _loaded;
        private void Requested(object? sender, EventArgs e) => host.Focus(scene);
        public void Present(Rect anchorBounds, Size size)
        {
            if (_loaded) return; _loaded = true;
            scene.SetPopupSurfaceHost(host); scene.FocusRequested += Requested; scene.OnLoaded();
            if (popup is not IDrawingPopupInputPolicy { TakesFocusOnOpen: false }) host.Focus(scene);
        }
        public void Dispose()
        {
            host.Live.Remove(this); scene.FocusRequested -= Requested;
            scene.SetPopupSurfaceHost(null); scene.OnUnloaded();
            if (ReferenceEquals(host.Focused, scene)) host.Focus(null);
        }
    }
    private sealed class View : IDisposable
    {
        internal readonly DrawingScene Scene = new() { AnimationsEnabled = false };
        internal readonly DrawingMenu Menu = new() { Width = 140, IsOverflowEnabled = true, SubMenuTrigger = DrawingMenuOpenTrigger.Hover };
        internal readonly DrawingButton Before = new() { Content = "Before menu", Width = 180, Height = 40 };
        internal readonly DrawingMenuItem Branch = new() { Header = "Export", MinWidth = 180 };
        internal readonly DrawingMenuItem Leaf = new() { Header = "PNG" };
        internal readonly DrawingMenuItem Other = new() { Header = "Other", MinWidth = 180 };
        internal readonly DrawingMenuItem More;
        internal readonly Host Host = new();
        private readonly IDisposable _styles;
        internal View(DrawingPopupPresentationMode mode)
        {
            Branch.Items.Add(Leaf); Menu.Items.Add(Branch); Menu.Items.Add(Other);
            var panel = new DrawingStack { PopupPresentationMode = mode, Spacing = 10 };
            panel.Children.Add(Before); panel.Children.Add(Menu); Scene.Content = panel;
            Scene.SetPopupSurfaceHost(Host); Scene.FocusRequested += (_, _) => Host.Focus(Scene);
            _styles = AntDesignStyles.Attach(Scene);
            Scene.Measure(1200, 800); Scene.Arrange(new Rect(0, 0, 1200, 800));
            Scene.OnLoaded(); Host.Focus(Scene); Before.Focus();
            var presenter = Menu.TemplateNameScope!.Get<DrawingMenuPresenter>("PART_ItemsPresenter");
            More = presenter.Children.OfType<DrawingMenuItem>().Single(item => Equals(item.Header, "…"));
            Assert.IsTrue(Branch.IsInOverflow); Assert.IsTrue(Other.IsInOverflow);
        }
        internal void Hover()
        {
            More.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse));
            Assert.IsTrue(Menu.IsOverflowOpen);
        }
        internal void Exit() => More.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        internal void EnterKeyboard()
        {
            var down = new KeyEventArgs(Key.Down); More.OnKeyDown(down);
            Assert.IsTrue(down.Handled); AssertFocus(Branch);
        }
        internal void Press(Key key)
        {
            var target = Host.Focused ?? Scene; var args = new KeyEventArgs(key);
            target.OnKeyDown(args); target.OnKeyUp(new(key));
        }
        internal void AssertFocus(DrawingMenuItem item)
            => Assert.AreSame(item, ((IDrawingScene)DrawingTree.GetVisualRoot(item)!).FocusedElement);
        public void Dispose()
        {
            _styles.Dispose(); Scene.Dispose(); Menu.Dispose(); Before.Dispose(); Branch.Dispose(); Leaf.Dispose(); Other.Dispose();
        }
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene, false)]
    [DataRow(DrawingPopupPresentationMode.Scene, true)]
    [DataRow(DrawingPopupPresentationMode.Native, false)]
    [DataRow(DrawingPopupPresentationMode.Native, true)]
    public void KeyboardOwnsOverflowAfterHoverExitBeforeOrAfterTakeover(DrawingPopupPresentationMode mode, bool exitBeforeKey)
    {
        using var view = new View(mode); view.Hover();
        if (exitBeforeKey) view.Exit();
        view.EnterKeyboard();
        if (!exitBeforeKey) view.Exit();
        view.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(view.Menu.IsOverflowOpen, "The overflow hover timer must preserve its keyboard-owned rows.");
        view.AssertFocus(view.Branch);
        view.Press(Key.Right); Assert.IsTrue(view.Branch.IsSubMenuOpen); view.AssertFocus(view.Leaf);
        view.Exit(); view.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(view.Menu.IsOverflowOpen); Assert.IsTrue(view.Branch.IsSubMenuOpen); view.AssertFocus(view.Leaf);
        view.Press(Key.Escape); Assert.IsFalse(view.Branch.IsSubMenuOpen); Assert.IsTrue(view.Menu.IsOverflowOpen);
        view.Press(Key.Escape); Assert.IsFalse(view.Menu.IsOverflowOpen);
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene)]
    [DataRow(DrawingPopupPresentationMode.Native)]
    public void PointerOnlyOverflowStillClosesOnHoverTimeout(DrawingPopupPresentationMode mode)
    {
        using var view = new View(mode); view.Hover();
        Assert.IsFalse(view.Branch.OwnsMenuFocus); Assert.IsFalse(view.Other.OwnsMenuFocus);
        view.Exit(); view.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsFalse(view.Menu.IsOverflowOpen); Assert.AreEqual(0, view.Host.Live.Count);
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene)]
    [DataRow(DrawingPopupPresentationMode.Native)]
    public void KeyboardOwnedOverflowStillClosesOnTab(DrawingPopupPresentationMode mode)
    {
        using var view = new View(mode); view.Hover(); view.EnterKeyboard();
        view.Exit(); view.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(view.Menu.IsOverflowOpen);
        view.Press(Key.Tab); Assert.IsFalse(view.Menu.IsOverflowOpen); Assert.AreEqual(0, view.Host.Live.Count);
    }
    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene)]
    [DataRow(DrawingPopupPresentationMode.Native)]
    public void ReopeningOverflowRecomputesHoverClickAndViewModelFocusPolicy(DrawingPopupPresentationMode mode)
    {
        using var view = new View(mode);
        var popup = view.More.LogicalOnlyChildren.OfType<DrawingPopup>().Single();
        var input = (IDrawingPopupInputPolicy)popup;
        // Hover -> click -> hover -> VM -> hover must not retain a previous
        // session's activation policy in either presentation mode.
        view.Hover(); Assert.IsFalse(input.TakesFocusOnOpen);
        Assert.AreSame(view.Before, view.Scene.FocusedElement); Assert.AreSame(view.Scene, view.Host.Focused);
        view.Menu.Close();
        view.Menu.SubMenuTrigger = DrawingMenuOpenTrigger.Click;
        view.More.OnClick(new ClickEventArgs(isKeyboardOriginated: false));
        Assert.IsTrue(view.Menu.IsOverflowOpen); Assert.IsTrue(input.TakesFocusOnOpen);
        view.Menu.Close(); view.Menu.SubMenuTrigger = DrawingMenuOpenTrigger.Hover;
        view.Hover(); Assert.IsFalse(input.TakesFocusOnOpen);
        view.Menu.Close(); view.Menu.IsOverflowOpen = true;
        Assert.IsTrue(view.Menu.IsOverflowOpen); Assert.IsTrue(input.TakesFocusOnOpen);
        view.Menu.Close(); view.Hover(); Assert.IsFalse(input.TakesFocusOnOpen);
    }
}
