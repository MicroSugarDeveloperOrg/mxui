using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>One XAML page for native and optional Skia hosts; no backend-specific container logic.</summary>
public partial class RenderSampleItemsPanels
{
    public RenderSampleItemsPanels()
    {
        InitializeModule();
        var ordinary = OrdinaryList.ItemsPanel;
        var compact = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = 6 });
        VirtualList.ItemsSource = Enumerable.Range(0, 2000).Select(index => new CompatibilityCaption { Text = "Virtual row " + index }).ToArray();
        OrdinaryList.ItemsSource = Enumerable.Range(0, 12).Select(index => new CompatibilityCaption { Text = "Measured row " + index }).ToArray();
        VirtualList.SelectedIndex = 0; OrdinaryList.SelectedIndex = 0;
        // Two-part templates (compiled XAML): PART_ScrollViewer containing PART_ItemsPresenter.
        TwoPartList.Template = RenderSampleTwoPartListTemplate.Create();
        TwoPartList.ItemsSource = Enumerable.Range(0, 2000).Select(index => new CompatibilityCaption { Text = "Two-part row " + index }).ToArray();
        HeaderScrollList.Template = RenderSampleHeaderListTemplate.Create();
        HeaderScrollList.ItemsSource = Enumerable.Range(0, 12).Select(index => new CompatibilityCaption { Text = "Header list row " + index }).ToArray();
        TwoPartList.SelectedIndex = 0; HeaderScrollList.SelectedIndex = 0;
        ChangeGap.Click += (_, _) =>
        {
            if (Viewport(VirtualList)?.Items?.ItemsPanelRoot is DrawingVirtualizingStackPanel panel)
                panel.Spacing = panel.Spacing == 4 ? 12 : 4;
            VirtualList.ScrollIntoView(VirtualList.SelectedIndex >= 0 ? VirtualList.SelectedIndex : 0);
            UpdateStatus();
        };
        SwapPanel.Click += (_, _) =>
        {
            OrdinaryList.ItemsPanel = ReferenceEquals(OrdinaryList.ItemsPanel, ordinary) ? compact : ordinary;
            OrdinaryList.ScrollIntoView(OrdinaryList.SelectedIndex >= 0 ? OrdinaryList.SelectedIndex : 0);
            UpdateStatus();
        };
        SelectLast.Click += (_, _) =>
        {
            VirtualList.SelectedIndex = 1999; OrdinaryList.SelectedIndex = 11;
            VirtualList.ScrollIntoView(1999); OrdinaryList.ScrollIntoView(11);
            TwoPartList.SelectedIndex = 1999; TwoPartList.ScrollIntoView(1999);
            HeaderScrollList.SelectedIndex = 11; HeaderScrollList.ScrollIntoView(11);
            UpdateStatus();
        };
        VirtualList.SelectionChanged += (_, _) => UpdateStatus();
        OrdinaryList.SelectionChanged += (_, _) => UpdateStatus();
    }
    private static DrawingListBoxPresenter? Viewport(DrawingListBox list) => list.TemplateNameScope?.Find<DrawingListBoxPresenter>("PART_ItemsPresenter");
    private void UpdateStatus()
    {
        var left = Viewport(VirtualList)?.Items;
        var right = Viewport(OrdinaryList)?.Items;
        PanelStatus.Text = $"Realized {left?.ItemContainers.Count ?? 0}/2000 | {right?.ItemContainers.Count ?? 0}/12; " +
            $"right virtual={right?.IsVirtualizing}; selected={VirtualList.SelectedIndex}/{OrdinaryList.SelectedIndex}";
    }
}
