using System.Drawing;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.WinForms;
using WinButton = System.Windows.Forms.Button;
using WinLabel = System.Windows.Forms.Label;
using WinTextBox = System.Windows.Forms.TextBox;
using Button = MicroSugar.Mxui.Button;
using TextBox = MicroSugar.Mxui.TextBox;
using Color = System.Drawing.Color;

namespace WinForms.ContractTests;

/// <summary>Native controls in an area with its own light or dark variant.</summary>
[TestClass]
[DoNotParallelize]
public sealed class NativeThemeScopeTests
{
    [TestMethod]
    [Timeout(60000)]
    public void NativeControlsTakeTheColorsOfTheirAreaAndGiveThemBack() => WindowDialogNativeTests.RunLoop(async window =>
    {
        var text = new TextBlock { Text = "Text" }; var box = new TextBox { Text = "Input" }; var button = new Button();
        var area = new StackPanel(); area.Children.Add(text); area.Children.Add(box); area.Children.Add(button);
        window.Content = area; await Task.Delay(50);
        var label = ((PlatformView<WinLabel>)text.Handler!.PlatformView!).View!;
        var input = ((PlatformView<WinTextBox>)box.Handler!.PlatformView!).View!;
        var native = ((PlatformView<WinButton>)button.Handler!.PlatformView!).View!;
        var before = (label.ForeColor, input.ForeColor, input.BackColor, native.ForeColor, native.BackColor);

        area.RequestedThemeVariant = ThemeVariant.Dark;
        foreach (var color in new[] { label.ForeColor, input.ForeColor, native.ForeColor }) Assert.IsGreaterThan(.8f, color.GetBrightness());
        foreach (var color in new[] { input.BackColor, native.BackColor }) Assert.IsLessThan(.3f, color.GetBrightness());

        text.Foreground = Colors.Red; Assert.AreEqual(Color.FromArgb(255, 255, 0, 0).ToArgb(), label.ForeColor.ToArgb());
        area.RequestedThemeVariant = ThemeVariant.Light;
        Assert.AreEqual(Color.FromArgb(255, 255, 0, 0).ToArgb(), label.ForeColor.ToArgb(), "A color of the application has priority.");
        Assert.IsLessThan(.2f, input.ForeColor.GetBrightness());
        text.Foreground = null; Assert.IsLessThan(.2f, label.ForeColor.GetBrightness(), "Without its own color the text uses the area again.");

        area.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(before, (label.ForeColor, input.ForeColor, input.BackColor, native.ForeColor, native.BackColor));
    });
}
