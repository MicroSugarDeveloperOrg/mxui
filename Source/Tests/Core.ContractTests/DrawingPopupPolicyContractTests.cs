using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPopupPolicyContractTests
{
    private sealed class PopupFrameSurface(IDrawingContext context) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1200,800),1200,800,1,1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Frame(context);
        private sealed class Frame(IDrawingContext drawing) : IDrawingSession
        {
            public IDrawingContext Context => drawing;
            public void Dispose() { }
        }
    }
    private sealed class Host : IDrawingPopupSurfaceHost
    {
        public event EventHandler? GeometryChanged { add { } remove { } }
        public readonly List<Surface> Live = new();
        public DrawingScene? Focused;
        public void Advance()
        {
            foreach(var surface in Live.ToArray()) if (!surface.Scene.IsDisposed)
            { surface.Scene.Animations.Tick(TimeSpan.FromSeconds(1)); surface.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); }
        }
        public void Focus(DrawingScene? scene)
        { if (ReferenceEquals(Focused,scene)) return; var old=Focused; Focused=scene; old?.OnLostFocus(EventArgs.Empty); scene?.OnGotFocus(EventArgs.Empty); }
        public IDrawingPopupSurface CreatePopup(IDrawingContent content, IDrawingPopupPresentation popup, Action closed)
        { var surface = new Surface(this,(DrawingScene)content,popup); Live.Add(surface); return surface; }
    }
    private sealed class Surface(Host host, DrawingScene content, IDrawingPopupPresentation popup) : IDrawingPopupSurface
    {
        public DrawingScene Scene => content;
        public IDrawingPopupPresentation Popup => popup;
        internal Size PresentedSize;
        private bool _loaded;
        private void Requested(object? sender, EventArgs e) { if (ReferenceEquals(sender,content)) host.Focus(content); }
        public void Present(Rect anchorBounds, Size size)
        {
            PresentedSize = size;
            if (_loaded) return; _loaded=true;
            content.SetPopupSurfaceHost(host); content.FocusRequested+=Requested; content.OnLoaded();
            if (popup is not IDrawingPopupInputPolicy { TakesFocusOnOpen:false }) host.Focus(content);
        }
        public void Dispose()
        {
            host.Live.Remove(this); content.FocusRequested-=Requested;
            content.SetPopupSurfaceHost(null); content.OnUnloaded();
            if (ReferenceEquals(host.Focused,content)) host.Focus(null);
        }
    }
    private static (DrawingScene Scene,DrawingStack Panel,Host Host) Create()
    {
        var scene=new DrawingScene(null); var host=new Host();
        var panel=new DrawingStack { PopupPresentationMode=DrawingPopupPresentationMode.Native,Spacing=10 };
        scene.Content=panel; scene.SetPopupSurfaceHost(host);
        scene.FocusRequested+=(_,_)=>host.Focus(scene);
        scene.OnLoaded(); host.Focus(scene);
        return (scene,panel,host);
    }
    private static void Layout(DrawingScene scene)
    { scene.Measure(1200,800); scene.Arrange(new Rect(0,0,1200,800)); }

    [TestMethod]
    public void InheritedPolicyReachesPickersAndExplicitPopupModeWins()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            var combo=new DrawingComboBox { ItemsSource=new[]{"Alpha","Beta"},Width=250 };
            var automatic=new DrawingAutoCompleteBox { ItemsSource=new[]{"Alpha","Alpine"},Width=250 };
            panel.Children.Add(combo); panel.Children.Add(automatic); Layout(scene);
            Assert.AreEqual(DrawingPopupPresentationMode.Native,combo.DropDownPopup.PresentationMode);
            Assert.AreEqual(DrawingPopupPresentationMode.Native,automatic.DropDownPopup.PresentationMode);
            Assert.AreEqual(combo.DropDownPopup.PresentationMode,combo.DropDownPopup.GetValue(DrawingPopup.PresentationModeProperty));
            combo.Focus(); combo.IsDropDownOpen=true; Assert.AreEqual(1,host.Live.Count);
            panel.PopupPresentationMode=DrawingPopupPresentationMode.Scene;
            Assert.IsFalse(combo.IsDropDownOpen); Assert.AreEqual(0,host.Live.Count);
            combo.DropDownPopup.PresentationMode=DrawingPopupPresentationMode.Scene;
            panel.PopupPresentationMode=DrawingPopupPresentationMode.Native;
            combo.IsDropDownOpen=true; Assert.AreEqual(0,host.Live.Count);
            Assert.AreSame(scene,DrawingTree.GetVisualRoot(combo.DropDownPopup));
        }
    }

    [TestMethod]
    public void ShouldUseOverlayLayerKeepsAPopupInTheSceneUnderNativePolicy()
    {
        var (scene,panel,host)=Create(); using(scene)
        {
            var anchor=new DrawingButton { Content="Open" }; panel.Children.Add(anchor); Layout(scene);
            var popup=new DrawingPopup { PlacementTarget=anchor,ShouldUseOverlayLayer=true,Content=new DrawingButton { Content="In" } };
            anchor.LogicalOnlyChildren.Add(popup);
            popup.IsOpen=true;
            Assert.AreEqual(0,host.Live.Count,"No native popup window is created.");
            Assert.AreSame(scene,DrawingTree.GetVisualRoot(popup)); Assert.IsTrue(popup.IsUsingOverlayLayer);
            popup.IsOpen=false; Assert.IsFalse(popup.IsUsingOverlayLayer);
            popup.ShouldUseOverlayLayer=false; popup.IsOpen=true;
            Assert.AreEqual(1,host.Live.Count); Assert.IsFalse(popup.IsUsingOverlayLayer,"The native window is not the overlay layer.");
            popup.IsOpen=false;
        }
    }

    [TestMethod]
    public void NativePolicyDoesNotTurnViewportOverlaysIntoIndependentPopups()
    {
        var (scene,panel,host)=Create(); using(scene)
        {
            var anchor=new DrawingButton { Content="Open" }; panel.Children.Add(anchor); Layout(scene);
            var overlay=new DrawingOverlayPopup { PlacementTarget=anchor,Content=new DrawingButton { Content="Close" } };
            anchor.LogicalOnlyChildren.Add(overlay);
            overlay.IsOpen=true;
            Assert.AreEqual(DrawingPopupPresentationMode.Scene,overlay.PresentationMode);
            Assert.AreSame(scene,DrawingTree.GetVisualRoot(overlay)); Assert.AreEqual(0,host.Live.Count);
            overlay.CloseImmediately(); overlay.PresentationMode=DrawingPopupPresentationMode.Native;
            Assert.ThrowsExactly<NotSupportedException>(()=>overlay.IsOpen=true);
            Assert.IsFalse(overlay.IsOpen);
        }
    }

    [TestMethod]
    public void NativePickerAndMenuKeepEndAlignmentGapAndRtlWithoutSourceViewportClamping()
    {
        var combo=new DrawingComboBox { DropDownPlacement=SelectPopupPlacement.TopEnd,DropDownGap=6 };
        var placement=(IDrawingNativePopupPlacement)combo.DropDownPopup;
        Assert.AreEqual(new DrawingNativePopupPlacement(PopupPlacement.Top,-60,-6),placement.GetNativePlacement(new(100,30),new(160,80),false));
        Assert.AreEqual(new DrawingNativePopupPlacement(PopupPlacement.Top,0,-6),placement.GetNativePlacement(new(100,30),new(160,80),true));
        var menu=new DrawingMenuFlyout { MenuPlacement=DrawingDropdownPlacement.TopRight,PlacementGap=4 };
        Assert.AreEqual(new DrawingNativePopupPlacement(PopupPlacement.Top,-60,-4),menu.GetNativePlacement(new(100,30),new(160,80),false));
        Assert.AreEqual(new DrawingNativePopupPlacement(PopupPlacement.Top,0,-4),menu.GetNativePlacement(new(100,30),new(160,80),true));
    }

    [TestMethod]
    public void EditableNativePickerKeepsEditorFocusAndAcceptsFurtherTyping()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            var automatic=new DrawingAutoCompleteBox { Width=280,ItemsSource=new[]{"Alpha","Alpine","Beta"} };
            panel.Children.Add(automatic); Layout(scene);
            var editor=(DrawingTextBox)automatic.EditorPart!; editor.Focus(); editor.Text="Al";
            Assert.IsTrue(automatic.IsDropDownOpen); Assert.AreEqual(1,host.Live.Count);
            Assert.IsFalse(((IDrawingPopupInputPolicy)automatic.DropDownPopup).TakesFocusOnOpen);
            Assert.AreSame(editor,scene.FocusedElement);
            editor.Text="Alp"; Assert.AreEqual("Alp",automatic.Text); Assert.AreEqual(2,automatic.Suggestions.Count);
            scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(automatic.IsDropDownOpen);
            Assert.AreSame(editor,scene.FocusedElement);
        }
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene, 2, 72d)]
    [DataRow(DrawingPopupPresentationMode.Native, 2, 72d)]
    [DataRow(DrawingPopupPresentationMode.Scene, 40, 264d)]
    [DataRow(DrawingPopupPresentationMode.Native, 40, 264d)]
    public void AutoCompletePopupFitsFilteredRowsAndUsesItsHeightLimitOnlyForOverflow(DrawingPopupPresentationMode mode, int count, double expectedHeight)
    {
        TestSnapshots.Capture(1200, 800, drawing =>
        {
            var (scene,panel,host)=Create(); using(scene)
            using(var styles=AntDesignStyles.Attach(scene))
            {
                scene.AnimationsEnabled=false; panel.PopupPresentationMode=mode;
                var automatic=new DrawingAutoCompleteBox { Width=300,ItemsSource=Enumerable.Range(0,count).Select(i=>i==0?"Alpha":i==1?"Alpine":"Alpine "+i).ToArray() };
                panel.Children.Add(automatic); Layout(scene);
                var renderer=scene.CreateRenderer(); var surface=new PopupFrameSurface(drawing); renderer.Attach(surface); renderer.Resize(surface.Info);
                try
                {
                var editor=(DrawingTextBox)automatic.EditorPart!; editor.Focus(); editor.Text="A";
                renderer.Render(new(1,TimeSpan.Zero,TimeSpan.Zero));
                Assert.AreEqual(count,automatic.Suggestions.Count); Assert.IsTrue(automatic.IsDropDownOpen);
                Assert.AreEqual(300d,automatic.DropDownPopup.LayoutRect.Width,0.001);
                Assert.AreEqual(expectedHeight,automatic.DropDownPopup.LayoutRect.Height,0.001,"A maximum viewport is not a minimum dropdown height.");
                if(mode==DrawingPopupPresentationMode.Native)
                { Assert.AreEqual(1,host.Live.Count); Assert.AreEqual(new Size(332,expectedHeight+32),host.Live[0].PresentedSize,"The native surface includes the theme shadow inset."); }
                else Assert.AreEqual(0,host.Live.Count);
                editor.Text="Alph"; renderer.Render(new(2,TimeSpan.FromMilliseconds(16),TimeSpan.FromMilliseconds(16)));
                Assert.AreEqual(1,automatic.Suggestions.Count); Assert.AreEqual(40d,automatic.DropDownPopup.LayoutRect.Height,0.001,"Filtering an open dropdown must shrink its final placement.");
                if(mode==DrawingPopupPresentationMode.Native) Assert.AreEqual(new Size(332,72),host.Live.Single().PresentedSize);
                Assert.AreSame(editor,scene.FocusedElement);
                }
                finally { renderer.Detach(); }
            }
        });
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene)]
    [DataRow(DrawingPopupPresentationMode.Native)]
    public void AutoCompleteContentFitKeepsIndependentPopupTemplatePaddingAndExplicitHeight(DrawingPopupPresentationMode mode)
    {
        TestSnapshots.Capture(1200, 800, drawing =>
        {
            var (scene,panel,host)=Create(); using(scene)
            using(var styles=AntDesignStyles.Attach(scene))
            {
                scene.AnimationsEnabled=false; panel.PopupPresentationMode=mode;
                var automatic=new DrawingAutoCompleteBox { Width=300,ItemExtent=30,MaxDropDownHeight=90,ItemsSource=new[]{"Alpha","Alpine"} };
                panel.Children.Add(automatic); Layout(scene);
                var popup=automatic.DropDownPopup; popup.Theme=null; popup.Padding=new Thickness(7,11);
                popup.Template=new DrawingControlTemplate(_=>new DrawingContentPresenter { Padding=new Thickness(7,11) },context=>context.RegisterName("PART_ContentPresenter",context.Root));
                var renderer=scene.CreateRenderer(); var surface=new PopupFrameSurface(drawing); renderer.Attach(surface); renderer.Resize(surface.Info);
                try
                {
                var editor=(DrawingTextBox)automatic.EditorPart!; editor.Focus(); editor.Text="A"; renderer.Render(new(1,TimeSpan.Zero,TimeSpan.Zero));
                Assert.AreEqual(82d,popup.LayoutRect.Height,0.001,"Independent template padding must remain part of natural content size.");
                popup.Height=110; renderer.Render(new(2,TimeSpan.FromMilliseconds(16),TimeSpan.FromMilliseconds(16)));
                Assert.AreEqual(110d,popup.LayoutRect.Height,0.001,"Explicit template-owner height still overrides natural content height.");
                if(mode==DrawingPopupPresentationMode.Native) Assert.AreEqual(new Size(300,110),host.Live.Single().PresentedSize);
                }
                finally { renderer.Detach(); }
            }
        });
    }

    private sealed class HoverKeyboardMenu : IDisposable
    {
        internal readonly DrawingScene Scene;
        internal readonly Host Host;
        internal readonly DrawingMenu Menu = new() { SubMenuTrigger = DrawingMenuOpenTrigger.Hover };
        internal readonly DrawingButton Before = new() { Content = "Before menu", Width = 180, Height = 36 };
        internal readonly DrawingMenuItem File = new() { Header = "File", MinWidth = 90 };
        internal readonly DrawingMenuItem New = new() { Header = "New" };
        internal readonly DrawingMenuItem Export = new() { Header = "Export" };
        internal readonly DrawingMenuItem Raster = new() { Header = "Raster" };
        internal readonly DrawingMenuItem Png = new() { Header = "PNG" };
        internal readonly DrawingMenuItem Edit = new() { Header = "Edit", MinWidth = 90 };
        private readonly IDisposable _styles;
        internal readonly bool Rtl;
        internal HoverKeyboardMenu(DrawingPopupPresentationMode mode, bool rtl)
        {
            var (scene, panel, host) = Create(); Scene = scene; Host = host; Rtl = rtl;
            Scene.AnimationsEnabled = false; Scene.FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
            panel.PopupPresentationMode = mode; _styles = AntDesignStyles.Attach(Scene);
            File.Items.Add(new DrawingMenuItem { Header = "Disabled", IsEnabled = false }); File.Items.Add(New); File.Items.Add(Export);
            Export.Items.Add(Raster); Raster.Items.Add(Png); Edit.Items.Add(new DrawingMenuItem { Header = "Undo" });
            Menu.Items.Add(File); Menu.Items.Add(Edit); panel.Children.Add(Before); panel.Children.Add(Menu); Layout(Scene); Before.Focus();
        }
        internal void HoverFile()
        {
            var bounds = DrawingVisualGeometry.GetBounds(Scene, File)!.Value;
            Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = bounds.X + bounds.Width / 2, Y = bounds.Y + bounds.Height / 2 });
            Assert.IsTrue(File.IsSubMenuOpen); Assert.AreSame(Before, Scene.FocusedElement);
            Assert.AreSame(Scene, Host.Focused, "Hover must not steal native focus from the owner.");
        }
        internal Key Forward => Rtl ? Key.Left : Key.Right;
        internal Key Backward => Rtl ? Key.Right : Key.Left;
        internal void Press(Key key)
        {
            var target = Host.Focused ?? Scene; var args = new KeyEventArgs(key);
            target.OnKeyDown(args); target.OnKeyUp(new(key)); Assert.IsTrue(args.Handled);
        }
        internal void AssertFocus(DrawingMenuItem item)
            => Assert.AreSame(item, ((IDrawingScene)DrawingTree.GetVisualRoot(item)!).FocusedElement);
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); Menu.Dispose(); Before.Dispose(); }
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene, false)]
    [DataRow(DrawingPopupPresentationMode.Scene, true)]
    [DataRow(DrawingPopupPresentationMode.Native, false)]
    [DataRow(DrawingPopupPresentationMode.Native, true)]
    public void HoverMenuEndAndLogicalArrowsEnterNestedCommandsWithoutMovingTheTopHeader(DrawingPopupPresentationMode mode, bool rtl)
    {
        using var view = new HoverKeyboardMenu(mode, rtl); var invoked = 0; view.Png.Click += (_, _) => invoked++;
        view.HoverFile(); view.Press(Key.End); view.AssertFocus(view.Export);
        view.Press(view.Forward); Assert.IsTrue(view.Export.IsSubMenuOpen); Assert.IsFalse(view.Raster.IsSubMenuOpen, "One physical Right must enter only one new level."); view.AssertFocus(view.Raster);
        view.Press(view.Forward); Assert.IsTrue(view.Raster.IsSubMenuOpen); view.AssertFocus(view.Png);
        Assert.IsFalse(view.Edit.IsSubMenuOpen);
        view.Press(Key.Return); Assert.AreEqual(1, invoked); Assert.IsFalse(view.File.IsSubMenuOpen);
        Assert.AreSame(view.Before, view.Scene.FocusedElement);
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene, false)]
    [DataRow(DrawingPopupPresentationMode.Scene, true)]
    [DataRow(DrawingPopupPresentationMode.Native, false)]
    [DataRow(DrawingPopupPresentationMode.Native, true)]
    public void HoverMenuFirstArrowEntersThePopupAndBackwardEscapeRetireOneLevel(DrawingPopupPresentationMode mode, bool rtl)
    {
        using var view = new HoverKeyboardMenu(mode, rtl);
        view.HoverFile(); view.Press(view.Forward); view.AssertFocus(view.New); Assert.IsFalse(view.Edit.IsSubMenuOpen);
        view.Press(Key.End); view.Press(view.Forward); view.Press(view.Forward); view.AssertFocus(view.Png);
        // A native owner can remain the key recipient while child levels are open.
        // Its stale header focus must not redirect Left/Right to File/Edit.
        view.File.Focus(); Assert.AreSame(view.File, view.Scene.FocusedElement);
        view.Press(view.Backward); Assert.IsFalse(view.Raster.IsSubMenuOpen); Assert.IsTrue(view.Export.IsSubMenuOpen); view.AssertFocus(view.Raster);
        view.Press(view.Forward); view.AssertFocus(view.Png);
        view.Press(Key.Escape); Assert.IsFalse(view.Raster.IsSubMenuOpen); Assert.IsTrue(view.Export.IsSubMenuOpen);
        view.Press(Key.Escape); Assert.IsFalse(view.Export.IsSubMenuOpen); Assert.IsTrue(view.File.IsSubMenuOpen);
        view.Press(Key.Escape); Assert.IsFalse(view.File.IsSubMenuOpen); view.AssertFocus(view.File);
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene)]
    [DataRow(DrawingPopupPresentationMode.Native)]
    public void HoverMenuIgnoresHandledCompositionAndModifiedNavigationBeforeKeyboardEntry(DrawingPopupPresentationMode mode)
    {
        using var view = new HoverKeyboardMenu(mode, false); view.HoverFile();
        foreach (var args in new[] { new KeyEventArgs(Key.End) { Handled = true }, new KeyEventArgs(Key.End) { IsComposing = true },
                     new KeyEventArgs(Key.End, ModifierKeys.Ctrl), new KeyEventArgs(Key.Right, ModifierKeys.Alt), new KeyEventArgs(Key.Right, ModifierKeys.Shift) })
        { view.Scene.OnKeyDown(args); Assert.AreSame(view.Before, view.Scene.FocusedElement); Assert.IsTrue(view.File.IsSubMenuOpen); Assert.IsFalse(view.Edit.IsSubMenuOpen); }
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene, false)]
    [DataRow(DrawingPopupPresentationMode.Scene, true)]
    [DataRow(DrawingPopupPresentationMode.Native, false)]
    [DataRow(DrawingPopupPresentationMode.Native, true)]
    public void KeyboardMenuKeepsItsBranchAfterHoverExitBeforeOrAfterKeyboardTakeover(DrawingPopupPresentationMode mode, bool exitBeforeKey)
    {
        using var view = new HoverKeyboardMenu(mode, false);
        view.HoverFile(); view.Press(Key.End); view.Press(view.Forward); view.AssertFocus(view.Raster);
        var parent = (DrawingScene)DrawingTree.GetVisualRoot(view.Export)!;
        Assert.IsTrue(view.Scene.IsMouseOver(view.File), "The owner pointer is still on File while keyboard focus enters its child.");
        if (exitBeforeKey) view.Export.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        view.Press(Key.Home); view.AssertFocus(view.Raster);
        if (!exitBeforeKey) view.Export.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        parent.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(view.Export.IsSubMenuOpen, "A hover-close lease must not retire the keyboard-owned child menu.");
        view.AssertFocus(view.Raster); Assert.IsTrue(view.File.IsSubMenuOpen);

        // Replay actual native-surface exits as well as the retained row lease.
        // Keyboard ownership, not a fabricated pointer re-entry, keeps the family alive.
        var surfaces = new[] { view.Scene, parent, (DrawingScene)DrawingTree.GetVisualRoot(view.Raster)! }.Distinct().ToArray();
        foreach (var surface in surfaces) surface.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        foreach (var surface in surfaces) surface.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(view.File.IsSubMenuOpen); Assert.IsTrue(view.Export.IsSubMenuOpen); view.AssertFocus(view.Raster);
        view.Menu.Close(); Assert.IsFalse(view.File.IsSubMenuOpen); Assert.AreEqual(0, view.Host.Live.Count);
        Assert.AreSame(view.Before, view.Scene.FocusedElement);
    }

    [TestMethod]
    [DataRow(DrawingPopupPresentationMode.Scene)]
    [DataRow(DrawingPopupPresentationMode.Native)]
    public void PointerOnlyHoverMenuStillClosesAfterActualSceneExit(DrawingPopupPresentationMode mode)
    {
        using var view = new HoverKeyboardMenu(mode, false); view.HoverFile();
        Assert.IsFalse(view.File.OwnsMenuFocus);
        view.Scene.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        view.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsFalse(view.File.IsSubMenuOpen); Assert.AreSame(view.Before, view.Scene.FocusedElement);
        Assert.AreEqual(0, view.Host.Live.Count);
    }

    [TestMethod]
    public void NativeHoverMenuKeepsPointerPresenceAcrossFocusHandoff()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            scene.AnimationsEnabled=false;
            var menu=new DrawingMenu { SubMenuTrigger=DrawingMenuOpenTrigger.Hover };
            var top=new DrawingMenuItem { Header="File" };
            top.Items.Add(new DrawingMenuItem { Header="Run" }); menu.Items.Add(top);
            panel.Children.Add(menu); Layout(scene);
            var bounds=DrawingVisualGeometry.GetBounds(scene,top)!.Value;
            scene.OnPointerMoved(new(PointerPhase.Moved,PointerDeviceType.Mouse)
                { X=bounds.X+bounds.Width/2,Y=bounds.Y+bounds.Height/2 });
            Assert.IsTrue(top.IsSubMenuOpen);
            Assert.AreSame(scene,host.Focused, "Hover opening preserves the owner's native focus.");
            Assert.IsFalse(((IDrawingPopupInputPolicy)host.Live.Single().Popup).TakesFocusOnOpen);
            Assert.IsTrue(scene.IsMouseOver(top),"Moving native keyboard focus must not manufacture a pointer exit.");
            scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
            Assert.IsTrue(top.IsSubMenuOpen,"The hover-close timer must not close the menu while the pointer remains on its header.");
            scene.OnPointerExited(new(PointerPhase.Exited,PointerDeviceType.Mouse));
            scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
            Assert.IsFalse(top.IsSubMenuOpen,"A real pointer exit still dismisses the menu.");
            Assert.AreEqual(0,host.Live.Count);
        }
    }

    [TestMethod]
    public void NativeHoverMenuTracksPointerAcrossNestedSurfacesAndClearsAfterLastClose()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            scene.AnimationsEnabled=false;
            var menu=new DrawingMenu { SubMenuTrigger=DrawingMenuOpenTrigger.Hover };
            var top=new DrawingMenuItem { Header="File" };
            var branch=new DrawingMenuItem { Header="Export" };
            var leaf=new DrawingMenuItem { Header="PNG" };
            branch.Items.Add(leaf); top.Items.Add(branch); menu.Items.Add(top);
            panel.Children.Add(menu); Layout(scene);
            void Move(DrawingScene surface,IDrawingElement element)
            {
                var bounds=DrawingVisualGeometry.GetBounds(surface,element)!.Value;
                surface.OnPointerMoved(new(PointerPhase.Moved,PointerDeviceType.Mouse)
                    { X=bounds.X+bounds.Width/2,Y=bounds.Y+bounds.Height/2 });
            }
            Move(scene,top); var parent=host.Live.Single().Scene;
            scene.OnPointerExited(new(PointerPhase.Exited,PointerDeviceType.Mouse));
            Move(parent,branch); var child=host.Live.Single(surface => !ReferenceEquals(surface.Scene,parent)).Scene;
            Assert.AreSame(scene,host.Focused,"Nested hover must not activate an unfocused parent popup.");
            Assert.AreNotSame(parent,child); Assert.IsTrue(branch.IsSubMenuOpen);
            parent.OnPointerExited(new(PointerPhase.Exited,PointerDeviceType.Mouse));
            Move(child,leaf);
            scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
            parent.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
            Assert.IsTrue(top.IsSubMenuOpen); Assert.IsTrue(branch.IsSubMenuOpen);
            Assert.IsTrue(scene.IsMouseOver(leaf),"Pointer presence queries must follow the native peer scene.");
            host.Focus(null); menu.Close(false);
            Assert.AreEqual(0,host.Live.Count);
            Assert.IsFalse(scene.IsMouseOver(top)); Assert.IsFalse(parent.IsMouseOver(branch));
            Assert.IsFalse(leaf.IsDisposed,"Native surfaces only borrow menu content.");
        }
    }

    [TestMethod]
    public void NativeMenuKeyboardReturnsOneLevelAndCommandClosesBeforeExecution()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            var before=new DrawingButton { Content="Before" }; var menu=new DrawingMenu();
            var top=new DrawingMenuItem { Header="File" }; var branch=new DrawingMenuItem { Header="Export" };
            var nested=new DrawingMenuItem { Header=new DrawingBorder { Width=320,Height=30 } }; var leaf=new DrawingMenuItem { Header="PNG" };
            nested.Items.Add(leaf); branch.Items.Add(nested); top.Items.Add(branch); menu.Items.Add(top);
            panel.Children.Add(before); panel.Children.Add(menu); Layout(scene); before.Focus();
            top.OpenSubMenu(); Assert.AreEqual(1,host.Live.Count); Assert.IsTrue(top.IsSubMenuOpen);
            Assert.AreSame(branch,host.Focused!.FocusedElement);
            var parentWidth=host.Focused.LayoutRect.Width;
            host.Focused.OnKeyDown(new(Key.Right)); Assert.AreEqual(2,host.Live.Count);
            Assert.IsTrue(host.Focused!.LayoutRect.Width>parentWidth,"A native submenu must not be constrained by its parent's surface width.");
            host.Focused!.OnKeyDown(new(Key.Right)); Assert.AreEqual(3,host.Live.Count);
            Assert.AreSame(leaf,host.Focused!.FocusedElement);
            host.Focused.OnKeyDown(new(Key.Escape)); host.Advance(); Assert.AreEqual(2,host.Live.Count);
            Assert.AreSame(nested,host.Focused!.FocusedElement); Assert.IsTrue(top.IsSubMenuOpen);
            host.Focused.OnKeyDown(new(Key.Left)); host.Advance(); Assert.AreEqual(1,host.Live.Count);
            Assert.AreSame(branch,host.Focused!.FocusedElement);
            branch.OpenSubMenu(); nested.OpenSubMenu();
            var invoked=false;
            leaf.Command=new Command(()=> { Assert.IsTrue(host.Live.All(surface=>!surface.Popup.IsOpen)); Assert.IsFalse(top.IsSubMenuOpen); invoked=true; });
            leaf.OnClick(); host.Advance(); Assert.IsTrue(invoked); Assert.AreEqual(0,host.Live.Count); Assert.IsFalse(leaf.IsDisposed);
            top.OnPointerEntered(new(PointerPhase.Entered,PointerDeviceType.Mouse));
            Assert.IsFalse(top.IsSubMenuOpen,"Synthetic mouse re-entry after native focus restoration must not reopen a keyboard-dismissed menu.");
            top.OnPointerExited(new(PointerPhase.Exited,PointerDeviceType.Mouse));
            menu.SubMenuTrigger=DrawingMenuOpenTrigger.Hover;
            top.OnPointerEntered(new(PointerPhase.Entered,PointerDeviceType.Mouse));
            Assert.IsTrue(top.IsSubMenuOpen,"A real exit and re-entry must resume the configured hover trigger.");
        }
    }

    [TestMethod]
    public void NativeKeyboardEscapeWhileMouseStayedOnHeaderDoesNotReopenOnFocusReturn()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            scene.AnimationsEnabled=false;
            var menu=new DrawingMenu { SubMenuTrigger=DrawingMenuOpenTrigger.Hover };
            var top=new DrawingMenuItem { Header="File" }; var action=new DrawingMenuItem { Header="Run" };
            top.Items.Add(action); menu.Items.Add(top); panel.Children.Add(menu); Layout(scene);
            var bounds=DrawingVisualGeometry.GetBounds(scene,top)!.Value;
            var x=bounds.X+bounds.Width/2; var y=bounds.Y+bounds.Height/2;
            scene.OnPointerMoved(new(PointerPhase.Moved,PointerDeviceType.Mouse) { X=x,Y=y });
            Assert.IsTrue(top.IsSubMenuOpen); top.OpenSubMenu();
            Assert.AreSame(action,host.Focused!.FocusedElement);
            host.Focused.OnKeyDown(new(Key.Escape)); host.Advance();
            Assert.IsFalse(top.IsSubMenuOpen);
            scene.OnPointerEntered(new(PointerPhase.Entered,PointerDeviceType.Mouse) { X=x,Y=y });
            Assert.IsFalse(top.IsSubMenuOpen,"Focus restoration is not a physical mouse exit/re-entry.");
            scene.OnPointerExited(new(PointerPhase.Exited,PointerDeviceType.Mouse));
            scene.OnPointerMoved(new(PointerPhase.Moved,PointerDeviceType.Mouse) { X=x,Y=y });
            Assert.IsTrue(top.IsSubMenuOpen);
        }
    }

    [TestMethod]
    public void ExplicitNativeContextMenuCarriesItsSubmenuAndTabReturnsToSource()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            panel.PopupPresentationMode=DrawingPopupPresentationMode.Scene;
            var anchor=new DrawingButton { Content="Open" }; var after=new DrawingButton { Content="After" };
            var context=new DrawingContextMenu { PresentationMode=DrawingPopupPresentationMode.Native };
            var branch=new DrawingMenuItem { Header="Export" }; branch.Items.Add(new DrawingMenuItem { Header="PNG" }); context.Items.Add(branch);
            panel.Children.Add(anchor); panel.Children.Add(after); Layout(scene); anchor.Focus();
            Assert.IsTrue(context.Open(anchor)); branch.OpenSubMenu(); Assert.AreEqual(2,host.Live.Count);
            Assert.AreEqual(DrawingPopupPresentationMode.Native,((DrawingPopup)host.Live[1].Popup).PresentationMode);
            host.Focused!.OnKeyDown(new(Key.Tab)); host.Advance(); Assert.AreEqual(0,host.Live.Count); Assert.IsFalse(context.IsOpen);
            Assert.AreSame(scene,host.Focused);
        }
    }

    [TestMethod]
    public void NativePopupWithSceneChildConsumesOneEscapeAndRestoresOwnerFocus()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            var anchor=new DrawingButton { Content="Open" }; panel.Children.Add(anchor); Layout(scene); anchor.Focus();
            using var body=new DrawingButton { Content="Native content" };
            using var parent=new DrawingPopup { PresentationMode=DrawingPopupPresentationMode.Native, PlacementTarget=anchor, Content=body };
            parent.IsOpen=true; var native=host.Focused!; body.Focus();
            using var childBody=new DrawingButton { Content="Child" };
            using var child=new DrawingPopup { PresentationMode=DrawingPopupPresentationMode.Scene, PlacementTarget=body, Content=childBody };
            child.IsOpen=true; Assert.IsNotNull(child.MountedHost); Assert.IsTrue(childBody.Focus()); native.OnKeyDown(new(Key.Escape));
            Assert.IsFalse(child.IsOpen); Assert.IsTrue(parent.IsOpen);
            native.OnKeyDown(new(Key.Escape,isRepeat:true)); Assert.IsTrue(parent.IsOpen);
            native.OnKeyUp(new(Key.Escape));
            native.OnKeyDown(new(Key.Escape)); host.Advance();
            Assert.IsFalse(parent.IsOpen); Assert.AreSame(scene,host.Focused); Assert.AreSame(anchor,scene.FocusedElement);
        }
    }

    [TestMethod]
    public void NativeMenuTabLeavesWholeMenuAndF10ReturnsToOriginalTrigger()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            var before=new DrawingButton(); var after=new DrawingButton(); var menu=new DrawingMenu();
            var top=new DrawingMenuItem { Header="File" }; top.Items.Add(new DrawingMenuItem { Header="Run" }); menu.Items.Add(top);
            panel.Children.Add(before); panel.Children.Add(menu); panel.Children.Add(after); Layout(scene); before.Focus();
            scene.OnKeyDown(new(Key.F10)); scene.OnKeyDown(new(Key.Down)); Assert.AreEqual(1,host.Live.Count);
            host.Focused!.OnKeyDown(new(Key.Tab)); host.Advance(); Assert.AreSame(after,scene.FocusedElement);
            before.Focus(); scene.OnKeyDown(new(Key.F10)); scene.OnKeyDown(new(Key.Down));
            host.Focused!.OnKeyDown(new(Key.F10)); host.Advance(); Assert.AreEqual(0,host.Live.Count); Assert.AreSame(before,scene.FocusedElement);
        }
    }

    [TestMethod, DoNotParallelize, DataRow(false), DataRow(true)]
    public void NativePopupCloseCallbacksCannotStealANewNativePopupsFocus(bool afterUnmount)
    {
        TestAppContext.EnsureInitialized();
        using var oldNativeFocus = new Button(); using var nextNativeFocus = new Button();
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            scene.AnimationsEnabled=false;
            var trigger=new DrawingButton { Content="Open" }; panel.Children.Add(trigger); Layout(scene); trigger.Focus();
            using var oldBody=new DrawingButton(); using var nextBody=new DrawingButton();
            using var oldPopup=new DrawingPopup { PresentationMode=DrawingPopupPresentationMode.Native,PlacementTarget=trigger, Content=oldBody };
            using var nextPopup=new DrawingPopup { PresentationMode=DrawingPopupPresentationMode.Native,PlacementTarget=trigger, Content=nextBody };
            oldPopup.IsOpen=true; oldBody.Focus(); oldNativeFocus.OnGotFocus(EventArgs.Empty);
            Assert.IsTrue(oldPopup.IsOpen); Assert.IsTrue(host.Focused!.IsFocused);
            DrawingScene? nextScene=null;
            void OpenNext(object? _,EventArgs e)
            {
                nextPopup.IsOpen=true; nextBody.Focus(); nextScene=host.Focused;
                // The next platform surface acknowledges focus while the retiring
                // owner's scene still remembers its original trigger.
                nextNativeFocus.OnGotFocus(EventArgs.Empty);
            }
            if(afterUnmount) oldPopup.Closed+=OpenNext; else oldPopup.Closing+=OpenNext;
            oldPopup.Close();
            Assert.IsFalse(oldPopup.IsOpen); Assert.IsTrue(nextPopup.IsOpen);
            Assert.AreSame(nextScene,host.Focused,"The old popup must not reactivate its original owner after a new native focus receipt.");
            Assert.AreSame(nextBody,nextScene!.FocusedElement); Assert.IsTrue(nextBody.IsFocused);
            Assert.AreSame(nextNativeFocus,View.CurrentlyFocusedView);
            nextPopup.Close(false);
        }
    }

    [TestMethod, DoNotParallelize]
    public void NativePopupCloseCallbackDoesNotRestoreOverAnOutsideNativeControl()
    {
        TestAppContext.EnsureInitialized();
        using var oldNativeFocus=new Button(); using var outsideNativeFocus=new Button();
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            scene.AnimationsEnabled=false;
            var trigger=new DrawingButton(); panel.Children.Add(trigger); Layout(scene); trigger.Focus();
            using var popup=new DrawingPopup { PresentationMode=DrawingPopupPresentationMode.Native,PlacementTarget=trigger,Content=new DrawingButton() };
            popup.IsOpen=true; ((DrawingButton)popup.Content!).Focus(); oldNativeFocus.OnGotFocus(EventArgs.Empty);
            Assert.IsTrue(popup.IsOpen); Assert.IsTrue(host.Focused!.IsFocused);
            popup.Closing+=(_,_)=>{ host.Focus(null); outsideNativeFocus.OnGotFocus(EventArgs.Empty); };
            popup.Close();
            Assert.IsFalse(popup.IsOpen); Assert.IsNull(host.Focused,"Closing must not activate a drawing scene over the newly focused native control.");
            Assert.AreSame(outsideNativeFocus,View.CurrentlyFocusedView);
        }
    }

    [TestMethod]
    public void NativeChildKeyboardStaysInsideItsOwnerModalAndReturnsFocus()
    {
        var (scene, panel, host) = Create(); using (scene)
        using (var styles = AntDesignStyles.Attach(scene))
        {
            var anchor = new DrawingButton { Content = "Open" }; panel.Children.Add(anchor); Layout(scene); anchor.Focus();
            using var trigger = new DrawingButton { Content = "Native child" };
            using var drawer = new DrawingDrawer { Content = trigger }; Assert.IsTrue(drawer.Show(anchor)); trigger.Focus();
            var input = new DrawingTextBox { UseSystemSoftKeyboard = false };
            var keyboard = new DrawingSoftKeyboard { Mode = SoftKeyboardMode.Latin };
            var content = new DrawingStack(); content.Children.Add(input); content.Children.Add(keyboard);
            using var child = new DrawingPopup { PlacementTarget = trigger, PresentationMode = DrawingPopupPresentationMode.Native, Content = content };
            child.IsOpen = true;
            Assert.IsTrue(drawer.IsOpen, "Native focus handoff must preserve the owning scene overlay.");
            Assert.IsTrue(child.IsOpen); Assert.HasCount(1, host.Live); input.Focus();
            var key = new SoftKeyboardKey("a"); Assert.IsTrue(keyboard.PressKeyCommand.CanExecute(key)); keyboard.PressKeyCommand.Execute(key);
            Assert.AreEqual("a", input.Text);
            keyboard.Target = new DrawingTextBox(); Assert.IsFalse(keyboard.PressKeyCommand.CanExecute(key)); keyboard.Target = null;
            host.Focused!.OnKeyDown(new(Key.Escape)); host.Advance();
            Assert.IsFalse(keyboard.IsOpen); Assert.IsTrue(child.IsOpen); Assert.IsTrue(drawer.IsOpen); Assert.AreSame(input,host.Focused!.FocusedElement);
            host.Focused.OnKeyUp(new(Key.Escape)); host.Focused.OnKeyDown(new(Key.Escape)); host.Advance();
            Assert.IsFalse(child.IsOpen); Assert.IsTrue(drawer.IsOpen); Assert.AreSame(trigger, scene.FocusedElement);
            Assert.AreSame(scene, host.Focused); Assert.IsFalse(keyboard.PressKeyCommand.CanExecute(key));
        }
    }

    [TestMethod]
    public void MissingNativeCapabilityRollsBackPickerAndMenuRequests()
    {
        var (scene,panel,_)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            scene.SetPopupSurfaceHost(null);
            var combo=new DrawingComboBox { ItemsSource=new[]{"A","B"} }; var menu=new DrawingMenu();
            var top=new DrawingMenuItem { Header="File" }; top.Items.Add(new DrawingMenuItem { Header="Run" }); menu.Items.Add(top);
            panel.Children.Add(combo); panel.Children.Add(menu); Layout(scene);
            Assert.ThrowsExactly<NotSupportedException>(()=>combo.IsDropDownOpen=true);
            Assert.IsFalse(combo.IsDropDownOpen);
            Assert.ThrowsExactly<NotSupportedException>(()=>top.IsSubMenuOpen=true);
            Assert.IsFalse(top.IsSubMenuOpen);
        }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void NativePickerAndThreeLevelMenuLifecyclePerformance()
    {
        var (scene,panel,host)=Create(); using(scene)
        using(var styles=AntDesignStyles.Attach(scene))
        {
            var combo=new DrawingComboBox { Width=250,ItemsSource=Enumerable.Range(0,80).Select(i=>"Option "+i).ToArray() };
            var menu=new DrawingMenu(); var top=new DrawingMenuItem { Header="File" }; var branch=new DrawingMenuItem { Header="Export" };
            var nested=new DrawingMenuItem { Header="Format" }; nested.Items.Add(new DrawingMenuItem { Header="PNG" }); branch.Items.Add(nested); top.Items.Add(branch); menu.Items.Add(top);
            panel.Children.Add(combo); panel.Children.Add(menu); Layout(scene);
            var sessions=new List<double>(400);
            void Cycle(bool measure=false)
            {
                var start=Stopwatch.GetTimestamp();
                void Record() { var now=Stopwatch.GetTimestamp(); if(measure) sessions.Add(Stopwatch.GetElapsedTime(start,now).TotalMilliseconds); start=now; }
                host.Focus(scene); combo.Focus(); combo.IsDropDownOpen=true; combo.IsDropDownOpen=false; Record();
                top.OpenSubMenu(); Record(); branch.OpenSubMenu(); Record();
                nested.OpenSubMenu(); menu.Close(); host.Advance(); Record(); Assert.AreEqual(0,host.Live.Count);
            }
            for(var i=0;i<5;i++) Cycle();
            var elapsed=new double[100]; var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<elapsed.Length;i++) { var watch=Stopwatch.StartNew(); Cycle(measure:true); elapsed[i]=watch.Elapsed.TotalMilliseconds; }
            var bytes=(GC.GetAllocatedBytesForCurrentThread()-before)/elapsed.Length; Array.Sort(elapsed);
            sessions.Sort(); var sessionP95=sessions[(int)(sessions.Count*.95)-1];
            Console.WriteLine($"1200x800 DIP, 80 picker options + 3 menu levels,100 cycles (4 popup sessions/cycle): cycle P95={elapsed[94]:F3}ms,max={elapsed[^1]:F3}ms; session P95={sessionP95:F3}ms,max={sessions[^1]:F3}ms,allocation/cycle={bytes},allocation/session={bytes/4}; excludes native paint.");
            Assert.IsLessThan(25d,sessionP95,"Measure the existing 25ms per-popup budget for each operation, rather than averaging four different operations.");
            Assert.IsLessThan(100d,elapsed[94],"A cycle performs four sequential popup operations.");
            Assert.IsLessThan(1_000_000L,bytes/4,"Retain the existing 1MB per-popup budget; a cycle creates four popup sessions.");
        }
    }

    [TestMethod,DataRow(DrawingPopupPresentationMode.Scene),DataRow(DrawingPopupPresentationMode.Native)]
    public void SelectRowsSpanTheDropdownWidth(DrawingPopupPresentationMode mode)
    {
        TestSnapshots.Capture(1200, 800, drawing =>
        {
            var (scene,panel,host)=Create(); using(scene)
            using(var styles=AntDesignStyles.Attach(scene))
            {
                scene.AnimationsEnabled=false; panel.PopupPresentationMode=mode;
                var combo=new DrawingComboBox { Width=340,ItemsSource=new[]{"上海 Shanghai","北京 Beijing","杭州 Hangzhou"},SelectedIndex=1 };
                panel.Children.Add(combo); Layout(scene);
                var renderer=scene.CreateRenderer(); var surface=new PopupFrameSurface(drawing); renderer.Attach(surface); renderer.Resize(surface.Info);
                try
                {
                    combo.IsDropDownOpen=true; renderer.Render(new(1,TimeSpan.Zero,TimeSpan.Zero)); renderer.Render(new(2,TimeSpan.FromMilliseconds(16),TimeSpan.FromMilliseconds(16)));
                    var popup=combo.DropDownPopup.LayoutRect.Width;
                    var row=DrawingTemplatedControl.EnumerateGeneratedTree(combo.DropDownList).OfType<DrawingListBoxItem>().First(item=>item.IsVisible);
                    Assert.AreEqual(340d,popup,0.5);
                    Assert.IsTrue(row.LayoutRect.Width>=popup-24,$"Rows span the dropdown ({row.LayoutRect.Width} of {popup}), so the selected row highlights the full width.");
                }
                finally { combo.IsDropDownOpen=false; renderer.Detach(); }
            }
        });
    }
}
