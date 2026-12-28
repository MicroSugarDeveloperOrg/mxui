using AppKit;
using MicroSugar.Mxui.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.macOS.Rendering.Tests;

/// <summary>
/// Native controls (Button, Panel, TextBlock, TextBox, ScrollViewer, Window, gradient layers, drag previews)
/// receive their colours from <see cref="MacColors"/>. Mxui colours are sRGB, so the AppKit colour must keep the same sRGB
/// channels as the software renderer. The calibrated constructor is checked as the counter-example
/// so the measurement itself is known to tell the two colour spaces apart.
/// </summary>
public sealed class MacNativeColorTests
{
    public void NativeControlColoursKeepTheirSrgbChannels()
    {
        foreach (var color in new[]
                 {
                     Color.FromArgb(255, 0x00, 0x5C, 0x8B), Color.FromArgb(255, 0x16, 0x77, 0xFF),
                     Color.FromArgb(128, 0x95, 0xDE, 0x64), Color.FromArgb(255, 0xFF, 0xFF, 0xFF),
                 })
        {
            var native = Srgb(color.ToNSColor());
            Assert.AreEqual((color.R, color.G, color.B, color.A), native,
                $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2} changed in AppKit.");
        }

        var generic = Srgb(NSColor.FromCalibratedRgba((nfloat)0, (nfloat)(0x5C / 255d), (nfloat)(0x8B / 255d), (nfloat)1));
        Assert.AreNotEqual(((byte)0x00, (byte)0x5C, (byte)0x8B, (byte)0xFF), generic,
            "The calibrated (Generic RGB) constructor no longer differs from sRGB, so this test cannot detect the regression.");
    }

    private static (byte R, byte G, byte B, byte A) Srgb(NSColor color)
    {
        var srgb = color.UsingColorSpace(NSColorSpace.SRGBColorSpace) ?? throw new AssertFailedException("AppKit could not convert the colour to sRGB.");
        static byte Channel(nfloat value) => (byte)Math.Clamp(Math.Round((double)value * 255), 0, 255);
        return (Channel(srgb.RedComponent), Channel(srgb.GreenComponent), Channel(srgb.BlueComponent), Channel(srgb.AlphaComponent));
    }
}
