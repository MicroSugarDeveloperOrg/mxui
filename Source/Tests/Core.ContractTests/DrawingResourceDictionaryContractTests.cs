using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingResourceDictionaryContractTests
{
    [TestMethod]
    public void GeneratedScopeReplacementPublishesFinalLookupAndRetainsDuplicateEdges()
    {
        var root = new DrawingResourceDictionary();
        var first = new DrawingResourceDictionary { ["ink"] = "first" };
        var second = new DrawingResourceDictionary { ["ink"] = "second" };
        root.MergedDictionaries.Add(first); root.MergedDictionaries.Add(first);
        var changes = 0;
        root.Changed += (_, _) => changes++;
        root.ReplaceMergedScope(new[] { first, second, first });
        Assert.AreEqual(1, changes);
        Assert.IsTrue(root.TryFindResource("ink", null, out var value)); Assert.AreEqual("first", value);
        root.ReplaceMergedScope(new[] { second });
        Assert.AreEqual(2, changes);
        Assert.IsTrue(root.TryFindResource("ink", null, out value)); Assert.AreEqual("second", value);
        var previous = changes; first["ink"] = "retired";
        Assert.AreEqual(previous, changes, "All retired duplicate observers must be released.");
        second["ink"] = "live";
        Assert.AreEqual(previous + 1, changes);
        Assert.IsTrue(root.TryFindResource("ink", null, out value)); Assert.AreEqual("live", value);
        root.ReplaceMergedScope(Array.Empty<DrawingResourceDictionary>());
        Assert.IsFalse(root.TryFindResource("ink", null, out _));
        previous = changes; second["ink"] = "detached"; Assert.AreEqual(previous, changes);
    }

    [TestMethod]
    public void InvalidGeneratedScopeReplacementLeavesPreviousGraphAndObserversIntact()
    {
        var root = new DrawingResourceDictionary();
        var previous = new DrawingResourceDictionary { ["ink"] = "previous" };
        root.MergedDictionaries.Add(previous);
        var cyclic = new DrawingResourceDictionary(); cyclic.MergedDictionaries.Add(root);
        var changes = 0; root.Changed += (_, _) => changes++;
        Assert.ThrowsExactly<InvalidOperationException>(() => root.ReplaceMergedScope(new[] { previous, cyclic }));
        Assert.AreEqual(0, changes); Assert.AreSame(previous, root.MergedDictionaries.Single());
        previous["ink"] = "still live";
        Assert.AreEqual(1, changes);
        Assert.IsTrue(root.TryFindResource("ink", null, out var value)); Assert.AreEqual("still live", value);
    }

    [TestMethod]
    public void AGraphMutationDuringLookupDoesNotCacheAnObsoleteMiss()
    {
        var root = new DrawingResourceDictionary(); var first = new DrawingResourceDictionary(); var last = new DrawingResourceDictionary();
        first.Add(new LookupMutationKey(() => last["caption"] = 42), "unrelated");
        last["other"] = 1; root.MergedDictionaries.Add(first); root.MergedDictionaries.Add(last);
        // The later dictionary has already been visited when the earlier
        // dictionary's equality callback adds the value to it.
        Assert.IsFalse(root.TryFindResource("caption", out _));
        Assert.IsTrue(root.TryFindResource("caption", out var value)); Assert.AreEqual(42, value);
    }

    private sealed class LookupMutationKey(Action mutation)
    {
        private Action? _mutation = mutation;
        public override int GetHashCode() => "caption".GetHashCode();
        public override bool Equals(object? value)
        {
            if (ReferenceEquals(this, value)) return true;
            if (value is "caption") { var action = _mutation; _mutation = null; action?.Invoke(); }
            return false;
        }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WarmResourceGraphLookupsAllocateNothingAndKeepThemeAndNullPrecedenceLive()
    {
        var root = new DrawingResourceDictionary(); var shared = new DrawingResourceDictionary();
        var dark = new DrawingResourceDictionary(); root.MergedDictionaries.Add(shared); root.ThemeDictionaries["dark"] = dark;
        shared[typeof(DrawingButton)] = "shared"; dark[typeof(DrawingButton)] = null;
        root.TryFindResource(typeof(DrawingButton), "dark", out _); root.TryFindResource("missing", "dark", out _);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 100; index++)
        { root.TryFindResource(typeof(DrawingButton), "dark", out _); root.TryFindResource("missing", "dark", out _); }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsTrue(root.TryFindResource(typeof(DrawingButton), "dark", out var value)); Assert.IsNull(value);
        dark.Remove(typeof(DrawingButton));
        Assert.IsTrue(root.TryFindResource(typeof(DrawingButton), "dark", out value)); Assert.AreEqual("shared", value);
        shared["missing"] = 42; Assert.IsTrue(root.TryFindResource("missing", "dark", out value)); Assert.AreEqual(42, value);
        shared[typeof(DrawingButton)] = "updated";
        Assert.IsTrue(root.TryFindResource(typeof(DrawingButton), "dark", out value)); Assert.AreEqual("updated", value);
        root.MergedDictionaries.Clear(); Assert.IsFalse(root.TryFindResource(typeof(DrawingButton), "dark", out _));
    }

    [TestMethod]
    public void InvalidatingGraphLookupsReleasesRemovedValuesWithoutAnotherRead()
    {
        var root = new DrawingResourceDictionary(); var child = new DrawingResourceDictionary(); root.MergedDictionaries.Add(child);
        var retired = CacheThenRemove(root, child);
        for (var attempt = 0; attempt < 3 && retired.IsAlive; attempt++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(retired.IsAlive); GC.KeepAlive(root); GC.KeepAlive(child);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference CacheThenRemove(DrawingResourceDictionary root, DrawingResourceDictionary child)
    {
        var value = new object(); child["retired"] = value;
        root.TryFindResource("retired", out _); child.Remove("retired");
        return new WeakReference(value);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RetiringManyFrameworkResourceObserversDoesNotCopyOtherListeners()
    {
        var resources = new DrawingResourceDictionary();
        var observers = Enumerable.Range(0, 4096).Select(_ => new ResourceObserver()).ToArray();
        var callbacks = observers.Select(observer => new EventHandler<DrawingResourceChangedEventArgs>(observer.Changed)).ToArray();
        foreach (var callback in callbacks) DrawingResourceSubscriptions.Add(resources, callback);
        resources["value"] = 1;
        Assert.IsTrue(observers.All(observer => observer.Count == 1));
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var callback in callbacks) DrawingResourceSubscriptions.Remove(resources, callback);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsTrue(allocated < 1024 * 1024, $"Listener removal allocated {allocated} bytes.");
        resources["value"] = 2;
        Assert.IsTrue(observers.All(observer => observer.Count == 1));
        GC.KeepAlive(callbacks);
    }

    [TestMethod]
    public void ResourceObserversHandleReentrantRemovalAndThrowingPublicCallbacks()
    {
        var resources = new DrawingResourceDictionary();
        var added = new ResourceObserver(); var removed = new ResourceObserver();
        var first = new ResourceObserver(() =>
        {
            DrawingResourceSubscriptions.Remove(resources, removed.Changed);
            DrawingResourceSubscriptions.Add(resources, added.Changed);
        });
        DrawingResourceSubscriptions.Add(resources, first.Changed);
        DrawingResourceSubscriptions.Add(resources, removed.Changed);
        resources.Changed += (_, _) => throw new InvalidOperationException("public callback");
        Assert.ThrowsExactly<InvalidOperationException>(() => resources["value"] = 1);
        Assert.AreEqual(1, first.Count); Assert.AreEqual(0, removed.Count); Assert.AreEqual(0, added.Count);
        DrawingResourceSubscriptions.Remove(resources, first.Changed);
        Assert.ThrowsExactly<InvalidOperationException>(() => resources["value"] = 2);
        Assert.AreEqual(1, added.Count);
        GC.KeepAlive(first); GC.KeepAlive(removed); GC.KeepAlive(added);
    }

    private sealed class ResourceObserver(Action? changed = null)
    {
        internal int Count;
        internal void Changed(object? sender, DrawingResourceChangedEventArgs args) { Count++; changed?.Invoke(); }
    }

    [TestMethod]
    public void RemovedSharedResourceReferencesDoNotRetainRetiredParents()
    {
        var shared = new DrawingResourceDictionary();
        var retired = DetachParent(shared);
        for (var attempt = 0; attempt < 3 && retired.IsAlive; attempt++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(retired.IsAlive, "Reverse invalidation edges must be released with forwarding subscriptions.");
        shared["value"] = 1; GC.KeepAlive(shared);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference DetachParent(DrawingResourceDictionary shared)
    {
        var parent = new DrawingResourceDictionary();
        parent.MergedDictionaries.Add(shared); parent.MergedDictionaries.Add(shared);
        parent.ThemeDictionaries["dark"] = shared; parent.ThemeDictionaries["light"] = shared;
        parent.TryFindResource("value", "dark", out _);
        parent.MergedDictionaries.Clear(); parent.ThemeDictionaries.Clear();
        return new WeakReference(parent);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void UnrelatedResourceMutationsKeepEmptyGraphLookupAllocationFree()
    {
        var root = new DrawingResourceDictionary(); var branch = root;
        for (var index = 0; index < 16; index++)
        {
            var next = new DrawingResourceDictionary(); branch.MergedDictionaries.Add(next); branch = next;
        }
        var unrelated = new DrawingResourceDictionary();
        root.TryFindResource("missing", out _);
        long lookupBytes = 0;
        for (var index = 0; index < 100; index++)
        {
            unrelated["value"] = index;
            var before = GC.GetAllocatedBytesForCurrentThread();
            root.TryFindResource("missing", out _);
            lookupBytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Assert.AreEqual(0L, lookupBytes, "Changes outside the graph must not invalidate its presence cache.");
        branch["missing"] = null;
        Assert.IsTrue(root.TryFindResource("missing", out var value)); Assert.IsNull(value);
        branch.Clear(); Assert.IsFalse(root.TryFindResource("missing", out _));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void SharedResourceEdgesRemainInvalidatedUntilLastMergeOrThemeReferenceIsRemoved()
    {
        var root = new DrawingResourceDictionary(); var shared = new DrawingResourceDictionary();
        root.MergedDictionaries.Add(shared); root.MergedDictionaries.Add(shared);
        root.ThemeDictionaries["dark"] = shared; root.ThemeDictionaries["light"] = shared;
        Assert.IsFalse(root.TryFindResource("value", "dark", out _));
        root.MergedDictionaries.RemoveAt(0); root.ThemeDictionaries.Remove("light");
        shared["value"] = 1; Assert.IsTrue(root.TryFindResource("value", "dark", out var value)); Assert.AreEqual(1, value);
        shared.Clear(); Assert.IsFalse(root.TryFindResource("value", "dark", out _));
        root.MergedDictionaries.Clear();
        shared["value"] = 2; Assert.IsTrue(root.TryFindResource("value", "dark", out value)); Assert.AreEqual(2, value);
        shared.Clear(); Assert.IsFalse(root.TryFindResource("value", "dark", out _));
        root.ThemeDictionaries.Clear(); root.TryFindResource("value", "dark", out _);
        shared["value"] = 3;
        var before = GC.GetAllocatedBytesForCurrentThread(); root.TryFindResource("value", "dark", out _);
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsFalse(root.TryFindResource("value", "dark", out _));
    }

    [TestMethod]
    public void ResourceGraphReplacementInvalidatesEveryParentBeforeEarlierChildObservers()
    {
        var shared = new DrawingResourceDictionary(); var left = new DrawingResourceDictionary(); var right = new DrawingResourceDictionary();
        shared.Changed += (_, _) =>
        {
            Assert.IsTrue(left.TryFindResource("value", "dark", out var a));
            Assert.IsTrue(right.TryFindResource("value", out var b));
            Assert.AreEqual(a, b);
        };
        left.ThemeDictionaries["dark"] = shared; right.MergedDictionaries.Add(shared);
        Assert.IsFalse(left.TryFindResource("value", "dark", out _)); Assert.IsFalse(right.TryFindResource("value", out _));
        shared["value"] = 7;
        var empty = new DrawingResourceDictionary();
        left.ThemeDictionaries["dark"] = empty; right.MergedDictionaries[0] = empty;
        Assert.IsFalse(left.TryFindResource("value", "dark", out _)); Assert.IsFalse(right.TryFindResource("value", out _));
        empty["value"] = 8;
        Assert.IsTrue(left.TryFindResource("value", "dark", out var value)); Assert.AreEqual(8, value);
        Assert.IsTrue(right.TryFindResource("value", out value)); Assert.AreEqual(8, value);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void PlainResourceLookupsDoNotAllocateGraphTraversalState()
    {
        var resources = new DrawingResourceDictionary { ["caption"] = "value", ["nullable"] = null };
        for (var index = 0; index < 100; index++) Read();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1000; index++) Read();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreEqual(0L, bytes, "Plain hit/miss/null lookup should not create lists, closures or visited sets.");
        Assert.IsTrue(resources.TryFindResource("nullable", "dark", out var value)); Assert.IsNull(value);
        resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary { ["caption"] = "dark" };
        Assert.IsTrue(resources.TryFindResource("caption", "dark", out value)); Assert.AreEqual("dark", value);
        resources.ThemeDictionaries.Clear(); resources["caption"] = "updated";
        Assert.IsTrue(resources.TryFindResource("caption", "dark", out value)); Assert.AreEqual("updated", value);

        void Read()
        {
            resources.TryFindResource("caption", "dark", out _);
            resources.TryFindResource("missing", "dark", out _);
            resources.TryFindResource("nullable", "dark", out _);
        }
    }

    [TestMethod]
    public void SharedResourceGraphPreservesThemeReverseMergeAndStoredNullPrecedence()
    {
        var shared = new DrawingResourceDictionary { ["fallback"] = "shared" };
        var first = new DrawingResourceDictionary { ["caption"] = "first" };
        var last = new DrawingResourceDictionary { ["caption"] = "last", ["nullable"] = null };
        first.MergedDictionaries.Add(shared); last.MergedDictionaries.Add(shared);
        var root = new DrawingResourceDictionary();
        root.MergedDictionaries.Add(first); root.MergedDictionaries.Add(last);
        root.ThemeDictionaries["dark"] = new DrawingResourceDictionary { ["caption"] = "dark" };
        Assert.IsTrue(root.TryFindResource("caption", "dark", out var value)); Assert.AreEqual("dark", value);
        Assert.IsTrue(root.TryFindResource("caption", "light", out value)); Assert.AreEqual("last", value);
        Assert.IsTrue(root.TryFindResource("fallback", "dark", out value)); Assert.AreEqual("shared", value);
        Assert.IsTrue(root.TryFindResource("nullable", "dark", out value)); Assert.IsNull(value);
        Assert.IsFalse(root.TryFindResource("missing", "dark", out _));
        shared["fallback"] = "updated";
        Assert.IsTrue(root.TryFindResource("fallback", "dark", out value)); Assert.AreEqual("updated", value);
    }

    [TestMethod]
    public void EmptyDictionaryStructureStillNotifiesAndLaterResourcesInvalidateLookup()
    {
        var root = new DrawingResourceDictionary(); var empty = new DrawingResourceDictionary();
        var changes = new List<DrawingResourceChangedEventArgs>(); root.Changed += (_, e) => changes.Add(e);
        root.MergedDictionaries.Add(empty);
        Assert.AreEqual(1, changes.Count); Assert.IsFalse(changes[^1].MayChangeLookup);
        empty["value"] = null;
        Assert.IsTrue(changes[^1].MayChangeLookup);
        Assert.IsTrue(root.TryFindResource("value", out var value)); Assert.IsNull(value);
        root.MergedDictionaries.Remove(empty); Assert.IsTrue(changes[^1].MayChangeLookup);
        var themed = new DrawingResourceDictionary(); root.ThemeDictionaries["dark"] = themed;
        Assert.IsFalse(changes[^1].MayChangeLookup);
        var merged = new DrawingResourceDictionary(); themed.MergedDictionaries.Add(merged);
        Assert.IsFalse(changes[^1].MayChangeLookup);
        merged["value"] = 3;
        Assert.IsTrue(changes[^1].MayChangeLookup); Assert.AreEqual("dark", changes[^1].Theme);
        Assert.IsTrue(root.TryFindResource("value", "dark", out value)); Assert.AreEqual(3, value);
    }

    [TestMethod]
    public void ResolvedLookup_UsesLocalThenReverseMergedOrderAndPreservesNull()
    {
        var resources = new DrawingResourceDictionary();
        var first = new DrawingResourceDictionary { ["accent"] = "first", ["fallback"] = 1 };
        var second = new DrawingResourceDictionary { ["accent"] = "second", ["nullable"] = null };
        resources.MergedDictionaries.Add(first);
        resources.MergedDictionaries.Add(second);

        Assert.IsTrue(resources.TryFindResource("accent", out var accent));
        Assert.AreEqual("second", accent);
        Assert.IsTrue(resources.TryFindResource("nullable", out var nullable));
        Assert.IsNull(nullable);
        Assert.IsTrue(resources.TryFindResource("fallback", out var fallback));
        Assert.AreEqual(1, fallback);

        resources["accent"] = "local";
        Assert.IsTrue(resources.TryFindResource("accent", out accent));
        Assert.AreEqual("local", accent);
        Assert.AreEqual(1, resources.Count, "IDictionary enumeration represents local entries only.");
    }

    [TestMethod]
    public void ThemeDictionary_OverridesDefaultAndFallsBackForMissingKeys()
    {
        var resources = new DrawingResourceDictionary
        {
            ["accent"] = "default",
            ["spacing"] = 8
        };
        resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary
        {
            ["accent"] = "dark"
        };

        Assert.IsTrue(resources.TryFindResource("accent", "dark", out var accent));
        Assert.AreEqual("dark", accent);
        Assert.IsTrue(resources.TryFindResource("spacing", "dark", out var spacing));
        Assert.AreEqual(8, spacing);
        Assert.IsTrue(resources.TryFindResource("accent", "light", out accent));
        Assert.AreEqual("default", accent);
    }

    [TestMethod]
    public void ElementLookup_FollowsLogicalParentBeforeTemplatedParent()
    {
        using var logical = new DrawingPanel();
        using var template = new DrawingPanel();
        using var child = new DrawingButton();
        logical.Resources["value"] = "logical";
        template.Resources["value"] = "template";
        template.Resources["template-only"] = 7;
        DrawingTree.SetTemplatedParent(child, template);

        Assert.IsTrue(child.TryFindResource("value", out var value));
        Assert.AreEqual("template", value);

        logical.Children.Add(child);
        Assert.IsTrue(child.TryFindResource("value", out value));
        Assert.AreEqual("logical", value);
        Assert.IsFalse(child.TryFindResource("template-only", out _),
            "Templated ancestry is fallback for a missing logical parent, not a second parallel chain.");
    }

    [TestMethod]
    public void LogicalReparent_ImmediatelyUsesCommittedResourceScope()
    {
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var child = new DrawingButton();
        first.Resources["scope"] = 1;
        second.Resources["scope"] = 2;
        first.LogicalOnlyChildren.Add(child);
        Assert.IsTrue(child.TryFindResource("scope", out var value));
        Assert.AreEqual(1, value);

        DrawingTree.MoveLogical(child, second.LogicalOnlyChildren, 0);

        Assert.IsTrue(child.TryFindResource("scope", out value));
        Assert.AreEqual(2, value);
    }

    [TestMethod]
    public void NestedChangesBubbleWithResourceAndThemeIdentity()
    {
        var resources = new DrawingResourceDictionary();
        var merged = new DrawingResourceDictionary();
        var dark = new DrawingResourceDictionary();
        resources.MergedDictionaries.Add(merged);
        resources.ThemeDictionaries["dark"] = dark;
        var changes = new List<DrawingResourceChangedEventArgs>();
        resources.Changed += (_, e) => changes.Add(e);

        merged["merged"] = 1;
        dark["accent"] = 2;

        Assert.AreEqual("merged", changes[0].Key);
        Assert.IsNull(changes[0].Theme);
        Assert.AreEqual("accent", changes[1].Key);
        Assert.AreEqual("dark", changes[1].Theme);
    }

    [TestMethod]
    public void MergeAndThemeGraphs_RejectDirectAndIndirectCycles()
    {
        var first = new DrawingResourceDictionary();
        var second = new DrawingResourceDictionary();
        var third = new DrawingResourceDictionary();
        first.MergedDictionaries.Add(second);
        second.ThemeDictionaries["dark"] = third;

        Assert.ThrowsExactly<InvalidOperationException>(() => third.MergedDictionaries.Add(first));
        Assert.ThrowsExactly<InvalidOperationException>(() => first.ThemeDictionaries["self"] = first);
    }

    [TestMethod]
    public void StaticResource_IsAValidatedLocalValueAndMissingKeyDoesNotMutateTarget()
    {
        using var scene = new DrawingScene(null);
        scene.OnLoaded();
        using var root = new DrawingPanel();
        scene.Children.Add(root);
        using var child = new DrawingButton { Width = 5 };
        root.Resources["width"] = 24d;
        root.Children.Add(child);

        child.SetStaticResource(DrawingElement.WidthProperty, "width");

        Assert.AreEqual(24d, child.Width);
        Assert.AreEqual(ValueSource.Local, child.GetValueSource(DrawingElement.WidthProperty));
        Assert.ThrowsExactly<KeyNotFoundException>(
            () => child.SetStaticResource(DrawingElement.WidthProperty, "missing"));
        Assert.AreEqual(24d, child.Width);
    }

    [TestMethod]
    public void DynamicResource_TracksMutationRemovalAndReappearanceWithoutLosingExpression()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingButton();
        child.SetStyleValue(DrawingElement.WidthProperty, 6d);
        root.Resources["width"] = 20d;
        root.Children.Add(child);
        var expression = child.SetDynamicResource(DrawingElement.WidthProperty, "width");

        Assert.AreEqual(20d, child.Width);
        Assert.AreEqual(ValueSource.Binding, child.GetValueSource(DrawingElement.WidthProperty));
        root.Resources["width"] = 30d;
        Assert.AreEqual(30d, child.Width);

        root.Resources.Remove("width");
        Assert.AreEqual(6d, child.Width);
        Assert.AreEqual(ValueSource.Binding, child.GetValueSource(DrawingElement.WidthProperty));

        root.Resources["width"] = 40d;
        Assert.AreEqual(40d, child.Width);
        expression.Dispose();
        Assert.AreEqual(6d, child.Width);
        Assert.AreEqual(ValueSource.Style, child.GetValueSource(DrawingElement.WidthProperty));
    }

    [TestMethod]
    public void DynamicResource_RebuildsSubscriptionsAfterReparentAndIgnoresOldScope()
    {
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var child = new DrawingButton();
        first.Resources["width"] = 10d;
        second.Resources["width"] = 20d;
        first.Children.Add(child);
        child.SetDynamicResource(DrawingElement.WidthProperty, "width");
        Assert.AreEqual(10d, child.Width);

        DrawingTree.MoveVisual(child, second.Children, 0);

        Assert.AreEqual(20d, child.Width);
        first.Resources["width"] = 11d;
        Assert.AreEqual(20d, child.Width);
        second.Resources["width"] = 21d;
        Assert.AreEqual(21d, child.Width);
    }

    [TestMethod]
    public void DynamicResource_UsesSelectedThemeAndIgnoresOtherThemeMutations()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingButton();
        var dark = new DrawingResourceDictionary { ["width"] = 32d };
        var light = new DrawingResourceDictionary { ["width"] = 18d };
        root.Resources.ThemeDictionaries["dark"] = dark;
        root.Resources.ThemeDictionaries["light"] = light;
        root.Children.Add(child);
        child.SetDynamicResource(DrawingElement.WidthProperty, "width", "dark");

        Assert.AreEqual(32d, child.Width);
        light["width"] = 19d;
        Assert.AreEqual(32d, child.Width);
        dark["width"] = 33d;
        Assert.AreEqual(33d, child.Width);
    }

    [TestMethod]
    public void ThrowingResourceObserver_DoesNotSkipDynamicResourceUpdate()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingButton();
        root.Resources["width"] = 10d;
        root.Children.Add(child);
        root.Resources.Changed += (_, _) => throw new InvalidOperationException("observer");
        child.SetDynamicResource(DrawingElement.WidthProperty, "width");

        Assert.ThrowsExactly<InvalidOperationException>(() => root.Resources["width"] = 11d);

        Assert.AreEqual(11d, child.Width);
    }
}
