using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingConditionalClassContractTests
{
    private sealed class State(bool active) : INotifyPropertyChanged
    {
        private bool _active = active;
        internal bool Active
        {
            get => _active;
            set
            {
                if (_active == value) return;
                _active = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Active)));
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void DataContextRebindingRetiresPreviousStateAndReappliesCompoundSelector()
    {
        using var target = new DrawingButton();
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active").And(DrawingStyleSelector.ForClass("armed")),
                [new DrawingStyleSetter(DrawingElement.OpacityProperty, .4)])
        ]).Attach(target);
        target.SetDataContextBinding(StyleClass.ConditionProperty("active"), typeof(State), static value => ((State)value).Active, nameof(State.Active));
        var old = new State(true);
        var replacement = new State(false);
        target.DataContext = old;
        Assert.AreEqual(1d, target.Opacity);
        target.SetValue(StyleClass.ConditionProperty("armed"), true);
        Assert.AreEqual(.4d, target.Opacity);
        target.DataContext = replacement;
        Assert.AreEqual(1d, target.Opacity);
        old.Active = false;
        old.Active = true;
        Assert.AreEqual(1d, target.Opacity);
        replacement.Active = true;
        Assert.AreEqual(.4d, target.Opacity);
        replacement.Active = false;
        Assert.AreEqual(1d, target.Opacity);
        target.Dispose();
        replacement.Active = true;
        Assert.IsFalse(StyleClass.Matches(target, "active"));
    }

    [TestMethod]
    public void ActiveConditionalClassesAreOrdinaryStyleClasses()
    {
        using var target = new DrawingButton();
        var changes = new List<string>();
        ((INotifyCollectionChanged)target.StyleClasses).CollectionChanged += (_, e) =>
            changes.Add(e.Action + ":" + string.Join(",", (e.NewItems ?? e.OldItems)!.Cast<string>()));
        var active = StyleClass.ConditionProperty("active");
        target.SetValue(active, true);
        Assert.IsTrue(target.StyleClasses.Contains("active"));
        CollectionAssert.AreEqual(new[] { "active" }, target.StyleClasses.ToArray());
        target.SetValue(active, true);
        StyleClass.SetPrefix(target, "state-");
        StyleClass.SetValue(target, "busy");
        CollectionAssert.AreEqual(new[] { "active", "state-busy" }, target.StyleClasses.ToArray());
        StyleClass.SetValue(target, "idle");
        StyleClass.SetValue(target, "idle");
        target.SetValue(active, false);
        StyleClass.SetValue(target, null);
        CollectionAssert.AreEqual(new[] { "Add:active", "Add:state-busy", "Remove:state-busy", "Add:state-idle", "Remove:active", "Remove:state-idle" }, changes,
            "One notification per actual membership change, none for repeated values.");
        Assert.AreEqual(0, target.StyleClasses.Count);
    }

    [TestMethod]
    public void ConditionsShareOneCollectionWithClassesAddedByHand()
    {
        using var target = new DrawingButton();
        var active = StyleClass.ConditionProperty("state-active");
        target.StyleClasses.Add("state-active");
        target.SetValue(active, true);
        CollectionAssert.AreEqual(new[] { "state-active" }, target.StyleClasses.ToArray(), "An existing class is not added twice.");
        target.SetValue(active, false);
        Assert.IsFalse(target.StyleClasses.Contains("state-active"), "A false condition removes the same-named class added by hand (Avalonia).");
        Assert.IsFalse(StyleClass.Matches(target, "state-active"));

        target.SetValue(active, true);
        StyleClass.SetPrefix(target, "state-");
        StyleClass.SetValue(target, "active");
        CollectionAssert.AreEqual(new[] { "state-active" }, target.StyleClasses.ToArray());
        StyleClass.SetValue(target, "idle");
        Assert.IsFalse(target.StyleClasses.Contains("state-active"), "Leaving a mapped value removes its class even while another condition is true.");
        CollectionAssert.AreEqual(new[] { "state-idle" }, target.StyleClasses.ToArray());
        Assert.IsFalse(StyleClass.Matches(target, "State-idle"));
        StyleClass.SetPrefix(target, "finished");
        StyleClass.SetValue(target, true);
        CollectionAssert.AreEqual(new[] { "finished" }, target.StyleClasses.ToArray());
        StyleClass.SetValue(target, false);
        Assert.AreEqual(0, target.StyleClasses.Count);
    }

    [TestMethod]
    public void RemovingAnActiveConditionalClassLastsUntilTheConditionBecomesTrueAgain()
    {
        using var target = new DrawingButton();
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), [new DrawingStyleSetter(DrawingElement.OpacityProperty, .4)])
        ]).Attach(target);
        var state = new State(true);
        target.SetDataContextBinding(StyleClass.ConditionProperty("active"), typeof(State), static value => ((State)value).Active, nameof(State.Active));
        target.DataContext = state;
        Assert.AreEqual(.4d, target.Opacity);
        Assert.IsTrue(target.StyleClasses.Remove("active"));
        Assert.AreEqual(1d, target.Opacity, "Selectors read the same collection.");
        Assert.IsTrue(state.Active, "Removing the class does not write back to the source.");
        state.Active = true;
        Assert.IsFalse(target.StyleClasses.Contains("active"), "Repeating the same value does not restore it.");
        state.Active = false; state.Active = true;
        Assert.IsTrue(target.StyleClasses.Contains("active"), "The next false-to-true edge adds it again.");
        Assert.AreEqual(.4d, target.Opacity);
        target.StyleClasses.Clear();
        Assert.AreEqual(1d, target.Opacity);
    }

    [TestMethod]
    public void RepeatedTogglingLeavesNoResidue()
    {
        using var target = new DrawingButton();
        var active = StyleClass.ConditionProperty("active");
        var notifications = 0;
        ((INotifyCollectionChanged)target.StyleClasses).CollectionChanged += (_, _) => notifications++;
        for (var i = 0; i < 100; i++) { target.SetValue(active, true); target.SetValue(active, false); }
        Assert.AreEqual(0, target.StyleClasses.Count);
        Assert.AreEqual(200, notifications);
    }

    [TestMethod]
    public void ConditionalClassStartsAndWithdrawsMatchingAnimation()
    {
        using var tree = new DrawingSubtreeSnapshotTests.Fixture();
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), [],
                animations: [DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
                    new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .2) },
                        TimeSpan.FromSeconds(1)))])
        ]).Attach(tree.Target);
        var active = StyleClass.ConditionProperty("active");
        Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        tree.Target.SetValue(active, true);
        tree.Render();
        Assert.IsTrue(tree.Scene.Animations.HasActiveAnimations);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(.6, tree.Target.Opacity, 1e-9);
        tree.Target.SetValue(active, false);
        Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        Assert.AreEqual(1d, tree.Target.Opacity);
    }
}
