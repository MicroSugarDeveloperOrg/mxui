using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed partial class GpuMeshCacheTests
{
    [TestMethod]
    public void PoseAndTextureChangesPreserveGeometryWhileDynamicEditsReplaceIt()
    {
        var mesh = Mesh3DContent.CreateCube();
        var posed = mesh.WithWorld(Matrix4x4.CreateTranslation(1, 2, 3));
        Assert.AreEqual(mesh.Batch.GeometryId, posed.Batch.GeometryId);
        Assert.AreEqual(Render3DContent.Cube(Matrix4x4.Identity)[0].GeometryId, Render3DContent.Cube(Matrix4x4.CreateRotationY(.2f))[0].GeometryId);
    }

    [TestMethod]
    public void DynamicGeometryAndImagesHaveIndependentIdentitiesAndCopyInputs()
    {
        var mesh = Mesh3DContent.CreateCube();
        var image = new GpuTextureData(1, 1, new byte[] { 255, 0, 0, 255 });
        var textured = mesh.WithTexture(image);
        Assert.AreEqual(mesh.Batch.GeometryId, textured.Batch.GeometryId);
        Assert.AreSame(image, textured.Batch.Texture);
        var vertices = textured.Batch.Vertices.ToArray();
        vertices[0] += 1;
        var updated = textured.WithGeometry(vertices, textured.Batch.Indices.Span);
        Assert.AreNotEqual(textured.Batch.GeometryId, updated.Batch.GeometryId);
        Assert.AreSame(image, updated.Batch.Texture);
        vertices[0] = 99;
        Assert.AreNotEqual(99f, updated.Batch.Vertices.Span[0]);
        Assert.AreNotEqual(image.ResourceId, new GpuTextureData(1, 1, image.Pixels.Span).ResourceId);
    }
}
