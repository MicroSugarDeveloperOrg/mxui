using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod, DataRow(SecondEngine.On)]
    public void DataGridStatusTextFollowsGlobalLocalAndOverriddenThemeBrush(bool skia)
    {
        using var frame = new InputRasterFixture(skia);
        var sample = new RenderSampleDataGrid();
        frame.Scene.Content = sample;

        void Check(string expected)
        {
            frame.Paint();
            var labels = SelectWalk(sample.Table).OfType<DrawingTextBlock>()
                .Where(text => text.StyleClasses.Contains("grid-status")).ToArray();
            Assert.IsGreaterThan(0, labels.Length, "The real status-cell template must be realized.");
            foreach (var label in labels)
            {
                Assert.IsInstanceOfType<SolidColorBrush>(label.Foreground);
                Assert.AreEqual(Color.FromHtml(expected), ((SolidColorBrush)label.Foreground!).Color);
            }
        }

        frame.Scene.RequestedThemeVariant = ThemeVariant.Light; Check("#1677ff");
        var template = sample.Table.TemplateRoot;
        frame.Scene.RequestedThemeVariant = ThemeVariant.Dark; Check("#1668dc");
        sample.RequestedThemeVariant = ThemeVariant.Light; Check("#1677ff");
        Assert.AreEqual(ThemeVariant.Dark, frame.Scene.ActualThemeVariant, "Local switching must not change the scene theme.");
        sample.RequestedThemeVariant = ThemeVariant.Dark; Check("#1668dc");
        frame.Scene.Resources["antd.primary"] = new SolidColorBrush(Color.FromHtml("#722ed1"));
        Check("#722ed1");
        Assert.AreSame(template, sample.Table.TemplateRoot, "Theme brush changes must not replace the grid template.");
        sample.Table.ScrollTo(0, 306); Check("#722ed1");
        sample.Table.ScrollTo(0, 0); Check("#722ed1");
    }
}
