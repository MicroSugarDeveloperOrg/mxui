using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStencilShapeCacheTests
{
    private static DrawingPath Ellipse() => new DrawingPathBuilder().AddEllipse(new Rect(0, 0, 40, 30)).Build();

    [TestMethod]
    public void RepeatedShapeIsFlattenedOnceForEachTolerance()
    {
        var cache = new DrawingStencilShapeCache();
        var path = Ellipse();
        var first = cache.Get(path, .125);
        Assert.IsTrue(first.FloatCount > 0 && first.FloatCount % 6 == 0);
        Assert.AreSame(first.Figures, cache.Get(path, .125).Figures);
        Assert.AreNotSame(first.Figures, cache.Get(path, .01).Figures, "Device scale changes need finer curves.");
        cache.Clear();
        Assert.AreNotSame(first.Figures, cache.Get(path, .125).Figures);
    }

    [TestMethod]
    public void CacheIsBoundedAndLargePathsAreNotRetained()
    {
        var cache = new DrawingStencilShapeCache();
        var first = Ellipse();
        var figures = cache.Get(first, .125).Figures;
        for (var i = 0; i < DrawingStencilShapeCache.MaximumShapes; i++) cache.Get(Ellipse(), .125);
        Assert.AreNotSame(figures, cache.Get(first, .125).Figures);

        var builder = new DrawingPathBuilder();
        for (var i = 0; i < DrawingStencilShapeCache.MaximumCommands; i++) builder.AddRectangle(new Rect(i * 2, 0, 1, 1));
        var large = builder.Build();
        Assert.AreNotSame(cache.Get(large, .125).Figures, cache.Get(large, .125).Figures);
    }
}
