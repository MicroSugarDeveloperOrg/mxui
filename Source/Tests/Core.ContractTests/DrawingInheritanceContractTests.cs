using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingInheritanceContractTests
{
    private class Node : DrawingPanel
    {
        static Node() { } // Explicit bootstrap before tree attachment; no reflected property discovery.
        internal static readonly BindableProperty ToneProperty = BindableProperty.Create<Node, int>(
            "InheritedTone", 1, inherits: true, options: BindablePropertyOptions.AffectsMeasure,
            propertyChanged: (node, oldValue, newValue) => node.Changes.Add((oldValue, newValue)));
        internal readonly List<(int Old, int New)> Changes = new();
        internal static readonly BindableProperty OtherProperty =
            BindableProperty.Create<Node, int>("OtherInheritedValue", 0, inherits: true);
        internal int Tone { get => (int)GetValue(ToneProperty)!; set => SetValue(ToneProperty, value); }
    }
    private sealed class DifferentDefault : Node
    {
        static DifferentDefault() => ToneProperty.OverrideMetadata<DifferentDefault, int>(9);
    }
    private sealed class CompletionNode : Node
    {
        internal int Completions, Coercions, Offset;
        internal static readonly BindableProperty ValueProperty = BindableProperty.Create<CompletionNode, int>(
            "NoopInheritedValue", 0, inherits: true,
            coerceValue: (node, value) => { node.Coercions++; return value + node.Offset; },
            validateValue: (_, value) => value >= 0);
        protected override void OnBindablePropertySetCompleted(BindableProperty property)
        { if (property == ValueProperty) Completions++; base.OnBindablePropertySetCompleted(property); }
    }

    [TestMethod]
    public void IdenticalProviderWritesDoNotRepublishInheritanceButStillCoerceAndComplete()
    {
        using var root = new CompletionNode(); using var child = new CompletionNode(); using var leaf = new CompletionNode();
        root.Children.Add(child); child.Children.Add(leaf);
        var token = new object();
        root.SetValueFromProvider(CompletionNode.ValueProperty, 3, BindableValuePriority.Theme, token);
        root.Completions = child.Completions = leaf.Completions = 0;
        var coercions = root.Coercions;
        root.SetValueFromProvider(CompletionNode.ValueProperty, 3, BindableValuePriority.Theme, token);
        Assert.AreEqual(coercions + 1, root.Coercions);
        Assert.AreEqual(1, root.Completions);
        Assert.AreEqual(0, child.Completions); Assert.AreEqual(0, leaf.Completions);
        root.SetValueFromProvider(CompletionNode.ValueProperty, -1, BindableValuePriority.Theme, token);
        Assert.AreEqual(2, root.Completions);
        Assert.AreEqual(0, child.Completions);
        root.Offset = 2;
        root.SetValueFromProvider(CompletionNode.ValueProperty, 3, BindableValuePriority.Theme, token);
        Assert.AreEqual(5, leaf.GetValue(CompletionNode.ValueProperty));
        Assert.IsTrue(child.Completions > 0 && leaf.Completions > 0);
    }

    [TestMethod]
    public void AddingAndRemovingProviderEqualToDefaultStillPropagatesToDifferentDefaults()
    {
        using var root = new Node(); using var child = new DifferentDefault(); root.Children.Add(child);
        var token = new object();
        root.SetValueFromProvider(Node.ToneProperty, 1, BindableValuePriority.Theme, token);
        Assert.AreEqual((9, 1), child.Changes.Last());
        root.ClearValueFromProvider(Node.ToneProperty, token);
        Assert.AreEqual((1, 9), child.Changes.Last());
    }
    private sealed class DelayedBinding : BindingBase
    {
        internal override void ValidateTarget(BindableObject target, BindableProperty property) { }
        internal override void Attach(BindableObject target, BindableProperty property) { }
    }

    [TestMethod]
    public void ParentChanges_NotifyWholeLogicalSubtreeAndInvalidateLayout()
    {
        using var root = new Node(); using var child = new Node(); using var leaf = new Node();
        root.Children.Add(child); child.Children.Add(leaf);
        var invalidated = 0;
        leaf.Invalidated += (_, _) => invalidated++;
        root.Tone = 4;
        CollectionAssert.AreEqual(new[] { (1, 4) }, child.Changes);
        CollectionAssert.AreEqual(new[] { (1, 4) }, leaf.Changes);
        Assert.AreEqual(4, leaf.Tone);
        Assert.AreEqual(ValueSource.Inherited, leaf.GetValueSource(Node.ToneProperty));
        Assert.IsNull(leaf.ReadLocalValue(Node.ToneProperty));
        Assert.IsTrue(invalidated > 0);
        root.ClearValue(Node.ToneProperty);
        Assert.AreEqual((4, 1), leaf.Changes.Last());
    }

    [TestMethod]
    public void OwnContributionsAndBinding_ShieldBranchUntilRemoved()
    {
        using var root = new Node(); using var child = new Node(); using var leaf = new Node();
        root.Children.Add(child); child.Children.Add(leaf);
        child.SetStyleValue(Node.ToneProperty, 3);
        child.Changes.Clear(); leaf.Changes.Clear();
        root.Tone = 7;
        Assert.AreEqual(0, child.Changes.Count);
        Assert.AreEqual(0, leaf.Changes.Count);
        child.ClearStyleValue(Node.ToneProperty);
        Assert.AreEqual((3, 7), leaf.Changes.Last());
        child.SetBinding(Node.ToneProperty, new DelayedBinding());
        root.Tone = 8;
        Assert.AreEqual(7, leaf.Tone);
        child.ClearBinding(Node.ToneProperty);
        Assert.AreEqual((7, 8), leaf.Changes.Last());
        child.Tone = 20;
        root.Tone = 10;
        Assert.AreEqual(20, leaf.Tone);
        child.ClearValue(Node.ToneProperty);
        Assert.AreEqual((20, 10), leaf.Changes.Last());
    }

    [TestMethod]
    public void ContributionEqualToParentDefault_StillChangesChildWithDifferentDefault()
    {
        using var root = new Node(); using var child = new DifferentDefault();
        root.Children.Add(child);
        Assert.AreEqual(9, child.Tone);
        root.Tone = 1;
        Assert.AreEqual((9, 1), child.Changes.Last());
        root.ClearValue(Node.ToneProperty);
        Assert.AreEqual((1, 9), child.Changes.Last());
    }

    [TestMethod]
    public void Reparenting_NotifiesCommittedValuesAndStopsOldParentSubscription()
    {
        using var first = new Node { Tone = 3 }; using var second = new Node { Tone = 7 };
        using var child = new Node(); using var leaf = new Node(); child.Children.Add(leaf);
        first.Children.Add(child);
        Assert.AreEqual((1, 3), leaf.Changes.Last());
        first.Children.Remove(child);
        Assert.AreEqual((3, 1), leaf.Changes.Last());
        second.Children.Add(child);
        Assert.AreEqual((1, 7), leaf.Changes.Last());
        child.Changes.Clear(); leaf.Changes.Clear();
        first.Tone = 99;
        Assert.AreEqual(0, child.Changes.Count);
        Assert.AreEqual(0, leaf.Changes.Count);
        second.Tone = 8;
        Assert.AreEqual((7, 8), leaf.Changes.Last());
    }

    [TestMethod]
    public void TemplatedParentFallback_IsIgnoredWhileLogicalParentExists()
    {
        using var logical = new Node { Tone = 3 }; using var template = new Node { Tone = 7 };
        using var child = new Node();
        DrawingTree.SetTemplatedParent(child, template);
        Assert.AreEqual((1, 7), child.Changes.Last());
        logical.Children.Add(child);
        Assert.AreEqual((7, 3), child.Changes.Last());
        child.Changes.Clear();
        template.Tone = 8;
        Assert.AreEqual(0, child.Changes.Count);
        logical.Children.Remove(child);
        Assert.AreEqual((3, 8), child.Changes.Last());
        DrawingTree.SetTemplatedParent(child, null);
        Assert.AreEqual((8, 1), child.Changes.Last());
    }

    [TestMethod]
    public void ReparentDuringInheritedNotification_DoesNotDeliverStaleValuesToDescendants()
    {
        using var root = new Node(); using var destination = new Node { Tone = 9 };
        using var child = new Node(); using var leaf = new Node();
        root.Children.Add(child); child.Children.Add(leaf);
        child.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == Node.ToneProperty.Name && ReferenceEquals(child.LogicalParent, root))
            { root.Children.Remove(child); destination.Children.Add(child); }
        };
        root.Tone = 3;
        Assert.AreSame(destination, child.LogicalParent);
        Assert.AreEqual(9, leaf.Tone);
        Assert.AreEqual((1, 9), leaf.Changes.Last());
        Assert.IsFalse(leaf.Changes.Any(change => change.New == 3));
    }

    [TestMethod]
    public void ThrowingSubscriber_DoesNotSkipSiblingsOrGrandchildren()
    {
        using var root = new Node(); using var first = new Node(); using var second = new Node();
        using var leaf = new Node();
        root.Children.Add(first); root.Children.Add(second); first.Children.Add(leaf);
        first.PropertyChanged += (_, _) => throw new InvalidOperationException("observer");
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Tone = 4);
        Assert.AreEqual((1, 4), second.Changes.Last());
        Assert.AreEqual((1, 4), leaf.Changes.Last());
        Assert.AreEqual(4, first.Tone);
    }

    [TestMethod]
    public void DisposedNode_UnsubscribesFromTemplateParent()
    {
        using var parent = new Node(); var child = new Node();
        DrawingTree.SetTemplatedParent(child, parent);
        child.Dispose(); child.Changes.Clear();
        parent.Tone = 4;
        Assert.AreEqual(0, child.Changes.Count);
    }

    [TestMethod]
    public void ChangingDifferentPropertyDuringNotification_DoesNotSuppressOriginalChange()
    {
        using var root = new Node(); using var child = new Node();
        root.Children.Add(child);
        child.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == Node.ToneProperty.Name) child.SetValue(Node.OtherProperty, 5);
        };
        root.Tone = 4;
        Assert.AreEqual((1, 4), child.Changes.Single());
        Assert.AreEqual(5, child.GetValue(Node.OtherProperty));
    }

    [TestMethod]
    public void ChangingSamePropertyDuringNotification_DropsStaleInheritedCallback()
    {
        using var root = new Node(); using var child = new Node(); using var leaf = new Node();
        root.Children.Add(child); child.Children.Add(leaf);
        var once = true;
        child.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == Node.ToneProperty.Name && once) { once = false; child.Tone = 9; }
        };
        root.Tone = 4;
        Assert.AreEqual(9, leaf.Tone);
        Assert.AreEqual((4, 9), child.Changes.Single());
        Assert.AreEqual((1, 9), leaf.Changes.Single());
    }
}
