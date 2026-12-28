using System.Numerics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public partial class MeshPickingExtensionTests
{
    [TestMethod]
    public void TransparentInstancesSortBackToFrontAndKeepGeometryIdentitiesAcrossPoses()
    {
        var near = new GpuTriangleBatch(Vertices, Indices, Matrix4x4.CreateTranslation(0, 0, -.25f), new(1, 0, 0, .5f), alphaMode: GpuMeshAlphaMode.Blend);
        var far = new GpuTriangleBatch(Vertices, Indices, Matrix4x4.CreateTranslation(0, 0, .25f), new(0, 0, 1, .5f), alphaMode: GpuMeshAlphaMode.Blend);
        var opaque = new GpuTriangleBatch(Vertices, Indices, Matrix4x4.Identity, Vector4.One);
        var order = GpuTriangleBatch.OrderForRendering(new[] { near, opaque, far, near }, Matrix4x4.Identity);
        CollectionAssert.AreEqual(new[] { opaque, far, near, near }, order.ToArray());
        Assert.AreEqual(1f, near.Uniforms(Matrix4x4.Identity).Parameters.Z);
        Assert.AreEqual(near.GeometryId, near.WithWorld(Matrix4x4.Identity).GeometryId);
        Assert.AreEqual(GpuMeshAlphaMode.Blend, near.WithGeometry(Vertices, Indices).AlphaMode);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GpuTriangleBatch(Vertices, Indices, Matrix4x4.Identity, Vector4.One, alphaMode: (GpuMeshAlphaMode)99));
    }
}
