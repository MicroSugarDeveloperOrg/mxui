using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public partial class MeshPickingExtensionTests
{
    [TestMethod]
    public void CutoutBilinearAlphaAndClippingPickTheVisibleTriangleBehindAHole()
    {
        // At uv.x=.5 alpha is exactly the two texels' bilinear average (.5).
        var texture = new GpuTextureData(2, 1, new byte[] { 255, 0, 0, 0, 255, 0, 0, 255 });
        var front = new Mesh3DContent(Vertices, Indices, texture: texture, alphaCutoff: .6f);
        var back = new Mesh3DContent(Vertices, Indices, world: Matrix4x4.CreateTranslation(0, 0, .3f));
        var scene = new Scene3DContent(new[] { front, back });
        var ray = new Ray3D(new(0, 0, 0), Vector3.UnitZ);
        Assert.IsTrue(ModelGeometry3D.TryPick(scene, ray, out var hit));
        Assert.AreSame(back, hit!.Mesh);
        Assert.IsTrue(ModelGeometry3D.TryPick(scene, ray, new(evaluateMaterial: false), out hit));
        Assert.AreSame(front, hit!.Mesh);
        var blended = new Mesh3DContent(Vertices, Indices, color: new(1, 1, 1, .1f), texture: texture, alphaMode: GpuMeshAlphaMode.Blend);
        Assert.IsFalse(ModelGeometry3D.TryPick(blended, ray, new(minimumBlendAlpha: .06f), out _));
        Assert.IsTrue(ModelGeometry3D.TryPick(blended, ray, new(minimumBlendAlpha: .04f), out _));
        var clipped = back.WithWorld(Matrix4x4.CreateTranslation(0, 0, 2));
        Assert.IsTrue(ModelGeometry3D.TryPick(clipped, ray, new(evaluateMaterial: false), out _));
        Assert.IsFalse(ModelGeometry3D.TryPick(clipped, ray, new(viewProjection: Matrix4x4.Identity), out _));
        Assert.IsFalse(ModelGeometry3D.TryPick(back, ray, new(maximumDistance: .7f), out _));
        Assert.IsTrue(ModelGeometry3D.TryPick(front, ray, new(evaluateMaterial: false, maximumDistance: .5f), out _), "MaximumDistance includes the boundary; equal-distance ties still retain the first surface.");
    }

    [TestMethod]
    public void BvhMatchesKnownGridHitAndSurvivesPoseAndGeometryReplacement()
    {
        const int count = 10000;
        var v = new float[count * 36];
        var ix = new uint[count * 3];
        for (var t = 0; t < count; t++)
            for (var j = 0; j < 3; j++)
            {
                Array.Copy(Vertices, j * 12, v, (t * 3 + j) * 12, 12);
                v[(t * 3 + j) * 12] += t * 3;
                ix[t * 3 + j] = (uint)(t * 3 + j);
            }

        var mesh = new Mesh3DContent(v, ix);
        var ray = new Ray3D(new(6000, 0, 0), Vector3.UnitZ);
        Assert.IsTrue(ModelGeometry3D.TryPick(mesh, ray, out var hit));
        Assert.AreEqual(2000, hit!.TriangleIndex);
        var posed = mesh.WithWorld(Matrix4x4.CreateScale(1, 1, 2) * Matrix4x4.CreateTranslation(0, 0, 1));
        Assert.IsTrue(ModelGeometry3D.TryPick(posed, ray, out hit));
        Assert.AreEqual(2f, hit!.Distance, 1e-5f);
        for (var i = 0; i < v.Length; i += 12)
            v[i] += 1;
        var updated = mesh.WithGeometry(v, ix);
        Assert.IsFalse(ModelGeometry3D.TryPick(updated, ray, out _));
    }
}
