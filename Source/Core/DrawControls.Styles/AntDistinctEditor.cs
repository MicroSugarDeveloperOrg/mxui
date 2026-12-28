using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Data;
using System.Windows.Input;
using Session = MicroSugar.Mxui.DrawControls.DrawingDataGridDistinctFilterSession;
using Item = MicroSugar.Mxui.DrawControls.DrawingDataGridDistinctFilterItem;

namespace MicroSugar.Mxui.DrawControls.Styles;

internal static class AntDistinctEditor
{
    internal static readonly DrawingDataTemplate Selection = new(value => Create((Session)value!, false));
    internal static readonly DrawingDataTemplate Matches = new(value => Create((Session)value!, true));

    private static DrawingGrid Create(Session session, bool matches)
    {
        var panel = new DrawingGrid { Width = 280, RowSpacing = 6, ColumnSpacing = 6 };
        panel.ColumnDefinitions.Add(new(GridLength.Star(1)));
        panel.ColumnDefinitions.Add(new(GridLength.Auto));
        panel.ColumnDefinitions.Add(new(GridLength.Auto));
        for (int row = 0; row < 6; row++)
            panel.RowDefinitions.Add(row == 2
                ? new RowDefinition(GridLength.Star(1)) { MinHeight = 96 }
                : new RowDefinition(GridLength.Auto));

        void Place(DrawingElement element, int row, int column = 0, int span = 3)
        {
            DrawingGrid.SetRow(element, row);
            DrawingGrid.SetColumn(element, column);
            DrawingGrid.SetColumnSpan(element, span);
            panel.Children.Add(element);
        }

        var search = new DrawingTextBox();
        DrawingControlText.SetPlaceholderKey(search, "Grid.Filter.Value");
        DrawingControlText.SetAutomationNameKey(search, "Grid.Filter.Value");
        search.SetBinding(DrawingTextBox.TextProperty, new DrawingDataContextBinding(
            new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.TwoWay, updateSourceTrigger: UpdateSourceTrigger.PropertyChanged),
            new DrawingBindingPathSegment(typeof(Session), s => ((Session)s).Search, nameof(Session.Search),
                (s, v) => ((Session)s).Search = (string?)v ?? "")));
        Place(search, 0);
        var all = new DrawingCheckBox { IsThreeState = false };
        DrawingControlText.SetContentKey(all, "Text.SelectAll");
        all.SetBinding(DrawingToggleButton.IsCheckedProperty, new DrawingDataContextBinding(
            new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.TwoWay),
            new DrawingBindingPathSegment(typeof(Session), s => ((Session)s).AreAllMatchesChecked, nameof(Session.AreAllMatchesChecked),
                (s, _) =>
                {
                    var draft = (Session)s;
                    (draft.AreAllMatchesChecked == true ? draft.ClearMatches : draft.SelectMatches).Execute(null);
                })));
        Place(all, 1);
        Place(new DrawingListBox
        {
            ItemsSource = session.Values,
            ItemTemplate = new DrawingDataTemplate(value =>
            {
                var check = new DrawingCheckBox { Content = ((Item)value!).Label };
                check.SetBinding(DrawingToggleButton.IsCheckedProperty, new DrawingDataContextBinding(
                    new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.TwoWay),
                    new DrawingBindingPathSegment(typeof(Item), i => ((Item)i).IsChecked, nameof(Item.IsChecked),
                        (i, v) => ((Item)i).IsChecked = v is true)));
                return check;
            })
        }, 2);
        var error = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap };
        error.SetBinding(DrawingTextBlock.TextProperty, new DrawingDataContextBinding(
            new DrawingBindingValueOptions(false, null, false, null),
            new DrawingBindingPathSegment(typeof(Session), s => ((Session)s).Error ?? "", nameof(Session.Error))));
        Place(error, 4);

        DrawingButton Button(string key, ICommand command)
        {
            var button = new DrawingButton { Command = command };
            DrawingControlText.SetContentKey(button, key);
            return button;
        }

        void PageAction(string key, ICommand command)
        {
            var button = Button(key, command);
            void RefreshVisibility(object? sender, EventArgs args) => button.IsVisible = command.CanExecute(null);
            command.CanExecuteChanged += RefreshVisibility;
            button.Disposed += (_, _) => command.CanExecuteChanged -= RefreshVisibility;
            RefreshVisibility(null, EventArgs.Empty);
            Place(button, 3);
        }

        PageAction("Grid.Filter.More", session.LoadNextPage);
        PageAction("Documents.Retry", session.Retry);
        var clear = Button("Grid.Filter.Clear", session.ClearFilter);
        clear.HorizontalAlignment = HorizontalAlignment.Left;
        Place(clear, 5, 0, 1);
        Place(Button("Common.Ok", matches ? session.ApplyMatches : session.ApplySelection), 5, 1, 1);
        Place(Button("Common.Cancel", session.Cancel), 5, 2, 1);
        return panel;
    }
}
