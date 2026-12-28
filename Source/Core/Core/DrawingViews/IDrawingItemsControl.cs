using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Generates owned visual containers for a borrowed item sequence.</summary>
public interface IDrawingItemsControl : IDrawingStack
{
    IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    IDrawingItemsPanelTemplate? ItemsPanel { get; set; }
    int RealizationStart { get; }
    int RealizationCount { get; }
    void SetRealizationWindow(int start, int count);
    void RefreshItems();
}
