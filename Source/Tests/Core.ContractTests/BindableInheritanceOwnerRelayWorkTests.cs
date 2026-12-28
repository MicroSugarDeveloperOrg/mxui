using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class BindableInheritanceOwnerRelayWorkTests
{
    private class Relay : DrawingPanel
    {
        internal readonly List<string> Hooks = new();
        protected override void OnBindablePropertyContributorsChanged(BindableProperty property)
        {
            if (ReferenceEquals(property, Owner.ValueProperty)) Hooks.Add("contribution");
            base.OnBindablePropertyContributorsChanged(property);
        }
        protected override void OnBindablePropertySetCompleted(BindableProperty property)
        {
            if (ReferenceEquals(property, Owner.ValueProperty)) Hooks.Add("completed");
            base.OnBindablePropertySetCompleted(property);
        }
    }
    private class Owner : Relay
    {
        static Owner() { }
        internal static readonly BindableProperty ValueProperty = BindableProperty.Create<Owner, int>(
            "OwnerRelayValue", 1, inherits: true, options: BindablePropertyOptions.AffectsMeasure,
            propertyChanged: (target, previous, current) => target.Changes.Add((previous, current)));
        internal readonly List<(int Previous, int Current)> Changes = new();
        internal int Value { get => (int)GetValue(ValueProperty)!; set => SetValue(ValueProperty, value); }
    }
    private sealed class DifferentDefault : Owner
    {
        static DifferentDefault() => ValueProperty.OverrideMetadata<DifferentDefault, int>(7);
    }

    [TestMethod]
    public void UnrelatedOwnerRelaysValuesWithoutPublishingInvalidWritesOrContributions()
    {
        using var parent = new Owner { Theme = null, Value = 3 };
        using var relay = new Relay { Theme = null };
        using var leaf = new DifferentDefault { Theme = null };
        relay.Children.Add(leaf);
        parent.Children.Add(relay);
        Assert.IsFalse(Owner.ValueProperty.IsValidOwner(relay.GetType()));
        Assert.AreEqual(3, leaf.Value);
        Assert.AreEqual((7, 3), leaf.Changes.Last());
        Assert.AreEqual(0, relay.Hooks.Count, "A non-owner must not receive property-specific completion/contribution hooks.");
        leaf.Hooks.Clear();
        parent.Value = 4;
        Assert.AreEqual(4, leaf.Value);
        CollectionAssert.AreEqual(new[] { "contribution", "completed" }, leaf.Hooks);
        Assert.AreEqual((3, 4), leaf.Changes.Last());
        Assert.AreEqual(0, relay.Hooks.Count);
    }

    [TestMethod]
    public void NonOwnerReparentingKeepsMetadataAndCurrentParentNotifications()
    {
        using var first = new Owner { Theme = null, Value = 3 };
        using var second = new Owner { Theme = null, Value = 5 };
        using var relay = new Relay { Theme = null };
        using var leaf = new DifferentDefault { Theme = null };
        relay.Children.Add(leaf); first.Children.Add(relay);
        first.Children.Remove(relay);
        Assert.AreEqual(7, leaf.Value, "A non-owner relay must not substitute its own default for the leaf metadata.");
        second.Children.Add(relay);
        Assert.AreEqual(5, leaf.Value);
        leaf.Changes.Clear();
        first.Value = 9;
        Assert.AreEqual(0, leaf.Changes.Count);
        second.Value = 6;
        Assert.AreEqual((5, 6), leaf.Changes.Single());
        Assert.AreEqual(0, relay.Hooks.Count);
    }

    [TestMethod]
    public void EligibleOwnContributionStillShieldsItsDescendants()
    {
        using var parent = new Owner { Theme = null, Value = 3 };
        using var relay = new Relay { Theme = null };
        using var boundary = new Owner { Theme = null, Value = 8 };
        using var leaf = new DifferentDefault { Theme = null };
        boundary.Children.Add(leaf); relay.Children.Add(boundary); parent.Children.Add(relay);
        boundary.Hooks.Clear(); leaf.Hooks.Clear(); leaf.Changes.Clear();
        parent.Value = 4;
        Assert.AreEqual(8, leaf.Value);
        CollectionAssert.AreEqual(new[] { "contribution", "completed" }, boundary.Hooks);
        Assert.AreEqual(0, leaf.Hooks.Count);
        Assert.AreEqual(0, leaf.Changes.Count);
        boundary.ClearValue(Owner.ValueProperty);
        Assert.AreEqual(4, leaf.Value);
        Assert.AreEqual((8, 4), leaf.Changes.Single());
        Assert.AreEqual(0, relay.Hooks.Count);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedNonOwnerInheritanceDoesNotDispatchUnrelatedHooks()
    {
        using var parent = new Owner { Theme = null };
        var nodes = new Relay[95 * 13];
        for (var index = 0; index < nodes.Length; index++)
        { nodes[index] = new Relay { Theme = null }; parent.Children.Add(nodes[index]); }
        try
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            for (var update = 0; update < 16; update++) parent.Value = update + 2;
            watch.Stop();
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            var hooks = nodes.Sum(node => node.Hooks.Count);
            Console.WriteLine($"1,235 unrelated drawing nodes × 16 inherited writes: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B, {hooks} non-owner hooks.");
            Assert.AreEqual(0, hooks);
            Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10));
        }
        finally
        {
            foreach (var node in nodes) node.Dispose();
        }
    }
}
