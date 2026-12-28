using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class Mesh3DTests
{
    [TestMethod]
    public void ImmutableMeshCopiesInputsAndHasIdenticalShaderAbi()
    {
        var cube = Mesh3DContent.CreateCube();
        var v = cube.Batch.Vertices.ToArray();
        var i = cube.Batch.Indices.ToArray();
        var pixels = new byte[]
        {
            255,
            0,
            0,
            255
        };
        var texture = new GpuTextureData(1, 1, pixels);
        var mesh = new Mesh3DContent(v, i, texture: texture);
        v[0] = 100;
        i[0] = 25;
        pixels[0] = 0;
        Assert.AreNotEqual(100f, mesh.Batch.Vertices.Span[0]);
        Assert.AreEqual(0u, mesh.Batch.Indices.Span[0]);
        Assert.AreEqual((byte)255, texture.Pixels.Span[0]);
        Assert.AreEqual(176, Marshal.SizeOf<GpuTriangleUniforms>());
        using var json = JsonDocument.Parse(GpuTrianglePacket.Serialize(Render3DContent.GetBatches(mesh), Matrix4x4.Identity));
        Assert.AreEqual(44, json.RootElement[0].GetProperty("u").GetArrayLength());
        using var untextured = JsonDocument.Parse(GpuTrianglePacket.Serialize(Render3DContent.GetBatches(cube), Matrix4x4.Identity));
        Assert.AreEqual(JsonValueKind.Null, untextured.RootElement[0].GetProperty("t").ValueKind);
        Assert.AreEqual(1, untextured.RootElement[0].GetProperty("w").GetInt32());
        Assert.AreEqual(1, untextured.RootElement[0].GetProperty("h").GetInt32());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Mesh3DContent(v, new uint[] { 0, 1, 10000 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Mesh3DContent.CreateCube(Matrix4x4.CreateScale(0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Mesh3DContent.CreateCube(color: new Vector4(1, 1, 1, .5f)));
    }

    [TestMethod]
    public void SceneCopiesInstancesAndRejectsUnboundedSubmission()
    {
        var mesh = Mesh3DContent.CreateCube();
        var items = new[]
        {
            mesh
        };
        var scene = new Scene3DContent(items);
        items[0] = Mesh3DContent.CreateCube(Matrix4x4.CreateTranslation(1, 0, 0));
        Assert.AreSame(mesh, scene.Meshes[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Scene3DContent(Enumerable.Repeat(mesh, 1025)));
        var texture = new GpuTextureData(4096, 4096, new byte[4096 * 4096 * 4]);
        Assert.ThrowsExactly<InvalidOperationException>(() => new Scene3DContent(new[] { Mesh3DContent.CreateCube(texture: texture) }));
    }
}
