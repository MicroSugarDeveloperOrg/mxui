using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Ordered application styles. Entries cannot be null.</summary>
public class DrawingStyleCollection : ObservableCollection<IDrawingStyle>
{
    protected override void InsertItem(int index, IDrawingStyle item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); base.InsertItem(index, item); }
    protected override void SetItem(int index, IDrawingStyle item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); base.SetItem(index, item); }
}
