using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.SampleDesignVerification;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;


public sealed partial class VisualBaselineTests
{
    public TestContext TestContext { get; set; } = null!;
    private static int Differences(byte[] expected, byte[] actual)
    {
        var changed = 0;
        for (var at = 0; at < actual.Length; at += 4)
            if (Different(expected, actual, at)) changed++;
        return changed;
    }
    private static bool Different(byte[] expected, byte[] actual, int at) =>
        Math.Abs(expected[at] - actual[at]) > 2 || Math.Abs(expected[at + 1] - actual[at + 1]) > 2 ||
        Math.Abs(expected[at + 2] - actual[at + 2]) > 2 || Math.Abs(expected[at + 3] - actual[at + 3]) > 2;
}
