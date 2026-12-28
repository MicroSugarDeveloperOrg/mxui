using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class AdaptiveValueContractTests
{
    private IMxuiApplication? _previous;
    [TestInitialize] public void Initialize() { _previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Cleanup() => MxuiApplication.SharedApplication = _previous!;
    private static AdaptiveEnvironmentSnapshot Phone => new(AdaptivePlatform.Android, AdaptiveIdiom.Phone, AdaptiveInteraction.Touch);
    private static AdaptiveEnvironmentSnapshot Desktop => new(AdaptivePlatform.Windows, AdaptiveIdiom.Desktop, AdaptiveInteraction.Pointer);
    private static AdaptiveValue<string> Choice(Func<string>? fallback = null) => new(fallback ?? (() => "default"),
        new AdaptiveCase<string>(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), () => "phone"));

    [TestMethod]
    public void UnknownUsesDefaultAndFirstMatchingBranchIsLazyAndStable()
    {
        var source = new AdaptiveEnvironment(); using var field = new DrawingTextBlock { Theme = null };
        Adaptive.SetEnvironment(field, source); var defaults = 0; var phone = 0; var other = 0;
        var choice = new AdaptiveValue<string>(() => { defaults++; return "default"; },
            new(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), () => { phone++; return "phone"; }),
            new(new AdaptiveCondition(platform: AdaptivePlatform.Android), () => { other++; return "other"; }));
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, choice);
        Assert.AreEqual("default", field.Text); Assert.AreEqual(1, defaults); Assert.AreEqual(0, phone);
        source.Update(Phone); Assert.AreEqual("phone", field.Text); Assert.AreEqual(1, phone); Assert.AreEqual(0, other);
        source.Update(new(AdaptivePlatform.IOS, AdaptiveIdiom.Phone, AdaptiveInteraction.Touch));
        Assert.AreEqual(1, phone, "A matching branch keeps its value when only irrelevant observations change.");
        source.Update(Desktop); Assert.AreEqual("default", field.Text); Assert.AreEqual(2, defaults);
    }

    [TestMethod]
    public void AttachedDeclarationOwnerIsSeparateFromItsTargetContract()
    {
        var factories = typeof(BindableProperty<BindableObject, double?>).GetMethods()
            .Where(method => method.Name == nameof(BindableProperty<BindableObject, double?>.CreateAttached)).ToArray();
        Assert.IsTrue(factories.Any(method => method.GetParameters().Length == 11 && method.GetParameters()[0].ParameterType == typeof(string)),
            "The original factory signature must remain available to compiled third-party libraries.");
        Assert.IsTrue(factories.Any(method => method.GetParameters().Length == 12 && method.GetParameters()[0].ParameterType == typeof(Type)));
        Assert.ThrowsExactly<ArgumentNullException>(() => BindableProperty<BindableObject, double?>.CreateAttached(null!, "InvalidAdaptiveOwner", null));
        foreach (var property in new BindableProperty[] { Adaptive.EnvironmentProperty, Adaptive.PlatformProperty,
            Adaptive.IdiomProperty, Adaptive.InteractionProperty, Adaptive.ViewportWidthProperty })
        {
            Assert.AreEqual(typeof(Adaptive), property.DeclaringType);
            Assert.AreEqual(typeof(BindableObject), property.OwnerType);
            Assert.IsTrue(property.IsValidOwner(typeof(DrawingTextBlock)));
            Assert.IsTrue(property.IsValidOwner(typeof(Window)));
        }
    }

    [TestMethod]
    public void ExplicitContainerWidthIsHalfOpenAndDoesNotGuessFromTheTarget()
    {
        using var field = new DrawingTextBlock { Theme = null, Width = 300 };
        var choice = new AdaptiveValue<string>(() => "unknown",
            new(new AdaptiveCondition(maxWidth: 400), () => "narrow"),
            new(new AdaptiveCondition(minWidth: 400), () => "wide"));
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, choice);
        Assert.AreEqual("unknown", field.Text);
        Adaptive.SetViewportWidth(field, 0); Assert.AreEqual("narrow", field.Text, "Known zero is distinct from an unknown width.");
        Adaptive.SetViewportWidth(field, 399.9); Assert.AreEqual("narrow", field.Text);
        Adaptive.SetViewportWidth(field, 400); Assert.AreEqual("wide", field.Text);
        Adaptive.SetViewportWidth(field, null); Assert.AreEqual("unknown", field.Text);
        Adaptive.SetViewportWidth(field, double.NaN); Adaptive.SetViewportWidth(field, double.PositiveInfinity);
        Assert.IsNull(Adaptive.GetViewportWidth(field), "Invalid values are rejected by the dependency property's validation.");
    }

    private sealed class CountingEnvironment(AdaptiveEnvironmentSnapshot current) : IAdaptiveEnvironment
    {
        private EventHandler? _changed;
        public int Observers, Reads;
        public AdaptiveEnvironmentSnapshot Current { get { Reads++; return current; } }
        public event EventHandler? Changed { add { Observers++; _changed += value; } remove { Observers--; _changed -= value; } }
        public void Update(AdaptiveEnvironmentSnapshot next) { current = next; _changed?.Invoke(this, EventArgs.Empty); }
    }

    [TestMethod]
    public void WidthOnlyDeclarationsNeitherReadNorObserveTheEnvironment()
    {
        var environment = new CountingEnvironment(Desktop);
        using var panel = new DrawingPanel { Theme = null }; using var field = new DrawingTextBlock { Theme = null };
        using var platformField = new DrawingTextBlock { Theme = null };
        Adaptive.SetEnvironment(panel, environment); Adaptive.SetViewportWidth(panel, 800);
        panel.Children.Add(field); panel.Children.Add(platformField);
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, new AdaptiveValue<string>(() => "wide",
            new AdaptiveCase<string>(new AdaptiveCondition(maxWidth: 1000), () => "narrow")));
        Assert.AreEqual("narrow", field.Text);
        Assert.AreEqual(0, environment.Observers, "An {OnWidth}-style value has no environment input to observe.");
        Assert.AreEqual(0, environment.Reads);
        Adaptive.SetViewportWidth(panel, 1200); Assert.AreEqual("wide", field.Text, "Inherited width changes still select.");
        panel.Children.Remove(field); Adaptive.SetViewportWidth(field, 300); Assert.AreEqual("narrow", field.Text);
        panel.Children.Add(field); field.ClearValue(Adaptive.ViewportWidthProperty); Assert.AreEqual("wide", field.Text, "Ancestry changes re-read the width.");

        // A declaration with an environment dimension still reads and follows it.
        BindableValueSubscription.ApplyLocal(platformField, DrawingTextBlock.TextProperty, Choice());
        Assert.AreEqual("default", platformField.Text); Assert.AreEqual(1, environment.Observers);
        environment.Update(Phone); Assert.AreEqual("phone", platformField.Text);
        Assert.AreEqual("wide", field.Text);
    }

    [TestMethod]
    public void LogicalScopesRetargetAndLocalNullDiffersFromClearingTheOverride()
    {
        var source = new AdaptiveEnvironment(Desktop);
        using var first = new DrawingPanel { Theme = null }; using var second = new DrawingPanel { Theme = null };
        using var field = new DrawingTextBlock { Theme = null };
        Adaptive.SetEnvironment(first, source); Adaptive.SetIdiom(first, AdaptiveIdiom.Phone);
        Adaptive.SetEnvironment(second, new AdaptiveEnvironment(Phone)); Adaptive.SetIdiom(second, AdaptiveIdiom.Desktop);
        first.Children.Add(field); BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, Choice());
        Assert.AreEqual("phone", field.Text);
        Adaptive.SetIdiom(field, null); Assert.AreEqual("default", field.Text, "Local null bypasses an inherited override and reads the environment.");
        field.ClearValue(Adaptive.IdiomProperty); Assert.AreEqual("phone", field.Text);
        first.Children.Remove(field); second.Children.Add(field); Assert.AreEqual("default", field.Text);
        Adaptive.SetIdiom(second, AdaptiveIdiom.Phone); Assert.AreEqual("phone", field.Text);
    }

    [TestMethod]
    public void ThemeContributionsKeepLocalPrecedenceAndWithdrawOnlyTheirOwnValue()
    {
        var source = new AdaptiveEnvironment(Phone); using var field = new DrawingTextBlock { Theme = null, Text = "local" };
        Adaptive.SetEnvironment(field, source);
        using var lease = BindableValueSubscription.Attach(field, DrawingTextBlock.TextProperty, Choice(), BindableValuePriority.Theme);
        Assert.AreEqual("local", field.Text);
        field.ClearValue(DrawingTextBlock.TextProperty); Assert.AreEqual("phone", field.Text);
        field.Text = "still local"; source.Update(Desktop); Assert.AreEqual("still local", field.Text);
        lease.Dispose(); Assert.AreEqual("still local", field.Text);
    }

    [TestMethod]
    public void NestedSourcesRetireOnBranchChangeAndIgnoreLatePublications()
    {
        var source = new AdaptiveEnvironment(Phone); var outer = new ValueSource(); var inner = new ValueSource();
        var factory = new Factory(() => outer); using var field = new DrawingTextBlock { Theme = null };
        Adaptive.SetEnvironment(field, source);
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty,
            new AdaptiveValue<string>(() => "desktop", new AdaptiveCase<string>(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), factory)));
        Assert.AreEqual(1, factory.Calls); Assert.AreEqual(1, outer.Listeners);
        outer.Publish(true, new Factory(() => inner)); inner.Publish(true, "live"); Assert.AreEqual("live", field.Text);
        var stale = inner.Last; source.Update(Desktop); Assert.AreEqual("desktop", field.Text);
        Assert.AreEqual(0, outer.Listeners); Assert.AreEqual(0, inner.Listeners);
        stale!(true, "stale"); Assert.AreEqual("desktop", field.Text);
    }

    [TestMethod]
    public void ResourcesAreBorrowedAndReentrantConditionChangesSettleOnTheLatestBranch()
    {
        var resource = new Borrowed(); var source = new AdaptiveEnvironment(Phone);
        using var field = new DrawingTextBlock { Theme = null };
        Adaptive.SetEnvironment(field, source);
        var publications = 0;
        field.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DrawingTextBlock.Text) && field.Text == "phone")
            { publications++; source.Update(Desktop); }
        };
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, Choice());
        Assert.AreEqual("default", field.Text); Assert.AreEqual(1, publications);
        var value = new AdaptiveValue<object>(() => resource);
        using var probe = new Probe();
        using var lease = BindableValueSubscription.Attach(probe, Probe.PayloadProperty, value, BindableValuePriority.Style);
        Assert.AreSame(resource, probe.GetValue(Probe.PayloadProperty)); lease.Dispose(); Assert.AreEqual(0, resource.Disposals);
    }

    [TestMethod]
    public void StyleAndLiveSourcePublicationsRetainTheirLatestReentrantValue()
    {
        var environment = new AdaptiveEnvironment(Phone); using var styled = new DrawingTextBlock { Theme = null };
        Adaptive.SetEnvironment(styled, environment);
        styled.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingTextBlock.Text) && styled.Text == "phone") environment.Update(Desktop); };
        using var lease = BindableValueSubscription.Attach(styled, DrawingTextBlock.TextProperty, Choice(), BindableValuePriority.Style);
        Assert.AreEqual("default", styled.Text);

        var source = new ValueSource(); using var field = new DrawingTextBlock { Theme = null };
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, new Factory(() => source));
        field.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingTextBlock.Text) && field.Text == "first") source.Publish(true, "latest"); };
        source.Publish(true, "first"); Assert.AreEqual("latest", field.Text);

        var styleSource = new ValueSource(); using var styleTarget = new DrawingTextBlock { Theme = null };
        using var styleLease = BindableValueSubscription.Attach(styleTarget, DrawingTextBlock.TextProperty,
            new Factory(() => styleSource), BindableValuePriority.Style);
        styleTarget.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingTextBlock.Text) && styleTarget.Text == "first") styleSource.Publish(true, "latest"); };
        styleSource.Publish(true, "first"); Assert.AreEqual("latest", styleTarget.Text);
        styleLease.Dispose(); Assert.IsNull(styleTarget.Text); Assert.AreEqual(0, styleSource.Listeners);
    }

    [TestMethod]
    public void NonConvergingLiveSourcesFailWithABoundedDiagnostic()
    {
        var source = new ValueSource(); using var field = new DrawingTextBlock { Theme = null };
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, new Factory(() => source));
        var changes = 0;
        field.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingTextBlock.Text)) { changes++; source.Publish(true, field.Text == "one" ? "two" : "one"); } };
        var failure = Assert.ThrowsExactly<InvalidOperationException>(() => source.Publish(true, "one"));
        StringAssert.Contains(failure.Message, "32"); Assert.IsTrue(changes <= 32);
    }

    [TestMethod]
    public void SourceRetargetAndTargetDisposalReleaseSubscriptions()
    {
        var first = new ObservedEnvironment(Phone); var second = new ObservedEnvironment(Desktop);
        using var field = new DrawingTextBlock { Theme = null }; Adaptive.SetEnvironment(field, first);
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, Choice());
        Assert.AreEqual(1, first.Listeners);
        Adaptive.SetEnvironment(field, second); Assert.AreEqual(0, first.Listeners); Assert.AreEqual(1, second.Listeners);
        first.Update(Phone); Assert.AreEqual("default", field.Text);
        field.Dispose(); Assert.AreEqual(0, second.Listeners);
    }

    [TestMethod]
    public void InvalidBranchesAndSelectionInputsFailWithoutLeakingEnvironmentObservers()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AdaptiveCondition(platform: AdaptivePlatform.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AdaptiveCondition(minWidth: 400, maxWidth: 400));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AdaptiveCondition(maxWidth: double.NaN));
        using var field = new DrawingTextBlock { Theme = null }; var source = new ObservedEnvironment(Phone);
        Adaptive.SetEnvironment(field, source);
        Assert.ThrowsExactly<ArgumentException>(() => BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty,
            new AdaptiveValue<string>(new Factory(() => new object()))));
        Assert.AreEqual(0, source.Listeners);
        Assert.ThrowsExactly<ArgumentException>(() => new AdaptiveValue<double?>(() => 200).Evaluate(field, Adaptive.ViewportWidthProperty));
    }

    [TestMethod]
    public void ALongLivedEnvironmentDoesNotOwnAnUnreferencedTarget()
    {
        var source = new ObservedEnvironment(Phone); var weak = AttachAndDrop(source);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(weak.IsAlive);
        source.Update(Desktop); Assert.AreEqual(0, source.Listeners);
    }

    [TestMethod]
    public void FailedLiveBranchWithdrawsItsValueAndRecoversOnTheNextNotification()
    {
        var source = new ObservedEnvironment(Desktop); using var field = new DrawingTextBlock { Theme = null };
        Adaptive.SetEnvironment(field, source); var attempts = 0;
        var choice = new AdaptiveValue<string>(() => "desktop", new AdaptiveCase<string>(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), () =>
        { if (++attempts == 1) throw new InvalidOperationException("Transient branch failure."); return "recovered"; }));
        using var lease = BindableValueSubscription.Attach(field, DrawingTextBlock.TextProperty, choice, BindableValuePriority.Style);
        Assert.AreEqual("desktop", field.Text);
        Assert.ThrowsExactly<InvalidOperationException>(() => source.Update(Phone));
        Assert.AreNotEqual("desktop", field.Text, "A failed branch cannot retain the stale contribution.");
        source.Update(Phone); Assert.AreEqual("recovered", field.Text); Assert.AreEqual(2, attempts);
    }

    [TestMethod]
    public void ExplicitApplicationSceneUsesItsOwnEnvironmentAndKeepsLocalOverrides()
    {
        var phone = new AdaptiveEnvironment(Phone); var desktop = new AdaptiveEnvironment(Desktop);
        var first = new App(); first.ConfigureAdaptivePresentation(phone, null, null, null);
        var other = new App(); other.ConfigureAdaptivePresentation(desktop, null, null, null);
        MxuiApplication.SharedApplication = other;
        using var scene = new DrawingScene(first); using var field = new DrawingTextBlock { Theme = null };
        scene.Children.Add(field); BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, Choice());
        Assert.AreEqual("phone", field.Text, "The scene's explicit application wins over the shared application.");
        Adaptive.SetEnvironment(scene, desktop); Assert.AreEqual("default", field.Text);
        scene.ClearValue(Adaptive.EnvironmentProperty); Assert.AreEqual("phone", field.Text);
        using var isolated = new DrawingScene(null); Adaptive.SetEnvironment(isolated, desktop);
        var scope = new DrawingApplicationScope(isolated, first);
        Assert.AreSame(desktop, Adaptive.GetEnvironment(isolated), "Application fallback must not overwrite an explicit scene scope.");
        scope.Dispose(); isolated.ClearValue(Adaptive.EnvironmentProperty);
        Assert.IsNull(Adaptive.GetEnvironment(isolated), "Detaching the application withdraws only its environment contribution.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AttachAndDrop(IAdaptiveEnvironment source)
    {
        var field = new DrawingTextBlock { Theme = null }; Adaptive.SetEnvironment(field, source);
        BindableValueSubscription.ApplyLocal(field, DrawingTextBlock.TextProperty, Choice()); return new WeakReference(field);
    }

    private sealed class Factory(Func<object?> create) : IBindableValueFactory
    { internal int Calls; public object? Evaluate(BindableObject target, BindableProperty property) { Calls++; return create(); } }
    private sealed class ValueSource : IBindableValueSource
    {
        private event Action<bool, object?>? Changed;
        internal Action<bool, object?>? Last;
        internal int Listeners;
        public IDisposable Subscribe(Action<bool, object?> publish)
        { Changed += publish; Last = publish; Listeners++; return new Close(() => { Changed -= publish; Listeners--; }); }
        internal void Publish(bool set, object? value) => Changed?.Invoke(set, value);
    }
    private sealed class Borrowed : IDisposable { internal int Disposals; public void Dispose() => Disposals++; }
    private sealed class Probe : DrawingPanel
    { internal static readonly BindableProperty<Probe, object?> PayloadProperty = BindableProperty<Probe, object?>.Create("AdaptivePayload", null); }
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class Close(Action action) : IDisposable
    { private Action? _action = action; public void Dispose() { var close = _action; _action = null; close?.Invoke(); } }
    private sealed class ObservedEnvironment(AdaptiveEnvironmentSnapshot snapshot) : IAdaptiveEnvironment
    {
        private EventHandler? _changed;
        internal int Listeners;
        public AdaptiveEnvironmentSnapshot Current { get; private set; } = snapshot;
        public event EventHandler? Changed { add { _changed += value; Listeners++; } remove { _changed -= value; Listeners--; } }
        internal void Update(AdaptiveEnvironmentSnapshot value) { Current = value; _changed?.Invoke(this, EventArgs.Empty); }
    }
}
