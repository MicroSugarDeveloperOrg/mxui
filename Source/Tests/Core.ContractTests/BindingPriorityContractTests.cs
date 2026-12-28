using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class BindingPriorityContractTests
{
    private IMxuiApplication? _previousApplication;

    [TestInitialize]
    public void UseSynchronousCoreContext()
    {
        _previousApplication = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
    }

    [TestCleanup]
    public void RestoreApplication() => MxuiApplication.SharedApplication = _previousApplication!;

    private sealed class Target : BindableObject
    {
        internal static readonly BindableProperty ValueProperty =
            BindableProperty.Create<Target, int>("Value", 1);
    }

    [TestMethod]
    public void SingleContributorReadsPreserveLocalAnimationAndTransactionalOrdering()
    {
        foreach (var priority in Enum.GetValues<BindableValuePriority>().Where(value => value != BindableValuePriority.Local))
        {
            var target = new Target(); var property = Target.ValueProperty; var first = new object(); var second = new object();
            target.SetValueFromProvider(property, 2, priority, first);
            var source = target.GetValueSource(property);
            Assert.AreEqual(2, target.GetValue(property));
            Assert.AreEqual(priority == BindableValuePriority.Animation ? 1 : 2, target.GetValueWithoutAnimation(property));
            Assert.AreEqual(1, target.GetValueExcludingProvider(property, first));
            target.SetValue(property, 9);
            Assert.AreEqual(priority == BindableValuePriority.Animation ? 2 : 9, target.GetValue(property));
            Assert.AreEqual(priority == BindableValuePriority.Animation ? ValueSource.Animation : ValueSource.Local, target.GetValueSource(property));
            Assert.AreEqual(9, target.GetValueWithoutAnimation(property));
            target.ClearValue(property);
            Assert.AreEqual(source, target.GetValueSource(property));
            target.SetValueFromProvider(property, 3, priority, second, 5);
            Assert.AreEqual(3, target.GetValue(property));
            target.SetValueFromProvider(property, 4, priority, first, 6);
            Assert.AreEqual(4, target.GetValue(property));
            target.ClearValueFromProvider(property, second);
            Assert.AreEqual(4, target.GetValue(property));
            target.ClearValueFromProvider(property, first);
            Assert.AreEqual(1, target.GetValue(property));
            Assert.AreEqual(ValueSource.Default, target.GetValueSource(property));
        }
    }

    // Static, reflection-free expression stand-in for generated/deferred bindings.
    private sealed class DeferredBinding : BindingBase
    {
        private BindableObject? _target;
        private BindableProperty? _property;
        internal Action? Attaching;
        internal bool Disposed;
        internal bool ThrowOnDispose;
        internal override void ValidateTarget(BindableObject target, BindableProperty property) { }
        internal override void Attach(BindableObject target, BindableProperty property)
        {
            _target = target;
            _property = property;
            Attaching?.Invoke();
        }
        internal void Publish(int value) => _target!.SetValueFromBinding(_property!, value, this);
        public override void Dispose()
        {
            Disposed = true;
            if (ThrowOnDispose) throw new InvalidOperationException("dispose");
        }
    }

    private sealed class Source : INotifyPropertyChanged
    {
        private int _value;
        public int Value
        {
            get => _value;
            set { if (_value == value) return; _value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void DeferredExpression_ReservesLocalBeforeAttachAndBlocksLowerProviders()
    {
        var target = new Target();
        var property = Target.ValueProperty;
        target.SetStyleValue(property, 2);
        var binding = new DeferredBinding();
        binding.Attaching = () => Assert.AreEqual(ValueSource.Binding, target.GetValueSource(property));
        target.SetBinding(property, binding);
        target.SetStyleValue(property, 3);
        target.SetValueFromProvider(property, 4, BindableValuePriority.StyleTrigger, new object());
        Assert.AreEqual(2, target.GetValue(property));
        Assert.IsNull(target.ReadLocalValue(property));
        binding.Publish(7);
        Assert.AreEqual(7, target.GetValue(property));
        target.ClearBinding(property);
        Assert.IsTrue(binding.Disposed);
        Assert.AreEqual(4, target.GetValue(property));
        Assert.AreEqual(ValueSource.StyleTrigger, target.GetValueSource(property));
        binding.Publish(99); // queued obsolete write must not revive the slot
        Assert.AreEqual(4, target.GetValue(property));
    }

    [TestMethod]
    public void Placeholder_DoesNotCaptureAnimationAndRemovalKeepsAnimation()
    {
        var target = new Target();
        var property = Target.ValueProperty;
        var animation = new object();
        target.SetStyleValue(property, 2);
        target.SetValueFromProvider(property, 10, BindableValuePriority.Animation, animation);
        var binding = new DeferredBinding();
        target.SetBinding(property, binding);
        target.ClearValueFromProvider(property, animation);
        Assert.AreEqual(2, target.GetValue(property));
        binding.Publish(7);
        target.SetValueFromProvider(property, 10, BindableValuePriority.Animation, animation);
        var changes = 0;
        target.PropertyChanged += (_, _) => changes++;
        target.ClearBinding(property);
        Assert.AreEqual(0, changes);
        Assert.AreEqual(10, target.GetValue(property));
        target.ClearValueFromProvider(property, animation);
        Assert.AreEqual(2, target.GetValue(property));
        Assert.AreEqual(1, changes);
    }

    [TestMethod]
    public void ClearValue_RemovesExpressionEvenBeforeItsFirstValue()
    {
        var target = new Target();
        var binding = new DeferredBinding();
        target.SetBinding(Target.ValueProperty, binding);
        target.ClearValue(Target.ValueProperty);
        Assert.IsTrue(binding.Disposed);
        Assert.AreEqual(ValueSource.Default, target.GetValueSource(Target.ValueProperty));
        binding.Publish(9);
        Assert.AreEqual(1, target.GetValue(Target.ValueProperty));
    }

    [TestMethod]
    public void Replacement_DiscardsOldWritesAndRetainsPlaceholderUntilNewValue()
    {
        var target = new Target();
        var first = new DeferredBinding();
        target.SetBinding(Target.ValueProperty, first);
        first.Publish(7);
        var second = new DeferredBinding();
        target.SetBinding(Target.ValueProperty, second);
        Assert.IsTrue(first.Disposed);
        first.Publish(99);
        Assert.AreEqual(7, target.GetValue(Target.ValueProperty));
        second.Publish(8);
        Assert.AreEqual(8, target.GetValue(Target.ValueProperty));
    }

    [TestMethod]
    public void AttachFailure_RemovesPartialValueAndRevealsStyle()
    {
        var target = new Target();
        target.SetStyleValue(Target.ValueProperty, 3);
        var binding = new DeferredBinding();
        binding.Attaching = () => { binding.Publish(7); throw new InvalidOperationException("attach"); };
        Assert.ThrowsExactly<InvalidOperationException>(() => target.SetBinding(Target.ValueProperty, binding));
        Assert.IsTrue(binding.Disposed);
        Assert.AreEqual(3, target.GetValue(Target.ValueProperty));
        Assert.AreEqual(ValueSource.Style, target.GetValueSource(Target.ValueProperty));
        binding.Publish(99);
        Assert.AreEqual(3, target.GetValue(Target.ValueProperty));
    }

    [TestMethod]
    public void DisposeFailure_StillRemovesSlotAndAllowsNextBinding()
    {
        var target = new Target();
        var binding = new DeferredBinding { ThrowOnDispose = true };
        target.SetBinding(Target.ValueProperty, binding);
        binding.Publish(7);
        Assert.ThrowsExactly<InvalidOperationException>(() => target.ClearBinding(Target.ValueProperty));
        Assert.AreEqual(1, target.GetValue(Target.ValueProperty));
        target.SetBinding(Target.ValueProperty, new DeferredBinding());
    }

    [TestMethod]
    public void DirectConstructor_UsesManagedSlotAndDisposeReleasesIt()
    {
        var target = new Target();
        var source = new Source { Value = 7 };
        target.SetStyleValue(Target.ValueProperty, 3);
        var binding = new Binding(source, nameof(Source.Value), target, Target.ValueProperty);
        Assert.AreEqual(7, target.GetValue(Target.ValueProperty));
        binding.Dispose();
        Assert.AreEqual(3, target.GetValue(Target.ValueProperty));
        source.Value = 9;
        Assert.AreEqual(3, target.GetValue(Target.ValueProperty));
    }

    [TestMethod]
    public void TwoWay_LocalWritesKeepExpressionAndClearDoesNotWriteFallbackToSource()
    {
        var target = new Target();
        var source = new Source { Value = 7 };
        target.SetBinding(Target.ValueProperty, new Binding(source, nameof(Source.Value), BindingMode.TwoWay));
        target.SetValue(Target.ValueProperty, 8);
        Assert.AreEqual(8, source.Value);
        Assert.AreEqual(ValueSource.Binding, target.GetValueSource(Target.ValueProperty));
        target.ClearBinding(Target.ValueProperty);
        Assert.AreEqual(8, source.Value);
        Assert.AreEqual(1, target.GetValue(Target.ValueProperty));
        source.Value = 9;
        Assert.AreEqual(1, target.GetValue(Target.ValueProperty));
    }

    [TestMethod]
    public void OneWayToSource_ReservesExistingTargetValueAgainstStyleUpdates()
    {
        var target = new Target();
        var source = new Source();
        target.SetStyleValue(Target.ValueProperty, 3);
        target.SetBinding(Target.ValueProperty, new Binding(source, nameof(Source.Value), BindingMode.OneWayToSource));
        Assert.AreEqual(3, source.Value);
        target.SetStyleValue(Target.ValueProperty, 4);
        Assert.AreEqual(3, source.Value);
        Assert.AreEqual(3, target.GetValue(Target.ValueProperty));
        target.ClearBinding(Target.ValueProperty);
        Assert.AreEqual(4, target.GetValue(Target.ValueProperty));
        Assert.AreEqual(3, source.Value);
    }

    [TestMethod]
    public void AttachReentrancy_IsRejectedAndCleansUpPlaceholder()
    {
        var target = new Target();
        var binding = new DeferredBinding { Attaching = () => target.ClearBinding(Target.ValueProperty) };
        Assert.ThrowsExactly<InvalidOperationException>(() => target.SetBinding(Target.ValueProperty, binding));
        Assert.IsTrue(binding.Disposed);
        Assert.AreEqual(ValueSource.Default, target.GetValueSource(Target.ValueProperty));
        target.SetBinding(Target.ValueProperty, new DeferredBinding());
    }

    [TestMethod]
    public void ReplacementDisposeFailure_ReleasesOldSlotWithoutAttachingCandidate()
    {
        var target = new Target();
        var first = new DeferredBinding { ThrowOnDispose = true };
        var attached = false;
        var second = new DeferredBinding { Attaching = () => attached = true };
        target.SetBinding(Target.ValueProperty, first);
        first.Publish(7);
        Assert.ThrowsExactly<InvalidOperationException>(() => target.SetBinding(Target.ValueProperty, second));
        Assert.IsFalse(attached);
        Assert.IsFalse(second.Disposed);
        Assert.AreEqual(ValueSource.Default, target.GetValueSource(Target.ValueProperty));
        first.Publish(99);
        Assert.AreEqual(1, target.GetValue(Target.ValueProperty));
        target.SetBinding(Target.ValueProperty, second);
        Assert.IsTrue(attached);
    }

    [TestMethod]
    public void ReadOnlyProperty_RejectsBindingBeforeAttachment()
    {
        var key = BindableProperty.CreateReadOnly<Target, int>("ReadOnlyBindingValue", 1);
        var target = new Target();
        var attached = false;
        var binding = new DeferredBinding { Attaching = () => attached = true };
        Assert.ThrowsExactly<InvalidOperationException>(() => target.SetBinding(key.BindableProperty, binding));
        Assert.IsFalse(attached);
        Assert.AreEqual(ValueSource.Default, target.GetValueSource(key.BindableProperty));
    }

    [TestMethod]
    public void OneTimeBinding_KeepsLocalSlotUntilExplicitRemoval()
    {
        var source = new Source { Value = 7 };
        var target = new Target();
        target.SetBinding(Target.ValueProperty, new Binding(source, nameof(Source.Value), BindingMode.OneTime));
        source.Value = 9;
        target.SetStyleValue(Target.ValueProperty, 3);
        Assert.AreEqual(7, target.GetValue(Target.ValueProperty));
        target.ClearBinding(Target.ValueProperty);
        Assert.AreEqual(3, target.GetValue(Target.ValueProperty));
    }
}
