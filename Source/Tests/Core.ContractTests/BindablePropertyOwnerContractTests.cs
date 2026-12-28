using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class BindablePropertyOwnerContractTests
{
    [TestCategory("Performance")]
    [TestMethod]
    public void IdenticalProviderWritesAndAbsentRemovalsDoNotAllocateLookupClosures()
    {
        var owner = new Owner(); var provider = new object(); var absent = new object();
        var property = BindableProperty.Create<Owner, int>(Name(), 0); object value = 27;
        for (var index = 0; index < 100; index++)
        { owner.SetValueFromProvider(property, value, BindableValuePriority.Theme, provider); owner.ClearValueFromProvider(property, absent); }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 10000; index++)
        { owner.SetValueFromProvider(property, value, BindableValuePriority.Theme, provider); owner.ClearValueFromProvider(property, absent); }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(27, owner.GetValue(property));
    }

    private class Owner : BindableObject { public int Changes; }
    private class Derived : Owner { }
    private class Leaf : Derived { }
    private class Other : BindableObject { public int Changes; }
    private class OtherLeaf : Other { }
    private static string Name() => Guid.NewGuid().ToString("N");

    [TestMethod]
    public void OwnerChecksInvalidateCachedRejectionsWhenAnOwnerIsRegistered()
    {
        var property = BindableProperty.Create<Owner, int>(Name(), 1);
        Parallel.For(0, 100, _ =>
        {
            Assert.IsTrue(property.IsValidOwner(typeof(Leaf)));
            Assert.IsFalse(property.IsValidOwner(typeof(OtherLeaf)));
        });
        property.AddOwner<Other, int>(7);
        Parallel.For(0, 100, _ => Assert.IsTrue(property.IsValidOwner(typeof(OtherLeaf))));
        Assert.AreEqual(7, new OtherLeaf().GetValue(property));
        Assert.IsFalse(property.IsValidOwner(typeof(BindableObject)));
    }

    [TestMethod]
    public void PublishedMetadataSupportsConcurrentReadsAndLateOverrideInvalidation()
    {
        var property = BindableProperty.Create<Owner, int>(Name(), 1);
        var initial = property.GetEffectiveMetadata(typeof(Derived));
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var index = 0; index < 1000; index++)
            {
                var value = property.GetEffectiveMetadata(typeof(Derived)).DefaultValue;
                Assert.IsTrue(Equals(value, 1) || Equals(value, 3));
            }
        })).ToArray();
        property.OverrideMetadata<Derived, int>(3);
        Task.WaitAll(readers);
        var updated = property.GetEffectiveMetadata(typeof(Derived));
        Assert.AreNotSame(initial, updated);
        Assert.AreEqual(3, updated.DefaultValue);
        Parallel.For(0, 100, _ => Assert.AreSame(updated, property.GetEffectiveMetadata(typeof(Derived))));
        property.AddOwner<Other, int>(7);
        Assert.AreEqual(3, property.GetEffectiveMetadata(typeof(Derived)).DefaultValue);
        Assert.AreEqual(7, property.GetEffectiveMetadata(typeof(OtherLeaf)).DefaultValue);
        Assert.IsTrue(property.IsValidOwner(typeof(OtherLeaf)));
        Assert.IsFalse(property.IsValidOwner(typeof(BindableObject)));
    }

    private sealed class UntouchedBinding : BindingBase
    {
        public bool Disposed;
        public override void Dispose() => Disposed = true;
    }

    [TestMethod]
    public void UnregisteredTarget_AllEntrypointsRejectBeforeCallbacksOrBinding()
    {
        var calls = 0;
        var property = BindableProperty.Create<Owner, int>(Name(), 1,
            coerceValue: (_, value) => { calls++; return value; },
            defaultValueCreator: _ => { calls++; return 1; });
        var target = new Other();
        var token = new object();
        var binding = new UntouchedBinding();
        Action[] operations =
        [
            () => target.GetValue(property), () => target.SetValue(property, 2),
            () => target.ClearValue(property), () => target.ResetValue(property),
            () => target.ReadLocalValue(property), () => target.GetValueSource(property),
            () => target.SetStyleValue(property, 2), () => target.ClearStyleValue(property),
            () => target.SetValueFromProvider(property, 2, BindableValuePriority.Animation, token),
            () => target.ClearValueFromProvider(property, token),
            () => target.SetBinding(property, binding), () => target.ClearBinding(property)
        ];
        foreach (var operation in operations) Assert.ThrowsExactly<ArgumentException>(operation);
        Assert.AreEqual(0, calls);
        Assert.IsFalse(binding.Disposed);
        Assert.IsTrue(property.IsValidOwner(typeof(Derived)));
        Assert.IsFalse(property.IsValidOwner(typeof(Other)));
    }

    [TestMethod]
    public void AddOwner_PreservesIdentityAndUsesIndependentTypedMetadata()
    {
        var property = BindableProperty.Create<Owner, int>(Name(), 1,
            propertyChanged: (owner, _, _) => owner.Changes++,
            options: BindablePropertyOptions.AffectsRender);
        var shared = property.AddOwner<Other, int>(10,
            coerceValue: (_, value) => Math.Max(0, value),
            propertyChanged: (owner, _, _) => owner.Changes++,
            defaultBindingMode: BindingMode.TwoWay);
        Assert.AreSame(property, shared);
        Assert.AreSame(property, BindableProperty.FindRegistered(typeof(OtherLeaf), property.Name));
        Assert.AreEqual(BindablePropertyOptions.AffectsRender, shared.Options);
        var original = new Owner();
        var other = new OtherLeaf();
        Assert.AreEqual(1, original.GetValue(property));
        Assert.AreEqual(10, other.GetValue(property));
        original.SetValue(property, -5);
        other.SetValue(property, -5);
        Assert.AreEqual(-5, original.GetValue(property));
        Assert.AreEqual(0, other.GetValue(property));
        Assert.AreEqual(1, original.Changes);
        Assert.AreEqual(1, other.Changes);
        Assert.AreEqual(BindingMode.TwoWay, property.GetEffectiveMetadata(typeof(OtherLeaf)).DefaultBindingMode);
        other.SetStyleValue(property, 4);
        other.ClearValue(property);
        Assert.AreEqual(4, other.GetValue(property));
        other.ClearStyleValue(property);
        Assert.AreEqual(10, other.GetValue(property));
    }

    [TestMethod]
    public void Overrides_UseTypeSpecificityAndPreserveInheritedCallbacks()
    {
        var property = BindableProperty.Create<Owner, int>(Name(), 1,
            propertyChanged: (owner, _, _) => owner.Changes++);
        property.OverrideMetadata<Leaf, int>(30);
        var target = new Leaf();
        Assert.AreEqual(30, target.GetValue(property)); // populate cache before later registration
        property.OverrideMetadata<Derived, int>(20, coerceValue: (_, value) => Math.Max(0, value));
        Assert.AreEqual(30, target.GetValue(property));
        Assert.AreEqual(20, new Derived().GetValue(property));
        target.SetValue(property, -1);
        Assert.AreEqual(0, target.GetValue(property));
        target.ClearValue(property);
        Assert.AreEqual(30, target.GetValue(property));
        target.SetValue(property, 9);
        target.ResetValue(property);
        Assert.AreEqual(30, target.ReadLocalValue(property));
        Assert.AreEqual(4, target.Changes);
    }

    [TestMethod]
    public void AddedOwnerOverride_DoesNotReuseOriginalOwnerCallbacksOrFactory()
    {
        var property = BindableProperty.Create<Owner, int>(Name(), 1,
            defaultValueCreator: target => { _ = (Owner)target; return 2; },
            propertyChanged: (owner, _, _) => owner.Changes++);
        property.AddOwner<Other, int>(5, propertyChanged: (owner, _, _) => owner.Changes++);
        property.OverrideMetadata<OtherLeaf, int>(8);
        var target = new OtherLeaf();
        Assert.AreEqual(8, target.GetValue(property));
        target.SetValue(property, 9);
        target.ResetValue(property);
        Assert.AreEqual(8, target.GetValue(property));
        Assert.AreEqual(2, target.Changes);
        Assert.AreEqual(2, new Owner().GetValue(property));
    }

    [TestMethod]
    public void InvalidRegistrations_DoNotCorruptRegistry()
    {
        var property = BindableProperty.Create<Owner, int>(Name(), 1);
        Assert.ThrowsExactly<ArgumentException>(() => property.AddOwner<Other, string>("bad"));
        Assert.ThrowsExactly<ArgumentException>(() => property.OverrideMetadata<Other, int>(2));
        Assert.ThrowsExactly<ArgumentException>(() => property.OverrideMetadata<Derived, string>("bad"));
        Assert.ThrowsExactly<InvalidOperationException>(() => property.AddOwner<Derived, int>(2));
        Assert.ThrowsExactly<InvalidOperationException>(() => property.AddOwner<BindableObject, int>(2));
        var collision = BindableProperty.Create<Other, int>(property.Name, 7);
        Assert.ThrowsExactly<InvalidOperationException>(() => property.AddOwner<Other, int>(2));
        Assert.AreSame(collision, BindableProperty.FindRegistered(typeof(Other), property.Name));
        Assert.IsFalse(property.IsValidOwner(typeof(Other)));
        property.OverrideMetadata<Derived, int>(2);
        Assert.ThrowsExactly<InvalidOperationException>(() => property.OverrideMetadata<Derived, int>(3));
        Assert.AreEqual(2, new Derived().GetValue(property));
    }

    [TestMethod]
    public void ReadOnlySharedProperty_RetainsOriginalKeyProtection()
    {
        var key = BindableProperty.CreateReadOnly<Owner, int>(Name(), 1);
        var property = key.BindableProperty.AddOwner<Other, int>(3);
        var target = new Other();
        Assert.ThrowsExactly<InvalidOperationException>(() => target.SetValue(property, 9));
        Assert.ThrowsExactly<InvalidOperationException>(() => target.ClearValue(property));
        target.SetValue(key, 9);
        Assert.AreEqual(9, target.GetValue(property));
        target.ClearValue(key);
        Assert.AreEqual(3, target.GetValue(property));
        Assert.ThrowsExactly<ArgumentException>(() => new BindableObject().ClearValue(key));
        Assert.ThrowsExactly<ArgumentException>(() => new BindableObject().SetValue(key, 9));
    }

    [TestMethod]
    public void AttachedProperties_RespectDeclaredTargetContract()
    {
        var broad = BindableProperty.CreateAttached<BindableObject, int>(Name(), 0);
        var narrow = BindableProperty.CreateAttached<Owner, int>(Name(), 0,
            propertyChanged: (owner, _, _) => owner.Changes++);
        var target = new Other();
        target.SetValue(broad, 2);
        Assert.AreEqual(2, target.GetValue(broad));
        Assert.ThrowsExactly<ArgumentException>(() => target.SetValue(narrow, 2));
        Assert.ThrowsExactly<InvalidOperationException>(() => narrow.AddOwner<Other, int>(2));
        var derived = new Derived();
        derived.SetValue(narrow, 3);
        Assert.AreEqual(1, derived.Changes);
    }

    private sealed class FirstAttachedOwner { }
    private sealed class SecondAttachedOwner { }
    private sealed class AttachedTarget : BindableObject
    {
        public BindableObject? Parent { get; init; }
        protected override BindableObject? GetInheritedParent() => Parent;
    }

    [TestMethod]
    public void AttachedPropertiesWithTheSameTargetAndNameKeepIndependentValues()
    {
        var name = Name();
        var first = BindableProperty<AttachedTarget, int>.CreateAttached(typeof(FirstAttachedOwner), name, 1, inherits: true);
        Assert.AreSame(first, BindableProperty.FindRegistered(typeof(AttachedTarget), name));
        var second = BindableProperty<AttachedTarget, int>.CreateAttached(typeof(SecondAttachedOwner), name, 2, inherits: true);
        Assert.IsFalse(BindableProperty.TryFindRegistered(typeof(AttachedTarget), name, out var ambiguous));
        Assert.IsNull(ambiguous);
        CollectionAssert.AreEquivalent(new BindableProperty[] { first, second },
            BindableProperty.GetRegisteredFor(typeof(AttachedTarget)).Where(property => property.Name == name).ToArray());

        var parent = new AttachedTarget();
        var child = new AttachedTarget { Parent = parent };
        Assert.AreEqual(1, child.GetValue(first));
        Assert.AreEqual(2, child.GetValue(second));
        parent.SetValueFromProvider(first, 17, BindableValuePriority.Theme, new object());
        var source = new Owner { Changes = 23 };
        parent.SetBinding(second, new TypedBinding<Owner, int>(source, static model => model.Changes, nameof(Owner.Changes)));
        Assert.AreEqual(17, child.GetValue(first));
        Assert.AreEqual(23, child.GetValue(second));
        child.SetValue(first, 31);
        Assert.AreEqual(31, child.GetValue(first));
        Assert.AreEqual(23, child.GetValue(second));
        child.ClearValue(first);
        Assert.AreEqual(17, child.GetValue(first));
        parent.ClearBinding(second);
        Assert.AreEqual(17, child.GetValue(first));
        Assert.AreEqual(2, child.GetValue(second));

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            BindableProperty<AttachedTarget, int>.CreateAttached(typeof(FirstAttachedOwner), name, 3));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            BindableProperty<Other, int>.CreateAttached(typeof(FirstAttachedOwner), name, 3));
        Assert.ThrowsExactly<InvalidOperationException>(() => BindableProperty.Create<AttachedTarget, int>(name, 0));
        var ordinary = BindableProperty.Create<Other, int>(name, 4);
        Assert.ThrowsExactly<InvalidOperationException>(() => ordinary.AddOwner<AttachedTarget, int>(0));
        Assert.AreSame(ordinary, BindableProperty.FindRegistered(typeof(Other), name));
    }

    private static class GeneratedRegistration
    {
        internal static readonly BindableProperty Property =
            BindableProperty.Create<Owner, int>("StaticallySharedValue", 1)
                .AddOwner<Other, int>(7);
    }

    [TestMethod]
    public void StaticRegistration_ResolvesSharedPropertyWithoutMemberDiscovery()
    {
        // Equivalent generated bootstrap: explicit references root the factories and typed callbacks.
        var descriptor = GeneratedRegistration.Property;
        Assert.AreSame(descriptor, BindableProperty.FindRegistered(typeof(Owner), "StaticallySharedValue"));
        Assert.AreSame(descriptor, BindableProperty.FindRegistered(typeof(OtherLeaf), "StaticallySharedValue"));
        var target = new OtherLeaf();
        target.SetValue(descriptor, 12);
        target.ClearValue(descriptor);
        Assert.AreEqual(7, target.GetValue(descriptor));
    }

    [TestMethod]
    public void DirectBindingConstructor_RejectsUnregisteredTargetBeforeSourceAccess()
    {
        var descriptor = BindableProperty.Create<Owner, int>(Name(), 0);
        Assert.ThrowsExactly<ArgumentException>(() =>
            new Binding(new object(), "Missing", new Other(), descriptor));
    }
}
