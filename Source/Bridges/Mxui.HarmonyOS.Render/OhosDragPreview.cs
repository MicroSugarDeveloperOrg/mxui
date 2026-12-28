using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>The picture under the pointer during a system drag: the application's image, or its label on a badge.</summary>
internal static unsafe class OhosDragPreview
{
    internal static ClipboardImage? Render(SystemDragPreview preview, double density)
    {
        if (preview.GetImage() is { } image) return image;
        if (!double.IsFinite(density) || density <= 0) density = 1;
        using var text = new TextLease();
        using var layout = text.Cache.Create(new TextLayoutRequest(preview.Label, new FontDescriptor(), new Size(240, double.PositiveInfinity),
            trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1), 1);
        double width = Math.Clamp(layout.Metrics.Size.Width, 1, 240) + 20, height = layout.Metrics.Size.Height + 16;
        var info = new RenderSurfaceInfo(new Size(width, height), (int)Math.Ceiling(width * density), (int)Math.Ceiling(height * density), density, 1);
        nint bitmap = Abi.OH_Drawing_BitmapCreate(), canvas = 0;
        if (bitmap == 0) return null;
        try
        {
            var format = new OhosDrawingBitmapFormat { ColorFormat = OhosColorFormat.Rgba8888, AlphaFormat = OhosAlphaFormat.Premul };
            Abi.OH_Drawing_BitmapBuild(bitmap, (uint)info.PixelWidth, (uint)info.PixelHeight, (nint)(&format));
            canvas = Abi.OH_Drawing_CanvasCreate();
            if (canvas == 0) return null;
            Abi.OH_Drawing_CanvasBind(canvas, bitmap);
            Abi.OH_Drawing_CanvasClear(canvas, 0);
            using (var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(canvas, text.Cache))
            {
                context.SetScale(info);
                // The badge is opaque, so its premultiplied and straight pixels are the same.
                context.FillRectangle(new Rect(0, 0, width, height), Opaque(preview.Border));
                context.FillRectangle(new Rect(1, 1, width - 2, height - 2), Opaque(preview.Background));
                context.DrawTextLayout(layout, new Point(10, 8), preview.Foreground);
            }
            nint pixels = Abi.OH_Drawing_BitmapGetPixels(bitmap);
            return pixels == 0 ? null : new ClipboardImage(info.PixelWidth, info.PixelHeight,
                new ReadOnlySpan<byte>((void*)pixels, checked(info.PixelWidth * info.PixelHeight * 4)).ToArray());
        }
        finally
        {
            if (canvas != 0) Abi.OH_Drawing_CanvasDestroy(canvas);
            Abi.OH_Drawing_BitmapDestroy(bitmap);
        }
    }

    private static Media.Color Opaque(Media.Color color) => Media.Color.FromRgb(color.R, color.G, color.B);

    private sealed class TextLease : IDisposable
    {
        internal OhosTextCache Cache { get; } = new();
        public void Dispose() => Cache.Clear();
    }
}
