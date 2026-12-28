using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingInputQueryPathTests
{
    private class VisualPanel() : DrawingPanel(DrawingChildRelationship.Visual);
    private sealed class PolicyPanel : VisualPanel
    {
        internal bool Fail;
        public override bool IsInputEnabled => Fail ? throw new InvalidOperationException("policy") : base.IsInputEnabled;
    }
    private static VisualPanel Append(VisualPanel parent, int depth)
    {
        for (var index = 0; index < depth; index++) { var child = new VisualPanel { Theme = null }; parent.Children.Add(child); parent = child; }
        return parent;
    }

    [TestMethod]
    [DataRow(4)] [DataRow(40)]
    public void CombinedVisualAndLogicalCyclesStayBoundedAndCanRecover(int depth)
    {
        using var root = new VisualPanel { Theme = null }; var leaf = Append(root, depth);
        leaf.LogicalOnlyChildren.Add(root);
        Assert.IsFalse(leaf.IsInputEnabled); Assert.IsFalse(root.IsInputEnabled);
        leaf.LogicalOnlyChildren.Remove(root);
        Assert.IsTrue(leaf.IsInputEnabled); root.IsEnabled = false; Assert.IsFalse(leaf.IsInputEnabled);
        root.IsEnabled = true; Assert.IsTrue(leaf.IsInputEnabled);
    }

    [TestMethod]
    [DataRow(4)] [DataRow(40)]
    public void ThrowingAncestorPolicyDoesNotPoisonTheNextInputQuery(int depth)
    {
        using var root = new PolicyPanel { Theme = null }; var leaf = Append(root, depth);
        root.Fail = true; Assert.ThrowsExactly<InvalidOperationException>(() => _ = leaf.IsInputEnabled);
        root.Fail = false; Assert.IsTrue(leaf.IsInputEnabled);
    }
}
