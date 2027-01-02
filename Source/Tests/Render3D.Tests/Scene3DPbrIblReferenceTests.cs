using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace Render3D.Tests;

[TestClass]
public sealed class Scene3DPbrIblReferenceTests
{
    private static readonly Vector3 DefaultSky = new(0.85f, 0.90f, 0.98f);
    private static readonly Vector3 DefaultGround = new(0.25f, 0.24f, 0.22f);
    private static readonly Vector3 BrushedAluminum = new(0.84f, 0.86f, 0.89f);
    private static readonly Vector3 Stainless304 = new(0.76f, 0.78f, 0.80f);

    private static bool IsFinite(Vector3 v) =>
        !float.IsNaN(v.X) && !float.IsInfinity(v.X) &&
        !float.IsNaN(v.Y) && !float.IsInfinity(v.Y) &&
        !float.IsNaN(v.Z) && !float.IsInfinity(v.Z);

    [TestMethod]
    public void ZeroAmbientIntensityProducesExactZeroEnvironmentContribution()
    {
        Assert.AreEqual(0f, Scene3DPbrReference.EvalEnvironmentScale(0f), 1e-7f);
        Assert.AreEqual(0f, Scene3DPbrReference.EvalEnvironmentScale(-1f), 1e-7f);

        var rgb = Scene3DPbrReference.EvaluateFragment(
            worldPosition: Vector3.Zero,
            worldNormal: Vector3.Normalize(new Vector3(0.3f, 0.5f, 0.8f)),
            cameraPosition: new Vector3(0f, 0f, 4f),
            albedo: Stainless304,
            shadingModel: MaterialShadingModel.PbrMetallicRoughness,
            metallicFactor: 0.85f,
            roughnessFactor: 0.22f,
            ambientSky: DefaultSky,
            ambientGround: DefaultGround,
            ambientIntensity: 0f,
            lights: Array.Empty<GpuLightParameters>());

        Assert.AreEqual(Vector3.Zero, rgb);
    }

    [TestMethod]
    public void BasicLambertAndUnlitAreUnaffectedByProceduralIbl()
    {
        var lights = new[] { GpuLightParameters.Directional(new Vector3(0.45f, 0.75f, 0.55f), Vector3.One, 1.0f) };
        var n = Vector3.Normalize(new Vector3(0.25f, 0.4f, 0.88f));
        var albedo = new Vector3(0.35f, 0.62f, 0.88f);

        // BasicLambert should produce the exact same result regardless of metallic/roughness.
        var lambert0 = Scene3DPbrReference.EvaluateFragment(
            Vector3.Zero, n, new Vector3(0f, 0f, 4f), albedo, MaterialShadingModel.BasicLambert,
            metallicFactor: 0f, roughnessFactor: 0.8f, DefaultSky, DefaultGround, 0.35f, lights);
        var lambert1 = Scene3DPbrReference.EvaluateFragment(
            Vector3.Zero, n, new Vector3(0f, 0f, 4f), albedo, MaterialShadingModel.BasicLambert,
            metallicFactor: 1f, roughnessFactor: 0.04f, DefaultSky, DefaultGround, 0.35f, lights);
        Assert.AreEqual(lambert0, lambert1);

        // Unlit ignores lighting and ambient completely.
        var unlit = Scene3DPbrReference.EvaluateFragment(
            Vector3.Zero, n, new Vector3(0f, 0f, 4f), albedo, MaterialShadingModel.Unlit,
            metallicFactor: 0.9f, roughnessFactor: 0.1f, DefaultSky, DefaultGround, 4.0f, lights,
            emissive: new Vector3(0.1f, 0f, 0f));
        Assert.AreEqual(albedo.X + 0.1f, unlit.X, 1e-6f);
        Assert.AreEqual(albedo.Y, unlit.Y, 1e-6f);
        Assert.AreEqual(albedo.Z, unlit.Z, 1e-6f);
    }

    [TestMethod]
    public void MetalsLiftFromDarkCharcoalToBrightSilverAtDefaultAmbient()
    {
        var lights = new[] { GpuLightParameters.Directional(new Vector3(0.45f, 0.75f, 0.55f), Vector3.One, 1.0f) };
        var cam = new Vector3(0f, 0f, 4f);
        float sumAlum = 0f, sumSteel = 0f;
        int count = 0;

        for (int iy = -12; iy <= 12; iy++)
        {
            for (int ix = -12; ix <= 12; ix++)
            {
                float nx = ix / 13f, ny = iy / 13f;
                if (nx * nx + ny * ny >= 0.95f) continue;
                float nz = MathF.Sqrt(1f - nx * nx - ny * ny);
                var n = new Vector3(nx, ny, nz);
                var a = Scene3DPbrReference.EvaluateFragment(n, n, cam, BrushedAluminum, MaterialShadingModel.PbrMetallicRoughness, 0.78f, 0.28f, DefaultSky, DefaultGround, 0.35f, lights);
                var s = Scene3DPbrReference.EvaluateFragment(n, n, cam, Stainless304, MaterialShadingModel.PbrMetallicRoughness, 0.85f, 0.22f, DefaultSky, DefaultGround, 0.35f, lights);
                sumAlum += (a.X + a.Y + a.Z) / 3f * 255f;
                sumSteel += (s.X + s.Y + s.Z) / 3f * 255f;
                count++;
            }
        }

        float avgAlum = sumAlum / count;
        float avgSteel = sumSteel / count;
        // Pre-fix average was ~47-53/255; with procedural IBL it lifts into realistic silver (~90-130/255) without clipping.
        Assert.IsTrue(avgAlum is >= 85f and <= 150f, $"Expected aluminum average in [85,150]/255, got {avgAlum:F2}");
        Assert.IsTrue(avgSteel is >= 85f and <= 150f, $"Expected steel average in [85,150]/255, got {avgSteel:F2}");
    }

    [TestMethod]
    public void ExtremeAmbientAndRoughnessBoundariesHaveNoNaNAndNoWhiteout()
    {
        var cam = new Vector3(0f, 0f, 4f);
        var ambientColors = new[]
        {
            (Vector3.Zero, Vector3.Zero, "black"),
            (DefaultSky, DefaultGround, "default"),
            (Vector3.One, Vector3.One, "white")
        };
        var intensities = new[] { 0f, 0.35f, 1.0f, 4.0f };
        var roughnesses = new[] { 0.04f, 0.25f, 1.0f };
        var metallics = new[] { 0f, 0.5f, 0.85f, 1.0f };

        foreach (var (sky, ground, label) in ambientColors)
        {
            foreach (var intensity in intensities)
            {
                foreach (var rough in roughnesses)
                {
                    foreach (var metal in metallics)
                    {
                        int clipped = 0, total = 0;
                        float minLum = 255f, maxLum = 0f;
                        for (int iy = -10; iy <= 10; iy++)
                        {
                            for (int ix = -10; ix <= 10; ix++)
                            {
                                float nx = ix / 11f, ny = iy / 11f;
                                if (nx * nx + ny * ny >= 0.95f) continue;
                                float nz = MathF.Sqrt(1f - nx * nx - ny * ny);
                                var n = new Vector3(nx, ny, nz);
                                var rgb = Scene3DPbrReference.EvaluateFragment(
                                    n, n, cam, Stainless304, MaterialShadingModel.PbrMetallicRoughness,
                                    metal, rough, sky, ground, intensity);

                                Assert.IsTrue(IsFinite(rgb), $"Non-finite output for {label} I={intensity} r={rough} m={metal}");
                                Assert.IsTrue(rgb.X is >= 0f and <= 1f && rgb.Y is >= 0f and <= 1f && rgb.Z is >= 0f and <= 1f);
                                if (sky == Vector3.Zero && ground == Vector3.Zero)
                                    Assert.AreEqual(Vector3.Zero, rgb, $"Black ambient must produce zero for I={intensity} r={rough}");
                                if (rgb.X >= 0.999f && rgb.Y >= 0.999f && rgb.Z >= 0.999f)
                                    clipped++;
                                float lum = (rgb.X + rgb.Y + rgb.Z) / 3f * 255f;
                                if (lum < minLum) minLum = lum;
                                if (lum > maxLum) maxLum = lum;
                                total++;
                            }
                        }

                        // Even at maximum intensity 4.0 and roughness 0.04/1.0, must not blow out into solid white.
                        Assert.IsTrue(clipped == 0, $"Blown-out white pixels ({clipped}/{total}) for {label} I={intensity} r={rough} m={metal}");
                        if (label == "default" && intensity >= 0.35f && metal >= 0.85f)
                            Assert.IsTrue(maxLum - minLum > 30f, $"Insufficient contrast ({minLum:F1}..{maxLum:F1}) for {label} I={intensity} r={rough} m={metal}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ReflectionMovesWithCameraRotationAndIsInvariantUnderCameraRelativeLargeCoordinates()
    {
        var n = Vector3.Normalize(new Vector3(0.2f, 0.3f, 0.93f));
        var relPos = n;
        var relCamA = new Vector3(0f, 0f, 4f);
        var relCamB = new Vector3(2.8f, 0.6f, 2.8f); // rotated camera orbit

        var originColor = Scene3DPbrReference.EvaluateFragment(
            relPos, n, relCamA, Stainless304, MaterialShadingModel.PbrMetallicRoughness, 0.85f, 0.22f, DefaultSky, DefaultGround, 0.35f);
        var rotatedColor = Scene3DPbrReference.EvaluateFragment(
            relPos, n, relCamB, Stainless304, MaterialShadingModel.PbrMetallicRoughness, 0.85f, 0.22f, DefaultSky, DefaultGround, 0.35f);

        // Rotating camera changes V and R -> specular reflection moves cleanly.
        Assert.IsTrue(Vector3.Distance(originColor, rotatedColor) > 0.05f, "Camera rotation must move metallic reflection.");

        // Large-coordinate scene uses double-precision camera-relative coordinates (camera at origin, node at P - Cam).
        var offset = new Vector3d(1_000_000.0, 500_000.0, -800_000.0);
        var worldCam = offset + new Vector3d(relCamA.X, relCamA.Y, relCamA.Z);
        var worldPt = offset + new Vector3d(relPos.X, relPos.Y, relPos.Z);
        var camRelPos = (worldPt - worldCam).ToVector3();
        var largeCoordColor = Scene3DPbrReference.EvaluateFragment(
            camRelPos, n, Vector3.Zero, Stainless304, MaterialShadingModel.PbrMetallicRoughness, 0.85f, 0.22f, DefaultSky, DefaultGround, 0.35f);

        Assert.AreEqual(originColor.X, largeCoordColor.X, 1e-5f);
        Assert.AreEqual(originColor.Y, largeCoordColor.Y, 1e-5f);
        Assert.AreEqual(originColor.Z, largeCoordColor.Z, 1e-5f);
    }

    [TestMethod]
    public void AllFiveGpuBackendShaderSourcesContainMatchingProceduralIblFormula()
    {
        var repoRoot = FindRepoRoot();
        var shaderFiles = new[]
        {
            "Source/Shared/ProjectAppleMetalRenderShared/MetalScene3DShaders.cs",
            "Source/Shared/ProjectOpenGlRenderShared/GlScene3DShaders.cs",
            "Source/Bridges/Mxui.Wasm.Render/wwwroot/triangle-gpu.js",
            "Source/Shaders/Scene3D/Scene3D.Phase7.hlsl",
            "Source/Shaders/Scene3D/Scene3D.hlsl",
            "Source/Shaders/Scene3D/scene_mesh.frag"
        };

        var requiredTokens = new[]
        {
            "0.6797", "0.2199", "0.6997",
            "-0.7621", "-0.1805", "0.6217",
            "-9.28",
            "3.40", "0.62"
        };

        foreach (var relPath in shaderFiles)
        {
            var fullPath = Path.Combine(repoRoot, relPath);
            Assert.IsTrue(File.Exists(fullPath), $"Missing shader source: {relPath}");
            var text = File.ReadAllText(fullPath);
            Assert.IsTrue(
                text.Contains("evalProceduralStudioEnv", StringComparison.OrdinalIgnoreCase),
                $"Shader {relPath} missing procedural studio env function.");
            Assert.IsTrue(
                text.Contains("envBrdfApprox", StringComparison.OrdinalIgnoreCase),
                $"Shader {relPath} missing split-sum BRDF approximation function.");
            foreach (var token in requiredTokens)
            {
                Assert.IsTrue(
                    text.Contains(token, StringComparison.Ordinal),
                    $"Shader {relPath} missing C461 constant token '{token}'.");
            }
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Source", "Shaders", "Scene3D")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing Source/Shaders/Scene3D.");
    }
}
