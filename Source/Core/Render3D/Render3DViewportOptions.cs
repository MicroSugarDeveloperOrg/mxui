namespace MicroSugar.Mxui.Rendering.ThreeD;
/// <summary>Hard color+depth output budget. No unlimited output pool or automatic resolution growth.</summary>
public sealed class Render3DViewportOptions
{
    /// <summary>Use the host's maximum edge, or 2048 pixels if unknown.</summary>
    public const int DeviceLimit = 0;
    /// <summary>Allow one reusable color target for ordered synchronous rendering.
    /// Use two targets when safe reuse is unavailable.</summary>
    public const int AutoSlots = 0;

    /// <summary>Maximum physical edge in pixels (1–16384), or DeviceLimit.
    /// Host limits and byte budgets may reduce the actual size.</summary>
    public int MaximumPixelDimension { get; }
    /// <summary>AutoSlots or an exact count of 1, 2 or 3. One requires safe
    /// synchronous reuse. Unsupported explicit counts are rejected.</summary>
    public int OutputSlots { get; }
    /// <summary>Hard byte limit for the entire output pool, including stored depth.</summary>
    public long MaximumBytes { get; }
    /// <summary>Whether to clear the background to transparent.</summary>
    public bool TransparentBackground { get; }

    /// <summary>Defaults to the device edge, automatic slots, 64 MiB and transparency.</summary>
    public Render3DViewportOptions(int maximumPixelDimension = DeviceLimit,
        int outputSlots = AutoSlots, long maximumBytes = 64L * 1024 * 1024,
        bool transparentBackground = true)
    {
        if (maximumPixelDimension < 0 || maximumPixelDimension > 16384)
            throw new ArgumentOutOfRangeException(nameof(maximumPixelDimension));
        if (outputSlots < 0 || outputSlots > 3)
            throw new ArgumentOutOfRangeException(nameof(outputSlots));
        if (maximumBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        MaximumPixelDimension = maximumPixelDimension;
        OutputSlots = outputSlots;
        MaximumBytes = maximumBytes;
        TransparentBackground = transparentBackground;
    }

    /// <summary>Fit without host capabilities using a 2048-pixel automatic edge,
    /// two automatic slots and eight bytes per pixel. Preserve logical geometry,
    /// generation and aspect ratio. Never upscale. Return an empty target if
    /// even one pixel per slot cannot fit.</summary>
    public RenderSurfaceInfo Fit(RenderSurfaceInfo info) =>
        Resolve(info, null, out _, geometryOnly: true);

    internal RenderSurfaceInfo Resolve(RenderSurfaceInfo info, Render3DFrameDiagnostics? diagnostics,
        out int slots, IGpuTriangleSurfaceLimitsFeature? limits = null, int pixelBytes = 8,
        long? singleBudget = null, bool geometryOnly = false)
    {
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (diagnostics != null) diagnostics.OutputError = null;
        slots = OutputSlots == AutoSlots ? 2 : OutputSlots;
        RenderSurfaceInfo Empty(Exception error)
        {
            if (diagnostics != null) diagnostics.OutputError = error;
            return new(info.LogicalSize, 0, 0, info.ScaleX, info.ScaleY, info.Generation);
        }

        if (slots == 1 && !singleBudget.HasValue && !geometryOnly)
            return Empty(new NotSupportedException("One output slot requires synchronous ordered target reuse."));
        if (info.PixelWidth == 0 || info.PixelHeight == 0 || info.LogicalSize.Width == 0 || info.LogicalSize.Height == 0)
            return info;

        int edge = MaximumPixelDimension == DeviceLimit ? limits?.MaximumTrianglePixelDimension ?? 2048
            : Math.Min(MaximumPixelDimension, limits?.MaximumTrianglePixelDimension ?? int.MaxValue);
        if (edge <= 0) return Empty(new NotSupportedException("The host has no usable triangle target edge."));
        double scale = Math.Min(1d, (double)edge / Math.Max(info.PixelWidth, info.PixelHeight));
        int FitEdge(int value) => Math.Max(1, (int)Math.Floor(value * scale));
        if (OutputSlots == AutoSlots && !geometryOnly && singleBudget.HasValue &&
            (long)FitEdge(info.PixelWidth) * FitEdge(info.PixelHeight) <= Math.Min(MaximumBytes, singleBudget.Value) / pixelBytes)
            slots = 1;

        // The host reserves different resources for a single ordered target and a rotating pool.
        long available = Math.Min(MaximumBytes, slots == 1 ? singleBudget ?? MaximumBytes
            : limits?.MaximumTrianglePoolBytes ?? MaximumBytes);
        int minimum = pixelBytes * slots;
        if (available < minimum)
            return Empty(new InvalidOperationException($"3D output pool requires at least {minimum} bytes, available {available} bytes."));
        long pixels = available / minimum;
        if ((long)FitEdge(info.PixelWidth) * FitEdge(info.PixelHeight) > pixels)
            scale = Math.Sqrt((double)pixels / info.PixelWidth / info.PixelHeight);
        int width = FitEdge(info.PixelWidth), height = FitEdge(info.PixelHeight);
        // Clamping the short edge to one pixel must not exceed the pool budget.
        if ((long)width * height > pixels)
        {
            if (width >= height) width = (int)(pixels / height);
            else height = (int)(pixels / width);
        }
        return new(info.LogicalSize, width, height, width / Math.Max(1e-6, info.LogicalSize.Width),
            height / Math.Max(1e-6, info.LogicalSize.Height), info.Generation);
    }
}
