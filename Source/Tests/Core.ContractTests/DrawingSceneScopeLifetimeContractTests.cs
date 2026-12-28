using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSceneScopeLifetimeContractTests
{
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class Style : IDrawingStyle
    {
        public DrawingResourceDictionary? Resources { get; } = new();
        internal bool FailAttach, FailDispose;
        internal int Attaches, Disposes;
        internal Action? OnAttach, OnDispose;
        public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0)
        {
            Attaches++; OnAttach?.Invoke(); if (FailAttach) throw new InvalidOperationException("attach primary");
            return new Lease(this);
        }
        private sealed class Lease(Style owner) : IDisposable
        {
            private bool _disposed;
            public void Dispose()
            {
                if (_disposed) return; _disposed = true; owner.Disposes++; owner.OnDispose?.Invoke();
                if (owner.FailDispose) throw new InvalidOperationException("lease cleanup");
            }
        }
    }
    [TestMethod]
    public void FailedPageScopeRestoresLastCommittedResourcesThemeAndSubscriptions()
    {
        using var scene = new DrawingScene(null);
        var previous = new DrawingStyleScope { RequestedThemeVariant = ThemeVariant.Dark };
        previous.Resources["ink"] = Brushes.Red; var oldStyle = new Style(); previous.Styles.Add(oldStyle);
        var next = new DrawingStyleScope { RequestedThemeVariant = ThemeVariant.Light };
        next.Resources["ink"] = Brushes.Blue; var failing = new Style { FailAttach = true }; next.Styles.Add(failing);
        scene.SetNativeStyleScopes([previous]); Assert.AreEqual(ThemeVariant.Dark, scene.ActualThemeVariant);
        Assert.Throws<Exception>(() => scene.SetNativeStyleScopes([next]));
        Assert.IsTrue(scene.TryFindResource("ink", out var ink)); Assert.AreEqual(Brushes.Red, ink);
        Assert.AreEqual(ThemeVariant.Dark, scene.ActualThemeVariant);
        var attaches = failing.Attaches; next.Styles.Add(new Style()); Assert.AreEqual(attaches, failing.Attaches);
        previous.RequestedThemeVariant = ThemeVariant.Light; Assert.AreEqual(ThemeVariant.Light, scene.ActualThemeVariant);
        Assert.AreEqual(2, oldStyle.Attaches);
    }
    [TestMethod]
    public void PageScopeDisposalReleasesAllLeasesAndResourcesDespiteOneFailure()
    {
        using var scene = new DrawingScene(null); var scope = new DrawingStyleScope();
        var first = new Style(); var second = new Style { FailDispose = true };
        scope.Styles.Add(first); scope.Styles.Add(second); scope.Resources["scope"] = Brushes.Red;
        var connection = new DrawingPageScope(scene, false); connection.SetScopes([scope]);
        Assert.Throws<Exception>(connection.Dispose); Assert.AreEqual(1, first.Disposes); Assert.AreEqual(1, second.Disposes);
        Assert.IsFalse(scene.TryFindResource("scope", out _)); Assert.AreEqual(0, scene.Resources.MergedDictionaries.Count);
        connection.Dispose(); scope.Styles.Clear(); Assert.AreEqual(1, first.Disposes);
    }
    [TestMethod]
    public void ApplicationScopeAttachFailurePreservesPrimaryAndCleanupErrorsWithoutLeakingResources()
    {
        var app = new App(); var first = new Style { FailDispose = true }; var next = new Style { FailAttach = true };
        app.Styles.Add(first); app.Styles.Add(next); app.Resources["scope"] = Brushes.Red;
        using var scene = new DrawingScene(null);
        var failure = Assert.Throws<AggregateException>(() => new DrawingApplicationScope(scene, app));
        var messages = failure.Flatten().InnerExceptions.Select(error => error.Message).ToArray();
        CollectionAssert.Contains(messages, "attach primary"); CollectionAssert.Contains(messages, "lease cleanup");
        Assert.AreEqual(1, first.Disposes); Assert.AreEqual(0, scene.Resources.MergedDictionaries.Count);
        var attaches = next.Attaches; app.Styles.Clear(); app.Styles.Add(next); Assert.AreEqual(attaches, next.Attaches);
    }
    [TestMethod]
    public void ApplicationScopeDisposeFailureStillUnsubscribesAndClearsMergedResources()
    {
        var app = new App(); var first = new Style(); var second = new Style { FailDispose = true };
        app.Styles.Add(first); app.Styles.Add(second); app.Resources["scope"] = Brushes.Red;
        using var scene = new DrawingScene(null); var connection = new DrawingApplicationScope(scene, app);
        Assert.Throws<Exception>(connection.Dispose); Assert.AreEqual(1, first.Disposes); Assert.AreEqual(1, second.Disposes);
        Assert.AreEqual(0, scene.Resources.MergedDictionaries.Count); Assert.IsFalse(scene.TryFindResource("scope", out _));
        var attaches = first.Attaches; app.Styles.Clear(); app.Styles.Add(first); Assert.AreEqual(attaches, first.Attaches);
        connection.Dispose();
    }
    [TestMethod]
    public void ApplicationStyleReentryDoesNotRetireTheSameLeaseTwiceOrEnumerateLiveCollections()
    {
        var app = new App(); var first = new Style(); var second = new Style(); var reentered = false;
        first.OnAttach = () => { if (!reentered) { reentered = true; app.Styles.Add(second); } };
        app.Styles.Add(first); using var scene = new DrawingScene(null);
        var connection = new DrawingApplicationScope(scene, app);
        Assert.AreEqual(2, first.Attaches); Assert.AreEqual(1, first.Disposes); Assert.AreEqual(1, second.Attaches);
        connection.Dispose(); Assert.AreEqual(2, first.Disposes); Assert.AreEqual(1, second.Disposes);
    }
    [TestMethod]
    public void SceneDisposalInsideStyleAttachDisposesTheReturnedLeaseInsteadOfCommittingIt()
    {
        var app = new App(); var scene = new DrawingScene(null); var first = new Style { OnAttach = scene.Dispose };
        app.Styles.Add(first); using var connection = new DrawingApplicationScope(scene, app);
        Assert.IsTrue(scene.IsDisposed); Assert.AreEqual(1, first.Attaches); Assert.AreEqual(1, first.Disposes);
    }
    [TestMethod]
    public void LeaseDisposalCanReenterStyleCollectionWithoutResurrectingRetiredLeases()
    {
        var app = new App(); var first = new Style(); var second = new Style(); var reentered = false;
        first.OnDispose = () => { if (!reentered) { reentered = true; app.Styles.Add(second); } };
        app.Styles.Add(first); using var scene = new DrawingScene(null);
        using var connection = new DrawingApplicationScope(scene, app); app.Styles.Add(new Style());
        Assert.IsTrue(reentered); Assert.AreEqual(first.Attaches - 1, first.Disposes);
        Assert.AreEqual(second.Attaches - 1, second.Disposes);
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ScopeDisposedByRetiredLeaseDoesNotRepopulateItsResources(bool page)
    {
        using var scene = new DrawingScene(null); var app = new App(); var scope = new DrawingStyleScope();
        var first = new Style(); var next = new Style();
        var styles = page ? scope.Styles : app.Styles; styles.Add(first);
        IDisposable connection;
        if (page)
        {
            var pageScope = new DrawingPageScope(scene, false); pageScope.SetScopes([scope]); connection = pageScope;
        }
        else connection = new DrawingApplicationScope(scene, app);
        try
        {
            var merged = scene.Resources.MergedDictionaries.Single(); first.OnDispose = connection.Dispose;
            styles.Add(next);
            Assert.AreEqual(0, scene.Resources.MergedDictionaries.Count);
            Assert.AreEqual(0, merged.MergedDictionaries.Count);
            Assert.AreEqual(0, next.Attaches); Assert.AreEqual(1, first.Disposes);
        }
        finally { connection.Dispose(); }
    }
}
