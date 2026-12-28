using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingThemeVariantReadTests
{
    [TestCategory("Performance")]
    [TestMethod]
    [DataRow(DrawingThemeVariants.Light)]
    [DataRow(DrawingThemeVariants.Dark)]
    [DataRow("default")]
    public void BuiltInVariantReadsDoNotAllocateAndCustomNamesRemainValidated(string key)
    {
        using var element = new DrawingBorder { Theme = null, ThemeVariant = key };
        for (var i = 0; i < 100; i++) _ = element.ActualThemeVariant;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var observed = 0;
        for (var i = 0; i < 10000; i++) observed += element.ActualThemeVariant.Key.Length;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"Built-in theme reads: count=10000; allocatedBytes={allocated}");
        Assert.AreEqual(key.Length * 10000, observed);
        Assert.AreSame(element.ActualThemeVariant, element.RequestedThemeVariant);
        Assert.IsLessThan(1024L, allocated, "Immutable built-in variants should not be recreated for each read.");

        element.ThemeVariant = "custom-test";
        Assert.AreEqual(new ThemeVariant("custom-test"), element.ActualThemeVariant);
        element.ThemeVariant = "invalid name";
        Assert.ThrowsExactly<ArgumentException>(() => _ = element.ActualThemeVariant);
    }

    [TestMethod]
    public void InheritanceLocalOverrideAndReattachmentKeepTheirVariant()
    {
        using var first = new DrawingPanel { ThemeVariant = DrawingThemeVariants.Light };
        using var second = new DrawingPanel { ThemeVariant = DrawingThemeVariants.Dark };
        using var child = new DrawingBorder();
        first.Children.Add(child);
        Assert.AreEqual(ThemeVariant.Light, child.ActualThemeVariant);
        DrawingTree.MoveVisual(child, second.Children, 0);
        Assert.AreEqual(ThemeVariant.Dark, child.ActualThemeVariant);
        child.RequestedThemeVariant = ThemeVariant.Light;
        Assert.AreEqual(ThemeVariant.Light, child.ActualThemeVariant);
        child.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(ThemeVariant.Dark, child.ActualThemeVariant);
        second.Children.Remove(child);
        Assert.AreEqual(ThemeVariant.Light, child.ActualThemeVariant);
        first.Children.Add(child);
        first.ThemeVariant = "custom-test";
        Assert.AreEqual(new ThemeVariant("custom-test"), child.ActualThemeVariant);
    }
}
