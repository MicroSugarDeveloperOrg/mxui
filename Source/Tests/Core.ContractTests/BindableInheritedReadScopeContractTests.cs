using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using System.Windows.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class BindableInheritedReadScopeContractTests
{
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void WideCollidingReadsKeepWritesNullContributionsAndReparentingLive(bool bounded)
    {
        var first = new Node(); first.SetValue(Node.Tone, 4); first.SetValue(Node.Text, null);
        var second = new Node(); second.SetValue(Node.Tone, 9); second.SetValue(Node.Text, "second");
        var leaves = Enumerable.Range(0, 300).Select(_ => new Node()).ToArray();
        foreach (var leaf in leaves) leaf.Reparent(first);
        var scope = new BindableInheritedReadScope(bounded);
        using (scope.Enter())
        {
            foreach (var leaf in leaves) { Assert.AreEqual(4, leaf.GetValue(Node.Tone)); Assert.IsNull(leaf.GetValue(Node.Text)); }
            first.SetValue(Node.Text, "changed");
            foreach (var leaf in leaves.Reverse())
            { Assert.AreEqual(4, leaf.GetValue(Node.Tone)); Assert.AreEqual("changed", leaf.GetValue(Node.Text)); }
            first.SetValue(Node.Tone, 7);
            for (var i = 0; i < leaves.Length; i++)
            {
                if (i % 2 == 0) leaves[i].Reparent(second);
                Assert.AreEqual(i % 2 == 0 ? 9 : 7, leaves[i].GetValue(Node.Tone));
                Assert.AreEqual(i % 2 == 0 ? "second" : "changed", leaves[i].GetValue(Node.Text));
            }
        }
        Assert.AreEqual(0, scope.Count);
        first.SetValue(Node.Tone, 12);
        using (scope.Enter()) Assert.AreEqual(12, leaves[1].GetValue(Node.Tone));
    }

    [TestMethod]
    public void WidePassesRetireEveryContributionOnFullInvalidation()
    {
        var root = new Node(); root.SetValue(Node.Tone, 4); root.SetValue(Node.Text, "root");
        var other = new Node(); other.SetValue(Node.Tone, 8);
        var leaves = Enumerable.Range(0, 3000).Select(_ => new Node()).ToArray();
        foreach (var leaf in leaves) leaf.Reparent(root);
        var scope = new BindableInheritedReadScope();
        using (scope.Enter())
        {
            for (var i = 0; i < 8; i++)
            {
                // A pass wider than 4096 contributions, then a full invalidation (a reparent) that retires all of them.
                foreach (var leaf in leaves) { Assert.AreEqual(leaf.Parent == root ? 4 : 8, leaf.GetValue(Node.Tone)); leaf.GetValue(Node.Text); }
                Assert.IsGreaterThan(4096, scope.Count);
                leaves[i].Reparent(other);
                leaves[^1].ParentReads = 0;
                Assert.AreEqual(4, leaves[^1].GetValue(Node.Tone));
                Assert.AreEqual(1, leaves[^1].ParentReads, "A retired contribution must be read again.");
                Assert.AreEqual(8, leaves[i].GetValue(Node.Tone));
            }
            // Selective invalidation after a full one still retires only that property's contributions.
            root.SetValue(Node.Tone, 5);
            Assert.AreEqual(5, leaves[^1].GetValue(Node.Tone)); Assert.AreEqual("root", leaves[^1].GetValue(Node.Text));
            Assert.AreEqual(8, leaves[0].GetValue(Node.Tone)); Assert.AreEqual("fallback", leaves[0].GetValue(Node.Text));
        }
        Assert.AreEqual(0, scope.Count);
        using (scope.Enter()) Assert.AreEqual(5, leaves[^1].GetValue(Node.Tone));
    }

    [TestMethod]
    public void PaintScopeKeepsInheritedReadsLiveAfterReachingItsRetentionLimit()
    {
        var root = new Node();
        root.SetValue(Node.Tone, 4);
        root.SetValue(Node.Text, "before");
        var leaves = Enumerable.Range(0, 3000).Select(_ => new Node()).ToArray();
        foreach (var leaf in leaves) leaf.Reparent(root);

        var limit = BindableInheritedReadScope.RetainedEntryLimit;
        var scope = new BindableInheritedReadScope(maximumEntries: limit);
        using (scope.Enter())
        {
            foreach (var leaf in leaves)
            {
                Assert.AreEqual(4, leaf.GetValue(Node.Tone));
                Assert.AreEqual("before", leaf.GetValue(Node.Text));
            }
            Assert.AreEqual(limit, scope.Count);
            root.SetValue(Node.Tone, 9);
            Assert.AreEqual(9, leaves[0].GetValue(Node.Tone));
            Assert.AreEqual(9, leaves[^1].GetValue(Node.Tone));
            Assert.AreEqual("before", leaves[^1].GetValue(Node.Text));
        }
        Assert.AreEqual(0, scope.Count);
        root.SetValue(Node.Text, "after");
        using (scope.Enter()) Assert.AreEqual("after", leaves[^1].GetValue(Node.Text));
    }

    [TestMethod]
    public void AWriteToAnotherInheritedPropertyKeepsTheUnchangedLookupButReparentingClearsBoth()
    {
        var root = new Node(); root.SetValue(Node.Tone, 4); root.SetValue(Node.Text, "before");
        var leaf = new Node(); leaf.Reparent(root);
        using var scope = new BindableInheritedReadScope().Enter();
        Assert.AreEqual(4, leaf.GetValue(Node.Tone)); Assert.AreEqual("before", leaf.GetValue(Node.Text));
        var reads = leaf.ParentReads; root.SetValue(Node.Text, "after");
        var afterNotification = leaf.ParentReads;
        Assert.AreEqual(4, leaf.GetValue(Node.Tone)); Assert.AreEqual(afterNotification, leaf.ParentReads, "An unrelated property write must not discard the cached ancestor contribution.");
        Assert.AreEqual("after", leaf.GetValue(Node.Text)); Assert.IsTrue(leaf.ParentReads >= reads);
        var other = new Node(); other.SetValue(Node.Tone, 7); other.SetValue(Node.Text, "other"); leaf.Reparent(other);
        Assert.AreEqual(7, leaf.GetValue(Node.Tone)); Assert.AreEqual("other", leaf.GetValue(Node.Text));
    }
    private class Node : BindableObject
    {
        static Node() { }
        internal static readonly BindableProperty Tone = BindableProperty.Create<Node, int>("ReadScopeTone", 1, inherits: true);
        internal static readonly BindableProperty Dynamic = BindableProperty.Create<Node, int>("ReadScopeDynamic", 0,
            inherits: true, defaultValueCreator: owner => ++((Node)owner).Defaults);
        internal static readonly BindableProperty Text = BindableProperty.Create<Node, string?>("ReadScopeNullable", "fallback", inherits: true);
        internal override bool SupportsScopedInheritanceReads => true;
        internal Node? Parent;
        internal int ParentReads, Defaults;
        protected override BindableObject? GetInheritedParent() { ParentReads++; return Parent; }
        internal void Reparent(Node? parent) { PrepareInheritanceChange(); Parent = parent; RefreshInheritanceParent(); }
    }
    private sealed class UntrackedNode : Node
    {
        internal override bool SupportsScopedInheritanceReads => false;
    }

    [TestMethod]
    public void UntrackedOwnersAndAncestorsKeepLiveParentQueries()
    {
        var first = new Node(); first.SetValue(Node.Tone, 4);
        var second = new Node(); second.SetValue(Node.Tone, 8);
        var legacy = new UntrackedNode { Parent = first };
        var child = new Node(); child.Reparent(legacy);
        using var scope = new BindableInheritedReadScope().Enter();
        Assert.AreEqual(4, legacy.GetValue(Node.Tone)); Assert.AreEqual(4, child.GetValue(Node.Tone));
        legacy.Parent = second; // Deliberately no inheritance notification, like legacy native objects.
        Assert.AreEqual(8, legacy.GetValue(Node.Tone)); Assert.AreEqual(8, child.GetValue(Node.Tone));
        Assert.AreEqual(0, scope.Count);
    }

    private sealed class DifferentDefault : Node
    {
        static DifferentDefault() => Tone.OverrideMetadata<DifferentDefault, int>(9);
    }
    private sealed class DelayedBinding : BindingBase
    {
        internal override void ValidateTarget(BindableObject target, BindableProperty property) { }
        internal override void Attach(BindableObject target, BindableProperty property) { }
    }
    private sealed class Command : ICommand
    {
        internal bool Enabled = true;
        internal int Reads;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) { Reads++; return Enabled; }
        public void Execute(object? parameter) { }
    }

    private sealed class PolicyPanel : DrawingPanel
    {
        internal bool Policy = true;
        public override bool IsInputEnabled => Policy && base.IsInputEnabled;
    }
    private sealed class SemanticPeer : DrawingPanel, IDrawingSemanticElement
    {
        internal string Label = "peer";
        internal Action? ReadName;
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Button;
        public string SemanticName { get { ReadName?.Invoke(); return Label; } }
        public bool IsSemanticEnabled => IsInputEnabled;
        public bool InvokeSemantic() => IsInputEnabled;
    }

    [TestMethod]
    public void SnapshotKeepsCustomPoliciesLiveAndNestedBridgeWritesInvalidateOuterReads()
    {
        using var scene = new DrawingScene(null); using var parent = new PolicyPanel();
        using var first = new SemanticPeer { Label = "first" }; using var second = new SemanticPeer { Label = "second" };
        scene.Children.Add(parent); parent.Children.Add(first); parent.Children.Add(second);
        parent.Arrange(new Rect(0, 0, 200, 100));
        first.Arrange(new Rect(0, 0, 20, 20)); second.Arrange(new Rect(30, 0, 20, 20));
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(scene);
        second.ReadName = () => parent.Policy = false;
        var nodes = bridge.Snapshot();
        Assert.IsTrue(nodes.Single(n => n.Name == "first").IsEnabled);
        Assert.IsFalse(nodes.Single(n => n.Name == "second").IsEnabled);
        Assert.IsNull(BindableInheritedReadScope.Current);

        using var nestedScene = new DrawingScene(null); using var nestedPeer = new SemanticPeer();
        nestedScene.Children.Add(nestedPeer); nestedPeer.Arrange(new Rect(0, 0, 20, 20));
        using var nestedBridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); nestedBridge.SetRoot(nestedScene);
        parent.Policy = true; second.ReadName = null;
        first.ReadName = () =>
        {
            first.ReadName = null;
            Assert.AreEqual(0, bridge.Snapshot().Count);
            nestedBridge.Snapshot();
        };
        nestedPeer.ReadName = () => { nestedPeer.ReadName = null; parent.IsEnabled = false; };
        first.InvalidateVisual();
        nodes = bridge.Snapshot();
        Assert.IsTrue(nodes.All(n => !n.IsEnabled));
        Assert.IsNull(BindableInheritedReadScope.Current);
        first.ReadName = () => throw new InvalidOperationException("semantic");
        first.InvalidateVisual();
        Assert.ThrowsExactly<InvalidOperationException>(() => bridge.Snapshot());
        Assert.IsNull(BindableInheritedReadScope.Current);
    }

    [TestMethod]
    public void RepeatedAndSiblingReadsReuseAncestorContributionsOnlyWithinThePass()
    {
        var root = new Node(); root.SetValue(Node.Tone, 4);
        var middle = new Node(); middle.Reparent(root);
        var leaf = new Node(); leaf.Reparent(middle);
        var sibling = new Node(); sibling.Reparent(middle);
        var scope = new BindableInheritedReadScope();
        using (scope.Enter())
        {
            Assert.AreEqual(4, middle.GetValue(Node.Tone));
            root.ParentReads = middle.ParentReads = leaf.ParentReads = 0;
            for (var i = 0; i < 20; i++) Assert.AreEqual(4, leaf.GetValue(Node.Tone));
            Assert.AreEqual(4, sibling.GetValue(Node.Tone));
            Assert.AreEqual(1, leaf.ParentReads);
            Assert.AreEqual(0, middle.ParentReads);
            Assert.AreEqual(0, root.ParentReads);
        }
        Assert.AreEqual(0, scope.Count);
        Assert.IsNull(BindableInheritedReadScope.Current);
        leaf.GetValue(Node.Tone); leaf.GetValue(Node.Tone);
        Assert.AreEqual(3, leaf.ParentReads);
    }

    [TestMethod]
    public void OwnerDefaultsAndFactoriesStayLiveAndEqualContributionWritesInvalidate()
    {
        var parent = new Node(); var child = new DifferentDefault(); child.Reparent(parent);
        parent.Defaults = child.Defaults = 0;
        var provider = new object(); var scope = new BindableInheritedReadScope();
        using (scope.Enter())
        {
            Assert.AreEqual(1, parent.GetValue(Node.Tone));
            Assert.AreEqual(9, child.GetValue(Node.Tone));
            Assert.AreEqual(1, child.GetValue(Node.Dynamic));
            Assert.AreEqual(2, child.GetValue(Node.Dynamic));
            Assert.AreEqual(0, parent.Defaults);
            parent.SetValueFromProvider(Node.Tone, 1, BindableValuePriority.Theme, provider);
            Assert.AreEqual(1, child.GetValue(Node.Tone));
            parent.ClearValueFromProvider(Node.Tone, provider);
            Assert.AreEqual(9, child.GetValue(Node.Tone));
            parent.SetValue(Node.Tone, 1);
            Assert.AreEqual(1, child.GetValue(Node.Tone));
            parent.ClearValue(Node.Tone);
            Assert.AreEqual(9, child.GetValue(Node.Tone));
        }
    }

    [TestMethod]
    public void CommittedWritesAreVisibleInsideCallbacksAndNestedScopes()
    {
        var root = new Node(); root.SetValue(Node.Tone, 4);
        var leaf = new Node(); leaf.Reparent(root);
        var outer = new BindableInheritedReadScope(); var inner = new BindableInheritedReadScope();
        using (outer.Enter())
        {
            Assert.AreEqual(4, leaf.GetValue(Node.Tone));
            root.PropertyChanging += (_, e) =>
            { if (e.PropertyName == Node.Tone.Name) Assert.AreEqual(4, leaf.GetValue(Node.Tone)); };
            root.PropertyChanged += (_, e) =>
            { if (e.PropertyName == Node.Tone.Name) Assert.AreEqual(7, leaf.GetValue(Node.Tone)); };
            using (inner.Enter())
            {
                Assert.AreEqual(4, leaf.GetValue(Node.Tone));
                root.SetValue(Node.Tone, 7);
                Assert.AreEqual(7, leaf.GetValue(Node.Tone));
            }
            Assert.AreEqual(7, leaf.GetValue(Node.Tone));
            Assert.AreSame(outer, BindableInheritedReadScope.Current);
        }
        Assert.AreEqual(0, inner.Count); Assert.AreEqual(0, outer.Count);
    }

    [TestMethod]
    public void ExplicitNullAndOwnerContributionsRemainDistinctFromMissingAncestors()
    {
        var root = new Node(); root.SetValue(Node.Text, null);
        var child = new Node(); child.Reparent(root);
        var scope = new BindableInheritedReadScope();
        using (scope.Enter())
        {
            Assert.IsNull(child.GetValue(Node.Text)); Assert.IsNull(child.GetValue(Node.Text));
            child.SetValue(Node.Text, "local"); root.SetValue(Node.Text, "parent");
            Assert.AreEqual("local", child.GetValue(Node.Text));
            child.ClearValue(Node.Text); Assert.AreEqual("parent", child.GetValue(Node.Text));
            root.ClearValue(Node.Text); Assert.AreEqual("fallback", child.GetValue(Node.Text));
        }
    }

    [TestMethod]
    public void BindingAttachUpdatesResetAndRemovalInvalidateContributions()
    {
        var root = new Node(); var leaf = new DifferentDefault(); leaf.Reparent(root);
        var binding = new DelayedBinding(); var scope = new BindableInheritedReadScope();
        using (scope.Enter())
        {
            Assert.AreEqual(9, leaf.GetValue(Node.Tone));
            root.SetBinding(Node.Tone, binding);
            Assert.AreEqual(1, leaf.GetValue(Node.Tone));
            root.SetValueFromBinding(Node.Tone, 6, binding);
            Assert.AreEqual(6, leaf.GetValue(Node.Tone));
            root.ResetValueFromBinding(Node.Tone, binding);
            Assert.AreEqual(1, leaf.GetValue(Node.Tone));
            root.ClearBinding(Node.Tone);
            Assert.AreEqual(9, leaf.GetValue(Node.Tone));
        }
    }

    [TestMethod]
    public void LogicalAndTemplateReparentingUseCommittedAncestry()
    {
        using var logical = new DrawingPanel { IsEnabled = false };
        using var template = new DrawingPanel { IsEnabled = true };
        using var child = new DrawingPanel();
        DrawingTree.SetTemplatedParent(child, template);
        var scope = new BindableInheritedReadScope();
        using (scope.Enter())
        {
            Assert.IsTrue(child.IsEnabled);
            logical.Children.Add(child); Assert.IsFalse(child.IsEnabled);
            logical.Children.Remove(child); Assert.IsTrue(child.IsEnabled);
            template.IsEnabled = false; Assert.IsFalse(child.IsEnabled);
            DrawingTree.SetTemplatedParent(child, null); Assert.IsTrue(child.IsEnabled);
        }
    }

    [TestMethod]
    public void DynamicCommandPolicyIsNeverMemoized()
    {
        var command = new Command();
        using var parent = new DrawingButton { Command = command };
        using var child = new DrawingPanel(); parent.Content = child;
        command.Reads = 0;
        var scope = new BindableInheritedReadScope();
        using (scope.Enter())
        {
            Assert.IsTrue(child.IsInputEnabled);
            command.Enabled = false;
            Assert.IsFalse(child.IsInputEnabled);
            command.Enabled = true;
            Assert.IsTrue(child.IsInputEnabled);
            Assert.AreEqual(3, command.Reads);
        }
    }

    [TestMethod]
    public void ExceptionAndLifoValidationReleaseAllReferencesAndAllowReuse()
    {
        var owner = new Node(); var outer = new BindableInheritedReadScope(); var inner = new BindableInheritedReadScope();
        using (outer.Enter())
        {
            using (inner.Enter())
            {
                owner.GetValue(Node.Tone);
                Assert.ThrowsExactly<InvalidOperationException>(outer.Dispose);
                Assert.AreSame(inner, BindableInheritedReadScope.Current);
            }
            Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                using var lease = inner.Enter(); owner.GetValue(Node.Tone);
                throw new InvalidOperationException("getter");
            });
            Assert.AreEqual(0, inner.Count);
            Assert.AreSame(outer, BindableInheritedReadScope.Current);
        }
        using (outer.Enter()) Assert.AreEqual(1, owner.GetValue(Node.Tone));
        Assert.IsNull(BindableInheritedReadScope.Current);
    }
}
