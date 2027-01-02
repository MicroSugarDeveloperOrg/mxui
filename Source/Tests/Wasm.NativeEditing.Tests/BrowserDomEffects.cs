using System.Collections.Generic;
using MicroSugar.Mxui;
using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using Color = MicroSugar.Mxui.Media.Color;

// ?text=dom&domEffects=matrix|transfer|pixel|shader|combined|contract|cleanup|input
// Verifies Wasm DOM mode color filters (SVG feColorMatrix / feComponentTransfer),
// pixel-effect graceful pass-through, shader pass-through, repeated repaint cleanup,
// and interactive TextBox inside a filtered parent.
internal static class BrowserDomEffects
{
    private static readonly Color RedSwatch = Color.FromArgb(255, 229, 57, 53);
    private static readonly Color BlueSwatch = Color.FromArgb(255, 30, 136, 229);
    private static readonly Color OrangeMarker = Color.FromArgb(255, 255, 152, 0);

    internal static IVirtualView CreateView(MxuiApplication app, string mode)
    {
        if (mode == "contract")
        {
            var probe = new ContractTileProbe();
            var scene = new DrawingScene(app) { Content = probe };
            var view = new DrawingContentView(scene);
            var window = new Window { Content = view, Width = 320, Height = 120 };
            _ = MonitorContractAsync(view, probe);
            return window;
        }

        if (mode == "cleanup")
        {
            var probe = new CleanupProbe();
            var scene = new DrawingScene(app) { Content = probe };
            var view = new DrawingContentView(scene);
            var window = new Window { Content = view, Width = 240, Height = 100 };
            _ = RunCleanupSequenceAsync(view, probe);
            return window;
        }

        if (mode is "unbounded-ref" or "unbounded-filtered")
        {
            var withFilter = mode == "unbounded-filtered";
            var rootUnbounded = BuildUnboundedRegionPage(withFilter);
            var scene = new DrawingScene(app) { Content = rootUnbounded };
            var view = new DrawingContentView(scene);
            var window = new Window { Content = view, Width = 400, Height = 240 };
            _ = MonitorCardsAsync(mode, view, null);
            return window;
        }

        var root = BuildCards(mode, out var inputBox);
        var cardScene = new DrawingScene(app) { Content = root };
        var cardView = new DrawingContentView(cardScene);
        var cardWindow = new Window { Content = cardView, Width = 680, Height = 300 };
        _ = MonitorCardsAsync(mode, cardView, inputBox);
        return cardWindow;
    }

    private static DrawingElement BuildCards(string mode, out DrawingTextBox? inputBox)
    {
        inputBox = null;
        var row = new DrawingStack
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10
        };

        if (mode == "combined")
        {
            row.Children.Add(MakeCard("Control", null));
            row.Children.Add(MakeCard("ColorMatrix", new DrawingColorMatrixEffect(DrawingColorMatrix.Grayscale(1.0))));
            row.Children.Add(MakeCard("Transfer", new DrawingComponentTransferEffect(InvertTransfer())));
            row.Children.Add(MakeCard("Pixel", new SwapRbPixelEffect()));
            row.Children.Add(MakeCard("Shader", new TintShaderEffect()));
            row.Children.Add(MakeTrailingCard());
        }
        else if (mode == "matrix")
        {
            row.Children.Add(MakeCard("Control", null));
            row.Children.Add(MakeCard("ColorMatrix", new DrawingColorMatrixEffect(DrawingColorMatrix.Grayscale(1.0))));
            row.Children.Add(MakeTrailingCard());
        }
        else if (mode == "transfer")
        {
            row.Children.Add(MakeCard("Control", null));
            row.Children.Add(MakeCard("Transfer", new DrawingComponentTransferEffect(InvertTransfer())));
            row.Children.Add(MakeTrailingCard());
        }
        else if (mode == "pixel")
        {
            row.Children.Add(MakeCard("Control", null));
            row.Children.Add(MakeCard("Pixel", new SwapRbPixelEffect()));
            row.Children.Add(MakeTrailingCard());
        }
        else if (mode == "shader")
        {
            row.Children.Add(MakeCard("Control", null));
            row.Children.Add(MakeCard("Shader", new TintShaderEffect()));
            row.Children.Add(MakeTrailingCard());
        }
        else if (mode == "input")
        {
            var box = new DrawingTextBox
            {
                Width = 220,
                Height = 32,
                Padding = new Thickness(6, 4, 6, 4),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Colors.White),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 64, 64, 64)),
                Foreground = new SolidColorBrush(Colors.Black),
                PlaceholderBrush = new SolidColorBrush(Color.FromArgb(255, 128, 128, 128)),
                Placeholder = "Type here",
                Text = "",
                Template = new DrawingControlTemplate(_ =>
                    new DrawingBorder
                    {
                        Background = new SolidColorBrush(Colors.White),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(255, 64, 64, 64)),
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(6, 4, 6, 4),
                        Child = new DrawingTextBoxPresenter()
                    })
            };
            inputBox = box;
            var filteredHost = new DrawingBorder
            {
                Width = 260,
                Height = 72,
                Padding = new Thickness(16),
                Background = new SolidColorBrush(RedSwatch),
                Effects = new DrawingEffectChain(new DrawingColorMatrixEffect(DrawingColorMatrix.Grayscale(1.0))),
                Child = box
            };
            row.Children.Add(filteredHost);
            row.Children.Add(MakeTrailingCard());
        }
        else
        {
            throw new ArgumentException("Unknown domEffects mode: " + mode);
        }

        return new DrawingBorder
        {
            Padding = new Thickness(12),
            Background = new SolidColorBrush(Color.FromArgb(255, 245, 247, 250)),
            Child = row
        };
    }

    private static DrawingElement MakeCard(string label, DrawingEffect? effect)
    {
        var swatch = new SwatchElement { Width = 88, Height = 64 };
        if (effect is not null) swatch.Effects = new DrawingEffectChain(effect);
        var card = new DrawingStack { Orientation = Orientation.Vertical, Spacing = 4, Width = 96 };
        card.Children.Add(new DrawingTextBlock { Text = label, FontSize = 12, Foreground = new SolidColorBrush(Colors.Black) });
        card.Children.Add(swatch);
        return card;
    }

    private static DrawingElement MakeTrailingCard()
    {
        var marker = new DrawingBorder
        {
            Width = 88,
            Height = 64,
            Background = new SolidColorBrush(OrangeMarker)
        };
        var card = new DrawingStack { Orientation = Orientation.Vertical, Spacing = 4, Width = 96 };
        card.Children.Add(new DrawingTextBlock { Text = "Trailing", FontSize = 12, Foreground = new SolidColorBrush(Colors.Black) });
        card.Children.Add(marker);
        return card;
    }

    private static DrawingComponentTransfer InvertTransfer() => new(
        DrawingTransferFunction.Linear(-1, 1),
        DrawingTransferFunction.Linear(-1, 1),
        DrawingTransferFunction.Linear(-1, 1),
        DrawingTransferFunction.Identity);

    private static DrawingElement BuildUnboundedRegionPage(bool withFilter)
    {
        var canvas = new DrawingCanvas
        {
            Width = 400,
            Height = 240,
            Background = new SolidColorBrush(Colors.White)
        };

        DrawingEffectChain? fx = withFilter
            ? new DrawingEffectChain(new DrawingColorMatrixEffect(DrawingColorMatrix.Grayscale(1.0)))
            : null;

        // 1. Scaled 0.25x, drawing width (1200) exceeds page width (400).
        var scaled = new UnboundedCustomElement(new Rect(0, 0, 1200, 160), RedSwatch)
        {
            RenderTransform = DrawingTransform.Scaling(0.25, 0.25)
        };
        if (fx is not null) scaled.Effects = fx;
        DrawingCanvas.SetLeft(scaled, 20);
        DrawingCanvas.SetTop(scaled, 20);
        canvas.Children.Add(scaled);

        // 2. Drawn 20px left and 20px above its own origin.
        var negOrigin = new UnboundedCustomElement(new Rect(-20, -20, 90, 60), BlueSwatch);
        if (fx is not null) negOrigin.Effects = fx;
        DrawingCanvas.SetLeft(negOrigin, 60);
        DrawingCanvas.SetTop(negOrigin, 110);
        canvas.Children.Add(negOrigin);

        // 3. Rotated 30 degrees, spanning negative and positive local coords.
        var rotated = new UnboundedCustomElement(new Rect(-30, -30, 120, 60), OrangeMarker)
        {
            RenderTransform = DrawingTransform.Rotation(30.0 * Math.PI / 180.0)
        };
        if (fx is not null) rotated.Effects = fx;
        DrawingCanvas.SetLeft(rotated, 250);
        DrawingCanvas.SetTop(rotated, 130);
        canvas.Children.Add(rotated);

        return canvas;
    }

    // Intentionally leaves ClipToBounds = false and does not implement IDrawingInkBounds
    // so DrawingScene passes sourceBounds = null to color filter layers.
    private sealed class UnboundedCustomElement : DrawingElement
    {
        private readonly Rect _rect;
        private readonly Color _fill;

        public UnboundedCustomElement(Rect rect, Color fill)
        {
            _rect = rect;
            _fill = fill;
            ClipToBounds = false;
        }

        protected override Size MeasureOverride(Size available) => new(40, 40);

        protected override void OnDraw(IDrawingContext context)
            => context.FillRectangle(_rect, _fill);
    }

    private static async Task MonitorCardsAsync(string mode, DrawingContentView view, DrawingTextBox? inputBox)
    {
        await Task.Delay(400);
        var error = view.LastRenderError;
        Console.WriteLine($"C462_DOM_MODE={mode} ERROR={(error is null ? "NONE" : error.GetType().Name + ": " + error.Message)}");
        if (inputBox is not null)
        {
            inputBox.TextChanged += (_, _) => Console.WriteLine($"C462_DOM_INPUT_TEXT={inputBox.Text}");
        }
    }

    private static async Task MonitorContractAsync(DrawingContentView view, ContractTileProbe probe)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!probe.Completed && view.LastRenderError is null && !cts.IsCancellationRequested)
            await Task.Delay(25);
        if (view.LastRenderError is { } err)
            Console.WriteLine("C462_DOM_CONTRACT_FAIL " + err);
        else if (probe.Completed)
            Console.WriteLine("C462_DOM_CONTRACT_READY");
        else
            Console.WriteLine("C462_DOM_CONTRACT_FAIL Timeout");
    }

    private static async Task RunCleanupSequenceAsync(DrawingContentView view, CleanupProbe probe)
    {
        for (int i = 0; i < 20; i++)
        {
            probe.Phase = i;
            probe.ShowFilters = true;
            probe.InvalidateVisual();
            await Task.Delay(25);
            if (view.LastRenderError is { } err)
            {
                Console.WriteLine("C462_DOM_CLEANUP_FAIL " + err);
                return;
            }
        }
        await Task.Delay(80);
        Console.WriteLine("C462_DOM_CLEANUP_ACTIVE");
        await Task.Delay(200);
        probe.ShowFilters = false;
        probe.InvalidateVisual();
        await Task.Delay(150);
        Console.WriteLine("C462_DOM_CLEANUP_CLEARED");
    }

    private sealed class SwatchElement : DrawingElement
    {
        protected override Size MeasureOverride(Size available) => new(88, 64);

        protected override void OnDraw(IDrawingContext context)
        {
            context.FillRectangle(new Rect(0, 0, 44, 64), RedSwatch);
            context.FillRectangle(new Rect(44, 0, 44, 64), BlueSwatch);
        }
    }

    private sealed class SwapRbPixelEffect : DrawingPixelEffect
    {
        protected override void Process(DrawingPixelEffectContext context)
        {
            var src = context.Source;
            var dst = context.Destination;
            for (int i = 0; i < src.Length; i += 4)
            {
                dst[i] = src[i + 2];
                dst[i + 1] = src[i + 1];
                dst[i + 2] = src[i];
                dst[i + 3] = src[i + 3];
            }
        }
    }

    private sealed class TintShaderEffect : DrawingShaderEffect
    {
        private static readonly DrawingShader ShaderDef = new(
            "DomTestTint",
            valueCount: 0,
            imageCount: 0,
            new Dictionary<string, string>
            {
                ["GLSLES300"] = "vec4 mxui_main(vec2 uv) { vec4 c = sampleInput(uv); return vec4(c.b, c.g, c.r, c.a); }"
            });

        public TintShaderEffect() : base(ShaderDef, ReadOnlySpan<float>.Empty) { }

        protected override DrawingShaderEffect WithValues(ReadOnlySpan<float> values) => new TintShaderEffect();
    }

    private sealed class ContractTileProbe : DrawingElement
    {
        internal bool Completed { get; private set; }

        protected override Size MeasureOverride(Size available) => new(300, 80);

        protected override void OnDraw(IDrawingContext context)
        {
            try
            {
                var colorFilters = context as IColorFilterLayerDrawingContext
                    ?? throw new InvalidOperationException(context.GetType().FullName + " lacks IColorFilterLayerDrawingContext.");
                var full = new Rect(0, 0, ColorFilterPixelContract.Size, ColorFilterPixelContract.Size);
                var grayscale = DrawingColorMatrix.Grayscale(1.0);
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushColorMatrix(grayscale, (DrawingColorInterpolation)99, full, 1 << 20));
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushColorMatrix(grayscale, DrawingColorInterpolation.Srgb, full, 0));
                Assert.ThrowsExactly<ArgumentNullException>(() => colorFilters.PushComponentTransfer(null!, DrawingColorInterpolation.Srgb, full, 1 << 20));
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushComponentTransfer(ColorFilterPixelContract.Transfer, (DrawingColorInterpolation)99, full, 1 << 20));
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushComponentTransfer(ColorFilterPixelContract.Transfer, DrawingColorInterpolation.Srgb, full, -1));

                for (int index = 0; index < ColorFilterPixelContract.Count; index++)
                {
                    int col = index % 6;
                    int row = index / 6;
                    double ox = 8 + col * 24;
                    double oy = 8 + row * 24;
                    using (context.Save())
                    {
                        context.ConcatTransform(DrawingTransform.Translation(ox, oy));
                        context.ClipRectangle(new Rect(0, 0, ColorFilterPixelContract.Size, ColorFilterPixelContract.Size));
                        ColorFilterPixelContract.Draw(context, index);
                    }
                }
                Completed = true;
            }
            catch (Exception error)
            {
                Console.WriteLine("C462_DOM_CONTRACT_FAIL " + error);
                throw;
            }
        }
    }

    private sealed class CleanupProbe : DrawingElement
    {
        internal int Phase { get; set; }
        internal bool ShowFilters { get; set; } = true;

        protected override Size MeasureOverride(Size available) => new(200, 80);

        protected override void OnDraw(IDrawingContext context)
        {
            if (!ShowFilters)
            {
                context.FillRectangle(new Rect(10, 10, 60, 40), BlueSwatch);
                return;
            }

            var filters = (IColorFilterLayerDrawingContext)context;
            using (filters.PushColorMatrix(DrawingColorMatrix.Grayscale(0.5 + (Phase % 5) * 0.1), DrawingColorInterpolation.Srgb, new Rect(10, 10, 60, 40), 1 << 20))
            {
                context.FillRectangle(new Rect(10, 10, 60, 40), RedSwatch);
            }
            using (filters.PushComponentTransfer(ColorFilterPixelContract.Transfer, DrawingColorInterpolation.LinearRgb, new Rect(80, 10, 60, 40), 1 << 20))
            {
                context.FillRectangle(new Rect(80, 10, 60, 40), BlueSwatch);
            }
        }
    }
}
