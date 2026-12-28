using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplateObservationContractTests
{
    [TestMethod]
    public void OptionalTemplateRegistriesStillRetireOwnedTreeNamesAndResources()
    {
        using var owner = new DrawingButton(); using var root = new DrawingPanel();
        using var child = new DrawingButton(); using var resource = new DrawingButton();
        root.Children.Add(child);
        var context = new DrawingTemplateContext(owner, root);
        context.RegisterName("child", child);
        context.AddOwnedResource(root, "owned", resource);
        context.RegisterName("resource", resource);
        Assert.ThrowsExactly<InvalidOperationException>(() => context.OwnGeneratedElement(resource));
        context.AddResource(root, "scalar", 42);
        context.Activate();
        Assert.AreSame(resource, context.NameScope.Find("resource"));
        context.Dispose(); context.Dispose();
        Assert.IsTrue(child.IsDisposed); Assert.IsTrue(resource.IsDisposed);
        Assert.IsFalse(root.IsDisposed);
        Assert.IsFalse(root.Resources.ContainsKey("owned")); Assert.IsFalse(root.Resources.ContainsKey("scalar"));
        Assert.IsNull(context.NameScope.Find("child")); Assert.IsNull(context.NameScope.Find("resource"));
    }

    public TestContext TestContext { get; set; } = null!;
    private static readonly FieldInfo PropertyChangedField = typeof(BindableObject)
        .GetField("PropertyChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;

    // Test-only inspection of an event backing field; runtime binding remains static/AOT.
    private static int Subscribers(BindableObject owner)
        => ((Delegate?)PropertyChangedField.GetValue(owner))?.GetInvocationList().Length ?? 0;

    private sealed class Probe : DrawingElement
    {
        public int Copies;
        public Action? Copied;
        protected override void OnBindablePropertySetCompleted(BindableProperty property)
        {
            base.OnBindablePropertySetCompleted(property);
            if (property == WidthProperty) { Copies++; Copied?.Invoke(); }
        }
    }

    [TestMethod]
    public void PlainCopiesShareOneOwnerSubscriptionAndFilterNamedNotifications()
    {
        using var owner = new DrawingTemplatedControl { Theme = null, FontSize = 20 };
        using var root = new DrawingPanel();
        var first = new Probe(); var second = new Probe(); root.Children.Add(first); root.Children.Add(second);
        var before = Subscribers(owner);
        using (var context = new DrawingTemplateContext(owner, root))
        {
            context.Bind(first, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty);
            context.Bind(second, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty);
            Assert.AreEqual(before + 1, Subscribers(owner));
            Assert.AreEqual(20d, first.Width); Assert.AreEqual(20d, second.Width);
            var copies = first.Copies;
            owner.RaisePropertyChanged(nameof(DrawingElement.Height));
            Assert.AreEqual(copies, first.Copies);
            owner.RaisePropertyChanged("");
            Assert.AreEqual(copies + 1, first.Copies);
            owner.FontSize = 25;
            Assert.AreEqual(25d, first.Width); Assert.AreEqual(25d, second.Width);
        }
        Assert.AreEqual(before, Subscribers(owner));
        Assert.IsTrue(double.IsNaN(first.Width));
    }

    [TestMethod]
    public void ReentrantAdditionUsesAnImmutableNotificationSnapshot()
    {
        using var owner = new DrawingTemplatedControl { Theme = null, FontSize = 20 };
        using var root = new DrawingPanel();
        var first = new Probe(); var second = new Probe(); root.Children.Add(first); root.Children.Add(second);
        using var context = new DrawingTemplateContext(owner, root);
        context.Bind(first, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty);
        first.Copied = () =>
        {
            first.Copied = null;
            context.Bind(second, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty);
        };
        owner.FontSize = 26;
        Assert.AreEqual(26d, second.Width);
        Assert.AreEqual(1, second.Copies, "A newly registered binding publishes once, not twice in the current event.");
        owner.FontSize = 27;
        Assert.AreEqual(2, second.Copies);
    }

    [TestMethod]
    public void ReentrantRetirementStopsRemainingCopiesAndReleasesTheOwner()
    {
        using var owner = new DrawingTemplatedControl { Theme = null, FontSize = 20 };
        using var root = new DrawingPanel();
        var first = new Probe(); var second = new Probe(); root.Children.Add(first); root.Children.Add(second);
        var before = Subscribers(owner);
        using var context = new DrawingTemplateContext(owner, root);
        context.Bind(first, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty);
        context.Bind(second, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty);
        first.Copied = () => { first.Copied = null; context.Dispose(); };
        owner.FontSize = 26;
        Assert.AreEqual(before, Subscribers(owner));
        Assert.IsTrue(second.IsDisposed);
        var copies = second.Copies;
        owner.FontSize = 27;
        Assert.AreEqual(copies, second.Copies);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void FirstPublicationCanRetireItsContextWithoutLeakingObservation(bool converted)
    {
        using var owner = new DrawingTemplatedControl { Theme = null, FontSize = 20 };
        using var root = new Probe();
        var before = Subscribers(owner);
        using var context = new DrawingTemplateContext(owner, root);
        root.Copied = () => { root.Copied = null; context.Dispose(); };
        var options = new DrawingBindingValueOptions(false, null, false, null,
            converted ? new DrawingBindingValueConverter(static value => value) : null);
        context.Bind(root, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty, options);
        Assert.AreEqual(before, Subscribers(owner));
        var copies = root.Copies;
        owner.FontSize = 27;
        Assert.AreEqual(copies, root.Copies);
        Assert.IsTrue(double.IsNaN(root.Width));
    }

    [TestMethod]
    public void FailedFirstPublicationReleasesItsSubscription()
    {
        using var owner = new DrawingTemplatedControl { Theme = null, FontSize = 20 };
        using var root = new Probe();
        var before = Subscribers(owner);
        using var context = new DrawingTemplateContext(owner, root);
        root.Copied = () => { root.Copied = null; throw new InvalidOperationException("Publication failed."); };
        Assert.ThrowsExactly<InvalidOperationException>(() => context.Bind(root,
            DrawingElement.WidthProperty, DrawingElement.FontSizeProperty));
        Assert.AreEqual(before, Subscribers(owner));
        Assert.IsTrue(double.IsNaN(root.Width));
    }

    [TestMethod]
    public void StyleRetirementStillWithdrawsLaterSlotsAfterAPropertyCallbackThrows()
    {
        using var target = new DrawingButton { Theme = null };
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 40d),
             new DrawingStyleSetter(DrawingElement.HeightProperty, 50d),
             new DrawingStyleSetter(DrawingButton.ContentProperty, "styled")])]);
        using var session = new DrawingStyleSession(sheet, target, null);
        PropertyChangedEventHandler changed = (_, args) =>
        {
            if (args.PropertyName == nameof(DrawingElement.Width) && double.IsNaN(target.Width))
                throw new InvalidOperationException("Withdrawal callback failed.");
        };
        target.PropertyChanged += changed;
        try
        {
            Assert.ThrowsExactly<InvalidOperationException>(session.Dispose);
            Assert.IsTrue(double.IsNaN(target.Width)); Assert.IsTrue(double.IsNaN(target.Height)); Assert.IsNull(target.Content);
            Assert.IsFalse(session.IsActive);
        }
        finally { target.PropertyChanged -= changed; }
        using var replacement = sheet.Attach(target);
        Assert.AreEqual(40d, target.Width); Assert.AreEqual(50d, target.Height); Assert.AreEqual("styled", target.Content);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void UnchangedResourceChainReusesObserversWithoutAllocatingAndReparentingStillWorks()
    {
        using var first = new DrawingPanel(); using var second = new DrawingPanel(); using var target = new Probe();
        first.Children.Add(target);
        var subscriptions = new List<DrawingResourceDictionary>(); var changes = 0;
        EventHandler<DrawingResourceChangedEventArgs> changed = (_, _) => changes++;
        try
        {
            // Only existing dictionaries are observed; observing never creates one.
            DrawingResourceSubscriptions.Update(target, subscriptions, changed);
            Assert.IsNull(first.ExistingResources); Assert.IsNull(target.ExistingResources);
            Assert.AreEqual(0, subscriptions.Count);
            _ = first.Resources; _ = second.Resources; _ = target.Resources;
            DrawingResourceSubscriptions.Update(target, subscriptions, changed);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 100; index++) DrawingResourceSubscriptions.Update(target, subscriptions, changed);
            Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            first.Resources["value"] = 1; Assert.AreEqual(1, changes);
            first.Children.Remove(target); second.Children.Add(target);
            DrawingResourceSubscriptions.Update(target, subscriptions, changed);
            changes = 0;
            first.Resources["value"] = 2; Assert.AreEqual(0, changes);
            second.Resources["value"] = 3; Assert.AreEqual(1, changes);
            target.Resources["value"] = 4; Assert.AreEqual(2, changes);
            DrawingResourceSubscriptions.Update(null, subscriptions, changed);
            Assert.AreEqual(0, subscriptions.Count);
            second.Resources["value"] = 5; Assert.AreEqual(2, changes);
        }
        finally { DrawingResourceSubscriptions.Update(null, subscriptions, changed); }
    }

    [TestMethod, TestCategory("Performance")]
    public void EightCellBindingsHaveLowerSetupAllocationThanTheGeneralConverterPath()
    {
        var pairs = new (BindableProperty Target, BindableProperty Source)[]
        {
            (DrawingElement.BackgroundProperty, DrawingElement.BackgroundProperty),
            (DrawingContentPresenter.ForegroundProperty, DrawingContentControl.ForegroundProperty),
            (DrawingElement.BorderBrushProperty, DrawingElement.BorderBrushProperty),
            (DrawingElement.BorderThicknessProperty, DrawingElement.BorderThicknessProperty),
            (DrawingElement.CornerRadiusProperty, DrawingElement.CornerRadiusProperty),
            (DrawingContentPresenter.PaddingProperty, DrawingContentControl.PaddingProperty),
            (DrawingContentPresenter.HorizontalContentAlignmentProperty, DrawingTemplatedControl.HorizontalContentAlignmentProperty),
            (DrawingContentPresenter.VerticalContentAlignmentProperty, DrawingTemplatedControl.VerticalContentAlignmentProperty)
        };
        (long SetupBytes, long ReleaseBytes, double SetupMs, double ReleaseMs) Measure(bool converted, int count)
        {
            var options = new DrawingBindingValueOptions(false, null, false, null,
                converted ? new DrawingBindingValueConverter(static value => value) : null);
            var owners = new DrawingContentControl[count]; var roots = new DrawingDataGridCellPresenter[count];
            var contexts = new DrawingTemplateContext[count];
            for (var index = 0; index < count; index++)
            {
                owners[index] = new DrawingContentControl { Theme = null, Padding = new Thickness(4), Content = "cell" };
                roots[index] = new DrawingDataGridCellPresenter();
                contexts[index] = new DrawingTemplateContext(owners[index], roots[index]);
            }
            try
            {
                var watch = Stopwatch.StartNew(); var before = GC.GetAllocatedBytesForCurrentThread();
                for (var index = 0; index < count; index++)
                    foreach (var pair in pairs) contexts[index].Bind(roots[index], pair.Target, pair.Source, options);
                var setupBytes = GC.GetAllocatedBytesForCurrentThread() - before; watch.Stop(); var setupMs = watch.Elapsed.TotalMilliseconds;
                foreach (var root in roots) Assert.AreEqual(new Thickness(4), root.Padding);
                before = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
                foreach (var context in contexts) context.Dispose();
                var releaseBytes = GC.GetAllocatedBytesForCurrentThread() - before; watch.Stop();
                return (setupBytes, releaseBytes, setupMs, watch.Elapsed.TotalMilliseconds);
            }
            finally
            {
                foreach (var context in contexts) context.Dispose();
                foreach (var root in roots) root.Dispose();
                foreach (var owner in owners) owner.Dispose();
            }
        }
        Measure(false, 1); Measure(true, 1); // JIT/default-property setup outside the measured batches.
        var plain = Measure(false, 256); var general = Measure(true, 256);
        Assert.IsTrue(plain.SetupBytes < general.SetupBytes * 0.8,
            $"Eight canonical owner copies should not allocate eight relative-source observer graphs: {plain.SetupBytes}B vs {general.SetupBytes}B.");
        TestContext.WriteLine($"256 templates x 8 cell chrome bindings; setup/retirement only (owners/roots/context creation excluded): " +
            $"plain setup={plain.SetupMs:F3}ms/{plain.SetupBytes}B, retire={plain.ReleaseMs:F3}ms/{plain.ReleaseBytes}B; " +
            $"identity-converter general path setup={general.SetupMs:F3}ms/{general.SetupBytes}B, retire={general.ReleaseMs:F3}ms/{general.ReleaseBytes}B. " +
            "Path comparison, not a before/after DataGrid or browser latency benchmark.");
    }
}
