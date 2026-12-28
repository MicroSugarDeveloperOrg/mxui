using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.SampleDesignVerification;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed partial class VisualBaselineTests
{
    [TestMethod]
    public void PixelComparisonDetectsOnePixelShiftsAndShortBorderGaps()
    {
        var reference = Enumerable.Repeat((byte)255, 128 * 64 * 4).ToArray();
        for (var y = 16; y < 48; y++) for (var x = 24; x < 96; x++)
            for (var channel = 0; channel < 3; channel++) reference[(y * 128 + x) * 4 + channel] = 0;
        var shifted = (byte[])reference.Clone();
        for (var y = 0; y < 64; y++) Array.Copy(reference, y * 128 * 4, shifted, (y * 128 + 1) * 4, 127 * 4);
        Assert.IsGreaterThan(8, Differences(reference, shifted));
        var gap = (byte[])reference.Clone();
        for (var y = 20; y < 32; y++) for (var channel = 0; channel < 3; channel++) gap[(y * 128 + 24) * 4 + channel] = 255;
        Assert.IsGreaterThan(8, Differences(reference, gap));
    }
}
