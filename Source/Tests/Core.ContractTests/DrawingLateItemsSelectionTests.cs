using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingLateItemsSelectionTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void TwoWaySelectedItemSurvivesUntilTheItemsArrive(bool comboBox, bool initiallyEmptyCollection)
    {
        var expected = new Choice("Second");
        var model = new Model(expected);
        using DrawingListBox selector = comboBox ? new DrawingComboBox { TextSelector = static value => ((Choice)value!).Text } : new DrawingListBox();
        selector.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<Model, object?>(
            model, static m => m.Selected, nameof(Model.Selected), BindingMode.TwoWay, static (m, value) => m.Selected = value));

        var choices = new ObservableCollection<Choice>();
        if (initiallyEmptyCollection)
            selector.ItemsSource = choices;
        Assert.AreSame(expected, model.Selected, "The binding must not write null to the view model while the source is unresolved.");
        Assert.AreSame(expected, selector.SelectedItem, "The pending selection is retained before there is a matching index.");
        Assert.AreEqual(-1, selector.SelectedIndex);

        if (initiallyEmptyCollection)
        {
            choices.Add(new Choice("First"));
            Assert.AreEqual(-1, selector.SelectedIndex);
            Assert.AreSame(expected, model.Selected);
            choices.Add(expected);
        }
        else
        {
            selector.ItemsSource = new[] { new Choice("First"), expected };
        }

        Assert.AreEqual(1, selector.SelectedIndex);
        Assert.AreSame(expected, selector.SelectedItem);
        Assert.AreSame(expected, model.Selected);
        Assert.AreEqual(0, model.NullWrites);
        if (selector is DrawingComboBox combo)
            Assert.AreEqual("Second", combo.SelectionBoxItem);
    }

    [TestMethod]
    public void ComboBoxInAnItemTemplateResolvesTheAncestorsLateDataContext()
    {
        var expected = new Choice("Chosen");
        var model = new Model(expected);
        DrawingComboBox? selector = null;
        using var items = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                var row = (Model)item!;
                selector = new DrawingComboBox { TextSelector = static option => ((Choice)option!).Text };
                selector.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<Model, object?>(
                    row, static source => source.Selected, nameof(Model.Selected), BindingMode.TwoWay,
                    static (source, value) => source.Selected = value));
                selector.SetSourceBinding(DrawingListBox.ItemsSourceProperty, DrawingSourceReference.Ancestor<OptionsHost>(1, DrawingAncestorTree.Logical), null,
                    new DrawingBindingPathSegment(typeof(OptionsHost), static source => ((OptionsHost)source).DataContext, nameof(OptionsHost.DataContext)),
                    new DrawingBindingPathSegment(typeof(Options), static source => ((Options)source).Choices, nameof(Options.Choices)));
                return selector;
            }),
            ItemsSource = new[] { model }
        };
        using var host = new OptionsHost { Content = items };
        using var scene = new DrawingScene { Content = host };
        scene.Measure(540, 400);
        scene.Arrange(new Rect(0, 0, 540, 400));

        Assert.IsNotNull(selector);
        Assert.AreSame(expected, model.Selected);
        Assert.AreEqual(-1, selector.SelectedIndex);
        host.DataContext = new Options(new[] { new Choice("Ignored"), expected });
        scene.UpdateLayout();

        Assert.AreEqual(1, selector.SelectedIndex);
        Assert.AreEqual("Chosen", selector.SelectionBoxItem);
        Assert.AreSame(expected, model.Selected);
        Assert.AreEqual(0, model.NullWrites);
    }

    [TestMethod]
    public void ExplicitlyClearingThePendingSelectionDoesNotReselectAfterSourceArrives()
    {
        var requested = new Choice("Requested");
        using var selector = new DrawingListBox { SelectedItem = requested };
        selector.ClearSelection();
        selector.ItemsSource = new[] { requested };
        Assert.AreEqual(-1, selector.SelectedIndex);
        Assert.IsNull(selector.SelectedItem);
    }

    private sealed record Choice(string Text);
    private sealed record Options(Choice[] Choices);
    private sealed class OptionsHost : DrawingContentControl;

    private sealed class Model(object initial)
    {
        private object? _selected = initial;

        public int NullWrites { get; private set; }

        public object? Selected
        {
            get => _selected;
            set
            {
                if (value is null) NullWrites++;
                _selected = value;
            }
        }
    }
}
