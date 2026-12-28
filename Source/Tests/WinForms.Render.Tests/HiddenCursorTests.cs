using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

/// <summary>Standard StandardCursorType.None: CursorShape.None maps to a cached, fully transparent cursor.</summary>
[TestClass]
public sealed class HiddenCursorTests
{
    [TestMethod]
    public void NoneMapsToACachedTransparentCursor()
    {
        var hidden = PanelHandler.MapCursor(CursorShape.None);
        Assert.AreSame(hidden, PanelHandler.MapCursor(CursorShape.None), "One shared cursor, not one per request.");
        Assert.AreNotSame(System.Windows.Forms.Cursors.Default, hidden);
        using var bitmap = new System.Drawing.Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        {
            graphics.Clear(System.Drawing.Color.White);
            hidden.Draw(graphics, new System.Drawing.Rectangle(0, 0, 32, 32));
        }
        for (var y = 0; y < 32; y++)
            for (var x = 0; x < 32; x++)
                Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(x, y).ToArgb(), $"Pixel {x},{y} stays untouched.");
    }
}
