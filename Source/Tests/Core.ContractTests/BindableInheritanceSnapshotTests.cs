using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class BindableInheritanceSnapshotTests
{
    private sealed class Node : BindableObject
    {
        internal Node? Parent;
        protected override BindableObject? GetInheritedParent() => Parent;
        internal void Reparent(Node? parent) { PrepareInheritanceChange(); Parent = parent; RefreshInheritanceParent(); }
    }
    private sealed class CustomProperty() : BindableProperty("SnapshotCustom", typeof(Node), typeof(string),
        new PropertyMetadata { DefaultValue = "fallback" }, inherits: true);
    private static readonly BindableProperty Normal = BindableProperty<Node, string?>.Create("SnapshotNormal", "fallback", inherits: true);
    private static readonly BindableProperty Custom = new CustomProperty();

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void NullContributionsAndReparentingKeepCommittedOldAndNewValues(bool custom)
    {
        var property = custom ? Custom : Normal;
        var first = new Node(); var second = new Node(); var leaf = new Node();
        first.SetValue(property, null); second.SetValue(property, "second");
        var changes = new List<object?>();
        leaf.PropertyChanged += (_, args) => { if (args.PropertyName == property.Name) changes.Add(leaf.GetValue(property)); };
        leaf.Reparent(first); Assert.IsNull(leaf.GetValue(property));
        first.SetValue(property, "first"); Assert.AreEqual("first", leaf.GetValue(property));
        leaf.Reparent(second); Assert.AreEqual("second", leaf.GetValue(property));
        first.SetValue(property, "detached"); Assert.AreEqual("second", leaf.GetValue(property));
        second.ClearValue(property); Assert.AreEqual("fallback", leaf.GetValue(property));
        CollectionAssert.AreEqual(new object?[] { null, "first", "second", "fallback" }, changes);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ReentrantInheritedWritesPublishTheNewestValueAndTheNextCorrectChange(bool custom)
    {
        var property = custom ? Custom : Normal; var root = new Node(); var leaf = new Node(); leaf.Reparent(root);
        var changes = new List<object?>();
        leaf.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != property.Name) return;
            var value = leaf.GetValue(property); changes.Add(value);
            if (Equals(value, "first")) root.SetValue(property, "second");
        };
        root.SetValue(property, "first"); Assert.AreEqual("second", leaf.GetValue(property));
        root.SetValue(property, "third"); Assert.AreEqual("third", leaf.GetValue(property));
        CollectionAssert.AreEqual(new object?[] { "first", "second", "third" }, changes);
    }
}
