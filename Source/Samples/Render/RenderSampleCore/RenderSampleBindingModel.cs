using System.ComponentModel;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>x:DataType discovers these paths and the static converter without a symbols file.</summary>
public sealed class RenderSampleBindingModel : INotifyPropertyChanged
{
    private Brush? accent = new SolidColorBrush(Colors.DodgerBlue);
    public Brush? Accent
    {
        get => accent;
        set { accent = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Accent))); }
    }
    public ImageSource? Icon { get; set; }
    private IList<ColumnDefinition> columns = new ColumnDefinitionCollection { new(GridLength.Pixels(120)), new(GridLength.Star(1)) };
    public IList<ColumnDefinition> Columns
    {
        get => columns;
        set { columns = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Columns))); }
    }
    private GridLength trackHeight = GridLength.Pixels(28);
    public GridLength TrackHeight
    {
        get => trackHeight;
        set { trackHeight = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TrackHeight))); }
    }
    private int gridStep;
    public void AdvanceGrid()
    {
        switch (gridStep++ % 3)
        {
            case 0: Columns[0].Width = GridLength.Pixels(180); TrackHeight = GridLength.Pixels(40); break;
            case 1: Columns.Add(new ColumnDefinition(GridLength.Star(1))); break;
            default: Columns = new ColumnDefinitionCollection { new(GridLength.Pixels(120)), new(GridLength.Star(1)) }; TrackHeight = GridLength.Pixels(28); break;
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public void ToggleAccent() => Accent = Accent is null ? new SolidColorBrush(Colors.DodgerBlue) : null;
}

public static class RenderSampleBindingConverters
{
    public static Brush? Identity(Brush? value) => value;
}
