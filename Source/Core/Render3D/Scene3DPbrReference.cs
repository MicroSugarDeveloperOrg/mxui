using System;
using System.Collections.Generic;
using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>
/// Single-source C# reference evaluator for Scene3D PBR shading and procedural studio environment
/// reflection (C461). Every GPU shader backend (Metal, OpenGL/ES, WebGL2, D3D11, Vulkan) mirrors
/// these equations line for line so cross-backend metal calibration stays within &lt;= 2/255.
/// </summary>
internal static class Scene3DPbrReference
{
    private const float Pi = 3.14159265f;
    private static readonly Vector3 KeyPanelDirection = new(0.6797f, 0.2199f, 0.6997f);
    private static readonly Vector3 FillPanelDirection = new(-0.7621f, -0.1805f, 0.6217f);

    internal static float EvalEnvironmentScale(float ambientIntensity)
    {
        var intensity = Math.Max(ambientIntensity, 0f);
        return (intensity * 3.40f) / (1.0f + intensity * 0.62f);
    }

    internal static Vector3 EvalProceduralStudioEnv(
        Vector3 reflectionDir,
        float roughness,
        Vector3 ambientSky,
        Vector3 ambientGround)
    {
        var blur = roughness * roughness;
        var ry = reflectionDir.Y;
        var domeT = Clamp01(ry * 0.5f + 0.5f);
        var wrapSky = Mix(Smoothstep(0.08f, 0.72f, domeT), domeT, 0.35f + 0.45f * blur);
        var floorColor = Vector3.Lerp(ambientGround, ambientSky, 0.22f);
        var baseEnv = Vector3.Lerp(floorColor, ambientSky, wrapSky);

        var zenithExp = Mix(7.0f, 1.4f, blur);
        var overhead = Pow(Clamp01(ry), zenithExp) * Mix(0.85f, 0.25f, blur);

        var panelExp = Mix(6.0f, 1.6f, blur);
        var keyPanel = Pow(Clamp01(Vector3.Dot(reflectionDir, KeyPanelDirection)), panelExp) * Mix(0.85f, 0.32f, blur);
        var fillPanel = Pow(Clamp01(Vector3.Dot(reflectionDir, FillPanelDirection)), panelExp) * Mix(0.55f, 0.24f, blur);

        var bandDelta = ry + 0.12f;
        var band = Exp(-(bandDelta * bandDelta) * Mix(7.0f, 1.8f, blur)) * Mix(0.38f, 0.16f, blur);
        var fillColor = Vector3.Lerp(ambientGround, ambientSky, 0.75f);
        return baseEnv * (1.0f + band) + ambientSky * (overhead + keyPanel) + fillColor * fillPanel;
    }

    internal static Vector3 EnvBrdfApprox(Vector3 f0, float roughness, float nDotV)
    {
        var rX = roughness * -1.0f + 1.0f;
        var rY = roughness * -0.0275f + 0.0425f;
        var rZ = roughness * -0.572f + 1.040f;
        var rW = roughness * 0.022f - 0.040f;
        var a004 = Math.Min(rX * rX, Pow(2.0f, -9.28f * nDotV)) * rX + rY;
        var abX = -1.04f * a004 + rZ;
        var abY = 1.04f * a004 + rW;
        return f0 * abX + new Vector3(abY);
    }

    internal static Vector3 EvaluateFragment(
        Vector3 worldPosition,
        Vector3 worldNormal,
        Vector3 cameraPosition,
        Vector3 albedo,
        MaterialShadingModel shadingModel,
        float metallicFactor,
        float roughnessFactor,
        Vector3 ambientSky,
        Vector3 ambientGround,
        float ambientIntensity,
        IReadOnlyList<GpuLightParameters>? lights = null,
        Vector3 emissive = default)
    {
        if (shadingModel == MaterialShadingModel.Unlit)
        {
            return Clamp01(albedo + emissive);
        }

        var n = worldNormal.Length() > 1e-6f ? Vector3.Normalize(worldNormal) : Vector3.UnitY;
        var vRaw = cameraPosition - worldPosition + new Vector3(0.0f, 0.0f, 1e-6f);
        var v = Vector3.Normalize(vRaw);
        if (Vector3.Dot(n, v) < 0.0f)
            n = -n;

        var metallic = Clamp01(metallicFactor);
        var roughness = Clamp(roughnessFactor, 0.04f, 1.0f);
        var f0 = Vector3.Lerp(new Vector3(0.04f), albedo, metallic);
        var nDotV = Math.Max(Vector3.Dot(n, v), 1e-4f);

        var hemi = n.Y * 0.5f + 0.5f;
        var diffuseEnv = Vector3.Lerp(ambientGround, ambientSky, hemi) * ambientIntensity;
        Vector3 total;
        if (shadingModel == MaterialShadingModel.PbrMetallicRoughness)
        {
            var maxF = new Vector3(
                Math.Max(1.0f - roughness, f0.X),
                Math.Max(1.0f - roughness, f0.Y),
                Math.Max(1.0f - roughness, f0.Z));
            var fEnv = f0 + (maxF - f0) * Pow(Clamp01(1.0f - nDotV), 5.0f);
            var kDEnv = (Vector3.One - fEnv) * (1.0f - metallic);
            var r = Vector3.Reflect(-v, n);
            var studioEnv = EvalProceduralStudioEnv(r, roughness, ambientSky, ambientGround);
            var specBrdf = EnvBrdfApprox(f0, roughness, nDotV);
            var specEnv = studioEnv * specBrdf * EvalEnvironmentScale(ambientIntensity);
            total = kDEnv * albedo * diffuseEnv + specEnv;
        }
        else
        {
            total = albedo * diffuseEnv;
        }

        if (lights is not null)
        {
            var count = Math.Min(lights.Count, GpuScene3DSubmission.MaxLights);
            for (var i = 0; i < count; i++)
            {
                var light = lights[i];
                if (light.ConeAndFlags.Z < 0.5f) continue;
                Vector3 l;
                var atten = 1.0f;
                if (light.PositionOrDirection.W < 0.5f)
                {
                    l = Vector3.Normalize(new Vector3(light.PositionOrDirection.X, light.PositionOrDirection.Y, light.PositionOrDirection.Z));
                }
                else
                {
                    var toLight = new Vector3(light.PositionOrDirection.X, light.PositionOrDirection.Y, light.PositionOrDirection.Z) - worldPosition;
                    var dist = toLight.Length();
                    l = toLight / Math.Max(dist, 1e-5f);
                    var range = light.SpotDirectionRange.W;
                    if (range > 0.0f)
                    {
                        var ratio = Clamp01(1.0f - dist / range);
                        atten = ratio * ratio;
                    }
                    if (light.PositionOrDirection.W > 1.5f)
                    {
                        var spotDir = Vector3.Normalize(new Vector3(light.SpotDirectionRange.X, light.SpotDirectionRange.Y, light.SpotDirectionRange.Z));
                        var theta = Vector3.Dot(-l, spotDir);
                        var eps = Math.Max(light.ConeAndFlags.X - light.ConeAndFlags.Y, 1e-4f);
                        atten *= Clamp01((theta - light.ConeAndFlags.Y) / eps);
                    }
                }

                var nDotL = Math.Max(Vector3.Dot(n, l), 0.0f);
                if (nDotL <= 0.0f) continue;
                var radiance = new Vector3(light.ColorIntensity.X, light.ColorIntensity.Y, light.ColorIntensity.Z) * light.ColorIntensity.W * atten;

                if (shadingModel == MaterialShadingModel.PbrMetallicRoughness)
                {
                    var h = Vector3.Normalize(v + l);
                    var nDotH = Math.Max(Vector3.Dot(n, h), 0.0f);
                    var hDotV = Math.Max(Vector3.Dot(h, v), 0.0f);
                    var d = DistGgx(nDotH, roughness);
                    var g = GeomSchlick(nDotV, roughness) * GeomSchlick(nDotL, roughness);
                    var f = f0 + (Vector3.One - f0) * Pow(Clamp01(1.0f - hDotV), 5.0f);
                    var spec = (d * g * f) / Math.Max(4.0f * nDotV * nDotL, 1e-4f);
                    var kD = (Vector3.One - f) * (1.0f - metallic);
                    total += (kD * albedo / Pi + spec) * radiance * nDotL;
                }
                else
                {
                    total += albedo * radiance * nDotL;
                }
            }
        }

        var rgb = total + emissive;
        rgb = new Vector3(
            rgb.X / (rgb.X + 1.0f) * 1.15f,
            rgb.Y / (rgb.Y + 1.0f) * 1.15f,
            rgb.Z / (rgb.Z + 1.0f) * 1.15f);
        return Clamp01(rgb);
    }

    private static float DistGgx(float nDotH, float rough)
    {
        var a = rough * rough;
        var a2 = a * a;
        var d = nDotH * nDotH * (a2 - 1.0f) + 1.0f;
        return a2 / Math.Max(Pi * d * d, 1e-5f);
    }

    private static float GeomSchlick(float nDotX, float rough)
    {
        var r = rough + 1.0f;
        var k = (r * r) * 0.125f;
        return nDotX / Math.Max(nDotX * (1.0f - k) + k, 1e-5f);
    }

    private static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
    private static float Clamp01(float value) => Clamp(value, 0.0f, 1.0f);
    private static Vector3 Clamp01(Vector3 v) => new(Clamp01(v.X), Clamp01(v.Y), Clamp01(v.Z));
    private static float Mix(float a, float b, float t) => a + (b - a) * t;
    private static float Smoothstep(float edge0, float edge1, float x)
    {
        var t = Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3.0f - 2.0f * t);
    }
    private static float Pow(float x, float y) => (float)Math.Pow(x, y);
    private static float Exp(float x) => (float)Math.Exp(x);
}
