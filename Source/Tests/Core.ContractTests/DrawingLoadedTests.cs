﻿using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    [TestMethod]
    public void DisposingContentInsideLoadedDoesNotLeakOrContinueUsingController()
    {
        var host = new Host();
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => host);
            return provider;
        });

        using var content = new IndependentContent(); var unloaded = 0;
        content.Loaded += (_, _) => content.Dispose();
        content.Unloaded += (_, _) => unloaded++;
        using var view = new DrawingContentView(content);
        Assert.IsNull(view.Handler); Assert.IsFalse(content.Presented);
        Assert.AreEqual(1, unloaded); Assert.AreEqual(1, host.Disposals);
    }

    [TestMethod]
    public void UnloadedFailureStillReleasesHostAndPresentation()
    {
        var host = new Host();
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => host);
            return provider;
        });

        using var content = new IndependentContent();
        content.Unloaded += (_, _) => throw new InvalidOperationException("Unloaded callback");
        using var view = new DrawingContentView(content);
        Assert.ThrowsExactly<InvalidOperationException>(() => view.Handler!.DisconnectHandler());
        Assert.IsNull(view.Handler); Assert.IsFalse(content.Presented);
        Assert.AreEqual(1, host.Disposals); Assert.AreEqual(1, host.LeaseDisposals);
    }

    [TestMethod]
    public void ContentLoadedUnloadedFollowMountAndViewNotifications()
    {
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => new Host());
            return provider;
        });

        using var content = new IndependentContent();
        var loads = 0; var unloads = 0;
        content.Loaded += (_, _) => loads++; content.Unloaded += (_, _) => unloads++;
        using var view = new DrawingContentView(content);
        Assert.AreEqual(1, loads); // Logical mount does not require an available graphics surface.
        view.OnLoaded(); Assert.AreEqual(1, loads);
        view.OnUnloaded(); view.OnUnloaded(); Assert.AreEqual(1, unloads);
        view.OnLoaded(); Assert.AreEqual(2, loads);
        view.Dispose(); Assert.AreEqual(2, unloads);
        content.Dispose(); Assert.AreEqual(2, unloads);
    }

    [TestMethod]
    public void LoadedFailureRollsBackAndNotifiesUnloaded()
    {
        var host = new Host();
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => host);
            return provider;
        });

        using var content = new IndependentContent(); var unloads = 0;
        content.Loaded += (_, _) => throw new InvalidOperationException("Loaded callback");
        content.Unloaded += (_, _) => unloads++;
        Assert.ThrowsExactly<InvalidOperationException>(() => new DrawingContentView(content));
        Assert.AreEqual(1, unloads); Assert.IsFalse(content.Presented);
        Assert.AreEqual(1, host.Disposals); Assert.AreEqual(1, host.LeaseDisposals);
    }

    [TestMethod]
    public void LoadedTreeHandlesDynamicAddReplaceRemoveAndClear()
    {
        using var root = new DrawingScene(); using var panel = new DrawingPanel();
        using var a = new DrawingButton(); using var b = new DrawingButton();
        var loads = 0; var unloads = 0;
        a.Loaded += (_, _) => loads++; b.Loaded += (_, _) => loads++;
        a.Unloaded += (_, _) => unloads++; b.Unloaded += (_, _) => unloads++;
        root.Children.Add(panel); root.OnLoaded();
        panel.Children.Add(a); Assert.AreEqual(1, loads);
        panel.Children[0] = b; Assert.AreEqual(2, loads); Assert.AreEqual(1, unloads);
        panel.Children.Remove(b); Assert.AreEqual(2, unloads);
        panel.Children.Add(a); panel.Children.Add(b); Assert.AreEqual(4, loads);
        panel.Children.Clear(); Assert.AreEqual(4, unloads);
        root.OnUnloaded(); Assert.AreEqual(4, unloads);
    }

    [TestMethod]
    public void ThrowingLifecycleSubscriberDoesNotSkipSiblings()
    {
        using var root = new DrawingScene(); using var a = new DrawingButton(); using var b = new DrawingButton();
        root.Children.Add(a); root.Children.Add(b);
        var loaded = 0; var unloaded = 0;
        a.Loaded += (_, _) => throw new InvalidOperationException("first child");
        b.Loaded += (_, _) => loaded++;
        a.Unloaded += (_, _) => throw new InvalidOperationException("first child");
        b.Unloaded += (_, _) => unloaded++;
        Assert.ThrowsExactly<InvalidOperationException>(() => root.OnLoaded()); Assert.AreEqual(1, loaded);
        Assert.ThrowsExactly<InvalidOperationException>(() => root.OnUnloaded()); Assert.AreEqual(1, unloaded);
        root.OnUnloaded(); Assert.AreEqual(1, unloaded);
    }
}
