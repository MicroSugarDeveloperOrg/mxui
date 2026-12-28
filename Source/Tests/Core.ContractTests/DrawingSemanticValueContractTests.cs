using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSemanticValueContractTests
{
    private sealed class ValuePeer : DrawingControl, IDrawingSemanticValueElement
    {
        public string Value = "first";
        public bool ReadOnly;
        public int Writes;
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ComboBox;
        public string SemanticName => "Stable name";
        public bool IsSemanticEnabled => IsInputEnabled;
        public bool InvokeSemantic() => false;
        public DrawingSemanticValueState SemanticValueState => new(Value, ReadOnly);
        public bool SetSemanticValue(string value) { Writes++; Value = value; InvalidateVisual(); return true; }
    }

    [TestMethod]
    public void ScalarValueIsIndependentOfNameAndReadOnlyAndInputGuardsRejectWrites()
    {
        using var scene = new DrawingScene(null); using var control = new ValuePeer { Theme = null };
        scene.Content = control; scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 320, 240));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var first = bridge.Snapshot().Single();
        Assert.AreEqual(new DrawingSemanticValueState("first", false), first.ValueState);
        Assert.IsFalse(bridge.TryGetTextState(first.Id, out _));
        Assert.IsTrue(bridge.SetValue(first.Id, "second"));
        var updated = bridge.Snapshot().Single(); Assert.AreEqual(first.Id, updated.Id); Assert.AreEqual(first.Name, updated.Name);
        Assert.AreNotEqual(first, updated); Assert.AreEqual("second", updated.ValueState!.Value.Value);
        control.ReadOnly = true; control.InvalidateVisual();
        Assert.IsTrue(bridge.TryGetValueState(first.Id, out var state)); Assert.IsTrue(state.IsReadOnly);
        Assert.IsFalse(bridge.SetValue(first.Id, "rejected")); Assert.AreEqual(1, control.Writes);
        control.ReadOnly = false; control.IsEnabled = false; Assert.IsFalse(bridge.SetValue(first.Id, "disabled"));
        Assert.IsTrue(bridge.TryGetValueState(first.Id, out state)); Assert.AreEqual("second", state.Value);
        scene.Content = null; Assert.IsFalse(bridge.TryGetValueState(first.Id, out _)); Assert.IsFalse(bridge.SetValue(first.Id, "detached"));
        Assert.AreEqual(1, control.Writes);
    }
}
