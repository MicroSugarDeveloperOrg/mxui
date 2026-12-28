using System.Numerics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.Rendering;
/// <summary>Version 1 browser packet for indexed basic meshes. Material pixels are source uploads;
/// there is no full-frame upload or GPU readback.</summary>
public static class GpuTrianglePacket
{
    public static string Serialize(IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection)
    {
        batches = GpuTriangleBatch.OrderForRendering(batches, viewProjection);
        var s = new StringBuilder("[");
        for (var n = 0; n < batches.Count; n++)
        {
            if (n != 0)
                s.Append(',');
            var b = batches[n];
            var u = b.Uniforms(viewProjection);
            s.Append("{\"g\":\"").Append(b.GeometryId.ToString(CultureInfo.InvariantCulture))
                .Append("\",\"x\":\"").Append((b.Texture?.ResourceId ?? 0).ToString(CultureInfo.InvariantCulture)).Append("\",\"v\":[");
            Append(s, b.Vertices.Span);
            s.Append("],\"i\":[");
            for (var i = 0; i < b.Indices.Length; i++)
            {
                if (i != 0)
                    s.Append(',');
                s.Append(b.Indices.Span[i].ToString(CultureInfo.InvariantCulture));
            }

            s.Append("],\"u\":[");
            Append(s, MemoryMarshal.Cast<GpuTriangleUniforms, float>(new GpuTriangleUniforms[] { u }.AsSpan()));
            s.Append("],\"w\":").Append((b.Texture?.Width ?? 1).ToString(CultureInfo.InvariantCulture)).Append(",\"h\":").Append((b.Texture?.Height ?? 1).ToString(CultureInfo.InvariantCulture)).Append(",\"t\":");
            if (b.Texture is null)
                s.Append("null");
            else
                s.Append('"').Append(Convert.ToBase64String(b.Texture.Pixels.ToArray())).Append('"');
            s.Append('}');
        }

        return s.Append(']').ToString();
    }

    private static void Append(StringBuilder s, ReadOnlySpan<float> values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (i != 0)
                s.Append(',');
            if (float.IsNaN(values[i]) || float.IsInfinity(values[i]))
                throw new ArgumentOutOfRangeException(nameof(values));
            s.Append(values[i].ToString("R", CultureInfo.InvariantCulture));
        }
    }
}
