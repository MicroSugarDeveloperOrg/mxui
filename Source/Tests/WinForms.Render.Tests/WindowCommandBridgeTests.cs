using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public class WindowCommandBridgeTests
{
    [TestMethod]
    [Timeout(20000)]
    public void WindowMessageFilterDeletesEditableComboInputAndKeepsEditorFocused() => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        var app = new CommandApplication();
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() =>
            {
                var provider = new ViewHandlerProvider(); provider.RegisterRenderSample(() => new WinFormsRenderSurfaceHost()); return provider;
            }).Build();
        try
        {
            using var window = new MicroSugar.Mxui.Window(); using var scene = new DrawingScene(null);
            using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
            using var combo = new DrawingComboBox { IsEditable = true, ItemsSource = new[] { "Alpha", "Alpine" } };
            scene.Children.Add(combo);
            using var host = new DrawingContentView(scene); window.Content = host;
            scene.Arrange(new Rect(0, 0, 400, 300)); combo.Arrange(new Rect(0, 0, 220, 32));
            host.OnGotFocus(EventArgs.Empty);
            var editor = combo.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox"); Assert.IsTrue(editor.Focus());
            var surface = (Control)host.Handler!.PlatformView!.View!;
            var keyPress = typeof(Control).GetMethod("OnKeyPress", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            keyPress.Invoke(surface, new object[] { new KeyPressEventArgs('a') }); Assert.AreEqual("a", editor.Text);
            var filter = (IMessageFilter)window.Handler!;
            var message = Message.Create(surface.Handle, 0x0100, (IntPtr)(int)Keys.Back, IntPtr.Zero);
            Assert.IsTrue(filter.PreFilterMessage(ref message)); Assert.AreEqual("", editor.Text); Assert.AreEqual("", combo.Text);
            Assert.AreSame(editor, scene.FocusedElement);
            keyPress.Invoke(surface, new object[] { new KeyPressEventArgs('a') }); editor.Selection = new(0, editor.Text.Length);
            message = Message.Create(surface.Handle, 0x0100, (IntPtr)(int)Keys.Delete, IntPtr.Zero);
            Assert.IsTrue(filter.PreFilterMessage(ref message)); Assert.AreEqual("", editor.Text);
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });
    [TestMethod]
    [DataRow("wheel")]
    [DataRow("focus")]
    [DataRow("scrollbar")]
    public void NativeGalleryScrollingThenClickingVisibleItemRetainsOffset(string input) => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        var app = new CommandApplication();
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() =>
            {
                var provider = new ViewHandlerProvider(); provider.RegisterRenderSample(() => new WinFormsRenderSurfaceHost()); return provider;
            }).Build();
        try
        {
            using var window = new RenderSampleGalleryWindow();
            window.ClientWidth = 1000; window.ClientHeight = 650;
            void Layout()
            {
                window.GalleryShell.InvalidateMeasure();
                window.GalleryShell.Measure(1000, 650);
                window.GalleryShell.Arrange(new Rect(0, 0, 1000, 650));
            }
            Layout();
            var native = (System.Windows.Forms.Panel)window.CategoryScroll.Handler!.PlatformView!.View!;
            var wheel = typeof(Control).GetMethod("OnMouseWheel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var wndProc = typeof(Control).GetMethod("WndProc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            // Exercise ScrollableControl's own wheel/focus paths, rather than sending a
            // synthetic Core offset or manually raising the scrollbar's Scroll event.
            for (var round = 0; round < 8; round++)
            {
                if (input == "focus")
                {
                    var target = window.CategoryNavigation.Children[round % 2 == 0 ? 28 : 18];
                    native.ScrollControlIntoView((Control)target.Handler!.PlatformView!.View!);
                }
                else if (input == "wheel")
                {
                    foreach (var delta in new[] { -120, -120, -120, 120, -120 })
                        wheel.Invoke(native, new object[] { new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, delta) });
                }
                else
                {
                    // WM_VSCROLL / SB_PAGEDOWN or SB_PAGEUP, through the native
                    // scrollbar handler (no synthetic Scroll event).
                    var message = Message.Create(native.Handle, 0x0115, (IntPtr)(round % 2 == 0 ? 3 : 2), IntPtr.Zero);
                    wndProc.Invoke(native, new object[] { message });
                }
                var offset = native.VerticalScroll.Value;
                var logicalOffset = offset * 96d / native.DeviceDpi;
                if (round == 0) Assert.IsTrue(offset > 0);
                var button = window.CategoryNavigation.Children.Cast<MicroSugar.Mxui.Button>().First(item =>
                    window.CategoryNavigation.LayoutRect.Y + item.LayoutRect.Top >= logicalOffset + 1 &&
                    window.CategoryNavigation.LayoutRect.Y + item.LayoutRect.Bottom < logicalOffset + window.CategoryScroll.EffectiveViewportHeight - 1);
                button.OnClick();
                Layout();
                Assert.AreEqual(offset, native.VerticalScroll.Value,
                    "Clicking a fully visible directory item must not move the native viewport.");
                Assert.AreEqual(logicalOffset, window.CategoryScroll.VerticalOffset, 0.001);
            }
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    [TestMethod]
    public void NativeProgrammaticTwoAxisScrollPublishesOnlyCommittedOffsets() => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        var app = new CommandApplication();
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() =>
            {
                var provider = new ViewHandlerProvider(); provider.RegisterRenderSample(() => new WinFormsRenderSurfaceHost()); return provider;
            }).Build();
        try
        {
            using var window = new MicroSugar.Mxui.Window();
            using var scroll = new MicroSugar.Mxui.ScrollViewer();
            using var content = new MicroSugar.Mxui.StackPanel { Width = 1500, Height = 1500 };
            scroll.Children.Add(content); window.Content = scroll;
            scroll.Measure(300, 200); scroll.Arrange(new Rect(0, 0, 300, 200));
            var native = (System.Windows.Forms.Panel)scroll.Handler!.PlatformView!.View!;
            var changes = new List<(double X, double Y)>();
            scroll.ScrollOffsetChanged += (_, _) => changes.Add((scroll.HorizontalOffset, scroll.VerticalOffset));
            foreach (var position in new[] { (125d, 250d), (220d, 350d), (0d, 0d) })
            {
                changes.Clear(); scroll.ScrollTo(position.Item1, position.Item2);
                CollectionAssert.AreEqual(new[] { position }, changes,
                    "Native content movement must not publish a half-applied programmatic scroll.");
                Assert.AreEqual((int)Math.Round(position.Item1 * native.DeviceDpi / 96d, MidpointRounding.AwayFromZero), native.HorizontalScroll.Value);
                Assert.AreEqual((int)Math.Round(position.Item2 * native.DeviceDpi / 96d, MidpointRounding.AwayFromZero), native.VerticalScroll.Value);
            }
            changes.Clear(); scroll.ScrollTo(0, 0); Assert.AreEqual(0, changes.Count);
            var wheel = typeof(Control).GetMethod("OnMouseWheel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            wheel.Invoke(native, new object[] { new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, -120) });
            Assert.AreEqual(1, changes.Count, "Content movement and MouseWheel must report one committed offset change.");
            Assert.AreEqual(native.VerticalScroll.Value * 96d / native.DeviceDpi, scroll.VerticalOffset, 0.001);
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    [TestMethod]
    public void NativeGalleryDirectoryRetainsOffsetWhenPagesInvalidateGridLayout() => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        var app = new CommandApplication();
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() =>
            {
                var provider = new ViewHandlerProvider(); provider.RegisterRenderSample(() => new WinFormsRenderSurfaceHost()); return provider;
            }).Build();
        try
        {
            using var window = new RenderSampleGalleryWindow();
            window.ClientWidth = 1000; window.ClientHeight = 650;
            void Layout()
            {
                window.GalleryShell.InvalidateMeasure();
                window.GalleryShell.Measure(1000, 650);
                window.GalleryShell.Arrange(new Rect(0, 0, 1000, 650));
            }
            Layout();
            var native = (System.Windows.Forms.Panel)window.CategoryScroll.Handler!.PlatformView!.View!;
            window.CategoryScroll.ScrollTo(0, 900);
            var offset = native.VerticalScroll.Value;
            var logicalOffset = window.CategoryScroll.VerticalOffset;
            Assert.IsTrue(offset > 0);
            foreach (var category in new[] { 20, 21, 27 })
            {
                ((MicroSugar.Mxui.Button)window.CategoryNavigation.Children[category]).OnClick();
                Layout();
                Assert.AreEqual(logicalOffset, window.CategoryScroll.VerticalOffset);
                Assert.AreEqual(offset, native.VerticalScroll.Value,
                    "Remeasure must preserve the real native scroll position as well as the Core value.");
            }
            ((MicroSugar.Mxui.Button)window.CategoryNavigation.Children[^1]).OnClick();
            Layout();
            Assert.IsTrue(native.VerticalScroll.Value > offset, "Selecting an offscreen button must scroll it into view.");
            var viewport = window.CategoryScroll.EffectiveViewportHeight;
            if (viewport <= 0) viewport = window.CategoryScroll.ViewportHeight;
            var last = ((MicroSugar.Mxui.Button)window.CategoryNavigation.Children[^1]).LayoutRect;
            Assert.IsTrue(window.CategoryNavigation.LayoutRect.Y + last.Bottom <= window.CategoryScroll.VerticalOffset + viewport + 1);
            window.OverviewPage.OnClick(); Layout();
            Assert.AreEqual(0, native.VerticalScroll.Value);
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void WindowMessageFilterRoutesOnlyFocusedSurfaceAndHonorsIme(bool skia) => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        var app = new CommandApplication();
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() =>
            {
                var provider = new ViewHandlerProvider(); provider.RegisterRenderSample(() => new WinFormsRenderSurfaceHost()); return provider;
            }).Build();
        try
        {
            using var window = new MicroSugar.Mxui.Window(); using var panel = new MicroSugar.Mxui.StackPanel(); window.Content = panel;
            using var firstScene = new DrawingScene(null); using var secondScene = new DrawingScene(null);
            using var firstButton = new DrawingButton(); using var secondButton = new DrawingButton();
            firstScene.Children.Add(firstButton); secondScene.Children.Add(secondButton);
            Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorator = skia ? renderer => renderer.UseSecondEngine() : null;
            using var firstHost = new DrawingContentView(firstScene, decorator); using var secondHost = new DrawingContentView(secondScene, decorator);
            panel.Children.Add(firstHost); panel.Children.Add(secondHost);
            var firstCount = 0; var secondCount = 0; var global = 0;
            KeyBinding Shortcut(Action action) => new() { Gesture = new(Key.F6), Command = new Command(action) };
            firstScene.InputBindings.Add(Shortcut(() => firstCount++)); secondScene.InputBindings.Add(Shortcut(() => secondCount++)); window.InputBindings.Add(Shortcut(() => global++));
            var filter = (IMessageFilter)window.Handler!;
            bool Dispatch(MicroSugar.Mxui.View host)
            {
                var control = (Control)host.Handler!.PlatformView!.View!;
                var message = Message.Create(control.Handle, 0x0100, (IntPtr)(int)Keys.F6, IntPtr.Zero);
                return filter.PreFilterMessage(ref message);
            }
            // Native focus notification drives the actual Render handler, including its scene lease.
            firstHost.OnGotFocus(EventArgs.Empty); Assert.IsTrue(Dispatch(firstHost));
            Assert.AreEqual(1, firstCount); Assert.AreEqual(0, secondCount); Assert.AreEqual(0, global);
            secondHost.OnGotFocus(EventArgs.Empty); Assert.IsTrue(Dispatch(secondHost)); Assert.AreEqual(1, secondCount);
            secondScene.InputBindings.Clear(); Assert.IsTrue(Dispatch(secondHost)); Assert.AreEqual(1, global);

            using var editor = new DrawingTextBox(); secondScene.Children.Clear(); secondScene.Children.Add(editor);
            secondScene.Arrange(new Rect(0, 0, 240, 80)); Assert.IsTrue(editor.Focus());
            // No paint yet: IME start must not depend on the first rendered caret.
            var surface = (Control)secondHost.Handler!.PlatformView!.View!;
            var start = Message.Create(surface.Handle, 0x010D, IntPtr.Zero, IntPtr.Zero);
            var composition = (IKeyboardCompositionSource)secondHost.Handler!;
            _ = System.Windows.Forms.Application.FilterMessage(ref start);
            Assert.IsFalse(composition.IsComposing, "A queue-filter pass must not observe IME start before WndProc receives it.");
            SendMessageW(surface.Handle, 0x010D, IntPtr.Zero, IntPtr.Zero);
            Assert.IsTrue(composition.IsComposing, "The surface must report IME start before preedit.");
            Assert.IsFalse(Dispatch(secondHost), "IME start must reserve shortcuts even before nonempty preedit is published.");
            Assert.AreEqual(1, global);
            SendMessageW(surface.Handle, 0x010E, IntPtr.Zero, IntPtr.Zero);
            Assert.IsTrue(Dispatch(secondHost)); Assert.AreEqual(2, global);
            _ = System.Windows.Forms.Application.FilterMessage(ref start);
            Assert.IsFalse(composition.IsComposing, "Filtering alone must not restart a completed composition.");
            secondHost.Dispose(); Assert.IsFalse(secondScene.IsDisposed);
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    [System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [TestMethod]
    public void ClosedWindowFilterDoesNotRecreateDisposedNativeHandle() => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).UseWinForms().Build();
        try
        {
            using var window = new MicroSugar.Mxui.Window();
            var form = (Form)window.Handler!.PlatformView!.View!;
            var filter = (IMessageFilter)window.Handler;
            form.Show(); window.Close();
            Assert.IsTrue(form.IsDisposed);
            using var other = new Form();
            var message = Message.Create(other.Handle, 0x0101, (nint)(int)Keys.Menu, nint.Zero);
            Assert.IsFalse(filter.PreFilterMessage(ref message));
            _ = System.Windows.Forms.Application.FilterMessage(ref message);
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });
    [TestMethod]
    [Timeout(20000)]
    public void PopupMessageFilterRoutesOnlyItsOwnChildKeyboardAndStopsAfterClose() => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        var app = new CommandApplication();
        ApplicationBuilder.UseMxuiApp(() => app).UseWinForms().UseRender().Build();
        try
        {
            using var window = new MicroSugar.Mxui.Window { ClientWidth = 600, ClientHeight = 400 };
            using var ownerScene = new DrawingScene(null);
            using var owner = new DrawingContentView(ownerScene);
            window.Content = owner;
            using var scene = new DrawingScene(null);
            using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
            using var editor = new DrawingTextBox { Text = "ab" };
            scene.Content = editor;
            using var child = new DrawingContentView(scene);
            using var popup = new MicroSugar.Mxui.Popup
                { PlacementTarget = owner, Child = child, StaysOpen = true, Width = 300, Height = 100 };
            var form = (Form)window.Handler!.PlatformView!.View!;
            form.Show();
            owner.Measure(600,400); owner.Arrange(new Rect(0,0,600,400));
            popup.Measure(300,100); popup.Arrange(new Rect(0,0,300,100)); popup.Open();
            Assert.IsTrue(popup.IsOpen);
            child.OnGotFocus(EventArgs.Empty); Assert.IsTrue(editor.Focus());
            editor.Selection = new(2,0);
            var surface = (Control)child.Handler!.PlatformView!.View!;
            var filter = (IMessageFilter)popup.Handler!;
            var message = Message.Create(surface.Handle,0x0100,(nint)(int)Keys.Back,nint.Zero);
            Assert.IsTrue(System.Windows.Forms.Application.FilterMessage(ref message)); Assert.AreEqual("a",editor.Text);
            var unrelated = Message.Create(form.Handle,0x0100,(nint)(int)Keys.Back,nint.Zero);
            Assert.IsFalse(filter.PreFilterMessage(ref unrelated)); Assert.AreEqual("a",editor.Text);
            popup.Close(); Assert.IsFalse(filter.PreFilterMessage(ref message));
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [Timeout(20000)]
    public void NativePickerRetainsNativeEditorFocusAndMenuTransfersItToItsOwnSurface(bool galleryTheme, bool hoverBeforeClick) => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        MxuiApplication app = galleryTheme ? new MicroSugar.Mxui.GallerySample.GallerySampleApp() : new CommandApplication();
        var hosts = new List<WinFormsRenderSurfaceHost>();
        ApplicationBuilder.UseMxuiApp(() => app).UseWinForms().UseRender(options => options.Register(
            new RenderBackendRegistration("WinForms:PopupFocusTest",RenderDrawingMode.Software,_ =>
            { var host=new WinFormsRenderSurfaceHost(); hosts.Add(host); return host; }))).Build();
        try
        {
            var size = galleryTheme ? new Size(1000, 800) : new Size(600, 400);
            using var window = new MicroSugar.Mxui.Window { ClientWidth = size.Width, ClientHeight = size.Height };
            using var scene = new DrawingScene(null);
            using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
            using var appearance = galleryTheme ? MicroSugar.Mxui.GallerySample.GalleryAppearance.Create().AttachScope(scene) : null;
            if (galleryTheme) scene.Resources.MergedDictionaries.Add(app.Resources);
            var stack = new DrawingStack { PopupPresentationMode = DrawingPopupPresentationMode.Native };
            var automatic = new DrawingAutoCompleteBox { Width = 280, ItemsSource = new[] { "Alpha", "Alpine", "Beta" } };
            var menu = new DrawingMenu(); var top = new DrawingMenuItem { Header = "File" };
            var branch = new DrawingMenuItem { Header = "Export" }; var leaf = new DrawingMenuItem { Header = "Images" };
            leaf.Items.Add(new DrawingMenuItem { Header = "PNG" });
            leaf.Items.Add(new DrawingMenuItem { Header = "Unavailable", IsEnabled = false });
            branch.Items.Add(leaf); top.Items.Add(branch); menu.Items.Add(top);
            var after = new DrawingButton { Content = "After" };
            stack.Children.Add(automatic); stack.Children.Add(menu); stack.Children.Add(after); scene.Content = stack;
            if (galleryTheme)
            {
                var page = new MicroSugar.Mxui.GallerySample.PopupPage(new MicroSugar.Mxui.GallerySample.ViewModels.Pages.PopupPageViewModel());
                scene.Content = new DrawingScrollViewer { Content = page };
                static IEnumerable<IDrawingElement> Walk(IDrawingElement element)
                { yield return element; if(element is IDrawingContainer container) foreach(var child in container.Children) foreach(var node in Walk(child)) yield return node; }
                automatic = Walk(page).OfType<DrawingAutoCompleteBox>().Single();
                menu = Walk(page).OfType<DrawingMenu>().Single();
                after = Walk(page).OfType<DrawingButton>().Single(button => button.Flyout is DrawingMenuFlyout);
                top = (DrawingMenuItem)menu.Items[0]; branch = (DrawingMenuItem)top.Items[1]; leaf = (DrawingMenuItem)branch.Items[0];
            }
            using var owner = new DrawingContentView(scene); window.Content = owner;
            var form = (Form)window.Handler!.PlatformView!.View!; window.Show();
            owner.Measure(size.Width, size.Height); owner.Arrange(new Rect(size));
            var surface = (Control)owner.Handler!.PlatformView!.View!;
            // The fixture can be occluded. Use the native WM_PRINT paint path so
            // the owner's frame queue can flush pending popup placement work.
            using var backing = new System.Drawing.Bitmap(surface.ClientSize.Width, surface.ClientSize.Height);
            void PaintSource() => surface.DrawToBitmap(backing, surface.ClientRectangle);
            PaintSource();
            owner.Focus(); var editor = (DrawingTextBox)automatic.EditorPart!; Assert.IsTrue(editor.Focus());
            editor.Text = "Al";
            Assert.IsTrue(automatic.IsDropDownOpen); Assert.IsTrue(surface.Focused,"Suggestion opening must restore actual source HWND focus.");
            var keyPress = typeof(Control).GetMethod("OnKeyPress", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            editor.Selection = new(2,0); keyPress.Invoke(surface,new object[] { new KeyPressEventArgs('p') });
            Assert.AreEqual("Alp",automatic.Text);
            automatic.DropDownPopup.CloseImmediately();
            MouseEventArgs MenuPointer()
            {
                top.BringIntoView(new Rect(0, 0, top.LayoutRect.Width, top.LayoutRect.Height + 100));
                Assert.IsTrue(WaitForWindow(() => DrawingSemanticTree.GetBounds(scene, top) is { Width: > 1 } visible &&
                    visible.Height >= top.LayoutRect.Height - 1, PaintSource),
                    "The native pointer must start over a visible menu header.");
                var bounds = DrawingSemanticTree.GetBounds(scene, top)!.Value;
                return new MouseEventArgs(MouseButtons.Left, 1,
                    (int)((bounds.X + bounds.Width / 2) * surface.DeviceDpi / 96),
                    (int)((bounds.Y + bounds.Height / 2) * surface.DeviceDpi / 96), 0);
            }
            var mouse = MenuPointer();
            var down=typeof(Control).GetMethod("OnMouseDown",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
            var up=typeof(Control).GetMethod("OnMouseUp",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
            if (hoverBeforeClick)
            {
                typeof(Control).GetMethod("OnMouseMove",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!
                    .Invoke(surface,new object[]{new MouseEventArgs(MouseButtons.None,0,mouse.X,mouse.Y,0)});
                Assert.IsTrue(WaitForWindow(() => top.IsSubMenuOpen), "The Gallery theme opens the native popup on hover before the click.");
                // A real click on the owner first activates it, unlike invoking MouseDown alone.
                form.Activate(); surface.Focus();
            }
            down.Invoke(surface,new object[]{mouse}); System.Windows.Forms.Application.DoEvents();
            up.Invoke(surface,new object[]{mouse}); System.Windows.Forms.Application.DoEvents();
            PaintSource();
            var popupScene = DrawingTree.GetVisualRoot(branch) as DrawingScene;
            Assert.IsNotNull(popupScene); Assert.AreNotSame(scene,popupScene);
            Console.WriteLine($"Menu scene={popupScene.LayoutRect},focusable={popupScene.Focusable},focused={popupScene.IsFocused},logical={popupScene.FocusedElement?.GetType().Name}; row={branch.LayoutRect},desired={branch.DesiredSize},template={branch.TemplateNameScope is not null},opacity={branch.Opacity},focus={branch.IsFocused}");
            Assert.AreSame(top.Items[0], popupScene.FocusedElement, "Opening must focus the first usable popup row.");
            if (!ReferenceEquals(branch,popupScene.FocusedElement)) NativeKey(Keys.Down);
            Assert.AreSame(branch,popupScene.FocusedElement,"Opening a menu must establish its own logical keyboard focus.");
            Assert.IsTrue(popupScene.IsFocused,"The native menu surface must own keyboard focus.");
            Assert.IsTrue(WaitForWindow(() => branch.LayoutRect.Width > 60 && branch.LayoutRect.Height >= 30, PaintSource),
                $"The menu must measure styled rows before accepting input. Actual row: {branch.LayoutRect}.");
            void NativeKey(Keys key)
            {
                Control? FocusedSurface() => hosts.Select(host => host.PlatformView.View).OfType<Control>()
                    .SingleOrDefault(control => control.Focused);
                Assert.IsTrue(WaitForWindow(() => FocusedSurface() is not null), $"No drawing HWND had focus before {key}.");
                var message = Message.Create(FocusedSurface()!.Handle, 0x0100, (nint)(int)key, nint.Zero);
                Assert.IsTrue(System.Windows.Forms.Application.FilterMessage(ref message), "Popup keyboard commands must route through the native message filter.");
                Assert.IsTrue(WaitForWindow(() => FocusedSurface() is not null, PaintSource),
                    $"No drawing HWND regained focus after {key}. Source logical focus={scene.FocusedElement?.GetType().Name}, " +
                    $"scene focused={scene.IsFocused}, active owner={ReferenceEquals(Form.ActiveForm, form)}, menu open={top.IsSubMenuOpen}.");
                var released = Message.Create(FocusedSurface()!.Handle, 0x0101, (nint)(int)key, nint.Zero);
                _ = System.Windows.Forms.Application.FilterMessage(ref released);
            }
            NativeKey(Keys.Right);
            var leafScene = DrawingTree.GetVisualRoot(leaf) as DrawingScene;
            Assert.IsNotNull(leafScene); Assert.AreSame(leaf,leafScene.FocusedElement);
            NativeKey(Keys.Left);
            Assert.IsTrue(popupScene.IsFocused); Assert.AreSame(branch,popupScene.FocusedElement);
            Assert.IsTrue(top.IsSubMenuOpen); Assert.IsFalse(branch.IsSubMenuOpen);
            NativeKey(Keys.Right);
            Assert.AreSame(leaf,leafScene.FocusedElement);
            NativeKey(Keys.Escape); Assert.IsTrue(popupScene.IsFocused); Assert.AreSame(branch,popupScene.FocusedElement);
            Assert.IsTrue(top.IsSubMenuOpen); Assert.IsFalse(branch.IsSubMenuOpen);
            NativeKey(Keys.Tab); Assert.IsFalse(top.IsSubMenuOpen); Assert.IsTrue(scene.IsFocused);
            Assert.IsTrue(surface.Focused, "Tab must restore the actual owner HWND, not only logical scene focus.");
            Assert.AreSame(after, scene.FocusedElement, "Tab must advance to the next control after the menu.");

            // Reopen using the ordinary menu action, then exercise the complete native key chain.
            top.OnClick(); NativeKey(Keys.End); NativeKey(Keys.Right); NativeKey(Keys.Right);
            var action = (DrawingMenuItem)leaf.Items[0];
            var actionScene = DrawingTree.GetVisualRoot(action) as DrawingScene;
            Assert.IsNotNull(actionScene); Assert.AreSame(action, actionScene.FocusedElement);
            NativeKey(Keys.Down); Assert.AreSame(action, actionScene.FocusedElement, "Disabled menu rows must be skipped.");
            var executed = 0; action.Click += (_, _) => executed++;
            NativeKey(Keys.Enter);
            Assert.AreEqual(1, executed, "Enter must execute the leaf action exactly once.");
            Assert.IsFalse(top.IsSubMenuOpen); Assert.IsFalse(branch.IsSubMenuOpen); Assert.IsFalse(leaf.IsSubMenuOpen);
            Assert.IsTrue(scene.IsFocused); Assert.IsTrue(surface.Focused);

            top.OnClick(); NativeKey(Keys.Escape);
            Assert.IsFalse(top.IsSubMenuOpen); Assert.IsTrue(scene.IsFocused); Assert.IsTrue(surface.Focused);
            Assert.AreSame(top, scene.FocusedElement, "Escape must return to the menu header, not the editor focused before opening.");
            if (galleryTheme)
            {
                var tab = new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Tab);
                owner.OnKeyDown(tab);
                Assert.IsTrue(tab.Handled); owner.OnKeyUp(new(MicroSugar.Mxui.Input.Key.Tab));
                Assert.IsFalse(BelongsToMenu(scene.FocusedElement, menu), "Tab after Escape must leave the menu's sequential scope.");
                var move=typeof(Control).GetMethod("OnMouseMove",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
                move.Invoke(surface,new object[]{new MouseEventArgs(MouseButtons.None,0,2,2,0)});
                mouse = MenuPointer();
                move.Invoke(surface,new object[]{new MouseEventArgs(MouseButtons.None,0,mouse.X,mouse.Y,0)});
                form.Activate(); surface.Focus();
                down.Invoke(surface,new object[]{mouse}); System.Windows.Forms.Application.DoEvents();
                up.Invoke(surface,new object[]{mouse}); System.Windows.Forms.Application.DoEvents();
                Assert.IsTrue(top.IsSubMenuOpen);
                var reopened = DrawingTree.GetVisualRoot((DrawingMenuItem)top.Items[0]) as DrawingScene;
                Assert.IsNotNull(reopened); Assert.IsTrue(reopened.IsFocused);
                _ = WaitForWindow(() => ReferenceEquals(top.Items[0], reopened.FocusedElement), PaintSource);
                Assert.AreSame(top.Items[0], reopened.FocusedElement,
                    $"Hover/click after Escape and Tab must re-enter the popup at the first row. Actual row: {(reopened.FocusedElement as DrawingMenuItem)?.Header}.");
                NativeKey(Keys.Escape);
                Assert.AreSame(top, scene.FocusedElement); Assert.IsTrue(surface.Focused);
            }

            Assert.IsTrue(top.Focus());
            NativeKey(Keys.Down); NativeKey(Keys.End); NativeKey(Keys.Right);
            Assert.IsTrue(top.IsSubMenuOpen && branch.IsSubMenuOpen);
            Assert.AreSame(leaf, (DrawingTree.GetVisualRoot(leaf) as DrawingScene)?.FocusedElement);
            NativeKey(Keys.Tab);
            Assert.IsFalse(top.IsSubMenuOpen || branch.IsSubMenuOpen);
            Assert.IsTrue(surface.Focused);
            Assert.AreSame(after, scene.FocusedElement);
            menu.Close();
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint window, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, EnumWindowsCallback callback, nint state);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private static Form? VisiblePopup(Form owner)
    {
        Form? found = null;
        EnumWindowsCallback callback = (window, _) => { if (Control.FromHandle(window) is Form { Visible: true } form && form.Owner == owner) found = form; return true; };
        EnumThreadWindows(GetCurrentThreadId(), callback, 0); GC.KeepAlive(callback);
        return found;
    }
    private delegate bool EnumWindowsCallback(nint window, nint state);

    [TestMethod]
    [Timeout(20000)]
    public void APopupFollowsItsWindowIntoAndOutOfTheTopMostBand() => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).UseWinForms().UseRender().Build();
        try
        {
            using var window = new MicroSugar.Mxui.Window { ClientWidth = 400, ClientHeight = 300 };
            using var scene = new DrawingScene(null);
            using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
            var flyout = new DrawingFlyout { PresentationMode = DrawingPopupPresentationMode.Native, Content = new DrawingButton { Content = "Popup" } };
            scene.Content = new DrawingButton { Content = "Owner", Width = 120, Height = 40, Flyout = flyout };
            using var owner = new DrawingContentView(scene); window.Content = owner;
            window.Show(); owner.Measure(400, 300); owner.Arrange(new Rect(0, 0, 400, 300));
            var surface = (Control)owner.Handler!.PlatformView!.View!;
            using var backing = new System.Drawing.Bitmap(surface.ClientSize.Width, surface.ClientSize.Height);
            void PaintSource() => surface.DrawToBitmap(backing, surface.ClientRectangle);
            PaintSource();
            var form = (Form)window.Handler!.PlatformView!.View!;
            foreach (var topMost in new[] { false, true, false, true })
            {
                window.TopMost = topMost;
                flyout.IsOpen = true;
                Form? opened = null;
                Assert.IsTrue(WaitForWindow(() => (opened = VisiblePopup(form)) is not null, PaintSource), $"The popup never appeared, TopMost={topMost}");
                Assert.AreEqual(topMost, (GetWindowLongPtrW(opened!.Handle, -20) & 0x8) != 0, $"TopMost={topMost}");
                flyout.CloseImmediately();
            }
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    [TestMethod]
    [Timeout(20000)]
    public void NativeComboRetainsItsPopupWhenTheOwnerIsActivatedBeforePicking() => Sta(() =>
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        var hosts = new List<WinFormsRenderSurfaceHost>();
        ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).UseWinForms().UseRender(options => options.Register(
            new RenderBackendRegistration("WinForms:ComboOwnerActivation", RenderDrawingMode.Software, _ =>
            {
                var host = new WinFormsRenderSurfaceHost();
                hosts.Add(host);
                return host;
            }))).Build();
        try
        {
            using var window = new MicroSugar.Mxui.Window { ClientWidth = 600, ClientHeight = 400 };
            using var scene = new DrawingScene(null);
            using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
            var combo = new DrawingComboBox { Width = 200, ItemsSource = new[] { "Alpha", "Beta" }, SelectedIndex = 0 };
            var stack = new DrawingStack { PopupPresentationMode = DrawingPopupPresentationMode.Native };
            stack.Children.Add(combo);
            scene.Content = stack;
            using var owner = new DrawingContentView(scene);
            window.Content = owner;
            var form = (Form)window.Handler!.PlatformView!.View!;
            window.Show();
            owner.Measure(600, 400);
            owner.Arrange(new Rect(0, 0, 600, 400));
            var source = (Control)owner.Handler!.PlatformView!.View!;
            source.Refresh();
            Assert.IsNull(hosts[0].LastError, hosts[0].LastError?.ToString());
            Assert.IsNull(owner.LastRenderError, owner.LastRenderError?.ToString());
            Assert.IsTrue(combo.Focus());
            combo.IsDropDownOpen = true;
            var popupSurface = (Control)hosts[^1].PlatformView.View!;
            var popupForm = popupSurface.FindForm()!;
            Assert.AreSame(form, popupForm.Owner);
            Assert.IsTrue(popupSurface.Focused);

            // UI clients can activate the owner before sending a click to its owned window.
            form.Activate();
            Assert.IsTrue(source.Focused);
            Assert.IsFalse(popupSurface.Focused);
            Assert.IsTrue(combo.IsDropDownOpen);
            // Drain the scene's before-render work deterministically. The test's
            // window can be occluded and may never receive another WM_PAINT.
            typeof(DrawingScene).GetMethod("FlushFrameWork", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(scene, null);
            Assert.IsTrue(combo.IsDropDownOpen);
            Assert.IsTrue(popupSurface.Visible);

            // The owner's actual outside press still runs the drawing scene's dismiss policy.
            var down = typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var up = typeof(Control).GetMethod("OnMouseUp", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var outside = new MouseEventArgs(MouseButtons.Left, 1, source.ClientSize.Width - 10, source.ClientSize.Height - 10, 0);
            down.Invoke(source, new object[] { outside });
            up.Invoke(source, new object[] { outside });
            Assert.IsFalse(combo.IsDropDownOpen);
            Assert.AreEqual(0, combo.SelectedIndex);
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(() => new CommandApplication()).Use(() => new ApplicationLifeCycle()).Build();
        }
    });

    private static bool BelongsToMenu(IDrawingElement? element, DrawingMenu menu)
    {
        for (var node=element; node is not null; node=node.LogicalParent ?? node.VisualParent)
            if (ReferenceEquals(node,menu)) return true;
        return false;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(20000)]
    public void NativePopupReportsMeasuredDpiGeometryAndUpdatesArrowAfterNativeMove(bool transparent) => Sta(() =>
    {
        var saved=MxuiApplication.SharedApplication as MxuiApplication;
        var hosts=new List<WinFormsRenderSurfaceHost>();
        ApplicationBuilder.UseMxuiApp(()=>new CommandApplication()).UseWinForms().UseRender(options=>options.Register(
            new RenderBackendRegistration("WinForms:PlacementTest",RenderDrawingMode.Software,_=>
            { var host=new WinFormsRenderSurfaceHost(); hosts.Add(host); return host; }))).Build();
        try
        {
            using var window=new MicroSugar.Mxui.Window { ClientWidth=600,ClientHeight=400 };
            using var scene=new DrawingScene(null);
            using var styles=MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
            var anchor=new DrawingButton { Width=180,Height=40 }; scene.Content=anchor;
            using var owner=new DrawingContentView(scene); window.Content=owner;
            var form=(Form)window.Handler!.PlatformView!.View!; form.Show(); owner.Measure(600,400); owner.Arrange(new Rect(0,0,600,400));
            using var menu=new DrawingMenuFlyout { Width=240,IsEnableTransparent=transparent,PresentationMode=DrawingPopupPresentationMode.Native,MenuPlacement=DrawingDropdownPlacement.BottomRight };
            menu.Items.Add(new DrawingMenuItem { Header="Export" });
            MicroSugar.Mxui.DrawControls.Styles.DropdownAssist.SetShowArrow(menu,true);
            Assert.IsTrue(menu.ShowAt(anchor)); Assert.IsNotNull(menu.NativePlacementResult);
            var content=(Control)hosts[^1].PlatformView.View!;
            var native=(Form)content.TopLevelControl!;
            Assert.AreEqual(transparent,((IWinFormsWindowAlphaHost)native).UsesPerPixelAlpha,"Only the enabled mode may allocate a per-pixel alpha presenter.");
            Assert.IsNull(hosts[^1].LastError);
            var source=(Control)owner.Handler!.PlatformView!.View!;
            void CheckGeometry()
            {
                var actual=menu.NativePlacementResult!.Value.ContentBounds;
                var at=source.PointToClient(content.PointToScreen(System.Drawing.Point.Empty));
                Assert.AreEqual(at.X*96d/source.DeviceDpi+10,actual.X,.6);
                Assert.AreEqual(at.Y*96d/source.DeviceDpi+10,actual.Y,.6);
                Assert.AreEqual(content.ClientSize.Width*96d/source.DeviceDpi-20,actual.Width,.6);
                Assert.AreEqual(content.ClientSize.Height*96d/source.DeviceDpi-20,actual.Height,.6);
            }
            CheckGeometry();
            var anchorScreen=source.PointToScreen(System.Drawing.Point.Empty);
            native.Location=new System.Drawing.Point(anchorScreen.X,anchorScreen.Y-native.Height-40);
            CheckGeometry(); Assert.AreEqual(DrawingDropdownPlacement.TopRight,menu.ActualPlacement);
            Assert.AreEqual(menu.LayoutRect.Height,menu.AnchorPoint.Y);
            native.Left+=20; CheckGeometry();
            var receipt=menu.NativePlacementResult; menu.CloseImmediately(); Assert.IsNull(menu.NativePlacementResult);
            ((IDrawingNativePopupPlacementObserver)menu).OnNativePopupPlaced(receipt!.Value); Assert.IsNull(menu.NativePlacementResult);
        }
        finally
        {
            if(saved is not null) ApplicationBuilder.UseMxuiApp(()=>saved).Use(()=>saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp(()=>new CommandApplication()).Use(()=>new ApplicationLifeCycle()).Build();
        }
    });

    private static bool WaitForWindow(Func<bool> ready, Action? paint = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!ready() && clock.ElapsedMilliseconds < 1500)
        {
            System.Windows.Forms.Application.DoEvents();
            paint?.Invoke();
            Thread.Sleep(5);
        }
        return ready();
    }

    private static void Sta(Action action)
    {
        Exception? failure = null; var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private sealed class CommandApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
