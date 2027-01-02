using System.Numerics;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Constructs a <see cref="Vector4"/> from four explicit scalar components instead of calling
/// <c>new Vector4(Vector3, float)</c>. Under Android Release (Mono AOT arm64), the
/// <c>Vector4(Vector3, float)</c> SIMD constructor can leave <see cref="Vector4.W"/> as 0 (C466),
/// causing transparent 3D meshes to render opaque and risking silent corruption of light,
/// camera, and picking uniforms.
/// </summary>
internal static class Vector4Factory
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector4 Create(Vector3 value, float w) => new(value.X, value.Y, value.Z, w);
}
