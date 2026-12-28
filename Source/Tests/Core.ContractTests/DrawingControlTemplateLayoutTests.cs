using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingControlTemplateLayoutTests
{
    private sealed class Surface(bool control = true, bool data = false, bool reject = false) : IRenderSurface, IDrawingControlTemplateLayoutFeature
    {
        internal readonly List<Presentation> Leases = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new(1200, 800), 1200, 800, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature =>
            typeof(T) == typeof(IDrawingControlTemplateLayoutFeature) ? (control ? this as T : null) :
            typeof(T) == typeof(IDrawingDataTemplateLayoutFeature) && data ? this as T : null;
        public IDrawingDataTemplateLayoutPresentation? TryCreate(DrawingDataTemplateLayoutPlan plan, IReadOnlyList<IDrawingElement> nodes, object? item)
        {
            if (reject) return null;
            var result = new Presentation(plan, (DrawingButton)item!); Leases.Add(result); return result;
        }
    }
    private sealed class Presentation(DrawingDataTemplateLayoutPlan plan, DrawingButton owner) : IDrawingDataTemplateLayoutPresentation, IDrawingDataTemplateLayoutValueUpdates
    {
        internal bool Disposed, Decline;
        internal int Updates;
        internal object? Text = plan.Bindings[0].Read(owner);
        public bool TryUpdate(object? item) { if (Decline) return false; Update(item); return true; }
        public void Update(object? item) { Updates++; Text = plan.Bindings[0].Read(item); }
        public Size Measure(Size constraint) => new(Math.Min(200, constraint.Width), 30);
        public void Draw(IDrawingContext context, Size size) { }
        public void Dispose() => Disposed = true;
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Panel = new() { Theme = null };
        internal readonly DrawingButton[] Buttons;
        internal readonly DrawingControlTemplate Template;
        internal int Factories, Initializations;
        internal Fixture(Surface surface, int count = 3, bool observeTemplate = false, bool useTheme = false)
        {
            Scene.Content = Panel; ((IDrawingLayoutSurfaceContent)Scene).SetLayoutSurface(surface);
            Template = new(_ => { Factories++; return new DrawingBorder { Theme = null, Child = new DrawingTextBlock { Theme = null } }; }, context =>
            {
                Initializations++;
                var root = (DrawingBorder)context.Root; var text = (DrawingTextBlock)root.Child!;
                context.Bind(text, DrawingTextBlock.TextProperty, DrawingContentControl.ContentProperty,
                    new DrawingBindingValueOptions(false, null, false, null, stringFormat: "{0}"));
                context.Bind(text, DrawingTextBlock.ForegroundProperty, DrawingTemplatedControl.ForegroundProperty);
                context.Bind(text, DrawingElement.FontSizeProperty, DrawingElement.FontSizeProperty);
                context.Bind(root, DrawingContentPresenter.PaddingProperty, DrawingTemplatedControl.PaddingProperty);
            }) { LayoutPlan = new([new(-1, typeof(DrawingBorder)), new(0, typeof(DrawingTextBlock))],
                [new(1, DrawingTextBlock.TextProperty, item => ((DrawingButton)item!).Content?.ToString() ?? "", DrawingContentControl.ContentProperty),
                 new(1, DrawingTextBlock.ForegroundProperty, item => ((DrawingButton)item!).Foreground, DrawingTemplatedControl.ForegroundProperty),
                 new(1, DrawingElement.FontSizeProperty, item => ((DrawingButton)item!).FontSize, DrawingElement.FontSizeProperty),
                 new(0, DrawingContentPresenter.PaddingProperty, item => ((DrawingButton)item!).Padding, DrawingTemplatedControl.PaddingProperty)]) };
            Buttons = Enumerable.Range(0, count).Select(index => new DrawingButton
                { Theme = null, Content = "button " + index, Padding = new(8), Foreground = new SolidColorBrush(Colors.Black) }).ToArray();
            var theme = useTheme ? new DrawingControlTheme(typeof(DrawingButton), template: Template) : null;
            foreach (var button in Buttons)
            {
                Panel.Children.Add(button);
                if (observeTemplate) button.TemplateApplied += (_, _) => { };
                if (useTheme) button.Theme = theme; else button.Template = Template;
            }
        }
        internal void Layout() { Scene.OnLoaded(); Scene.Measure(1200, 800); Scene.Arrange(new(0, 0, 1200, 800)); }
        public void Dispose() { foreach (var button in Buttons) button.Dispose(); Panel.Dispose(); Scene.Dispose(); }
    }
    [TestMethod]
    public void PassiveSiblingsUseOneRealFactoryAndKeepOwnerBindingsAndCommands()
    {
        var surface = new Surface(); using var f = new Fixture(surface);

        f.Layout();
        Assert.AreEqual(1, f.Factories); Assert.AreEqual(1, f.Initializations); Assert.AreEqual(2, surface.Leases.Count);
        f.Buttons[1].Content = "updated"; Assert.AreEqual("updated", surface.Leases[0].Text);
        var calls = 0; f.Buttons[1].Command = new TestCommand(() => calls++);
        Assert.IsTrue(f.Buttons[1].InvokeSemantic()); Assert.AreEqual(1, calls);
        f.Buttons[1].IsEnabled = false; Assert.IsFalse(f.Buttons[1].InvokeSemantic()); Assert.AreEqual(1, calls);
        f.Scene.OnUnloaded(); Assert.IsTrue(surface.Leases.All(value => value.Disposed));
    }
    [TestMethod]
    public void SharedThemeAttachmentScopesAreNotMistakenForOwnerPrivateResources()
    {
        var surface = new Surface(); using var f = new Fixture(surface, useTheme: true); f.Layout();
        Assert.AreEqual(1, f.Factories); Assert.AreEqual(2, surface.Leases.Count);
        f.Buttons[1].Resources.MergedDictionaries.Add(new DrawingResourceDictionary()); f.Layout();
        Assert.AreEqual(2, f.Factories); Assert.IsTrue(surface.Leases[0].Disposed);
        Assert.IsFalse(surface.Leases[1].Disposed);
    }
    private sealed class TestCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, true, false)]
    [DataRow(true, false, true)]
    public void SoftwareDataOnlyAndDecliningSurfacesKeepEveryFactory(bool control, bool data, bool reject)
    {
        using var f = new Fixture(new(control, data, reject)); f.Layout();
        Assert.AreEqual(3, f.Factories); Assert.AreEqual(3, f.Initializations);
        foreach (var owner in f.Buttons)
        {
            Assert.IsInstanceOfType<DrawingBorder>(owner.TemplateRoot);
            Assert.AreSame(owner, owner.TemplateRoot!.TemplatedParent);
            Assert.IsGreaterThan(0d, owner.TemplateRoot.DesiredSize.Height);
        }
    }
    [TestMethod]
    public void DeclinedValueRestoresOneWholeTemplateAndItsInitialization()
    {
        var surface = new Surface(); using var f = new Fixture(surface); f.Layout();
        surface.Leases[0].Decline = true; f.Buttons[1].Content = "restore"; f.Layout();
        Assert.IsTrue(surface.Leases[0].Disposed); Assert.IsFalse(surface.Leases[1].Disposed);
        Assert.AreEqual(2, f.Factories); Assert.AreEqual(2, f.Initializations);
        var root = (DrawingBorder)f.Buttons[1].TemplateRoot!;
        Assert.AreEqual("restore", ((DrawingTextBlock)root.Child!).Text);
    }
    [TestMethod]
    public void ExplicitApplyAndTemplateObserversKeepTheOriginalInspectionContract()
    {
        var surface = new Surface(); using var f = new Fixture(surface); f.Layout();
        Assert.IsTrue(f.Buttons[1].ApplyTemplate()); Assert.IsTrue(surface.Leases[0].Disposed);
        Assert.IsInstanceOfType<DrawingBorder>(f.Buttons[1].TemplateRoot);
        using var observed = new Fixture(new(), observeTemplate: true); observed.Layout();
        Assert.AreEqual(3, observed.Factories); Assert.AreEqual(3, observed.Initializations);
    }
    [TestMethod]
    public void LocalStylesResourcesAndInheritedFontChangesWithdrawOnlyAffectedOwners()
    {
        var surface = new Surface(); using var f = new Fixture(surface, 4); f.Layout();
        f.Buttons[1].Resources["local"] = Colors.Red;
        f.Buttons[2].Styles.Add(new DrawingStyleSheet([]));
        f.Buttons[3].FontWeight = MicroSugar.Mxui.Typography.FontWeight.Bold;
        f.Layout(); Assert.AreEqual(4, f.Factories);
        Assert.IsTrue(surface.Leases.All(value => value.Disposed));
    }
    [TestMethod]
    public void FontSizeSlotsDoNotShareUnboundFontChangesAndGeometryDoesNotLoopSourceUpdates()
    {
        var surface = new Surface(); using var f = new Fixture(surface); f.Layout();
        var updates = surface.Leases[0].Updates;
        for (var i = 0; i < 20; i++) { f.Buttons[1].InvalidateMeasure(); f.Layout(); }
        Assert.AreEqual(updates, surface.Leases[0].Updates, "Layout state is not a binding source slot.");
        f.Buttons[1].FontSize = 20; f.Layout(); Assert.AreEqual(1, f.Factories);
        f.Buttons[0].FontSize = 18; f.Layout();
        Assert.AreEqual(2, surface.Leases.Count, "Prototype carrier fonts must not rebuild accepted sibling layouts.");
        Assert.IsTrue(surface.Leases.All(value => !value.Disposed));
        f.Buttons[0].Resources["prototype-local"] = true; f.Layout();
        Assert.AreEqual(3, f.Factories); Assert.IsTrue(surface.Leases.All(value => value.Disposed));
    }
    [TestMethod]
    public void PerOwnerAccessibilityTextScaleRestoresTheActualTemplate()
    {
        var surface = new Surface(); using var f = new Fixture(surface); f.Layout();
        f.Buttons[1].SystemTextScale = 1.5; f.Layout();
        Assert.AreEqual(2, f.Factories); Assert.IsTrue(surface.Leases[0].Disposed);
        var root = (DrawingBorder)f.Buttons[1].TemplateRoot!;
        Assert.AreEqual(f.Buttons[1].FontSize * 1.5, ((DrawingTextBlock)root.Child!).TextStyle.FontSize);
    }
    [TestMethod]
    public void ReparentAndSurfaceMigrationRestoreUsableParts()
    {
        var surface = new Surface(); using var f = new Fixture(surface); f.Layout();
        var owner = f.Buttons[1]; f.Panel.Children.Remove(owner);
        using var other = new DrawingStack { Theme = null }; f.Panel.Children.Add(other); other.Children.Add(owner); f.Layout();
        Assert.IsInstanceOfType<DrawingBorder>(owner.TemplateRoot); Assert.IsTrue(surface.Leases[0].Disposed);
        ((IDrawingLayoutSurfaceContent)f.Scene).SetLayoutSurface(null); f.Layout();
        Assert.IsInstanceOfType<DrawingBorder>(f.Buttons[2].TemplateRoot); Assert.AreEqual(3, f.Factories);
    }
    [TestMethod]
    public void ANewNativeSurfaceReleasesOldLeasesAndRenegotiatesWithoutRebuildingFactories()
    {
        var original = new Surface(); using var f = new Fixture(original); f.Layout();
        var replacement = new Surface(); ((IDrawingLayoutSurfaceContent)f.Scene).SetLayoutSurface(replacement); f.Layout();
        Assert.IsTrue(original.Leases.All(value => value.Disposed));
        Assert.AreEqual(2, replacement.Leases.Count); Assert.AreEqual(1, f.Factories);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void TwoHundredControlTemplatesExecuteOneFactoryWithinDirectedBudget()
    {
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
        var surface = new Surface(); using var f = new Fixture(surface, 200); f.Layout(); watch.Stop();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(1, f.Factories); Assert.AreEqual(199, surface.Leases.Count);
        Assert.IsLessThan(3000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(64L * 1024 * 1024, bytes);
        Console.WriteLine($"200 control templates: factory={f.Factories}, leases={surface.Leases.Count}, {watch.Elapsed.TotalMilliseconds:F2}ms, {bytes}B; directed harness, not browser acceptance.");
    }
}
