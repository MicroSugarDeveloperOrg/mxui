using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class BindablePropertyInheritanceRegistryContractTests
{
    private sealed class Owner : BindableObject { }
    private sealed class AdditionalOwner : BindableObject { }

    [TestMethod]
    public void WarmReadsReuseTheImmutableRegistrationSnapshot()
    {
        var first = BindableProperty.GetInheritableProperties();
        Assert.AreSame(first, BindableProperty.GetInheritableProperties());
    }

    [TestMethod]
    public void LateInheritableRegistrationInvalidatesTheSnapshot()
    {
        var before = BindableProperty.GetInheritableProperties();
        var property = BindableProperty.Create<Owner, int>("LateInherited" + Guid.NewGuid().ToString("N"), 0, inherits: true);
        var after = BindableProperty.GetInheritableProperties();
        Assert.AreNotSame(before, after);
        Assert.IsFalse(before.Contains(property));
        Assert.IsTrue(after.Contains(property));
        Assert.AreSame(after, BindableProperty.GetInheritableProperties());
    }

    [TestMethod]
    public void AdditionalOwnerPreservesOnePropertyIdentityInTheSnapshot()
    {
        var property = BindableProperty.Create<Owner, int>("SharedInherited" + Guid.NewGuid().ToString("N"), 0, inherits: true);
        var before = BindableProperty.GetInheritableProperties();
        property.AddOwner<AdditionalOwner, int>(1);
        var after = BindableProperty.GetInheritableProperties();
        Assert.AreSame(before, after);
        Assert.AreEqual(1, after.Count(item => ReferenceEquals(item, property)));
        Assert.IsTrue(property.IsValidOwner(typeof(AdditionalOwner)));
    }
}
