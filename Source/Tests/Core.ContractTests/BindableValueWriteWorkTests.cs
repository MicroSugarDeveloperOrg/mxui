using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class BindableValueWriteWorkTests
{
    private sealed class Probe : BindableObject
    {
        internal int Coercions, Validations, Completions, Offset;
        internal bool Reject;
        protected override void OnBindablePropertySetCompleted(BindableProperty property)
        { Completions++; base.OnBindablePropertySetCompleted(property); }
    }
    private sealed class MeasuredProperty : BindableProperty
    {
        internal int Lookups;
        internal MeasuredProperty() : base("MeasuredWriteValue", typeof(Probe), typeof(int), new PropertyMetadata {
            DefaultValue = 0,
            CoerceValue = (target, value) => { var probe=(Probe)target; probe.Coercions++; return (int)value!+probe.Offset; },
            ValidateValue = (target, _) => { var probe=(Probe)target; probe.Validations++; return !probe.Reject; }
        }) { }
        public override int GetHashCode() { Lookups++; return base.GetHashCode(); }
    }
    private static readonly MeasuredProperty Value = new();

    [TestMethod]
    public void EqualLocalWritesKeepCallbacksWithoutResolvingTheSameSlotTwice()
    {
        var probe=new Probe(); probe.SetValue(Value, 7); Value.Lookups=0;
        for(var index=0;index<80;index++) probe.SetValue(Value,7);
        Assert.AreEqual(80,Value.Lookups,"An identical coerced local write needs only its existing context lookup.");
        Assert.AreEqual(81,probe.Coercions); Assert.AreEqual(81,probe.Validations); Assert.AreEqual(81,probe.Completions);
        probe.Offset=3; probe.SetValue(Value,7); Assert.AreEqual(10,probe.GetValue(Value));
        probe.Reject=true; probe.SetValue(Value,9); Assert.AreEqual(10,probe.GetValue(Value));
        Assert.AreEqual(83,probe.Coercions); Assert.AreEqual(83,probe.Validations); Assert.AreEqual(83,probe.Completions);
    }

    [TestMethod]
    public void EqualLocalWritesStillRespectAnimationAndRevealTheRemainingProvider()
    {
        var probe=new Probe();var style=new object();var animation=new object();
        probe.SetValueFromProvider(Value,3,BindableValuePriority.Style,style);
        probe.SetValue(Value,7);probe.SetValueFromProvider(Value,9,BindableValuePriority.Animation,animation);
        probe.SetValue(Value,7);Assert.AreEqual(9,probe.GetValue(Value));
        probe.ClearValueFromProvider(Value,animation);Assert.AreEqual(7,probe.GetValue(Value));
        probe.ClearValue(Value);Assert.AreEqual(3,probe.GetValue(Value));
        probe.ClearValueFromProvider(Value,style);Assert.AreEqual(0,probe.GetValue(Value));
    }
}
