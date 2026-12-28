using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Shared Native/Skia component pages; only the requested section participates in layout.</summary>
public partial class RenderSampleValueControls
{
    private readonly ObservableCollection<string> _choices = new() { "北京", "上海", "广州", "深圳", "杭州" };
    private readonly ObservableCollection<DrawingTabItem> _tabs = new();
    private int _nextChoice = 1, _nextTab = 1;
    public RenderSampleValueControls(int section = 0)
    {
        InitializeModule();
        if (section == 0) { ComboExamples.Children.Clear(); ComboExamples.Children.Add(new RenderSampleSelects()); }
        if (section == 2) { SliderExamples.Children.Clear(); SliderExamples.Children.Add(new RenderSampleAntRanges(1)); }
        if (section == 3) { ProgressExamples.Children.Clear(); ProgressExamples.Children.Add(new RenderSampleAntRanges(2)); }
        var sections = new DrawingElement[] { ComboExamples, ExpanderExamples, SliderExamples, ProgressExamples, TabExamples };
        for (var i = 0; i < sections.Length; i++)
        {
            sections[i].IsVisible = i == section;
            // Hidden controls still participate in ancestry/theme attachment.
            // Generated children remain owned and disposed by this XAML page.
            if (i != section) ControlLayout.Children.Remove(sections[i]);
        }
        BusyProgress.IsIndeterminate = section == 3;
        PrimaryCombo.ItemsSource = _choices;
        EditableCity.ItemsSource = _choices;
        AutoCompleteCity.ItemsSource = _choices;
        AsyncCity.SuggestionProvider = new CitySuggestions();
        foreach (var box in new[] { EditableCity, AutoCompleteCity, AsyncCity })
            box.SuggestionChosen += (_, _) => ControlStatus.Text = $"Text={box.Text}; SelectedIndex={box.SelectedIndex}; Suggestion={box.SelectedSuggestion}";
        LargeCombo.ItemsSource = Enumerable.Range(1, 5000).Select(i => "选项 " + i).ToArray();
        PrimaryCombo.SelectionChanged += (_, _) => ControlStatus.Text = $"SelectedIndex={PrimaryCombo.SelectedIndex}; SelectedItem={PrimaryCombo.SelectedItem}";
        AddChoice.Click += (_, _) => _choices.Add("新增选项 " + _nextChoice++);
        RemoveChoice.Click += (_, _) => { if (PrimaryCombo.SelectedIndex >= 0) _choices.RemoveAt(PrimaryCombo.SelectedIndex); };
        PrimaryExpander.Expanded += (_, _) => ControlStatus.Text = "展开；输入框内容保留。";
        PrimaryExpander.Collapsed += (_, _) => ControlStatus.Text = "折叠；内容不再参与布局。";
        foreach (var slider in Walk(SliderExamples).OfType<DrawingSlider>())
            slider.ValueChanged += (_, _) => ControlStatus.Text = $"Value={slider.Value:0.##}";
        AdvanceProgress.Click += (_, _) => PrimaryProgress.Value = PrimaryProgress.Value >= 100 ? 0 : PrimaryProgress.Value + 10;
        ToggleBusy.Click += (_, _) => BusyProgress.IsIndeterminate = !BusyProgress.IsIndeterminate;
        PrimaryTabs.HeaderTemplate = new DrawingDataTemplate(header => new DrawingTextBlock { Text = header?.ToString() ?? "" });
        PrimaryTabs.ItemsSource = _tabs;
        AddTab.Click += (_, _) => { CreateTab(); PrimaryTabs.SelectedIndex = _tabs.Count - 1; };
        RemoveTab.Click += (_, _) => { if (PrimaryTabs.SelectedIndex >= 0) _tabs.RemoveAt(PrimaryTabs.SelectedIndex); };
        PlaceTabs.Click += (_, _) => PrimaryTabs.TabStripPlacement = (Dock)(((int)PrimaryTabs.TabStripPlacement + 1) % 4);
        if (section == 4) { TabExamples.Children.Insert(1, new RenderSampleAntTabs()); CreateTab(); CreateTab(); CreateTab(); }
    }
    private static IEnumerable<IDrawingElement> Walk(IDrawingElement node)
    {
        yield return node;
        if (node is IDrawingContainer container) foreach (var child in container.Children) foreach (var item in Walk(child)) yield return item;
    }
    private void CreateTab()
    {
        var content = new DrawingStack { Spacing = 8 };
        var text = new DrawingTextBlock { Text = "标签页 " + _nextTab + "：输入值在切换页后保留。" };
        var input = new DrawingTextBox { Placeholder = "输入后切换到其他页，再切回来" };
        content.Children.Add(text); content.Children.Add(input);
        var tab = new DrawingTabItem { Header = "Tab " + _nextTab++, Content = content };
        _tabs.Add(tab);
    }
    sealed class CitySuggestions : IDrawingSuggestionProvider
    {
        public async Task<IReadOnlyList<object?>> SearchAsync(string text, CancellationToken cancellationToken)
        {
            await Task.Delay(200, cancellationToken);
            return new[] { "北京", "上海", "广州", "深圳", "杭州", "南京", "成都", "武汉" }
                .Where(city => city.Contains(text)).Cast<object?>().ToArray();
        }
    }
}
