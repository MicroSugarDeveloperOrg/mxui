using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>The exact same live theme sample is used by software, native GPU, Skia and browser hosts.</summary>
public sealed class RenderSampleAlgorithmThemes : DrawingStack
{
    public AntDesignTheme AntTheme { get; }
    private readonly IMxuiApplication? _application;
    public StudioTheme StudioTheme { get; } = new();
    public DrawingStack AntPreview { get; } = new() { Spacing = 10 };
    public DrawingStack StudioPreview { get; } = new() { Spacing = 10 };
    public RenderSampleAlgorithmThemes() : this(MxuiApplication.SharedApplication) { }
    public RenderSampleAlgorithmThemes(IMxuiApplication? application)
    {
        _application = application;
        AntTheme = application?.Styles.OfType<AntDesignTheme>().LastOrDefault() ?? new AntDesignTheme();
        if (application is not null && !application.Styles.Contains(AntTheme)) application.Styles.Add(AntTheme);
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "输入主色同时生成明暗快照。全局 Ant Design 配色立即更新所有页面；Studio 预览使用独立公共契约算法；切换不重建模板或改变绘制模式。", Wrapping = MicroSugar.Mxui.Rendering.TextLayoutWrapping.Wrap });
        var status = new DrawingTextBlock();
        var picker = new DrawingColorPicker { SelectedColor = AntTheme.Seed.Primary, Palette = AntDesignPalette.CreatePresetPalette() };
        picker.Editor.IsAlphaVisible = false;
        picker.ColorChanged += (_, _) =>
        {
            if (picker.SelectedColor.A != 255) { status.Text = "主题主色需要不透明颜色，保留原配色。"; return; }
            SetPrimary(picker.SelectedColor); status.Text = "已更新全局配色。";
        };
        Children.Add(picker);
        var input = new DrawingTextBox { Text = "#722ed1", Placeholder = "输入不透明主色，如 #722ed1", Height = 44 };
        Children.Add(input);
        AddAction("应用输入的主色", () =>
        {
            try { SetPrimary(Color.FromHtml(input.Text)); status.Text = "已发布完整明暗配色。"; }
            catch (Exception error) when (error is FormatException or ArgumentException or OverflowException)
            { status.Text = "颜色无效，保留原配色：" + error.Message; }
        });
        Children.Add(status);
        foreach (var hex in new[] { "#1677ff", "#722ed1", "#fa8c16" })
        {
            var seed = Color.FromHtml(hex);
            AddAction("主色 " + hex, () => SetPrimary(seed));
        }
        AddAction("切换全局明暗", () =>
        {
            var current = _application?.ActualThemeVariant ?? RequestedThemeVariant;
            var variant = Equals(current, MicroSugar.Mxui.ThemeVariant.Dark) ? MicroSugar.Mxui.ThemeVariant.Light : MicroSugar.Mxui.ThemeVariant.Dark;
            if (_application is not null) _application.RequestedThemeVariant = variant; else RequestedThemeVariant = variant;
        });
        AddAction("跟随系统主题", () => { if (_application is not null) _application.RequestedThemeVariant = MicroSugar.Mxui.ThemeVariant.Default; else RequestedThemeVariant = MicroSugar.Mxui.ThemeVariant.Default; });
        AddAction("切换用户主色覆盖（红色）", ToggleOverride);
        if (_application is null) AntPreview.Styles.Add(AntTheme);
        var primary = new DrawingButton { Content = "Ant Design：主色 / Hover / Active", Height = 44 }; primary.StyleClasses.Add("primary");
        AntPreview.Children.Add(primary);
        AntPreview.Children.Add(new DrawingTextBox { Text = "切换配色时保留文本、光标和选区", Height = 44 });
        AntPreview.Children.Add(new DrawingButton { Content = "局部覆盖：绿色不受主色变化影响", Background = Brushes.Green, Height = 44 });
        Children.Add(AntPreview);
        StudioPreview.Styles.Add(StudioTheme);
        var studio = new DrawingButton { Content = "Studio：HSL 与对比度算法", Height = 44 };
        studio.SetDynamicResource(DrawingElement.BackgroundProperty, "studio.brand");
        studio.SetDynamicResource(DrawingButton.ForegroundProperty, "studio.ink");
        StudioPreview.Children.Add(studio);
        StudioPreview.SetDynamicResource(DrawingElement.BackgroundProperty, "studio.surface");
        Children.Add(StudioPreview);
    }
    public void SetPrimary(Color color)
    {
        AntTheme.Seed = AntTheme.Seed.WithPrimary(color);
        StudioTheme.Seed = color;
    }
    public void ToggleOverride()
    {
        if (AntTheme.Overrides.ContainsKey("antd.primary")) AntTheme.Overrides.Remove("antd.primary");
        else AntTheme.Overrides["antd.primary"] = Brushes.Red;
    }
    private void AddAction(string caption, Action action)
    {
        var button = new DrawingButton { Content = caption, Height = 44 };
        button.Click += (_, _) => action(); Children.Add(button);
    }
}
