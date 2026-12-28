using System.Numerics;
using MicroSugar.Mxui.Graphics.Tests;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Native3D.Tests;

/// <summary>Phase 7.3 parity for the native Direct3D 11 Scene3D path: directional shadow map and normal mapping
/// must change real GPU pixels the same way the OpenGL / Metal / Vulkan / WebGL2 backends do.</summary>
[TestClass]
public sealed class Direct3DScene3DPhase7Tests
{
    private const int Size = 128;

    [TestMethod]
    public void DirectionalShadowDarkensTheFloorBehindTheCasterAndNeverBrightens()
    {
        var lit = Render(BuildShadowScene(castsShadows: false));
        var shadowed = Render(BuildShadowScene(castsShadows: true));

        var darker = 0;
        var brighter = 0;
        for (var i = 0; i < Size * Size; i++)
        {
            var delta = Luma(shadowed, i) - Luma(lit, i);
            if (delta < -30) darker++;
            if (delta > 3) brighter++;
        }

        Assert.IsTrue(darker > 150, $"The caster must shade a visible patch of the floor (darker pixels: {darker}).");
        Assert.AreEqual(0, brighter, "A shadow term may only attenuate direct light.");
    }

    [TestMethod]
    public void SectionPlanesAlsoRemoveTheCutGeometryFromTheShadowMap()
    {
        var shadowed = Render(BuildShadowScene(castsShadows: true));
        // Cut everything above y = 0.3 (the caster sits on 0.5..1.5): the floor must be fully lit again.
        var cut = Render(BuildShadowScene(castsShadows: true, sectionAboveFloor: true));
        var lit = Render(BuildShadowScene(castsShadows: false, sectionAboveFloor: true));

        Assert.IsTrue(Enumerable.Range(0, Size * Size).Count(i => Luma(shadowed, i) < Luma(cut, i) - 30) > 150,
            "Cutting the caster away must remove its shadow.");
        Assert.AreEqual(0, Enumerable.Range(0, Size * Size).Count(i => Math.Abs(Luma(cut, i) - Luma(lit, i)) > 3),
            "With the caster cut away the shadowed render must match the unshadowed one.");
    }

    [TestMethod]
    public void NormalMapTiltsShadingAndAFlatMapKeepsTheGeometricNormal()
    {
        var none = Render(BuildNormalScene(normalTexture: null));
        var flat = Render(BuildNormalScene(Solid(128, 128, 255)));
        var tilted = Render(BuildNormalScene(Solid(255, 128, 128)));

        var center = Size / 2 * Size + Size / 2;
        // The sample cube's +Z face carries a blue vertex colour, so a fully lit face reads about 150 in luma.
        Assert.IsTrue(Luma(none, center) > 120, $"Head-on light must fully light the face (luma {Luma(none, center)}).");
        Assert.AreEqual(Luma(none, center), Luma(flat, center), 3, "A flat (0,0,1) normal map must not change shading.");
        Assert.IsTrue(Luma(tilted, center) < Luma(none, center) - 80,
            $"A normal tilted 90° away from the light must drop to ambient (flat {Luma(flat, center)}, tilted {Luma(tilted, center)}).");
    }

    private static GpuScene3DSubmission BuildShadowScene(bool castsShadows, bool sectionAboveFloor = false)
    {
        var graph = new Scene3DGraph();
        // Light above and behind the caster so its shadow falls on the floor between the caster and the camera.
        graph.AddLight(Light3D.CreateDirectional(new Vector3(0f, 1f, -0.8f), Vector3.One, 1.4f, castsShadows));
        var material = new Material3D(MaterialShadingModel.BasicLambert, new Vector4(0.85f, 0.85f, 0.85f, 1f));

        var floor = graph.CreateNode("Floor");
        floor.Mesh = Mesh3DContent.CreateCube(Matrix4x4.CreateScale(6f, 0.1f, 6f));
        floor.Material = material;

        var caster = graph.CreateNode("Caster");
        caster.Position = new Vector3d(0, 1.0, 0);
        caster.Mesh = Mesh3DContent.CreateCube();
        caster.Material = material;

        if (sectionAboveFloor)
            graph.AddClipPlane(ClipPlane3D.FromPointAndNormal(new Vector3d(0, 0.3, 0), new Vector3d(0, -1, 0)));

        var camera = new Camera3D(new Vector3(0, 5, 6), new Vector3(0, 0, 1), Vector3.UnitY);
        return Scene3DSubmissionBuilder.Build(Scene3DFrameCompiler.Compile(graph, camera, 1f));
    }

    private static GpuScene3DSubmission BuildNormalScene(GpuTextureData? normalTexture)
    {
        var graph = new Scene3DGraph();
        graph.AddLight(Light3D.CreateDirectional(new Vector3(0f, 0f, 1f), Vector3.One, 3f));
        var node = graph.CreateNode("Panel");
        node.Mesh = Mesh3DContent.CreateCube(Matrix4x4.CreateScale(2f, 2f, 0.2f));
        node.Material = new Material3D(MaterialShadingModel.BasicLambert, new Vector4(0.9f, 0.9f, 0.9f, 1f),
            normalTexture: normalTexture, normalScale: 1f);
        var camera = new Camera3D(new Vector3(0, 0, 4), Vector3.Zero, Vector3.UnitY);
        return Scene3DSubmissionBuilder.Build(Scene3DFrameCompiler.Compile(graph, camera, 1f));
    }

    private static GpuTextureData Solid(byte r, byte g, byte b)
    {
        var pixels = new byte[8 * 8 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = 255;
        }
        return new GpuTextureData(8, 8, pixels);
    }

    private static byte[] Render(GpuScene3DSubmission submission)
    {
        using var device = new Direct3D11Device();
        using var pipeline = new Direct3D11Cube(device);
        using var lease = device.CreateGpuSurface(Size, Size);
        Assert.IsTrue(lease.TryBeginWrite(out var writing));
        using (writing)
        {
            using var target = pipeline.CreateTarget(writing!);
            pipeline.DrawScene(target, Size, Size, false, submission);
            writing!.Publish();
        }
        return GpuPixelProbe.Read(device, lease);
    }

    // BGRA8 readback; Rec. 601 luma is enough to compare lighting.
    private static int Luma(byte[] bgra, int pixel) =>
        (int)(0.114 * bgra[pixel * 4] + 0.587 * bgra[pixel * 4 + 1] + 0.299 * bgra[pixel * 4 + 2]);
}
