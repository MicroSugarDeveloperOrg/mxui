using System.Runtime.InteropServices;
using Android.App;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MxColor = MicroSugar.Mxui.Media.Color;
using MxPoint = MicroSugar.Mxui.Point;
using MxRect = MicroSugar.Mxui.Rect;

[Activity(Name = "com.microsugar.mxui.damageprobe.MainActivity", MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity
{
    private const string Tag = "MxuiDamageProbe";

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        using var host = new AndroidRenderSurfaceHost(this, enableDrawing: true);
        using var handler = new Handler(Looper.MainLooper!);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = (ViewGroup)host.PlatformView.View!;
        var surface = (SurfaceView)view.GetChildAt(0)!;
        host.StateChanged += (_, _) =>
        {
            if (host.IsAvailable && host.IsVisible && host.Info.PixelWidth > 0 && host.Info.LogicalSize.Width > 0)
                ready.TrySetResult();
        };
        SetContentView(view);
        try
        {
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
            var info = host.Info;
            Log.Info(Tag, $"size={info.LogicalSize} pixels={info.PixelWidth}x{info.PixelHeight} scale={info.ScaleX}");
            var partialCopies = 0;
            RenderPerformanceDiagnostics.Sink = (stage, subject, elapsed) =>
            {
                if (stage == "Android.Canvas.Lock" && subject == "software.partial") partialCopies++;
                if (stage == "Android.Canvas.Lock" || stage == "Android.Canvas.Copy")
                    Log.Info(Tag, $"{stage} {subject} {elapsed.TotalMilliseconds:F4} ms");
            };
            await Paint(null, 48);
            for (var index = 0; index < 8; index++)
            {
                var x = index % 2 == 0 ? 93 : 48;
                await Paint(new MxRect(45, 49, 100, 50), x);
                var partial = await ReadPixels();
                var y = (int)(72 * info.ScaleY);
                var marker = (int)((x + 22) * info.ScaleX);
                if (partial[y * info.PixelWidth + marker] != unchecked((int)0xffff0000) ||
                    partial[y * info.PixelWidth] != unchecked((int)0xff0000ff))
                    throw new InvalidOperationException($"Unexpected marker or background pixels on pass {index}.");
                await Paint(null, x);
                var full = await ReadPixels();
                if (!partial.AsSpan().SequenceEqual(full))
                    throw new InvalidOperationException($"Partial and full pixel buffers differ on pass {index}.");
            }
            if (partialCopies != 8) throw new InvalidOperationException($"Expected 8 partial locks; observed {partialCopies}.");
            Log.Info(Tag, "MXUI_DAMAGE_PASS 8 full-surface PixelCopy comparisons");
            await CheckRasterFrames();
            Log.Info(Tag, "MXUI_RASTER_FRAME_PASS strided premultiplied RGBA, two disjoint partial updates and owned pixels");
            await CheckGradientAlpha();
            await CheckSoftwareColors();
        }
        catch (Exception error) { Log.Error(Tag, "MXUI_DAMAGE_FAIL " + error); }
        finally
        {
            RenderPerformanceDiagnostics.Sink = null;
            FinishAndRemoveTask();
        }

        Task Paint(MxRect? dirty, double markerX, Action<IDrawingContext>? draw = null)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnFrame(object? sender, EventArgs args)
            {
                host.Frame -= OnFrame;
                try
                {
                    using (var session = host.BeginDraw())
                    {
                        if (draw is null)
                        {
                            session.Context.FillRectangle(new MxRect(host.Info.LogicalSize), Colors.Blue);
                            session.Context.FillRectangle(new MxRect(markerX, 52, 44, 43), Colors.Red);
                        }
                        else
                        {
                            draw(session.Context);
                        }
                    }
                    done.SetResult();
                }
                catch (Exception error) { done.SetException(error); }
            }
            host.Frame += OnFrame;
            host.SetDamage(dirty);
            host.RequestFrame();
            return done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        async Task<int[]> ReadPixels()
        {
            var info = host.Info;
            using var bitmap = Bitmap.CreateBitmap(info.PixelWidth, info.PixelHeight, Bitmap.Config.Argb8888!)!;
            var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var callback = new CopyCallback(done);
            PixelCopy.Request(surface, bitmap, callback, handler);
            var result = await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (result != (int)PixelCopyResult.Success)
                throw new InvalidOperationException($"PixelCopy failed with status {result}.");
            var pixels = new int[info.PixelWidth * info.PixelHeight];
            bitmap.GetPixels(pixels, 0, info.PixelWidth, 0, 0, info.PixelWidth, info.PixelHeight);
            return pixels;
        }

        async Task CheckSoftwareColors()
        {
            var colors = new[] { MxColor.FromRgb(0, 92, 139), MxColor.FromRgb(129, 129, 129),
                MxColor.FromRgb(22, 119, 255), MxColor.FromRgb(255, 209, 102), Colors.White, Colors.Black };
            int[] expected = [0x005C8B, 0x818181, 0x1677FF, 0xFFD166, 0xFFFFFF, 0x000000];
            var info = host.Info;
            var width = info.PixelWidth / colors.Length;
            if (width < 3) throw new InvalidOperationException("Surface too narrow for the color strips.");
            await Paint(null, 0, context =>
            {
                for (var i = 0; i < colors.Length; i++)
                    context.FillRectangle(new MxRect(i * width / info.ScaleX, 0, width / info.ScaleX, info.LogicalSize.Height), colors[i]);
            });
            var pixels = await ReadPixels();
            var mismatches = 0;
            for (var i = 0; i < colors.Length; i++)
            {
                var start = i * width;
                var argb = unchecked((int)0xff000000) | expected[i];
                // Avoid the antialiased seam between adjacent rectangles.
                for (var y = 0; y < info.PixelHeight; y++)
                    for (var x = start + 1; x < start + width - 1; x++)
                        if (pixels[y * info.PixelWidth + x] != argb) mismatches++;
                Log.Info(Tag, $"color {argb:X8} read {pixels[info.PixelHeight / 2 * info.PixelWidth + start + width / 2]:X8}");
            }
            if (mismatches != 0) throw new InvalidOperationException($"Software color mismatch at {mismatches} pixels.");
            Log.Info(Tag, "MXUI_COLOR_PASS");
        }

        async Task CheckRasterFrames()
        {
            var info = host.Info;
            var feature = host.GetFeature<IRenderSurfaceRasterFrameFeature>()
                ?? throw new InvalidOperationException("The software host did not expose raster frame presentation.");
            if (feature.ChannelOrder != RasterFrameChannelOrder.Rgba32)
                throw new InvalidOperationException("Expected an RGBA raster source.");
            var rowBytes = checked(info.PixelWidth * 4 + 8);
            var regions = new[] { new MxRect(18.25, 21.25, 73, 91), new MxRect(126.25, 57.25, 66, 79) };
            var straight = new byte[checked(info.PixelWidth * info.PixelHeight * 4)];
            var premultiplied = new byte[checked(rowBytes * info.PixelHeight)];
            for (var y = 0; y < info.PixelHeight; y++)
            for (var x = 0; x < info.PixelWidth; x++)
            {
                var channel = x < info.PixelWidth / 3 ? 0 : 1;
                var offset = x * 4;
                var straightIndex = y * info.PixelWidth * 4 + offset;
                var borrowedIndex = y * rowBytes + offset;
                straight[straightIndex + channel] = 255;
                straight[straightIndex + 3] = 128;
                premultiplied[borrowedIndex + channel] = premultiplied[borrowedIndex + 3] = 128;
            }
            var original = (byte[])premultiplied.Clone();
            var image = DrawingImage.FromRgba32(info.PixelWidth, info.PixelHeight, straight);

            async Task<int[]> Capture(bool borrow)
            {
                await Paint(null, 48);
                foreach (var bounds in regions)
                {
                    original.CopyTo(premultiplied, 0);
                    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void OnFrame(object? sender, EventArgs args)
                    {
                        host.Frame -= OnFrame;
                        try
                        {
                            if (borrow)
                            {
                                var pin = GCHandle.Alloc(premultiplied, GCHandleType.Pinned);
                                try
                                {
                                    if (!feature.TryPresentRasterFrame(info, pin.AddrOfPinnedObject(), rowBytes))
                                        throw new InvalidOperationException("The surface declined the raster frame.");
                                }
                                finally { pin.Free(); }
                                Array.Clear(premultiplied);
                            }
                            else
                            {
                                using var drawing = host.BeginDraw();
                                ((IImageDrawingContext)drawing.Context).DrawImage(image, new MxRect(0, 0, info.PixelWidth, info.PixelHeight),
                                    new MxRect(0, 0, info.PixelWidth / info.ScaleX, info.PixelHeight / info.ScaleY));
                            }
                            done.SetResult();
                        }
                        catch (Exception error) { done.SetException(error); }
                    }
                    host.Frame += OnFrame;
                    host.SetDamage(bounds);
                    host.RequestFrame();
                    await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }
                return await ReadPixels();
            }

            var fallback = await Capture(false);
            var direct = await Capture(true);
            if (!fallback.AsSpan().SequenceEqual(direct) || direct[0] != unchecked((int)0xff0000ff))
                throw new InvalidOperationException("Borrowed presentation altered channel order, alpha, clipping or preserved pixels.");
        }

        async Task CheckGradientAlpha()
        {
            var transparentBlack = MxColor.FromArgb(0, 0, 0, 0);
            var translucentBlack = MxColor.FromArgb(128, 0, 0, 0);
            await Paint(null, 0, context =>
            {
                context.FillRectangle(new MxRect(host.Info.LogicalSize), Colors.White);
                var brushContext = (IBrushDrawingContext)context;
                brushContext.FillRectangle(new MxRect(16, 16, 64, 64),
                    new LinearGradientBrush(new MxPoint(0, 0), new MxPoint(0, 1),
                        new GradientStop(0, transparentBlack), new GradientStop(1, Colors.Black)));
                brushContext.FillRectangle(new MxRect(88, 16, 64, 64),
                    new LinearGradientBrush(new MxPoint(0, 0), new MxPoint(0, 1),
                        new GradientStop(0, translucentBlack), new GradientStop(1, Colors.Black)));
                brushContext.FillRectangle(new MxRect(16, 88, 64, 64),
                    new RadialGradientBrush(transparentBlack, Colors.Black));
            });
            var pixels = await ReadPixels();
            var info = host.Info;
            int Lightness(int x, int y) =>
                pixels[(int)(y * info.ScaleY) * info.PixelWidth + (int)(x * info.ScaleX)] & 0xff;

            var linearTop = Lightness(48, 20);
            var linearBottom = Lightness(48, 76);
            var translucentTop = Lightness(120, 20);
            var translucentBottom = Lightness(120, 76);
            var radialCenter = Lightness(48, 120);
            var radialEdge = Lightness(20, 120);
            var samples = $"linear={linearTop}/{linearBottom}, translucent={translucentTop}/{translucentBottom}, radial={radialCenter}/{radialEdge}";
            if (linearTop < 225 || linearBottom > 30 ||
                translucentTop is < 105 or > 135 || translucentBottom > 25 ||
                radialCenter < 235 || radialEdge > 45)
                throw new InvalidOperationException($"Unexpected gradient alpha pixels: {samples}.");
            Log.Info(Tag, $"MXUI_GRADIENT_ALPHA_PASS {samples}");
        }
    }

    private sealed class CopyCallback(TaskCompletionSource<int> done) : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
    {
        public void OnPixelCopyFinished(int copyResult) => done.TrySetResult(copyResult);
    }
}
