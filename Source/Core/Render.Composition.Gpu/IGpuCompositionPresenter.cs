using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

/// <summary>Owned by exactly one dedicated presentation thread. No toolkit/UI calls.
/// Driver presents cached textures, never calls a painter or the DrawingScene.</summary>
public interface IGpuCompositionPresenter : IDisposable
{
    void Initialize(RenderSurfaceInfo info);
    void Resize(RenderSurfaceInfo info);
    void Upload(int id, int width, int height, byte[] premultipliedBgra);
    void Remove(int id);
    void Present(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info);
}

/// <summary>Optional presenter guarantee: Present waits for its output's refresh. Drivers using
/// immediate swaps must leave this false; the worker supplies bounded compatibility pacing.</summary>
public interface IGpuCompositionFramePacing
{
    bool IsRefreshPaced { get; }
}

/// <summary>One complete sampled state. Bounds and offsets are logical DIPs; OffsetX/Y
/// add to Bounds.TopLeft once. Scale/rotation pivot at that same layer-local top-left.
/// Present consumes every member of the frame together, never one axis at a time.
/// This coordinate contract does not certify texture sampling/shared raster equivalence.</summary>
public struct GpuCompositionLayerFrame
{
    public int Id;
    public int ParentId;
    public Rect? Clip;
    public Rect Bounds;
    public double Opacity, OffsetX, OffsetY, ScaleX, ScaleY, RotationAngle;
    /// <summary>3D projection (degrees, X then Y; perspective w = 1 − z / depth) about the layer-local center.</summary>
    public double RotationAngleX, RotationAngleY, PerspectiveDepth, CenterX, CenterY;
    public readonly bool IsProjected => RotationAngleX != 0 || RotationAngleY != 0;
    /// <summary>Layer-local DIPs to surface DIPs: T(Bounds.TopLeft + Offset) · projection · rotation · scale.</summary>
    public readonly DrawingProjectiveTransform LayerTransform
        => DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(Bounds.X + OffsetX, Bounds.Y + OffsetY))
            .Concat(IndependentCompositionProjection.Compute(RotationAngleX, RotationAngleY, PerspectiveDepth, new Point(CenterX, CenterY)))
            .Concat(DrawingTransform.Rotation(RotationAngle).Concat(DrawingTransform.Scaling(ScaleX, ScaleY)));
    /// <summary>The GLES2 mat3 (column-major) mapping the unit quad of <paramref name="rect"/> under <paramref name="world"/> to
    /// clip space; its third component is the homogeneous w, so the GPU divides and interpolates perspective-correctly.</summary>
    public static void ClipMatrix(DrawingProjectiveTransform world, Rect rect, Size logical, Span<float> matrix)
    {
        var ndc = DrawingTransform.Translation(-1, 1).Concat(DrawingTransform.Scaling(2 / logical.Width, -2 / logical.Height));
        var m = DrawingProjectiveTransform.FromAffine(ndc).Concat(world)
            .Concat(DrawingTransform.Translation(rect.X, rect.Y).Concat(DrawingTransform.Scaling(rect.Width, rect.Height)));
        // Row-vector M maps (x, y, 1) to (x·M11 + y·M21 + M31, …); GLES column-major columns are (M11, M12, M13) etc.
        matrix[0] = (float)m.M11; matrix[1] = (float)m.M12; matrix[2] = (float)m.M13;
        matrix[3] = (float)m.M21; matrix[4] = (float)m.M22; matrix[5] = (float)m.M23;
        matrix[6] = (float)m.M31; matrix[7] = (float)m.M32; matrix[8] = (float)m.M33;
    }
}

internal interface IGpuCompositionPresentationStatus
{
    bool LastFramePresented { get; }
}

/// <summary>Actual hierarchical texture consumer, including nested clip and isolated group
/// opacity. The worker never substitutes multiplication of leaf alpha for group isolation.</summary>
public interface IGpuCompositionTreePresenter
{
    void PresentTree(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info);
}
