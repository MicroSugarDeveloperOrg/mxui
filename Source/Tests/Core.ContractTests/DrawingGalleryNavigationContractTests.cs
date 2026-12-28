using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingGalleryNavigationContractTests
{
    private IMxuiApplication? _previousApplication;
    private GalleryDispatcher? _dispatcher;
    [TestInitialize]
    public void CreateUiHost()
    {
        _previousApplication = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        TestAppContext.EnsureInitialized().AttachDispatcherProvider(_dispatcher = new GalleryDispatcher());
    }
    [TestCleanup]
    public void ReleaseUiHost() { _dispatcher?.Dispose(); MxuiApplication.SharedApplication = _previousApplication!; }
    private sealed class GalleryDispatcher : MxuiDispatcherBase, IDisposable
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();
        private readonly object _gate = new(); private bool _closed;
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        protected override void Post(Action action) { lock (_gate) if (!_closed) _queue.Enqueue(action); }
        internal void Drain() { Assert.IsFalse(IsInvokeRequired); while (_queue.TryDequeue(out var work)) work(); }
        public void Dispose() { lock (_gate) { _closed = true; _queue.Clear(); } }
    }
    private static int Category(string name)
    {
        var matches = RenderSampleGalleryPage.Categories.Select((title, index) => (title, index))
            .Where(item => item.title.Contains(name, StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(1, matches.Length, "Category must be unambiguous: " + name); return matches[0].index;
    }
    private static void RetainedOffScene(IDrawingElement element)
    {
        Assert.IsFalse(element.IsDisposed, "A retained page/control can be mounted again.");
        Assert.IsNull(DrawingTree.GetVisualRoot(element)); Assert.IsNull(DrawingTree.GetLogicalRoot(element));
    }
    public TestContext TestContext { get; set; } = null!;
    private DrawingScene Scene(RenderSampleGalleryWindow window)
    {
        _dispatcher?.Drain(); var scene = (DrawingScene)((DrawingContentView)window.ExampleScroll.Children[0]).Content!;
        // An application's platform supplies the scene's loader. These tests run without one and only need a picture.
        scene.ImageSourceLoader ??= new AnyPicture(); return scene;
    }
    private sealed class AnyPicture : IDrawingImageSourceLoader
    { public DrawingImage Load(ImageSource source) => DrawingImage.FromRgba32(1, 1, [0, 0, 0, 255]); }
    [TestMethod]
    [DataRow("Badge")]
    [DataRow("Timeline")]
    public void BadgeAndTimelineCanBeEnteredAndLeftAfterOtherPages(string name)
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 1100, 900)); scene.OnLoaded();
            void Navigate(string category)
            {
                var index = Array.FindIndex(RenderSampleGalleryPage.Categories, value => value.Contains(category, StringComparison.Ordinal));
                Assert.IsTrue(index >= 0);
                ((Button)window.CategoryNavigation.Children[index]).OnClick(); scene.UpdateLayout();
            }
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                scene.RequestedThemeVariant = variant;
                Navigate("Steps");
                var old = Find<RenderSampleGalleryPage>(scene);
                var watch = Stopwatch.StartNew(); Navigate(name); watch.Stop();
                RetainedOffScene(old);
                var page = Find<RenderSampleGalleryPage>(scene);
                Assert.IsTrue(page.LayoutRect.Width > 0 && page.LayoutRect.Height > 0);
                if (name == "Timeline") Assert.IsNotNull(Find<DrawingTimelinePresenter>(page));
                else Assert.IsNotNull(Find<DrawingBadgePresenter>(page));
                TestContext.WriteLine($"{name}/{variant}: complete gallery navigation={watch.Elapsed.TotalMilliseconds:F2}ms, scene=1100x900; no device/presentation timing claim.");
                Navigate("Typography"); RetainedOffScene(page);
                window.OverviewPage.OnClick(); scene.UpdateLayout();
            }
        }
        finally { app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void CalendarEntryAndExitReportLifecycleWorkAndRetainHeldDayTemplates()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        var previousSink = RenderPerformanceDiagnostics.Sink;
        var stages = new Dictionary<string, double>();
        RenderPerformanceDiagnostics.Sink = (stage, subject, duration) =>
        { var key = stage + "/" + subject; stages.TryGetValue(key, out var total); stages[key] = total + duration.TotalMilliseconds; };
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 650)); scene.OnLoaded();
            for (var round = 0; round < 3; round++)
            {
                stages.Clear(); var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
                ((Button)window.CategoryNavigation.Children[Category("Calendar 日历")]).OnClick(); watch.Stop();
                var calendar = Find<DrawingCalendar>(scene);
                var page = Find<RenderSampleGalleryPage>(scene);
                var liveDetach = 0;
                page.AncestryChanged += (_, _) => { if (!page.IsDisposed && page.VisualParent is null) liveDetach++; };
                var presenter = calendar.TemplateNameScope!.Get<DrawingCalendarPresenter>("PART_Days");
                var days = presenter.Children.OfType<DrawingCalendarDayButton>().ToArray();
                var roots = days.Select(day => day.TemplateRoot).ToArray();
                Assert.AreEqual(42, days.Length); Assert.IsTrue(roots.All(root => root is not null));
                TestContext.WriteLine($"round={round} Calendar entry={watch.Elapsed.TotalMilliseconds:F2}ms bytes={GC.GetAllocatedBytesForCurrentThread() - allocated}; " + string.Join("; ", stages.Select(pair => $"{pair.Key}={pair.Value:F2}ms")));
                calendar.MoveMonth(1);
                CollectionAssert.AreEqual(roots, days.Select(day => day.TemplateRoot).ToArray());
                stages.Clear(); allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
                window.OverviewPage.OnClick(); watch.Stop();
                RetainedOffScene(calendar); RetainedOffScene(presenter);
                Assert.IsTrue(days.All(day => !day.IsDisposed)); Assert.IsTrue(roots.All(root => !root!.IsDisposed));
                Assert.IsTrue(liveDetach > 0, "Ordinary page replacement unmounts the retained page.");
                Assert.AreEqual(1, window.ExampleScroll.Children.Count);
                TestContext.WriteLine($"round={round} Calendar exit={watch.Elapsed.TotalMilliseconds:F2}ms bytes={GC.GetAllocatedBytesForCurrentThread() - allocated}; " + string.Join("; ", stages.Select(pair => $"{pair.Key}={pair.Value:F2}ms")) + ". No surface/device presentation latency claim.");
            }
        }
        finally { RenderPerformanceDiagnostics.Sink = previousSink; app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void DrawingScrollViewerGalleryRevealsContentAndKeepsVirtualizationBounded()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 650)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
            ((Button)window.CategoryNavigation.Children[Category("ScrollViewer 滚动容器")]).OnClick();
            var sample = Find<RenderSampleScrollViewer>(scene);
            AssertBars();
            scene.Arrange(new Rect(0, 0, 420, 650)); scene.UpdateLayout(); AssertBars();
            Assert.IsTrue(sample.Ordinary.ExtentHeight > sample.Ordinary.ViewportHeight);
            sample.RevealLast.OnClick();
            scene.UpdateLayout();
            var lastBounds = DrawingSemanticTree.GetBounds(scene, sample.LastButton)!.Value;
            var viewportBounds = DrawingSemanticTree.GetBounds(scene, sample.Ordinary)!.Value;
            Assert.IsTrue(lastBounds.Top >= viewportBounds.Top && lastBounds.Bottom <= viewportBounds.Bottom,
                "BringIntoView reveals the control without requiring trailing margin to fill the viewport.");
            var offset = sample.Ordinary.VerticalOffset; sample.RevealLast.OnClick();
            Assert.AreEqual(offset, sample.Ordinary.VerticalOffset);
            sample.Home.OnClick(); Assert.AreEqual(0d, sample.Ordinary.VerticalOffset);
            sample.VirtualLast.OnClick();
            Assert.AreEqual(sample.Virtual.ExtentHeight - sample.Virtual.ViewportHeight, sample.Virtual.VerticalOffset);
            Assert.IsTrue(sample.Virtual.Items!.ItemContainers.Count < 12);
            sample.VirtualLast.OnClick(); Assert.AreEqual(0d, sample.Virtual.VerticalOffset);
            window.OverviewPage.OnClick(); RetainedOffScene(sample);

            void AssertBars()
            {
                Assert.AreEqual(Math.Max(0, sample.Ordinary.ExtentWidth - sample.Ordinary.ViewportWidth), sample.HorizontalBar.Maximum);
                Assert.AreEqual(sample.Ordinary.ViewportWidth, sample.HorizontalBar.ViewportSize);
                Assert.AreEqual(Math.Max(0, sample.Ordinary.ExtentHeight - sample.Ordinary.ViewportHeight), sample.VerticalBar.Maximum);
                Assert.AreEqual(sample.Ordinary.ViewportHeight, sample.VerticalBar.ViewportSize);
            }
        }
        finally { app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void DataGridAndPickerNavigationReportsBoundedPageLifecycleWork()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        var saved = RenderPerformanceDiagnostics.Sink;
        var stages = new Dictionary<string, double>();
        RenderPerformanceDiagnostics.Sink = (stage, subject, elapsed) =>
        { var key = stage + "/" + subject; stages.TryGetValue(key, out var prior); stages[key] = prior + elapsed.TotalMilliseconds; };
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 650)); scene.OnLoaded();
            for (var round = 0; round < 3; round++)
                foreach (var category in new[] { 36, 33, 34, 16, 0 })
                {
                    stages.Clear(); var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
                    ((Button)window.CategoryNavigation.Children[category]).OnClick(); watch.Stop();
                    if (category == 36)
                    {
                        var grid = Find<RenderSampleDataGrid>(scene);
                        Assert.IsTrue(grid.Table.RealizedRowCount < 30);
                        Assert.IsTrue(grid.Table.RealizedCellCount < 400);
                    }
                    Assert.AreEqual(1, window.ExampleScroll.Children.Count);
                    TestContext.WriteLine($"round={round} category={category} elapsed={watch.Elapsed.TotalMilliseconds:F2}ms bytes={GC.GetAllocatedBytesForCurrentThread() - bytes}; " +
                        string.Join("; ", stages.Select(pair => $"{pair.Key}={pair.Value:F2}ms")));
                }
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void NativeDirectoryKeepsScrollPositionAcrossPageNavigationAndGridRemeasure()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleGalleryWindow();
        void Layout()
        {
            window.GalleryShell.Measure(1000, 650);
            window.GalleryShell.Arrange(new Rect(0, 0, 1000, 650));
        }
        Layout();
        window.CategoryScroll.ScrollTo(0, 900);
        var offset = window.CategoryScroll.VerticalOffset;
        Assert.IsTrue(offset > 0);
        foreach (var category in new[] { 20, 21, 27 })
        {
            ((Button)window.CategoryNavigation.Children[category]).OnClick();
            Layout();
            Assert.AreEqual(offset, window.CategoryScroll.VerticalOffset,
                "Changing the content page must not reset the native directory's scroll position.");
        }
    }
    [TestMethod]
    public void NativeDirectoryMinimallyRevealsClippedSelectedButtonsAndToolbarTargets()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleGalleryWindow();
        window.ClientWidth = 1000; window.ClientHeight = 650;
        window.GalleryShell.Measure(1000, 650);
        window.GalleryShell.Arrange(new Rect(0, 0, 1000, 650));
        var viewer = window.CategoryScroll;
        var button = (Button)window.CategoryNavigation.Children[20];
        var top = window.CategoryNavigation.LayoutRect.Y + button.LayoutRect.Top;
        var bottom = top + button.LayoutRect.Height;
        var viewport = viewer.ViewportHeight;

        viewer.ScrollTo(0, top + 10); button.OnClick();
        Assert.AreEqual(top, viewer.VerticalOffset, "Only reveal the clipped top edge.");
        viewer.ScrollTo(0, bottom - viewport - 10); button.OnClick();
        Assert.AreEqual(bottom - viewport, viewer.VerticalOffset, "Same-page clicks must also reveal a clipped bottom edge.");
        var offset = viewer.VerticalOffset; button.OnClick();
        Assert.AreEqual(offset, viewer.VerticalOffset, "Fully visible buttons must not move.");

        window.NextPage.OnClick();
        var next = (Button)window.CategoryNavigation.Children[21];
        Assert.AreEqual(window.CategoryNavigation.LayoutRect.Y + next.LayoutRect.Bottom - viewport, viewer.VerticalOffset);
        ((Button)window.CategoryNavigation.Children[^1]).OnClick();
        Assert.AreEqual(viewer.ExtentHeight - viewport, viewer.VerticalOffset);
        window.OverviewPage.OnClick();
        Assert.AreEqual(0d, viewer.VerticalOffset);
    }
    [TestMethod]
    public void ComponentPagesMountOnlyRequestedSectionsAndDisposeDetachedGeneratedSections()
    {
        TestAppContext.EnsureInitialized();
        for (var section = 0; section < 5; section++)
        {
            using var values = new RenderSampleValueControls(section);
            var valueSections = new[] { values.ComboExamples, values.ExpanderExamples, values.SliderExamples,
                values.ProgressExamples, values.TabExamples };
            Assert.AreEqual(1, valueSections.Count(child => values.ControlLayout.Children.Contains(child)));
            Assert.IsTrue(values.ControlLayout.Children.Contains(valueSections[section]));
            values.Dispose(); Assert.IsTrue(valueSections.All(child => child.IsDisposed));
            using var overlays = new RenderSampleOverlayTree(section);
            var overlaySections = new[] { overlays.DecoratorExamples, overlays.AdornerExamples, overlays.FlyoutExamples,
                overlays.ToolTipExamples, overlays.TreeExamples };
            Assert.AreEqual(1, overlaySections.Count(child => overlays.OverlayLayout.Children.Contains(child)));
            Assert.IsTrue(overlays.OverlayLayout.Children.Contains(overlaySections[section]));
            overlays.Dispose(); Assert.IsTrue(overlaySections.All(child => child.IsDisposed));
        }
    }
    [TestMethod]
    public void RepeatedNavigationReleasesRetiredPagesWhileApplicationAndSceneStayAlive()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 650)); scene.OnLoaded();
            var retired = RetirePages(window, scene);
            // Released branches may still be referenced by a queued callback or a finalizer for one round; a real retention
            // survives every round.
            for (var round = 0; round < 5 && retired.Any(reference => reference.IsAlive); round++)
            {
                _dispatcher!.Drain();
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                if (retired.Any(reference => reference.IsAlive)) Thread.Sleep(20);
            }
            if (retired.Any(reference => reference.IsAlive))
            {
                var survivors = retired.Select(reference => reference.Target).OfType<IDrawingElement>().ToArray();
                TestContext.WriteLine("Retired survivors: " + string.Join("; ", survivors.GroupBy(element => element.GetType().Name)
                    .OrderByDescending(group => group.Count()).Select(group => $"{group.Key}={group.Count()}")));
                foreach (var page in survivors.OfType<RenderSampleGalleryPage>())
                    TestContext.WriteLine($"Retired page: {page.PageHeading.Text}; disposed={page.IsDisposed}; visual={page.VisualParent?.GetType().Name ?? "null"}; logical={page.LogicalParent?.GetType().Name ?? "null"}");
            }
            Assert.AreEqual(0, retired.Count(reference => reference.IsAlive),
                "Live application resources/scene subscriptions must not retain retired page branches.");
            GC.KeepAlive(scene); GC.KeepAlive(window); GC.KeepAlive(theme);
        }
        finally { app.Styles.Remove(theme); }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static List<WeakReference> RetirePages(RenderSampleGalleryWindow window, DrawingScene scene)
    {
        var retired = new List<WeakReference>();
        for (var index = 0; index < RenderSampleGalleryPage.Categories.Length * 2; index++)
        {
            CaptureRetiredBranch(Find<RenderSampleGalleryPage>(scene), retired);
            window.NextPage.OnClick(); scene.UpdateLayout();
        }
        return retired;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void CaptureRetiredBranch(IDrawingElement root, List<WeakReference> retired)
    {
        var nodes = new Stack<IDrawingElement>(); var seen = new HashSet<IDrawingElement>(); nodes.Push(root);
        while (nodes.Count > 0)
        {
            var node = nodes.Pop(); if (!seen.Add(node)) continue;
            retired.Add(new WeakReference(node));
            foreach (var child in node.LogicalChildren) nodes.Push(child);
            if (node is IDrawingContainer container) foreach (var child in container.Children) nodes.Push(child);
        }
    }
    [TestMethod]
    public void OpenLongMenuThenSwitchPageClosesAndRetainsHeldLazyItems()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        var totals = new Dictionary<string, (int Count, double Milliseconds)>();
        var previousSink = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, subject, duration) =>
        {
            var key = stage + "/" + subject; totals.TryGetValue(key, out var previous);
            totals[key] = (previous.Count + 1, previous.Milliseconds + duration.TotalMilliseconds);
        };
        try
        {
            using var window = new RenderSampleGalleryWindow();
            Scene(window).Arrange(new Rect(0, 0, 700, 1400)); Scene(window).OnLoaded();
            totals.Clear();
            ((Button)window.CategoryNavigation.Children[Category("/ Menu 菜单")]).OnClick();
            var page = Find<RenderSampleMenus>(Scene(window));
            Assert.IsFalse(page.LogicalChildren.OfType<DrawingContextMenu>().Single().Items.Any());
            page.OpenLongMenu.OnClick();
            var menu = page.LogicalChildren.OfType<DrawingContextMenu>().Single();
            Assert.IsTrue(menu.IsOpen); Assert.AreEqual(40, menu.Items.Count);
            var items = menu.Items.ToArray();
            window.OverviewPage.OnClick();
            Assert.IsFalse(menu.IsOpen); RetainedOffScene(menu);
            Assert.IsTrue(items.All(item => !item.IsDisposed)); Assert.AreEqual(1, Scene(window).Children.Count);
            foreach (var entry in totals.OrderByDescending(pair => pair.Value.Milliseconds).Take(30))
                TestContext.WriteLine($"{entry.Key}: {entry.Value.Count} calls, {entry.Value.Milliseconds:F1} ms");
        }
        finally { RenderPerformanceDiagnostics.Sink = previousSink; app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void PopupClosedCanRequestAnotherPageOrCloseWindowDuringNavigation()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 1400)); scene.OnLoaded();
            ((Button)window.CategoryNavigation.Children[23]).OnClick();
            var page = Find<RenderSampleOverlayTree>(scene);
            Assert.IsTrue(page.ExampleFlyout.ShowAt(page.FlyoutButton));
            page.ExampleFlyout.Closed += (_, _) => window.OverviewPage.OnClick();
            window.NextPage.OnClick();
            Assert.AreEqual(1, scene.Children.Count);
            Assert.AreEqual(RenderSampleGalleryPage.Categories[0], Find<RenderSampleGalleryPage>(scene).PageHeading.Text);
            RetainedOffScene(page);

            ((Button)window.CategoryNavigation.Children[23]).OnClick();
            page = Find<RenderSampleOverlayTree>(scene);
            Assert.IsTrue(page.ExampleFlyout.ShowAt(page.FlyoutButton));
            page.ExampleFlyout.Closed += (_, _) => window.Dispose();
            window.NextPage.OnClick();
            Assert.IsTrue(window.IsDisposed); Assert.IsFalse(page.IsDisposed);
        }
        finally { app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void SwitchingGalleryPagesAfterOpeningFlyoutAndRealizingListDoesNotThrow()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var host = (DrawingContentView)window.ExampleScroll.Children[0];
            var scene = Scene(window);
            DrawingFlyout? openFlyout = null;
            foreach (var category in new[] { 6, 23, 25, 16, 27, 0 })
            {
                var previousPage = Find<RenderSampleGalleryPage>(scene);
                var previousContent = previousPage.Examples.Child!;
                var watch = Stopwatch.StartNew();
                ((Button)window.CategoryNavigation.Children[category]).OnClick();
                Assert.AreSame(host, window.ExampleScroll.Children.Single());
                Assert.AreSame(scene, Scene(window));
                RetainedOffScene(previousPage);
                RetainedOffScene(previousContent);
                if (openFlyout is not null) Assert.IsFalse(openFlyout.IsOpen);
                scene.Arrange(new Rect(0, 0, 700, 1400)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
                if (category == 6)
                    Find<DrawingListBox>(scene).ScrollIntoView(1999);
                if (category == 23)
                {
                    var page = Find<RenderSampleOverlayTree>(scene);
                    Assert.IsTrue(page.ExampleFlyout.ShowAt(page.FlyoutButton));
                    openFlyout = page.ExampleFlyout;
                }
                TestContext.WriteLine($"category {category}: {watch.Elapsed.TotalMilliseconds:F1} ms");
            }
        }
        finally { app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void PreviousNextAndOverviewReuseSurfaceAndUnmountEveryReplacedPage()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        var previousSink = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, subject, duration) =>
        { if (stage.StartsWith("Sample.Page", StringComparison.Ordinal)) TestContext.WriteLine($"{stage} {subject}: {duration.TotalMilliseconds:F1} ms"); };
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var host = (DrawingContentView)window.ExampleScroll.Children.Single(); var scene = Scene(window);
            Assert.IsNotNull(scene.Background, "The scene must paint its own themed background, independently of native chrome.");
            scene.Arrange(new Rect(0, 0, 700, 1400)); scene.OnLoaded();
            for (var index = 1; index <= RenderSampleGalleryPage.Categories.Length; index++)
            {
                var previous = Find<RenderSampleGalleryPage>(scene);
                window.NextPage.OnClick();
                RetainedOffScene(previous);
                Assert.AreSame(scene, Scene(window)); Assert.AreSame(host, window.ExampleScroll.Children.Single());
                Assert.AreEqual(1, scene.Children.Count);
            }
            window.PreviousPage.OnClick(); window.OverviewPage.OnClick();
            var current = scene.Children[0];
            window.Dispose();
            Assert.IsTrue(window.IsDisposed); Assert.IsFalse(current.IsDisposed || scene.IsDisposed || host.IsDisposed);
        }
        finally { RenderPerformanceDiagnostics.Sink = previousSink; app.Styles.Remove(theme); }
    }
    [TestMethod]
    public void OptInMultipleSurfacesKeepThemesUpdatesAndLifetimesIndependent()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleMultiSurfaceWindow();
        var hosts = window.SurfaceSlots.Children.Cast<DrawingContentView>().ToArray();
        Assert.AreEqual(2, hosts.Length);
        var first = (DrawingScene)hosts[0].Content!;
        var second = (DrawingScene)hosts[1].Content!;
        Assert.AreNotSame(first, second);
        Assert.AreEqual(ThemeVariant.Light, first.ActualThemeVariant);
        Assert.AreEqual(ThemeVariant.Dark, second.ActualThemeVariant);
        var secondInvalidations = 0;
        second.Invalidated += (_, _) => secondInvalidations++;
        Find<DrawingButton>(first).OnClick();
        Assert.AreEqual(0, secondInvalidations);
        var firstEditor = Find<DrawingTextBox>(first);
        var secondEditor = Find<DrawingTextBox>(second);
        firstEditor.Text = "independent";
        Assert.AreNotEqual(firstEditor.Text, secondEditor.Text);
        window.Dispose();
        Assert.IsTrue(window.IsDisposed);
        Assert.IsFalse(first.IsDisposed || second.IsDisposed);
        Assert.IsFalse(firstEditor.IsDisposed || secondEditor.IsDisposed);
    }

    [TestMethod]
    public void OverviewRealizesOnlyVisibleCategoriesAndCanNavigateToLastEntry()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 650)); scene.OnLoaded(); scene.UpdateLayout();
            var page = Find<RenderSampleGalleryPage>(scene);
            var items = Find<DrawingVirtualizingItemsControl>(page);
            var viewer = Find<DrawingScrollViewer>(page);
            Assert.IsTrue(items.IsVirtualizing);
            Assert.IsTrue(items.ItemContainers.Count <= 10, "The directory must not instantiate every category during startup.");
            Assert.IsTrue(items.ItemContainers.Count > 0);
            viewer.ScrollTo(viewer.ScrollableExtent); scene.UpdateLayout();
            var last = (DrawingButton)items.ItemContainers.Last().TemplateRoot!;
            Assert.AreEqual(RenderSampleGalleryPage.Categories[^1], last.Content);
            last.OnClick();
            RetainedOffScene(page);
            // Verify the final catalog entry's actual content, not only its heading.
            Assert.AreEqual(RenderSampleGalleryPage.Categories[^1], Find<RenderSampleGalleryPage>(scene).PageHeading.Text);
            var form = Find<RenderSampleMobileForm>(scene);
            Assert.IsNotNull(Find<DrawingTextBox>(form), "The last entry presents the mobile form editors.");
        }
        finally { app.Styles.Remove(theme); }
    }

    [TestMethod]
    [DataRow(360d)] [DataRow(700d)] [DataRow(1200d)]
    public void TransitionContentGalleryLaysOutAndPointerClicksVisibleControls(double width)
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, width, 900)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
            var category = Array.IndexOf(RenderSampleGalleryPage.Categories, "导航 / TransitionContentControl");
            ((Button)window.CategoryNavigation.Children[category]).OnClick(); scene.UpdateLayout();
            var sample = Find<RenderSampleTransitionContent>(scene);
            Assert.IsTrue(sample.DesiredSize.Width > 0 && sample.DesiredSize.Height > 300,
                "The user-control page must measure its generated root, not leave it at zero size.");
            Assert.AreEqual(300d, sample.PageHost.LayoutRect.Height);
            Assert.IsNotNull(sample.PageHost.TemplateRoot);
            foreach (var button in new[] { sample.Previous, sample.Next, sample.ChangeMode, sample.Pause, sample.Finish, sample.ReduceMotion,
                sample.EntranceMode, sample.LeftSlideMode, sample.RightSlideMode, sample.BottomSlideMode, sample.DrillMode,
                sample.FadeMode, sample.SuppressMode, sample.PreviewForward, sample.PreviewBack, sample.ChangeDuration })
            {
                Assert.IsNotNull(button.TemplateRoot);
                Assert.IsTrue(button.LayoutRect.Width > 0 && button.LayoutRect.Height > 0);
                var bounds = DrawingSemanticTree.GetBounds(scene, button);
                Assert.IsNotNull(bounds, "A visible toolbar button must have scene-space bounds.");
                Assert.IsTrue(Within(scene.HitTest(new Point(bounds.Value.X + bounds.Value.Width / 2, bounds.Value.Y + bounds.Value.Height / 2)), button));
            }
            var first = (IDrawingElement)sample.PageHost.Content!;
            Click(sample.Next); scene.UpdateLayout();
            var second = (IDrawingElement)sample.PageHost.Content!;
            Assert.AreNotSame(first, second); Assert.IsNull(first.VisualParent);
            Assert.IsTrue(second.LayoutRect.Width > 0 && second.LayoutRect.Height > 0);
            var action = Find<DrawingButton>(second); Click(action);
            StringAssert.Contains((string)action.Content!, "1");
            Click(sample.Previous); scene.UpdateLayout(); Assert.AreSame(first, sample.PageHost.Content);
            Click(sample.ReduceMotion); Assert.AreEqual(DrawingPageTransition.None, sample.PageHost.PageTransition);

            void Click(DrawingButton button)
            {
                var bounds = DrawingSemanticTree.GetBounds(scene, button)!.Value;
                var point = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                Assert.IsTrue(Within(scene.HitTest(point), button));
                scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
                    { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Left });
                scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
                    { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Left });
            }
        }
        finally { app.Styles.Remove(theme); }
        static bool Within(IDrawingElement? hit, IDrawingElement target)
        {
            for (; hit is not null; hit = hit.VisualParent) if (ReferenceEquals(hit, target)) return true;
            return false;
        }
    }

    [TestMethod]
    public void EveryGalleryPageLaysOutItsSingleRootWithoutSampleForwarding()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 1400)); scene.OnLoaded();
            for (var category = 0; category < RenderSampleGalleryPage.Categories.Length; category++)
            {
                ((Button)window.CategoryNavigation.Children[category]).OnClick(); scene.UpdateLayout();
                var gallery = Find<RenderSampleGalleryPage>(scene);
                Assert.AreEqual(1, gallery.Children.Count);
                Assert.IsTrue(gallery.Children[0].LayoutRect.Width > 0 && gallery.Children[0].LayoutRect.Height > 0,
                    RenderSampleGalleryPage.Categories[category]);
                foreach (var sample in ((DrawingStack)gallery.Examples.Child!).Children.OfType<DrawingUserControl>())
                {
                    Assert.AreEqual(1, sample.Children.Count);
                    Assert.IsTrue(sample.DesiredSize.Width > 0 && sample.DesiredSize.Height > 0, sample.GetType().Name);
                    Assert.IsTrue(sample.Children[0].LayoutRect.Width > 0 && sample.Children[0].LayoutRect.Height > 0, sample.GetType().Name);
                }
            }
        }
        finally { app.Styles.Remove(theme); }
    }

    [TestMethod]
    public void CompositionPageContentIsNotClippedByItsOldFixedPageHeight()
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        try
        {
            using var window = new RenderSampleGalleryWindow();
            var scene = Scene(window); scene.Arrange(new Rect(0, 0, 700, 650)); scene.OnLoaded();
            ((Button)window.CategoryNavigation.Children[26]).OnClick(); scene.UpdateLayout();
            var page = Find<RenderSampleGalleryPage>(scene); var sample = Find<RenderSampleComposition>(scene);
            var viewport = Find<DrawingScrollViewer>(scene);
            Assert.IsTrue(double.IsNaN(page.Height), "No explicit fixed page height.");
            Assert.IsTrue(page.DesiredSize.Height > 900, "The controls determine their own extent.");
            Assert.IsTrue(viewport.ExtentHeight >= page.DesiredSize.Height);
            viewport.ScrollTo(0, double.MaxValue); scene.UpdateLayout();
            Assert.AreEqual(viewport.ExtentHeight - viewport.ViewportHeight, viewport.VerticalOffset);
            Assert.IsTrue(sample.CancelIndependent.LayoutRect.Height > 0);
            Assert.IsTrue(sample.GpuSurfaceSlot.LayoutRect.Height > 0);
            viewport.BringIntoView(sample.CancelIndependent); scene.UpdateLayout();
            Assert.IsTrue(viewport.VerticalOffset > 0, "The formerly clipped removal button is reachable.");
        }
        finally { app.Styles.Remove(theme); }
    }
    private static T Find<T>(IDrawingElement root) where T : class, IDrawingElement
    {
        var pending = new Stack<IDrawingElement>(); var seen = new HashSet<IDrawingElement>(); pending.Push(root);
        while (pending.Count > 0)
        {
            var element = pending.Pop(); if (!seen.Add(element)) continue;
            if (element is T result) return result;
            foreach (var child in element.LogicalChildren) pending.Push(child);
            if (element is IDrawingContainer container) foreach (var child in container.Children) pending.Push(child);
        }
        throw new AssertFailedException("Missing " + typeof(T).Name);
    }
}
