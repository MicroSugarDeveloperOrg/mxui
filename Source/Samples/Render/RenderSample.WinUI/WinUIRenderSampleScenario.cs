using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSurface.WinUI;

public sealed class WinUIRenderSampleScenario : IRenderSampleScenario
{
    private DrawingSurface? _drawing;
    private TextLayout? _statusLayout;
    private long _statusLayoutGeneration = -1;
    private static readonly DrawingImage ValidationImage = CreateValidationImage();
    private static readonly DrawingPath ImagePath = new DrawingPathBuilder()
        .MoveTo(390, 292).LineTo(680, 302).LineTo(650, 380).LineTo(374, 368).Close()
        .MoveTo(458, 318).LineTo(592, 324).LineTo(580, 354).LineTo(446, 348).Close()
        .Build();

    public void Dispose()
    {
        _statusLayout?.Dispose();
        _statusLayout = null;
        _drawing = null;
    }

    public IVirtualView CreateView()
    {
        var drawing = new DrawingSurface
        {
            Width = 720,
            Height = 500,
            Renderer = new DrawingRenderer(Draw)
        };
        _drawing = drawing;
        var panel = new StackPanel { Spacing = 8 };
        var toggle = new Button { Content = "Hide drawing surface", Width = 220, Height = 36 };
        var attached = true;
        toggle.Click += (_, _) =>
        {
            if (attached)
            {
                panel.Children.Remove(drawing);
                toggle.Content = "Restore drawing surface";
            }
            else
            {
                panel.Children.Add(drawing);
                toggle.Content = "Hide drawing surface";
            }
            attached = !attached;
        };
        panel.Children.Add(toggle);
        panel.Children.Add(drawing);
        return new Window
        {
            Title = "Mxui WinUI Render validation",
            Width = 820,
            Height = 680,
            Content = panel
        };
    }

    private void Draw(IDrawingContext context, RenderSurfaceInfo info, RenderFrame frame)
    {
        context.FillRectangle(new Rect(info.LogicalSize), Color.FromRgb(24, 32, 48));
        if (context is not IBrushDrawingContext brushes)
            throw new NotSupportedException("This sample requires IBrushDrawingContext.");

        var gradient = new LinearGradientBrush(
            new Point(0, 0.5), new Point(1, 0.5),
            new GradientStop(0, Color.FromArgb(255, 244, 63, 94)),
            new GradientStop(0.48, Color.FromArgb(160, 139, 92, 246)),
            // Equal offsets form a hard edge; XAML must retain this order and the transparent stop.
            new GradientStop(0.48, Color.FromArgb(255, 34, 211, 238)),
            new GradientStop(1, Color.FromArgb(255, 34, 211, 238)));
        brushes.FillRectangle(new Rect(32, 28, 300, 96), gradient);

        var path = new DrawingPathBuilder()
            .MoveTo(390, 36).LineTo(666, 70).LineTo(620, 178).LineTo(416, 142).Close()
            .Build();
        brushes.FillPath(path, new Rect(390, 28, 280, 160), gradient);

        var radial = new RadialGradientBrush(
            new Point(0.5, 0.5), 0.5, 0.5, new Point(0.36, 0.4),
            new GradientStop(0, Color.FromArgb(255, 255, 255, 255)),
            new GradientStop(0.55, Color.FromArgb(190, 34, 211, 238)),
            new GradientStop(1, Color.FromArgb(0, 34, 211, 238)));
        brushes.FillRectangle(new Rect(32, 186, 178, 82), radial);
        var radialPath = new DrawingPathBuilder()
            .MoveTo(270, 190).LineTo(432, 202).LineTo(402, 270).LineTo(252, 252).Close()
            .Build();
        brushes.FillPath(radialPath, new Rect(242, 182, 200, 96), radial);

        if (context is not IImageBrushDrawingContext imageBrushes)
            throw new NotSupportedException("This sample requires IImageBrushDrawingContext.");
        var tiled = new DrawingImageBrush(ValidationImage, new Rect(4, 4, 40, 24), ImageStretch.None,
            DrawingImageTileMode.Mirror, DrawingImageTileMode.Repeat);
        imageBrushes.FillRectangle(new Rect(32, 292, 300, 82), tiled);
        var cropped = new DrawingImageBrush(ValidationImage, new Rect(4, 4, 40, 24), ImageStretch.UniformToFill);
        imageBrushes.FillPath(ImagePath, new Rect(374, 286, 310, 102), cropped, DrawingFillRule.EvenOdd);
        // This line exposes leaked image-tile clips or transforms immediately.
        context.FillRectangle(new Rect(32, 394, 652, 5), Colors.White);

        if (context is ITextLayoutContext layouts)
        {
            if (_statusLayout is null || _statusLayoutGeneration != info.Generation)
            {
                _statusLayout?.Dispose();
                _statusLayout = layouts.CreateTextLayout(new TextLayoutRequest(
                    "DirectWrite LTR · Unicode 中文 · wrapping\nمرحبا بالعالم · فقرة طويلة لاختبار اتجاه السطر وموضع علامة الحذف المرئية",
                    new FontDescriptor(fontSize: 16, weight: FontWeight.Bold),
                    new Size(652, 48), TextLayoutWrapping.Wrap, TextLayoutAlignment.Start,
                    TextLayoutTrimming.WordEllipsis, maxLines: 2, lineHeight: 22, language: "en-US"));
                _statusLayoutGeneration = info.Generation;
            }
            layouts.DrawTextLayout(_statusLayout, new Point(32, 404), Colors.White);
        }
        else if (context is ITextDrawingContext fallback)
        {
            fallback.DrawText("TextLayout unavailable", new Point(32, 404), Colors.White,
                new FontDescriptor(fontSize: 16, weight: FontWeight.Bold));
        }

        if (context is ITextDrawingContext text)
        {
            text.DrawText($"Logical {info.LogicalSize.Width:0} × {info.LogicalSize.Height:0}  |  Pixels {info.PixelWidth} × {info.PixelHeight}  |  Scale {info.ScaleX:0.##} × {info.ScaleY:0.##}  |  Generation {info.Generation}",
                new Point(32, 462), Colors.White, new FontDescriptor(fontSize: 13));
        }
    }

    private static DrawingImage CreateValidationImage()
    {
        const int width = 48;
        const int height = 32;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                var band = x * 4 / width;
                (pixels[offset], pixels[offset + 1], pixels[offset + 2]) = band switch
                {
                    0 => ((byte)244, (byte)63, (byte)94),
                    1 => ((byte)250, (byte)204, (byte)21),
                    2 => ((byte)34, (byte)211, (byte)238),
                    _ => ((byte)59, (byte)130, (byte)246)
                };
                pixels[offset + 3] = (byte)((x + y) % 9 < 3 ? 144 : 255);
            }
        }
        return DrawingImage.FromRgba32(width, height, pixels);
    }
}
