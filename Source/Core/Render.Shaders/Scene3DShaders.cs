using System;
using System.IO;

namespace MicroSugar.Mxui.Rendering.Shaders;

/// <summary>Offline-compiled Direct3D 11 SM 5.0 DXBC bytecode and Vulkan SPIR-V 1.0 bytecode for the
/// industrial Scene3D shader package (D3D11 compiled via Windows SDK fxc.exe /WX /O3 from
/// Source/Shaders/Scene3D/Scene3D.hlsl; Vulkan compiled via glslc and verified via spirv-val
/// --target-env vulkan1.0 from Source/Shaders/Scene3D/*.{vert,frag}).
/// Supports Cook-Torrance PBR, Lambert, Unlit, up to 6 hardware clip planes, 4 lights,
/// hardware per-instance draws, clipped LineList/LineStrip/PointList primitives, and
/// Phase 7.3 Vulkan directional shadow maps + screen-space derivative normal mapping.</summary>
public static class Scene3DShaders
{
    public const int FrameConstantBytes = 480;
    public const int DrawConstantBytes = 176;
    public const int InstanceStride = 80;

    /// <summary>Phase 7.3 Vulkan mesh uniform buffer sizes (std140 SceneFrame + SceneDraw).</summary>
    public const int VulkanMeshFrameUniformBytes = 560;
    public const int VulkanMeshDrawUniformBytes = 192;
    /// <summary>Phase 5 Vulkan line/point uniform buffer sizes (std140 SceneFrame + SceneDraw).</summary>
    public const int VulkanLineFrameUniformBytes = 480;
    public const int VulkanLineDrawUniformBytes = 176;

    public static byte[] Direct3DMeshVertex => Bytes("Mxui.Scene3D.D3D11.", "MeshVS");
    public static byte[] Direct3DMeshInstancedVertex => Bytes("Mxui.Scene3D.D3D11.", "MeshInstancedVS");
    public static byte[] Direct3DMeshFragment => Bytes("Mxui.Scene3D.D3D11.", "MeshPS");
    public static byte[] Direct3DLinePointVertex => Bytes("Mxui.Scene3D.D3D11.", "LinePointVS");
    public static byte[] Direct3DLinePointFragment => Bytes("Mxui.Scene3D.D3D11.", "LinePointPS");

    /// <summary>Phase 7.3 Direct3D 11 constant buffer sizes (Scene3D.Phase7.hlsl: frame adds the light
    /// view-projection and shadow parameters, draw adds the normal-map parameters).</summary>
    public const int Direct3DPhase7FrameConstantBytes = 560;
    public const int Direct3DPhase7DrawConstantBytes = 192;

    /// <summary>Phase 7.3 Direct3D 11 bytecode compiled from Scene3D.Phase7.hlsl (fxc /WX /O3): the Phase 5 feature set
    /// plus the directional shadow map, a depth-only shadow pixel shader and screen-space derivative normal mapping.</summary>
    public static byte[] Direct3DPhase7MeshVertex => Bytes("Mxui.Scene3D.D3D11.Phase7.", "MeshVS");
    public static byte[] Direct3DPhase7MeshInstancedVertex => Bytes("Mxui.Scene3D.D3D11.Phase7.", "MeshInstancedVS");
    public static byte[] Direct3DPhase7MeshFragment => Bytes("Mxui.Scene3D.D3D11.Phase7.", "MeshPS");
    public static byte[] Direct3DPhase7ShadowFragment => Bytes("Mxui.Scene3D.D3D11.Phase7.", "ShadowPS");
    public static byte[] Direct3DPhase7LinePointVertex => Bytes("Mxui.Scene3D.D3D11.Phase7.", "LinePointVS");
    public static byte[] Direct3DPhase7LinePointFragment => Bytes("Mxui.Scene3D.D3D11.Phase7.", "LinePointPS");

    public static byte[] VulkanMeshVertex => Bytes("Mxui.Scene3D.Vulkan.", "MeshVert");
    public static byte[] VulkanMeshFragment => Bytes("Mxui.Scene3D.Vulkan.", "MeshFrag");
    public static byte[] VulkanLinePointVertex => Bytes("Mxui.Scene3D.Vulkan.", "LinePointVert");
    public static byte[] VulkanLinePointFragment => Bytes("Mxui.Scene3D.Vulkan.", "LinePointFrag");

    private static byte[] Bytes(string prefix, string name)
    {
        using var stream = Open(prefix, name);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static Stream Open(string prefix, string name) =>
        typeof(Scene3DShaders).Assembly.GetManifestResourceStream(prefix + name)
        ?? throw new InvalidOperationException("Missing Scene3D shader asset: " + prefix + name);
}
