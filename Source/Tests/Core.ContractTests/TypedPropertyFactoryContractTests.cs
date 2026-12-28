using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>The factories on the non-generic class return the same strongly typed properties as the generic class.</summary>
[TestClass]
public class TypedPropertyFactoryContractTests
{
    private enum Mode { Idle, Busy }
    private class Owner : BindableObject { public int Changes; }
    private class Other : BindableObject { public int Changes; }
    private static string Name() => Guid.NewGuid().ToString("N");

    [TestMethod]
    public void CreatedPropertyReadsAndWritesWithoutCasts()
    {
        BindableProperty<Owner, Mode> property = BindableProperty.Create<Owner, Mode>(Name(), Mode.Busy,
            coerceValue: (_, value) => value, propertyChanged: (owner, _, _) => owner.Changes++, defaultBindingMode: BindingMode.TwoWay);
        var target = new Owner();

        Mode initial = target.GetValue(property);
        target.SetValue(property, Mode.Idle);
        Mode changed = target.GetValue(property);

        Assert.AreEqual(Mode.Busy, initial);
        Assert.AreEqual(Mode.Idle, changed);
        Assert.AreEqual(1, target.Changes);
        Assert.AreEqual(Mode.Busy, property.DefaultValue);
        Assert.AreEqual(BindingMode.TwoWay, property.DefaultBindingMode);
        Assert.IsFalse(property.IsAttached); Assert.IsFalse(property.IsReadOnly);
        Assert.AreEqual(typeof(Owner), property.OwnerType); Assert.AreEqual(typeof(Mode), property.PropertyType);
        Assert.AreSame(property, BindableProperty.FindRegistered(typeof(Owner), property.Name));
    }

    [TestMethod]
    public void ExistingUntypedDeclarationsKeepWorking()
    {
        BindableProperty property = BindableProperty.Create<Owner, int>(Name(), 3);
        BindablePropertyKey key = BindableProperty.CreateReadOnly<Owner, int>(Name(), 4);
        var target = new Owner();

        Assert.AreEqual(3, target.GetValue(property));
        target.SetValue(property, 5);
        Assert.AreEqual(5, (int)target.GetValue(property)!);
        target.SetValue(key, 6);
        Assert.AreEqual(6, target.GetValue(key.BindableProperty));
    }

    [TestMethod]
    public void AttachedAndReadOnlyFactoriesKeepTheirContracts()
    {
        BindableProperty<Owner, string?> attached = BindableProperty.CreateAttached<Owner, string?>(Name(), null, inherits: true);
        BindablePropertyKey<Owner, double> key = BindableProperty.CreateReadOnly<Owner, double>(Name(), 1.5);
        BindablePropertyKey<Owner, double> attachedKey = BindableProperty.CreateAttachedReadOnly<Owner, double>(Name(), 2.5);
        var target = new Owner();

        Assert.IsTrue(attached.IsAttached); Assert.IsTrue(attached.Inherits); Assert.AreEqual(typeof(Owner), attached.DeclaringType);
        Assert.IsTrue(key.BindableProperty.IsReadOnly); Assert.IsFalse(key.BindableProperty.IsAttached);
        Assert.IsTrue(attachedKey.BindableProperty.IsReadOnly); Assert.IsTrue(attachedKey.BindableProperty.IsAttached);
        Assert.AreSame(key, key.BindableProperty.Key);
        Assert.AreEqual(1.5, target.GetValue(key.BindableProperty)); Assert.AreEqual(2.5, target.GetValue(attachedKey.BindableProperty));
        Assert.ThrowsExactly<InvalidOperationException>(() => target.SetValue(key.BindableProperty, 9d));
        target.SetValue(key, 7d);
        Assert.AreEqual(7d, target.GetValue(key.BindableProperty));
    }

    [TestMethod]
    public void BothFactoriesShareOneRegistry()
    {
        var name = Name();
        BindableProperty.Create<Owner, int>(name, 1);
        Assert.ThrowsExactly<InvalidOperationException>(() => BindableProperty<Owner, int>.Create(name, 1));
    }

    [TestMethod]
    public void TypedAddOwnerReturnsTheSamePropertyWithIndependentMetadata()
    {
        var property = BindableProperty.Create<Owner, Mode>(Name(), Mode.Idle, propertyChanged: (owner, _, _) => owner.Changes++);

        BindableProperty<Owner, Mode> shared = property.AddOwner<Other>(Mode.Busy, propertyChanged: (other, _, _) => other.Changes += 10);

        var first = new Owner(); var second = new Other();
        Assert.AreSame(property, shared);
        Assert.AreEqual(Mode.Idle, first.GetValue(property)); Assert.AreEqual(Mode.Busy, second.GetValue(shared));
        first.SetValue(property, Mode.Busy); second.SetValue(shared, Mode.Idle);
        Assert.AreEqual(1, first.Changes); Assert.AreEqual(10, second.Changes);
        Assert.ThrowsExactly<InvalidOperationException>(() => property.AddOwner<Other>(Mode.Idle));
    }
}
