using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class GeneratedTypeVisibilityTests
{
    // Every edit of a style renumbers these classes, so they cannot be part of a stable API.
    [TestMethod]
    public void OnlyTheClassOfAStyleFileIsPublic()
    {
        var assembly = typeof(AntDesignResources).Assembly;
        Assert.IsTrue(assembly.GetTypes().Any(type => type.Name.Contains("_ApplicationAsset")), "The styles still have generated helpers.");
        CollectionAssert.AreEqual(Array.Empty<string>(), assembly.GetExportedTypes().Select(type => type.Name).Where(name => name.Contains('_')).ToArray());
        Assert.IsTrue(typeof(AntDesignResources).IsPublic);
        Assert.IsTrue(typeof(DrawingButtonResources).IsPublic);
    }
}
