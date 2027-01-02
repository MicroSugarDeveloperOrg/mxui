using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;
/// <summary>CPU picking policy for the basic mesh shader. Alpha uses top-left,
/// bilinear clamp-to-edge sampling of source RGBA8, multiplied by vertex and tint
/// alpha. No mipmap, custom shader or order-independent visibility simulation.</summary>
public sealed class MeshPickOptions
{
    public bool EvaluateMaterial { get; }
    public float MinimumBlendAlpha { get; }
    public Matrix4x4? ViewProjection { get; }
    public float MaximumDistance { get; }

    public MeshPickOptions(bool evaluateMaterial = true, float minimumBlendAlpha = .01f, Matrix4x4? viewProjection = null, float maximumDistance = float.PositiveInfinity)
    {
        if (float.IsNaN(minimumBlendAlpha) || minimumBlendAlpha < 0 || minimumBlendAlpha > 1 || float.IsNaN(maximumDistance) || maximumDistance <= 0)
            throw new ArgumentOutOfRangeException(nameof(minimumBlendAlpha));
        if (viewProjection is { } matrix)
            GpuTriangleBatch.ValidateViewProjection(matrix);
        EvaluateMaterial = evaluateMaterial;
        MinimumBlendAlpha = minimumBlendAlpha;
        ViewProjection = viewProjection;
        MaximumDistance = maximumDistance;
    }

    internal static MeshPickOptions Default { get; } = new();

    internal bool Visible(GpuTriangleBatch b, Vector3 barycentric, Vector2 uv, int ia, int ib, int ic, Vector3 position)
    {
        if (ViewProjection is { } projection)
        {
            var p = Vector4.Transform(Vector4Factory.Create(position, 1f), projection);
            if (p.W <= 0 || p.X < -p.W || p.X > p.W || p.Y < -p.W || p.Y > p.W || p.Z < 0 || p.Z > p.W)
                return false;
        }

        if (!EvaluateMaterial)
            return true;
        var vertices = b.Vertices.Span;
        var alpha = vertices[ia + 9] * barycentric.X + vertices[ib + 9] * barycentric.Y + vertices[ic + 9] * barycentric.Z;
        alpha *= b.Tint.W * SampleAlpha(b.Texture, uv);
        if (alpha < b.AlphaCutoff)
            return false;
        return b.AlphaMode != GpuMeshAlphaMode.Blend || Math.Max(0, Math.Min(1, alpha)) >= MinimumBlendAlpha;
    }

    private static float SampleAlpha(GpuTextureData? image, Vector2 uv)
    {
        if (image is null)
            return 1;
        var x = Math.Max(0, Math.Min(1, uv.X)) * image.Width - .5f;
        var y = Math.Max(0, Math.Min(1, uv.Y)) * image.Height - .5f;
        var ix = (int)Math.Floor(x);
        var iy = (int)Math.Floor(y);
        var fx = x - ix;
        var fy = y - iy;
        var x0 = Math.Max(0, Math.Min(image.Width - 1, ix));
        var x1 = Math.Max(0, Math.Min(image.Width - 1, ix + 1));
        var y0 = Math.Max(0, Math.Min(image.Height - 1, iy));
        var y1 = Math.Max(0, Math.Min(image.Height - 1, iy + 1));
        var p = image.Pixels.Span;
        var top = p[(y0 * image.Width + x0) * 4 + 3] * (1 - fx) + p[(y0 * image.Width + x1) * 4 + 3] * fx;
        var bottom = p[(y1 * image.Width + x0) * 4 + 3] * (1 - fx) + p[(y1 * image.Width + x1) * 4 + 3] * fx;
        return (top * (1 - fy) + bottom * fy) / 255f;
    }
}
