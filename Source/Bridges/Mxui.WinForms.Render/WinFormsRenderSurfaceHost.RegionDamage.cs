
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Opt-in for a WinForms GPU backend that can preserve every pixel outside a sparse paint.</summary>
internal interface IWinFormsRegionDamageGpuFeature
{
    bool CanRepairRegions(RenderSurfaceInfo info);
}

public sealed partial class WinFormsRenderSurfaceHost : IRenderSurfaceRegionDamageFeature, IRenderSurfaceSparseTraversalFeature
{
    private IReadOnlyList<Rect>? _requestedRegions;
    private bool SupportsRegionDamage => _gpuDrawing is null or IWinFormsRegionDamageGpuFeature;
    private bool CanRepairRegions => AlphaWindow is null &&
        (_gpuDrawing is null || _gpuDrawing is IWinFormsRegionDamageGpuFeature feature && feature.CanRepairRegions(Info));

    void IRenderSurfaceRegionDamageFeature.SetDamageRegions(IReadOnlyList<Rect>? regions)
    {
        CheckThread();
        _damage = null;
        _requestedRegions = regions;
    }

    private bool InvalidateRegions(IReadOnlyList<Rect> regions)
    {
        if (!CanRepairRegions || regions.Count == 0 || regions.Count > RenderDamageRegion.MaximumRectangles) return false;
        using var region = new Region();
        region.MakeEmpty();
        long area = 0;
        foreach (var logical in regions)
        {
            if (!double.IsFinite(logical.Left) || !double.IsFinite(logical.Top) ||
                !double.IsFinite(logical.Right) || !double.IsFinite(logical.Bottom)) return false;
            var aligned = RenderDamageRegion.AlignToDevicePixels(logical, Info);
            if (aligned.IsEmpty) continue;
            var rectangle = Rectangle.FromLTRB((int)Math.Round(aligned.Left * Info.ScaleX),
                (int)Math.Round(aligned.Top * Info.ScaleY), (int)Math.Round(aligned.Right * Info.ScaleX),
                (int)Math.Round(aligned.Bottom * Info.ScaleY));
            area += (long)rectangle.Width * rectangle.Height;
            region.Union(rectangle);
        }

        // Match the shared 24-rectangle budget. Above three quarters of the
        // viewport a complete repaint avoids the cost of a complex HRGN.
        // Summing overlap conservatively favors the complete repaint.
        if (area == 0 || area >= (long)Info.PixelWidth * Info.PixelHeight * .75) return false;
        _control.Invalidate(region);
        return true;
    }

    private Rect ToLogical(Rectangle pixels) => new(pixels.X / Info.ScaleX, pixels.Y / Info.ScaleY,
        pixels.Width / Info.ScaleX, pixels.Height / Info.ScaleY);

    private RenderSurfaceExposeEventArgs GetExpose(PaintEventArgs e, Rectangle[]? native)
    {
        var bounds = ToLogical(e.ClipRectangle);
        var visible = VisibleSoftwareBounds();
        if (!SupportsRegionDamage) return new(bounds, visible);
        if (!CanRepairRegions) return new();

        if (native is null) return new(bounds, visible, [bounds]);

        var clips = new List<Rect>(native.Length);
        var union = Rect.Zero;
        foreach (var rectangle in native)
        {
            var pixels = Rectangle.Intersect(rectangle, e.ClipRectangle);
            if (pixels.Width <= 0 || pixels.Height <= 0) continue;
            var clip = ToLogical(pixels);
            union = clips.Count == 0 ? clip : RenderDamageRegion.Union(union, clip);
            clips.Add(clip);
        }

        return clips.Count == 0 ? new(bounds, visible, [bounds]) : new(union, visible, clips);
    }

    private sealed partial class SurfaceControl
    {
        private const int WmPaint = 0x000F;
        private readonly bool _readNativeDamage;
        internal Rectangle[]? PaintRegion { get; private set; }

        private void PaintWithUpdateRegion(ref Message message)
        {
            var previous = PaintRegion;
            // BeginPaint (inside Control.WndProc) validates the region. A
            // PaintEventArgs.ClipRectangle alone loses all the holes.
            var read = ReadUpdateRegion(message.HWnd);
            PaintRegion = read.Rectangles;
            try { base.WndProc(ref message); }
            finally
            {
                PaintRegion = previous;
                // A very fragmented or failed read cannot prove coverage.
                // Queue a fresh complete redraw after this native paint.
                if (read.RetryFull && !IsDisposed && IsHandleCreated) Invalidate();
            }
        }

        private static unsafe (Rectangle[]? Rectangles, bool RetryFull) ReadUpdateRegion(nint window)
        {
            var region = CreateRectRgn(0, 0, 0, 0);
            if (region == 0) return (null, true);
            try
            {
                var kind = GetUpdateRgn(window, region, false);
                const int complexRegion = 3;
                if (kind != complexRegion) return (null, kind == 0);

                // Win32 can split the requested rectangles into bands. This
                // larger readback bound admits such splitting without a
                // dynamically sized native allocation.
                const int maxNativeRectangles = RenderDamageRegion.MaximumRectangles * RenderDamageRegion.MaximumRectangles;
                const int headerInts = 8; // RGNDATAHEADER is 32 bytes.
                const int rectInts = 4;
                const int capacity = (headerInts + maxNativeRectangles * rectInts) * sizeof(int);
                int* data = stackalloc int[capacity / sizeof(int)];
                var bytes = GetRegionData(region, capacity, data);
                if (bytes < headerInts * sizeof(int) || data[0] != headerInts * sizeof(int) || data[1] != 1 ||
                    data[2] <= 0 || data[2] > maxNativeRectangles ||
                    bytes < (headerInts + data[2] * rectInts) * sizeof(int)) return (null, true);

                var rectangles = new Rectangle[data[2]];
                for (var index = 0; index < rectangles.Length; index++)
                {
                    var rect = data + headerInts + index * rectInts;
                    rectangles[index] = Rectangle.FromLTRB(rect[0], rect[1], rect[2], rect[3]);
                }
                return (rectangles, false);
            }
            finally { DeleteObject(region); }
        }

        [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
        [DllImport("user32.dll")] private static extern int GetUpdateRgn(nint window, nint region, bool erase);
        [DllImport("gdi32.dll")] private static extern unsafe uint GetRegionData(nint region, uint bufferSize, int* data);
    }
}
