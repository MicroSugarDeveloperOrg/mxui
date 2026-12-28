using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleEditableRows : DrawingStack
{
    public RenderSampleEditableRows(bool hierarchical)
    {
        Spacing = 8;
        var rows = new Rows(hierarchical);
        var editable = true;
        var selection = new DrawingTextBlock();
        selection.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<Rows, string>(
            rows, static model => model.Selection, nameof(Rows.Selection)));

        var toggle = new DrawingButton { Content = "切换行模板", Focusable = false };
        DrawingControl selector;
        if (hierarchical)
        {
            var editTree = new DrawingTreeDataTemplate(CreateEditorRow, static item => ((Row)item!).Children,
                typeof(Row), [nameof(Row.Children)]);
            var labelTree = new DrawingTreeDataTemplate(item => new DrawingTextBlock { Text = ((Row)item!).Label },
                static item => ((Row)item!).Children, typeof(Row), [nameof(Row.Children)]);
            var tree = new DrawingTreeView
            {
                AutomationName = "可编辑树", Height = 260, ItemExtent = 48,
                ItemsSource = new[] { rows.Parent }, ItemTemplate = editTree,
                SemanticItemNameSelector = static item => ((Row)item!).Label
            };
            tree.SetBinding(DrawingTreeView.SelectedItemProperty, new TypedBinding<Rows, object?>(
                rows, static model => model.Selected, nameof(Rows.Selected), BindingMode.TwoWay,
                static (model, item) => model.Selected = item));
            tree.SetIsExpanded(rows.Parent, true);
            toggle.Command = new Command(() => { editable = !editable; tree.ItemTemplate = editable ? editTree : labelTree; });
            selector = tree;
        }
        else
        {
            var activeTemplate = new DrawingDataTemplate(CreateEditorRow);
            var passiveTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = ((Row)item!).Label });
            var list = new DrawingListBox
            {
                AutomationName = "可编辑列表", Height = 260, ItemExtent = 48,
                ItemsSource = rows.Parent.Children, ItemTemplate = activeTemplate,
                SemanticItemNameSelector = static item => ((Row)item!).Label
            };
            list.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<Rows, object?>(
                rows, static model => model.Selected, nameof(Rows.Selected), BindingMode.TwoWay,
                static (model, item) => model.Selected = item));
            toggle.Command = new Command(() => { editable = !editable; list.ItemTemplate = editable ? activeTemplate : passiveTemplate; });
            selector = list;
        }
        Children.Add(toggle);
        Children.Add(selection);
        Children.Add(selector);
        Children.Add(new DrawingButton { Content = "行编辑后的操作" });
    }

    private static readonly string[] Priorities = ["普通", "优先", "紧急"];

    private static DrawingGrid CreateEditorRow(object? item)
    {
        var row = (Row)item!;
        var grid = new DrawingGrid { ColumnSpacing = 10, Margin = new Thickness(4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Pixels(125)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Pixels(190)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Pixels(140)));
        var label = new DrawingTextBlock { Text = row.Label, VerticalAlignment = VerticalAlignment.Center };
        var editor = new DrawingTextBox { AutomationName = "编辑 " + row.Label, Height = 32 };
        editor.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<Row, string>(
            row, static model => model.Text, nameof(Row.Text), BindingMode.TwoWay, static (model, text) => model.Text = text));
        var fields = new DrawingStack { Children = { editor }, VerticalAlignment = VerticalAlignment.Center };
        DrawingGrid.SetColumn(fields, 1);
        var commands = new DrawingCommandBar { AutomationName = "行命令 " + row.Label, Height = 32, VerticalAlignment = VerticalAlignment.Center };
        commands.PrimaryCommands.Add(new DrawingButton { Content = "重置", AutomationName = "重置 " + row.Label,
            Command = row.Reset, Height = 30, Width = 56 });
        var mark = new DrawingCommandBarToggleButton { Label = "标记", AutomationName = "标记 " + row.Label, Height = 30, Width = 56 };
        mark.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<Row, bool?>(
            row, static model => model.IsMarked, nameof(Row.IsMarked), BindingMode.TwoWay, static (model, value) => model.IsMarked = value));
        commands.PrimaryCommands.Add(mark);
        commands.SecondaryCommands.Add(new DrawingCommandBarButton { Label = "填写草稿", AutomationName = "填写草稿 " + row.Label,
            Command = new Command(() => row.Text = row.Label + " 已填写") });
        DrawingGrid.SetColumn(commands, 2);

        var priority = new DrawingComboBox { ItemsSource = Priorities, Height = 32, VerticalAlignment = VerticalAlignment.Center };
        DrawingAutomation.SetName(priority, "优先级 " + row.Label);
        priority.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<Row, object?>(
            row, static model => model.Priority, nameof(Row.Priority), BindingMode.TwoWay, static (model, value) => model.Priority = value));
        DrawingGrid.SetColumn(priority, 3);
        grid.Children.Add(label);
        grid.Children.Add(fields);
        grid.Children.Add(commands);
        grid.Children.Add(priority);
        return grid;
    }

    private sealed class Rows : BindableObject
    {
        private object? _selected;
        public Row Parent { get; }
        public object? Selected
        {
            get => _selected;
            set { if (SetProperty(ref _selected, value)) RaisePropertyChanged(nameof(Selection)); }
        }
        public string Selection => "行选择：" + (Selected is Row row ? row.Label : "无");

        public Rows(bool hierarchical)
        {
            var prefix = hierarchical ? "树节点" : "列表项";
            Parent = new Row("父节点", Enumerable.Range(1, 2_000)
                .Select(index => new Row(FormattableString.Invariant($"{prefix} {index:0000}"))).ToArray());
        }
    }

    private sealed class Row : BindableObject
    {
        private string _text;
        private object? _priority = Priorities[0];
        private bool? _isMarked = false;
        public Row(string label, Row[]? children = null)
        {
            Label = label;
            Children = children ?? Array.Empty<Row>();
            _text = label;
            Reset = new Command(() => Text = Label + " 已重置");
        }
        public string Label { get; }
        public Row[] Children { get; }
        public Command Reset { get; }
        public string Text { get => _text; set => SetProperty(ref _text, value); }
        public object? Priority { get => _priority; set => SetProperty(ref _priority, value); }
        public bool? IsMarked { get => _isMarked; set => SetProperty(ref _isMarked, value); }
    }
}
