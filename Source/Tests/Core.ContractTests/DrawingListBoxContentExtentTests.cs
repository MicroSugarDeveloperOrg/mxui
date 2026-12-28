using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingListBoxContentExtentTests
{
    [TestMethod]
    public void EstimatesOptInAndRebuildsAfterSourceTemplateOrWidthChanges()
    {
        var source = new ObservableCollection<int>(new[] { 44, 52, 60 });
        using var list = MakeList(source);
        using var scene = new DrawingScene(null) { Content = list };
        using var theme = AntDesignStyles.Attach(scene);
        scene.OnLoaded();
        Layout(scene, 200, 360);
        var rows = GetPresenter(list).Items!;
        Assert.IsFalse(list.AutoEstimateItemExtent);
        Assert.AreEqual(96d, rows.TotalExtent);

        list.AutoEstimateItemExtent = true;
        Layout(scene, 200, 360);
        Layout(scene, 200, 360);
        Assert.AreEqual(156d, rows.TotalExtent, .01);
        Layout(scene, 100, 360);
        Assert.AreEqual(216d, rows.TotalExtent, .01);

        source.Insert(1, 72);
        source.RemoveAt(0);
        Layout(scene, 200, 360);
        Assert.AreEqual(184d, rows.TotalExtent, .01);
        source.Clear();
        source.Add(76);
        Layout(scene, 200, 360);
        Assert.AreEqual(76d, rows.TotalExtent, .01);

        list.ItemsSource = new[] { 68, 82 };
        list.ItemTemplate = new DrawingDataTemplate(item => new DrawingBorder { Height = (int)item! + 10 });
        Layout(scene, 200, 360);
        Assert.AreEqual(170d, rows.TotalExtent, .01);

        list.Template = PresenterTemplate();
        Layout(scene, 200, 360);
        var remounted = GetPresenter(list).Items!;
        Assert.AreNotSame(rows, remounted);
        Assert.AreEqual(170d, remounted.TotalExtent, .01);
        list.AutoEstimateItemExtent = false;
        Layout(scene, 200, 360);
        Assert.AreEqual(64d, remounted.TotalExtent, .01);
    }

    [TestMethod]
    public void UnseenTallRowsBecomeVisibleWithoutRealizingTheCollection()
    {
        const int itemCount = 200_000;
        const int target = 4_112;
        using var list = MakeList(Enumerable.Range(0, itemCount).Select(index => index % 3 == 0 ? 58 : 42).ToArray());
        list.AutoEstimateItemExtent = true;
        Layout(list, 220, 180);
        var presenter = GetPresenter(list);
        var rows = presenter.Items!;
        list.ScrollIntoView(target);
        Layout(list, 220, 180);
        var bounds = rows.GetItemBounds(target);
        Assert.IsTrue(bounds.Top >= presenter.VerticalOffset - .01);
        Assert.IsTrue(bounds.Bottom <= presenter.VerticalOffset + presenter.ViewportHeight + .01);
        Assert.IsLessThan(20, rows.ItemContainers.Count);

        var anchor = Enumerable.Range(rows.RealizationStart, rows.ItemContainers.Count)
            .First(index => rows.GetItemBounds(index).Bottom > presenter.VerticalOffset);
        var withinRow = presenter.VerticalOffset - rows.GetItemBounds(anchor).Top;
        Layout(list, 100, 180);
        Assert.AreEqual(withinRow, presenter.VerticalOffset - rows.GetItemBounds(anchor).Top, .01);
        Assert.IsLessThan(20, rows.ItemContainers.Count);
    }

    [TestMethod]
    public void FontChangesRecomputeRealizedExtent()
    {
        var fontRows = new List<FontRow>();
        using var list = new FixtureListBox
        {
            AutoEstimateItemExtent = true,
            FontSize = 14,
            ItemExtent = 32,
            ItemsSource = new[] { 1, 2, 3 },
            ItemTemplate = new DrawingDataTemplate(_ =>
            {
                var row = new FontRow();
                fontRows.Add(row);
                return row;
            }),
            Template = PresenterTemplate()
        };
        using var scene = new DrawingScene(null) { Content = list };
        using var theme = AntDesignStyles.Attach(scene);
        scene.OnLoaded();
        Layout(scene, 200, 360);
        Layout(scene, 200, 360);
        var rows = GetPresenter(list).Items!;
        var initial = rows.TotalExtent;
        Assert.IsGreaterThan(0d, initial);

        Assert.HasCount(3, fontRows);
        foreach (var row in fontRows) row.FontSize = 22;
        Layout(scene, 200, 360);
        Assert.AreEqual(initial + 24d, rows.TotalExtent, .01);
    }

    [TestMethod]
    public void ComboBoxKeepsABoundedPopupAndReopensWithTheSameOptIn()
    {
        using var combo = new DrawingComboBox
        {
            Width = 240,
            MaxDropDownHeight = 120,
            AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 40).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Height = 62 })
        };
        combo.SelectedIndex = 30;
        using var scene = new DrawingScene(null)
        {
            Content = new DrawingStack { Children = { combo } },
            AnimationsEnabled = false
        };
        using var theme = AntDesignStyles.Attach(scene);
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        Layout(scene, 500, 400);

        for (var open = 0; open < 2; open++)
        {
            combo.IsDropDownOpen = true;
            Layout(scene, 500, 400);
            var popup = combo.DropDownPopup;
            var list = DrawingTemplatedControl.EnumerateGeneratedTree(popup).OfType<DrawingListBox>().Single();
            var rows = GetPresenter(list).Items!;
            Assert.IsTrue(list.AutoEstimateItemExtent);
            Assert.IsTrue(rows.TotalExtent > 40 * list.ItemExtent);
            Assert.AreEqual(120d, list.Height);
            var selectedRow = rows.GetItemBounds(30);
            var offset = GetPresenter(list).VerticalOffset;
            Assert.IsTrue(selectedRow.Top >= offset - .01);
            Assert.IsTrue(selectedRow.Bottom <= offset + 120 + .01);
            combo.IsDropDownOpen = false;
            Layout(scene, 500, 400);
        }

        combo.AutoEstimateItemExtent = false;
        combo.IsDropDownOpen = true;
        Layout(scene, 500, 400);
        var fixedList = DrawingTemplatedControl.EnumerateGeneratedTree(combo.DropDownPopup).OfType<DrawingListBox>().Single();
        Assert.IsFalse(fixedList.AutoEstimateItemExtent);
        Assert.AreEqual(40 * fixedList.ItemExtent, GetPresenter(fixedList).Items!.TotalExtent, .01);
    }

    private static DrawingControlTemplate PresenterTemplate() => new(_ => new DrawingListBoxPresenter(),
        context => context.RegisterName("PART_ItemsPresenter", context.Root));

    private static DrawingListBox MakeList(IEnumerable<int> source) => new FixtureListBox()
    {
        ItemsSource = source,
        ItemExtent = 32,
        Template = PresenterTemplate(),
        ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel()),
        ItemTemplate = new DrawingDataTemplate(item => new DrawingBorder { Child = new ReflowingRow((int)item!) })
    };

    private static DrawingListBoxPresenter GetPresenter(DrawingListBox list)
        => list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");

    private static void Layout(DrawingElement element, double width, double height)
    {
        element.Measure(width, height);
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    private sealed class FixtureListBox : DrawingListBox
    {
        protected internal override DrawingListBoxItem CreateItemContainer() => new()
        {
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(),
                context => context.RegisterName("PART_ContentPresenter", context.Root))
        };
    }

    private sealed class FontRow : DrawingControl
    {
        protected override Size MeasureOverride(Size constraint) => new(50, FontSize + 24);
    }

    private sealed class ReflowingRow(int height) : DrawingElement
    {
        protected override Size MeasureOverride(Size constraint)
            => new(Math.Min(80, constraint.Width), Math.Min(height + (constraint.Width < 120 ? 20 : 0), constraint.Height));
    }
}
