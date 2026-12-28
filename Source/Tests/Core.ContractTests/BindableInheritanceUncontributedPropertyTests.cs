using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// A parent change skips inheritable properties that no object has ever held a value for.
/// Every reader keeps its own default until the first contribution; values and later
/// notifications must stay the same as when every property is revisited.
/// </summary>
[TestClass]
public class BindableInheritanceUncontributedPropertyTests
{
    private sealed class Node : BindableObject
    {
        internal Node? Parent;
        protected override BindableObject? GetInheritedParent() => Parent;
        internal void Reparent(Node? parent) { PrepareInheritanceChange(); Parent = parent; RefreshInheritanceParent(); }
    }

    // Registered for this test only, so no other object contributes before the first write below.
    private static readonly BindableProperty Untouched =
        BindableProperty<Node, string?>.Create("UncontributedInheritance", "fallback", inherits: true);

    [TestMethod]
    public void UncontributedReparentingKeepsDefaultsAndLaterContributionsStillResolve()
    {
        Node firstRoot = new(), secondRoot = new(), middle = new(), leaf = new();
        var changes = new List<object?>();
        leaf.PropertyChanged += (_, args) => { if (args.PropertyName == Untouched.Name) changes.Add(leaf.GetValue(Untouched)); };

        leaf.Reparent(middle);
        middle.Reparent(firstRoot);
        middle.Reparent(secondRoot);
        Assert.AreEqual("fallback", leaf.GetValue(Untouched));
        Assert.AreEqual(0, changes.Count, "Reparenting cannot change a property nobody has contributed.");

        secondRoot.SetValue(Untouched, "root");
        Assert.AreEqual("root", leaf.GetValue(Untouched));

        middle.Reparent(firstRoot);
        Assert.AreEqual("fallback", leaf.GetValue(Untouched));

        firstRoot.SetValue(Untouched, "first");
        Assert.AreEqual("first", leaf.GetValue(Untouched));
        // Once contributed, reparenting and later writes notify descendants again.
        CollectionAssert.Contains(changes, "fallback");
        Assert.AreEqual("first", changes[^1]);
    }
}
