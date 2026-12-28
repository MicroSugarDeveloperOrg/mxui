using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.AotSmoke;

internal static class ThemeAlgorithmSmoke
{
    public static void Verify()
    {
        var algorithm = new ThemeAlgorithmPipeline<AntDesignSeed>(new AntDesignThemeAlgorithm());
        var light = algorithm.Generate(AntDesignSeed.Default, new(ThemeVariant.Light));
        var dark = algorithm.Generate(AntDesignSeed.Default, new(ThemeVariant.Dark));
        if (light.Get(AntDesignTokens.Primary) != Color.FromHtml("#1677ff") || dark.Get(AntDesignTokens.Primary) != Color.FromHtml("#1668dc"))
            throw new InvalidOperationException("Typed palette generation failed under AOT.");
        using var scene = new DrawingScene(null);
        using var sample = new RenderSampleAlgorithmThemes(); scene.Children.Add(sample);
        var button = (DrawingButton)sample.AntPreview.Children[0];
        var editor = (DrawingTextBox)sample.AntPreview.Children[1]; editor.SelectText(1, 3);
        var root = button.TemplateRoot; var selection = editor.Selection; var text = editor.Text;
        sample.ToggleOverride(); sample.SetPrimary(Color.FromHtml("#722ed1"));
        if (!sample.AntTheme.Resources.TryFindResource("antd.primary", "dark", out var overridden) || !Equals(overridden, Brushes.Red))
            throw new InvalidOperationException("AOT seed update overwrote user resources.");
        sample.ToggleOverride(); sample.RequestedThemeVariant = ThemeVariant.Dark;
        if (!ReferenceEquals(root, button.TemplateRoot) || editor.Selection != selection || editor.Text != text)
            throw new InvalidOperationException("AOT palette update recreated a template or changed editing state.");
        if (sample.StudioTheme.Resources.TryFindResource("antd.primary", out _))
            throw new InvalidOperationException("Third-party theme depends on Ant resources.");
        sample.SetPrimary(Color.FromHtml("#fa8c16"));
        if (!sample.StudioTheme.Resources.TryFindResource("studio.brand", "light", out var brand))
            throw new InvalidOperationException("Third-party typed mapper failed under AOT.");
        // Algorithm outputs remain managed immutable data; the software renderer consumes them normally.
        // No GPU surface, context, upload or global render-mode mutation is involved in theme updates.
        var color = ((SolidColorBrush)brand!).Color;
        var pixels = MicroSugar.Mxui.ContractTests.TestSnapshots.Capture(8, 8, context =>
            context.FillRectangle(new Rect(0, 0, 8, 8), color)).CopyRgba32Pixels();
        if (pixels[0] != color.R || pixels[1] != color.G || pixels[2] != color.B || pixels[3] != 255)
            throw new InvalidOperationException("AOT generated colors failed software rendering.");
        using var controls = new DrawingScene(null);
        using var style = AntDesignStyles.Attach(controls);
        var picker = new DrawingColorPicker(); var view = new DrawingColorView();
        controls.Children.Add(picker); controls.Children.Add(view);
        picker.SetHsv(240, 1, 1);
        view.SetHsv(120, .8, 0, .5);
        var spectrum = view.TemplateNameScope!.Get<DrawingColorSpectrum>("PART_Spectrum");
        if (picker.SelectedColor != Colors.Blue || spectrum.Hue != 120 || spectrum.Saturation != .8)
            throw new InvalidOperationException("AOT color editing or generated templates failed.");
        spectrum.SetPosition(.8, 1);
        if (view.SelectedColor.G <= view.SelectedColor.R || view.SelectedColor.A != 128)
            throw new InvalidOperationException("AOT spectrum and color view did not synchronize.");
        picker.Editor.Theme = new DrawingControlTheme(typeof(DrawingColorView), template: new DrawingControlTemplate(_ => new DrawingBorder()));
        picker.SetHsv(0, 1, 1);
        if (picker.SelectedColor != Colors.Red) throw new InvalidOperationException("AOT third-party color template failed.");
    }
}
