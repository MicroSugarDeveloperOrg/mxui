
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WindowRegionDamageTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativePaintAcquiresSeparatedRegionsAndRecoversAfterResizeAndHide(bool direct2D)
    {
        RunSta(() =>
        {
            using var form = new Form { ClientSize = new(960, 720), ShowInTaskbar = false };
            using var host = direct2D ? WinFormsDirect2D.CreateHost() : new WinFormsRenderSurfaceHost();
            var control = (Control)host.PlatformView.View!;
            control.Dock = DockStyle.Fill;
            form.Controls.Add(control);

            RenderFrame? rendered = null;
            bool? gapWasVisible = null;
            using var controller = new RenderSurfaceController(host)
            {
                Renderer = host.DecorateRenderer(new DrawingRenderer((context, info, frame) =>
                {
                    if (!direct2D && frame.DamageRegions is { Count: > 1 })
                        gapWasVisible = host.Graphics.IsVisible(info.PixelWidth / 2, info.PixelHeight / 2);
                    context.FillRectangle(new Rect(info.LogicalSize), Colors.White);
                    rendered = frame;
                }))
            };
            form.Show();
            control.Invalidate();
            control.Update();
            Assert.IsNotNull(rendered);
            var sizes = new[] {new System.Drawing.Size(960,720), new System.Drawing.Size(1016,744)};
            foreach (var size in sizes)
            {
                form.Hide();
                form.ClientSize = size;
                form.Show();
                control.Invalidate();
                control.Update();

                var info = host.Info;
                var left = new Rect(28, 32, 31, 22);
                var right = new Rect(info.LogicalSize.Width - 91, info.LogicalSize.Height - 83, 34, 25);
                var regionHost = host.GetFeature<IRenderSurfaceRegionDamageFeature>();
                Assert.IsNotNull(regionHost);
                var previous = rendered!.Number;
                regionHost.SetDamageRegions([left, right]);
                host.RequestFrame();
                Pump(() => rendered is { DamageRegions.Count: > 1 } frame && frame.Number > previous);
                Assert.IsNull(controller.LastError,controller.LastError?.ToString());
                var clips = rendered!.DamageRegions!;
                Assert.AreEqual(2, clips.Count);
                Assert.IsTrue(clips[0].X <= left.X - 1 / info.ScaleX + 1e-6, "Expand by one device pixel.");
                Assert.IsTrue(clips[1].Right >= right.Right + 1 / info.ScaleX - 1e-6, "Expand by one device pixel.");
                Assert.IsTrue(clips.Sum(r => r.Width * r.Height) < info.LogicalSize.Width * info.LogicalSize.Height / 40);
                if (!direct2D) Assert.IsFalse(gapWasVisible, "GDI painting must exclude the inter-region gap.");
                Console.WriteLine($"{(direct2D ? "Direct2D" : "GDI+")}; {control.DeviceDpi} DPI; {info.PixelWidth}x{info.PixelHeight}; clip {string.Join(", ", clips)}");
            }
        });
    }

    private static void Pump(Func<bool> ready)
    {
        var watch = Stopwatch.StartNew();
        while (!ready() && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Application.DoEvents();
            Thread.Sleep(2);
        }
        Assert.IsTrue(ready(), "The private native paint did not consume the disjoint request.");
    }

    private static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(25)), "The WinForms region test did not exit.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
