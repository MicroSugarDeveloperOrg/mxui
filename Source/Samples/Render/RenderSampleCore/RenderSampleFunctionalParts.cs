using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleFunctionalParts
{
    public RenderSampleFunctionalParts()
    {
        InitializeModule();
        List.ItemsSource = Enumerable.Range(0, 10000).Select(index => "Row " + index).ToArray();
        List.SelectionChanged += (_, _) => Status.Text = "Selected row=" + List.SelectedIndex;
        var branch = new DrawingTreeViewItem { Header = "Shared tree branch", IsExpanded = true };
        branch.Items.Add(new DrawingTreeViewItem { Header = "Child A" });
        branch.Items.Add(new DrawingTreeViewItem { Header = "Child B" });
        Tree.Items.Add(branch); Tree.Items.Add(new DrawingTreeViewItem { Header = "Move target" });
        Tree.SelectionChanged += (_, _) => Status.Text = "Tree selected=" + (Tree.SelectedItem as DrawingTreeViewItem)?.Header;
        Paging.PageChanged += (_, _) => Status.Text = "Page=" + Paging.CurrentPage;
        Table.Columns.Add(new DrawingDataGridTextColumn { Header = "Name", Width = GridLength.Pixels(200),
            Binding = new DrawingDataGridValueAccessor<PresenterRow, string>(row => row.Name, (row, value) => row.Name = value, DrawingDataGridValueParsers.String, nameof(PresenterRow.Name)) });
        Table.Columns.Add(new DrawingDataGridTextColumn { Header = "Value", Width = GridLength.Pixels(700),
            Binding = new DrawingDataGridValueAccessor<PresenterRow, int>(row => row.Value, (row, value) => row.Value = value, DrawingDataGridValueParsers.Int32, nameof(PresenterRow.Value)) });
        Table.ItemsSource = Enumerable.Range(0, 1000).Select(index => new PresenterRow { Name = "Shared row " + index, Value = index }).ToArray();
        Table.CellEditEnded += (_, _) => Status.Text = "Independent table edit committed";
        Tabs.ItemsSource = new[] { "Alpha", "Beta", "Gamma" }; Tabs.SelectedIndex = 0;
        Calendar.SelectedDatesChanged += (_, _) => Status.Text = "Selected date=" + Calendar.SelectedDate;
        foreach (var item in Menu.Items.OfType<DrawingMenuItem>()) item.Click += (_, _) => Status.Text = "Menu=" + item.Header;
        ContextAction.Click += (_, _) => Status.Text = "Context action invoked";
        OpenMenu.Click += (_, _) => ContextActions.Open(OpenMenu);
    }
    public sealed class PresenterRow { public string Name { get; set; } = ""; public int Value { get; set; } }
}
