extern alias GalleryFeature;

using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Input;
using GalleryFeature::MicroSugar.Mxui.GallerySample;
using GalleryFeature::MicroSugar.Mxui.GallerySample.ViewModels;
using GalleryFeature::MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using GalleryFeature::MicroSugar.Mxui.GallerySample.Navigation;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed partial class GallerySearchNavigationTests
{
    [TestMethod]
    public void GalleryThemeSwitchFollowsTheSameSystemUpdateAsTheScene()
    {
        WithGalleryTheme((application, system, scene, _, model, toggle) =>
        {
            AssertTheme(ThemeVariant.Default, ThemeVariant.Light);
            system.Set(SystemTheme.Dark);
            AssertTheme(ThemeVariant.Default, ThemeVariant.Dark);
            system.Set(SystemTheme.Light);
            AssertTheme(ThemeVariant.Default, ThemeVariant.Light);

            void AssertTheme(ThemeVariant requested, ThemeVariant expected)
            {
                scene.UpdateLayout();
                Console.WriteLine($"Scene={scene.ActualThemeVariant.Key} App={application.ActualThemeVariant.Key} Model={model.IsDarkTheme} Switch={toggle.IsChecked} Requested={application.RequestedThemeVariant.Key}");
                Assert.AreEqual(requested, application.RequestedThemeVariant);
                Assert.AreEqual(expected, scene.ActualThemeVariant);
                Assert.AreEqual(expected == ThemeVariant.Dark, model.IsDarkTheme);
                Assert.AreEqual(expected == ThemeVariant.Dark, toggle.IsChecked);
            }
        });
    }

    [TestMethod]
    public void GalleryThemeSwitchHonorsExplicitOverridesAndReturnsToDefault()
    {
        WithGalleryTheme((application, system, scene, _, model, toggle) =>
        {
            toggle.OnClick();
            AssertTheme(ThemeVariant.Dark, dark: true);
            system.Set(SystemTheme.Dark);
            system.Set(SystemTheme.Light);
            AssertTheme(ThemeVariant.Dark, dark: true);

            toggle.OnClick();
            AssertTheme(ThemeVariant.Light, dark: false);
            system.Set(SystemTheme.Dark);
            AssertTheme(ThemeVariant.Light, dark: false);

            application.RequestedThemeVariant = ThemeVariant.Default;
            AssertTheme(ThemeVariant.Default, dark: true);
            system.Set(SystemTheme.Light);
            AssertTheme(ThemeVariant.Default, dark: false);

            void AssertTheme(ThemeVariant requested, bool dark)
            {
                scene.UpdateLayout();
                Assert.AreEqual(requested, application.RequestedThemeVariant);
                Assert.AreEqual(dark ? ThemeVariant.Dark : ThemeVariant.Light, scene.ActualThemeVariant);
                Assert.AreEqual(dark, model.IsDarkTheme);
                Assert.AreEqual(dark, toggle.IsChecked);
            }
        });
    }

    [TestMethod]
    public void GalleryThemeSwitchStopsObservingWhenUnmountedAndCatchesUpOnRemount()
    {
        WithGalleryTheme((application, system, scene, shell, model, toggle) =>
        {
            scene.Content = null;
            system.Set(SystemTheme.Dark);
            application.RequestedThemeVariant = ThemeVariant.Dark;
            Assert.IsFalse(model.IsDarkTheme, "The detached shell must not keep updating its model.");

            scene.Content = shell;
            scene.UpdateLayout();
            Assert.AreEqual(ThemeVariant.Dark, scene.ActualThemeVariant);
            Assert.IsTrue(model.IsDarkTheme);
            Assert.IsTrue(toggle.IsChecked);

            application.RequestedThemeVariant = ThemeVariant.Default;
            system.Set(SystemTheme.Light);
            scene.UpdateLayout();
            Assert.IsFalse(model.IsDarkTheme);
            Assert.IsFalse(toggle.IsChecked);
        });
    }

    private static void WithGalleryTheme(Action<MxuiApplication, LiveTheme, DrawingScene, GalleryShell,
        GalleryWindowViewModel, DrawingSwitch> test)
    {
        var previous = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        var application = TestAppContext.EnsureInitialized();
        var system = new LiveTheme();
        application.AttachSystemThemeProvider(system);
        application.ActivatePlatformServices();
        try
        {
            var model = new GalleryWindowViewModel();
            using var shell = new GalleryShell();
            using var scene = new DrawingScene(application);
            application.Styles.Add(new AntDesignTheme());
            shell.Attach(model);
            scene.Content = shell;
            scene.Measure(1280, 840);
            scene.Arrange(new Rect(0, 0, 1280, 840));
            scene.OnLoaded();
            scene.UpdateLayout();
            var toggle = (DrawingSwitch)DrawingTree.FindName(shell, "ThemeSwitch")!;
            test(application, system, scene, shell, model, toggle);
        }
        finally
        {
            application.AttachSystemThemeProvider(null);
            MxuiApplication.SharedApplication = previous;
        }
    }

    private sealed class LiveTheme : ISystemThemeProvider
    {
        private SystemTheme _current = SystemTheme.Light;
        public bool IsSupported => true;
        public event EventHandler<ThemeChangedEventArgs>? Changed;
        public SystemTheme? GetCurrentTheme() => _current;
        public void StartWatching() { }
        public void StopWatching() { }

        public void Set(SystemTheme theme)
        {
            _current = theme;
            Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
        }
    }

    [TestMethod]
    public void SelectingAPageResetsContentScrollWhileFilteringKeepsIt()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        var model = new GalleryWindowViewModel { SelectedKey = "popup" };
        using var shell = new GalleryShell();
        shell.Attach(model);
        scene.Content = shell;
        scene.Measure(1100, 540);
        scene.Arrange(new Rect(0, 0, 1100, 540));
        scene.OnLoaded();
        scene.UpdateLayout();

        var viewport = Visuals(shell).OfType<DrawingScrollViewer>()
            .Single(viewer => viewer.Content is DrawingBorder { Child: DrawingStack });
        viewport.ScrollTo(200);
        scene.UpdateLayout();
        var offset = viewport.VerticalOffset;
        Assert.IsTrue(offset > 0);

        model.SearchText = "Button";
        scene.UpdateLayout();
        Assert.AreEqual(offset, viewport.VerticalOffset);

        model.SelectedKey = "button";
        scene.UpdateLayout();
        Assert.AreEqual(0d, viewport.VerticalOffset);
    }

    [TestMethod]
    public void PopupMenuCommandsReportTheirAction()
    {
        var model = new PopupPageViewModel();
        model.CountCommand.Execute(null);
        Assert.AreEqual("尚未执行菜单命令", model.LastAction);

        model.MenuCountCommand.Execute(null);
        Assert.AreEqual("已执行菜单命令（2）", model.LastAction);
        Assert.AreEqual("弹层按钮计数：2", model.Status);

        model.ExportCommand.Execute(null);
        Assert.AreEqual("已执行三级菜单：导出 PNG（3）", model.LastAction);
    }

    [TestMethod, DataRow(820d), DataRow(900d), DataRow(390d)]
    public void HeaderThemeSwitchIsFullyVisible(double width)
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var shell = new GalleryShell();
        shell.Attach(new GalleryWindowViewModel());
        scene.Content = shell;
        Adaptive.SetViewportWidth(scene, width);
        scene.Measure(width, 700);
        scene.Arrange(new Rect(0, 0, width, 700));
        scene.OnLoaded();
        scene.UpdateLayout();

        var toggle = Visuals(shell).OfType<DrawingSwitch>().Single(control => control.AutomationName == "深色主题");
        var bounds = DrawingVisualGeometry.GetBounds(scene, toggle);
        Assert.IsNotNull(bounds);
        Assert.AreEqual(58d, bounds.Value.Width, .01);
    }

    [TestMethod]
    public void CompactNavigationDrawerKeepsTheSamePageAndClosesAcrossTheBreakpoint()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        var vm = new GalleryWindowViewModel { SelectedKey = "mobile-form", SearchText = "Mobile Form" };
        using var shell = new GalleryShell();
        shell.Attach(vm);
        scene.Content = shell;
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        void Layout(double width)
        {
            Adaptive.SetViewportWidth(scene, width);
            scene.Measure(width, 840);
            scene.Arrange(new Rect(0, 0, width, 840));
            scene.UpdateLayout();
            scene.HitTest(Point.Zero);
        }

        Layout(1180);
        var sidebar = Visuals(shell).OfType<DrawingMenu>().Single();
        var trigger = Visuals(shell).OfType<DrawingButton>().Single(button => button.AutomationName == "打开组件导航");
        using var semantics = new DrawingSemanticBridge(() => { });
        semantics.SetRoot(scene);
        var sidebarForm = MenuRows(sidebar.Items).Single(item => Equals(item.Key, "mobile-form"));
        var sidebarFormId = semantics.GetElementId(sidebarForm);
        Assert.IsTrue(sidebarFormId > 0);
        var page = vm.CurrentPage;
        Assert.IsTrue(DrawingVisualGeometry.Contains(scene, sidebar));
        Layout(390);
        Assert.IsFalse(DrawingVisualGeometry.Contains(scene, sidebar));
        Assert.AreEqual(0, semantics.GetElementId(sidebarForm));
        trigger.Focus();
        trigger.Command!.Execute(null);
        Layout(390);
        var drawer = Visuals(scene).OfType<DrawingDrawer>().Single();
        Assert.IsTrue(drawer.IsOpen);
        Assert.AreEqual(0d, drawer.LayoutRect.X);
        Assert.AreEqual(304d, drawer.LayoutRect.Width);
        var drawerMenu = Visuals(drawer).OfType<DrawingMenu>().Single();
        var formItem = MenuRows(drawerMenu.Items).Single(item => Equals(item.Key, "mobile-form"));
        var buttonItem = MenuRows(drawerMenu.Items).Single(item => Equals(item.Key, "button"));
        Assert.IsTrue(formItem.IsVisible);
        Assert.IsFalse(buttonItem.IsVisible);
        scene.Animations.Tick(TimeSpan.Zero);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(350));

        scene.OnKeyDown(new KeyEventArgs(Key.Escape));
        scene.OnKeyUp(new KeyEventArgs(Key.Escape));
        Assert.IsFalse(vm.IsNavigationDrawerOpen);
        Assert.AreSame(trigger, scene.FocusedElement);

        var search = Visuals(shell).OfType<DrawingTextBox>().Single(box => box.Placeholder == "搜索组件");
        search.Text = "Tree";
        Layout(390);
        Assert.IsTrue(formItem.IsVisible, "Search must preserve the exiting drawer's content.");
        scene.Animations.Tick(TimeSpan.Zero);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(350));
        Assert.IsFalse(DrawingVisualGeometry.Contains(scene, drawer));
        Layout(1180);
        var reconciles = 0;
        using (RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage == "Menu.Source.Reconcile") reconciles++;
        }))
        {
            search.Text = "Button";
            Layout(1180);
            Assert.IsFalse(buttonItem.IsVisible, "Search must leave the closed menu idle.");
        }
        Assert.AreEqual(0, reconciles);

        Layout(390);
        trigger.Command.Execute(null);
        Layout(390);
        Assert.AreSame(drawerMenu, Visuals(drawer).OfType<DrawingMenu>().Single());
        Assert.IsFalse(formItem.IsVisible);
        Assert.IsTrue(buttonItem.IsVisible, "The retained menu must show the latest filter on its first layout.");
        vm.SearchText = "Mobile Form";
        Assert.IsTrue(formItem.IsVisible);
        Assert.IsFalse(buttonItem.IsVisible);
        Layout(1180);
        Assert.IsFalse(vm.IsNavigationDrawerOpen);
        Assert.IsTrue(DrawingVisualGeometry.Contains(scene, sidebar));
        Assert.AreEqual(sidebarFormId, semantics.GetElementId(sidebarForm));
        Assert.IsTrue(sidebarForm.Focusable);
        Layout(390);
        Assert.IsFalse(drawer.IsOpen);
        Assert.AreSame(page, vm.CurrentPage);
        Assert.AreEqual("Mobile Form", vm.SearchText);
    }

    [TestMethod]
    public void VerticalFoldKeepsGalleryContentAndPopupInTheirPanes()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
        using var scene = new DrawingScene(null) { Window = window, AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        var model = new GalleryWindowViewModel(compact: true) { SelectedKey = "mobile-form", SearchText = "Mobile Form" };
        using var shell = new GalleryShell();
        shell.Attach(model);
        scene.Content = shell;
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        var sidebar = Visuals(shell).OfType<DrawingMenu>().Single();
        var editor = Visuals(shell).OfType<DrawingTextBox>().Single(box => box.AutomationName == "联系人");
        var trigger = Visuals(shell).OfType<DrawingButton>().Single(button => button.AutomationName == "打开组件导航");
        void Layout(double width, params WindowLayoutFeature[] features)
        {
            var viewport = new Rect(0, 0, width, 760);
            Adaptive.SetViewportWidth(scene, width);
            environment.Publish(new WindowEnvironmentSnapshot(viewport, viewport).WithLayoutFeatures(features));
            scene.Measure(width, 760);
            scene.Arrange(viewport);
            scene.UpdateLayout();
            scene.HitTest(Point.Zero);
        }
        var hinge = new WindowLayoutFeature(new Rect(400, 0, 20, 760), WindowDivisionAxis.Vertical, true);
        Layout(390);
        trigger.Focus(); trigger.Command!.Execute(null);
        Assert.IsTrue(model.IsNavigationDrawerOpen);
        Layout(820, hinge);
        Assert.IsFalse(model.IsNavigationDrawerOpen);
        Assert.IsTrue(scene.FocusedElement is DrawingMenuItem { IsNavigationSelected: true });
        Assert.IsTrue(DrawingVisualGeometry.GetBounds(scene, sidebar) is { Right: <= 400 });
        Assert.IsTrue(DrawingVisualGeometry.GetBounds(scene, editor) is { Left: >= 420 });
        Assert.IsFalse(sidebar.IsInlineCollapsed);

        editor.Focus(); editor.Text = "fold draft"; editor.SelectionStart = 0; editor.SelectionEnd = 4;
        using var popup = new DrawingPopup { PlacementTarget = editor, TakesFocusFromNativeControl = false,
            Content = new DrawingBorder { Width = 160, Height = 60 } };
        editor.LogicalOnlyChildren.Add(popup);
        popup.IsOpen = true;
        Assert.IsTrue(popup.LayoutRect is { Left: >= 420, Right: <= 820 });
        Layout(820);
        Assert.IsTrue(popup.IsOpen);
        Assert.IsTrue(popup.LayoutRect.Left < 420);
        Layout(820, hinge);
        Assert.IsTrue(popup.IsOpen);
        Assert.IsTrue(popup.LayoutRect is { Left: >= 420, Right: <= 820 });
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.AreEqual("fold", editor.SelectedText);
        Assert.AreEqual("fold draft", editor.Text);
    }

    [TestMethod]
    public void HorizontalHalfFoldMovesTheSameGalleryEditorAboveTheHinge()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
        using var scene = new DrawingScene(null) { Window = window, NativeContentOrigin = Point.Zero, AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        var model = new GalleryWindowViewModel(compact: true) { SelectedKey = "mobile-form" };
        using var shell = new GalleryShell();
        shell.Attach(model);
        scene.Content = shell;
        scene.OnLoaded();
        var editor = Visuals(shell).OfType<DrawingTextBox>().Single(box => box.AutomationName == "联系人");
        var viewport = new Rect(0, 0, 820, 760);
        Adaptive.SetViewportWidth(scene, viewport.Width);
        var seam = new WindowLayoutFeature(new Rect(0, 320, 820, 20), WindowDivisionAxis.Horizontal, true, WindowFoldPosture.Flat);
        void Layout(WindowLayoutFeature feature, Rect? keyboard = null)
        {
            environment.Publish(new WindowEnvironmentSnapshot(viewport, viewport, inputPaneOcclusion: keyboard,
                isInputPaneVisible: keyboard.HasValue).WithLayoutFeatures([feature]));
            scene.Measure(viewport.Width, viewport.Height);
            scene.Arrange(viewport);
            scene.UpdateLayout();
        }

        Layout(seam);
        Assert.IsTrue(DrawingVisualGeometry.GetBounds(scene, editor) is { Top: >= 340 });
        scene.OnGotFocus(EventArgs.Empty);
        editor.Focus(); editor.Text = "tabletop draft"; editor.SelectionStart = 0; editor.SelectionEnd = 8;
        Layout(seam with { Posture = WindowFoldPosture.HalfOpened }, new Rect(0, 340, 820, 420));
        Assert.IsTrue(DrawingVisualGeometry.GetBounds(scene, editor) is { Bottom: <= 320 });
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.AreEqual("tabletop", editor.SelectedText);
        Assert.AreEqual("tabletop draft", editor.Text);
    }

    [TestMethod]
    public void RecreatedOrderModelRestoresSelectionAndDraftWithoutSaving()
    {
        var original = new BusinessWorkflowModel();
        original.Page = 2;
        var row = original.Rows[1];
        original.Selected = row;
        original.EditCommand.Execute(null);
        original.Customer = "待保存客户草稿";
        var snapshot = original.CaptureDraft();

        var saveCalls = 0;
        var recreated = new BusinessWorkflowModel((_, _) => { saveCalls++; return Task.CompletedTask; });
        recreated.RestoreDraft(snapshot);
        Assert.AreEqual(2, recreated.Page);
        Assert.AreEqual(row.Id, recreated.Selected?.Id);
        Assert.AreEqual(row.Customer, recreated.Selected?.Customer);
        Assert.AreEqual("待保存客户草稿", recreated.Customer);
        Assert.IsTrue(recreated.IsEditorOpen);
        Assert.IsFalse(recreated.IsBusy);
        Assert.AreEqual(0, saveCalls);

        recreated.CancelCommand.Execute(null);
        var cancelled = recreated.CaptureDraft();
        var next = new BusinessWorkflowModel();
        next.RestoreDraft(cancelled);
        Assert.AreEqual(row.Id, next.Selected?.Id);
        Assert.IsFalse(next.IsEditorOpen);
    }

    private sealed class QueuedUiSynchronizationContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _pending = new();
        public int Count => _pending.Count;
        public override void Post(SendOrPostCallback d, object? state) => _pending.Enqueue((d, state));
        public void Drain()
        {
            while (_pending.Count > 0)
            {
                var (callback, state) = _pending.Dequeue();
                callback(state);
            }
        }
    }

    [TestMethod]
    public void NarrowViewportPrewarmsDrawerNavigationWhileWideViewportRemainsLazy()
    {
        TestAppContext.EnsureInitialized();
        var previousSync = SynchronizationContext.Current;
        var uiSync = new QueuedUiSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiSync);
        try
        {
            using var scene = new DrawingScene(null) { AnimationsEnabled = false };
            using var theme = AntDesignStyles.Attach(scene);
            var vm = new GalleryWindowViewModel();
            using var shell = new GalleryShell();
            shell.Attach(vm);
            scene.Content = shell;
            scene.OnLoaded();

            void Layout(double width, bool updateLayout = true)
            {
                Adaptive.SetViewportWidth(scene, width);
                scene.Measure(width, 840);
                scene.Arrange(new Rect(0, 0, width, 840));
                if (updateLayout) scene.UpdateLayout();
            }

            var trigger = Visuals(shell).OfType<DrawingButton>().Single(button => button.AutomationName == "打开组件导航");
            var drawer = trigger.LogicalOnlyChildren.OfType<DrawingDrawer>().Single();

            Layout(1180);
            Assert.IsFalse(trigger.IsVisible);
            Assert.AreEqual(0, uiSync.Count);
            Assert.AreSame(vm, drawer.DeferredContent);
            Assert.IsNull(drawer.Content);
            Assert.IsFalse(Visuals(drawer).OfType<DrawingMenu>().Any());

            Layout(390, updateLayout: false);
            Assert.IsTrue(trigger.IsVisible);
            Assert.IsNull(drawer.Content);
            Assert.IsFalse(Visuals(drawer).OfType<DrawingMenu>().Any());
            Assert.AreEqual(1, uiSync.Count);

            Layout(1180);
            uiSync.Drain();
            Assert.IsFalse(Visuals(drawer).OfType<DrawingMenu>().Any());

            Layout(390);
            Assert.AreEqual(1, uiSync.Count);
            uiSync.Drain();
            Assert.AreSame(vm, drawer.Content);
            var menu = Visuals(drawer).OfType<DrawingMenu>().Single();

            trigger.Command!.Execute(null);
            Layout(390);
            Assert.IsTrue(drawer.IsOpen);
            Assert.AreSame(menu, Visuals(drawer).OfType<DrawingMenu>().Single());
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousSync); }
    }
}
