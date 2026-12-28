using System.ComponentModel;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>One shared control-library page used by native and optional Skia hosts.</summary>
public partial class RenderSampleControlLibrary
{
    public RenderSampleChoiceModel Model { get; } = new();
    public RenderSampleControlLibrary()
    {
        InitializeModule();
        DataContext = Model;
        Choices.SelectionChanged += (_, _) => UpdateSelectionSummary();
        AddChoice.Click += (_, _) => Model.Choices.Add("New choice " + (Model.Choices.Count + 1));
        RemoveChoices.Click += (_, _) =>
        {
            foreach (var index in Choices.SelectedIndexes.Reverse().ToArray()) Model.Choices.RemoveAt(index);
        };
        UpdateSelectionSummary();
        LocalDark.IsCheckedChanged += (_, _) =>
        {
            LibraryPanel.RequestedThemeVariant =
                LocalDark.IsChecked == true ? MicroSugar.Mxui.ThemeVariant.Dark : MicroSugar.Mxui.ThemeVariant.Default;
            Resources["markup.accent"] = new MicroSugar.Mxui.Media.SolidColorBrush(
                LocalDark.IsChecked == true ? MicroSugar.Mxui.Media.Color.FromRgb(105, 177, 255) : MicroSugar.Mxui.Media.Color.FromRgb(22, 119, 255));
            if (Resources["markup.accent"] is MicroSugar.Mxui.Media.Brush accent) RenderSamplePalette.Current.Accent = accent;
        };
    }
    private void UpdateSelectionSummary() => SelectionSummary.Text = "Selected: " +
        (Choices.SelectedItems.Count == 0 ? "none" : string.Join(", ", Choices.SelectedItems));
}

public sealed class RenderSampleChoiceModel : INotifyPropertyChanged
{
    private bool? _enabled = false;
    public bool? Enabled
    {
        get => _enabled;
        set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(Enabled))); }
    }
    public RenderSampleChoice Choice { get; } = new("Data-template content");
    public ObservableCollection<string> Choices { get; } = new(Enumerable.Range(1, 25).Select(index => "Choice " + index));
    private int _selectedChoiceIndex = 1;
    public int SelectedChoiceIndex
    {
        get => _selectedChoiceIndex;
        set { if (_selectedChoiceIndex == value) return; _selectedChoiceIndex = value; PropertyChanged?.Invoke(this, new(nameof(SelectedChoiceIndex))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record RenderSampleChoice(string Caption);

public static class RenderSampleChoiceTemplate
{
    // Discovered from source by the build compiler; no user-provided symbol file.
    public static IDrawingDataTemplate Create() => new DrawingDataTemplate(value =>
    {
        var text = new DrawingTextBlock { Text = (value as RenderSampleChoice)?.Caption };
        text.SetDynamicResource(DrawingTextBlock.ForegroundProperty, "antd.text-light");
        return text;
    });
}

/// <summary>Symbol-free attached-property extension used by the scoped template example.</summary>
public static class RenderSampleButtonAssists
{
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingControl, MicroSugar.Mxui.Media.Brush?> HoverBrushProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingControl, MicroSugar.Mxui.Media.Brush?>.CreateAttached("HoverBrush", null);
    public static MicroSugar.Mxui.Media.Brush? GetHoverBrush(DrawingControl target) => target.GetValue(HoverBrushProperty);
    public static void SetHoverBrush(DrawingControl target, MicroSugar.Mxui.Media.Brush? value) => target.SetValue(HoverBrushProperty, value);
}
public static class RenderSamplePalette
{
    public static RenderSamplePaletteValues Current { get; } = new();
}
public sealed class RenderSamplePaletteValues : INotifyPropertyChanged
{
    private MicroSugar.Mxui.Media.Brush _accent = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Color.FromRgb(22, 119, 255));
    public MicroSugar.Mxui.Media.Brush Accent
    { get => _accent; set { _accent = value; PropertyChanged?.Invoke(this, new(nameof(Accent))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
