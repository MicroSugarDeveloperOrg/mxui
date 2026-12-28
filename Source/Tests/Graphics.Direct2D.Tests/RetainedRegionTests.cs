
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Direct3D11;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class RetainedRegionTests
{
    [TestMethod]
    [DataRow(1.0)]
    [DataRow(1.5)]
    public void RegionRepairMatchesAFullDrawAndPreservesEveryOtherPixel(double scale)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        foreach (var width in new[] { 240, 280 })
        {
            var info = new RenderSurfaceInfo(new Size(width, 180), (int)(width * scale), (int)(180 * scale), scale, 1);
            var first = new Rect(12, 16, 32, 32);
            var second = new Rect(width - 84, 102, 44, 36);
            var bounds = new Rect(first.X, first.Y, second.Right - first.X, second.Bottom - first.Y);
            using (var old = backend.BeginGpuDraw(info, new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero)))
                old.Context.FillRectangle(new Rect(info.LogicalSize), Colors.SteelBlue);
            var before = GpuPixelProbe.Read(device, output!);

            using (var partial = backend.BeginGpuDraw(info, new RenderFrame(2, TimeSpan.Zero, TimeSpan.Zero, bounds)
                { DamageRegions = new[] { first, second } }))
            {
                // Intentionally draw across the gap. Only exact region pixels
                // may be copied into the retained surface.
                partial.Context.FillRectangle(new Rect(info.LogicalSize), Colors.Tomato);
            }
            var repaired = GpuPixelProbe.Read(device, output!);
            using (var full = backend.BeginGpuDraw(info, new RenderFrame(3, TimeSpan.Zero, TimeSpan.Zero)))
            {
                full.Context.FillRectangle(new Rect(info.LogicalSize), Colors.SteelBlue);
                full.Context.FillRectangle(first, Colors.Tomato);
                full.Context.FillRectangle(second, Colors.Tomato);
            }
            var reference = GpuPixelProbe.Read(device, output!);
            CollectionAssert.AreEqual(reference, repaired);

            var changed = 0;
            for (var i = 0; i < before.Length; i += 4)
                if (!before.AsSpan(i,4).SequenceEqual(repaired.AsSpan(i,4))) changed++;
            Assert.AreEqual((int)((first.Width * first.Height + second.Width * second.Height) * scale * scale), changed);
            Console.WriteLine($"D2D retained texture: {info.PixelWidth}x{info.PixelHeight}, scale {scale}, {changed} changed pixels.");
        }
    }
}
