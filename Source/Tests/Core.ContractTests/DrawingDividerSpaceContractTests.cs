using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Divider title geometry and Space layout, separators and generated items.</summary>
[TestClass]
public sealed class DrawingDividerSpaceContractTests
{
    private const double Tolerance = .1;
    private static DrawingBorder Box(double width, double height) => new() { Width = width, Height = height };

    [TestMethod]
    public void DividerTitleFollowsBindingPlacementMarginAndFlowDirection()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            var model = new Item("Section");
            using var divider = new DrawingDivider { Width = 900, Margin = Thickness.Zero, TitlePlacement = DividerTitlePlacement.Start };
            divider.SetBinding(DrawingDivider.ContentProperty, new TypedBinding<Item, object?>(model, static value => value.Title, nameof(Item.Title)));
            host.Scene.Children.Add(divider);
            host.Paint();
            var before = divider.TemplateNameScope!.Get<AntDesignDividerLine>("PART_Before");
            var after = divider.TemplateNameScope!.Get<AntDesignDividerLine>("PART_After");
            var title = divider.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
            Assert.IsTrue(divider.HasTitle);
            Assert.AreEqual(45, before.LayoutRect.Width, Tolerance, "The themed edge is 5% of the width.");
            model.Title = "Renamed";
            host.Paint();
            Assert.AreEqual("Renamed", ((DrawingTextBlock)title.PresentedContent!).Text);

            divider.TitleMargin = 20;
            host.Paint();
            Assert.AreEqual(20, before.LayoutRect.Width, Tolerance);
            divider.TitlePlacement = DividerTitlePlacement.End;
            host.Paint();
            Assert.AreEqual(20, after.LayoutRect.Width, Tolerance);
            divider.FlowDirection = DrawingFlowDirection.RightToLeft;
            host.Paint();
            Assert.IsTrue(after.LayoutRect.X < before.LayoutRect.X, "Right-to-left mirrors the end placement.");
        });
    }

    [TestMethod]
    public void DividerVariantsEmptyTitleVerticalLineAndTitleTemplate()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            using var divider = new DrawingDivider { Width = 900, Margin = Thickness.Zero, Content = "Section", IsPlain = true, Variant = DividerVariant.Dotted };
            host.Scene.Children.Add(divider);
            host.Paint();
            var before = divider.TemplateNameScope!.Get<AntDesignDividerLine>("PART_Before");
            var after = divider.TemplateNameScope!.Get<AntDesignDividerLine>("PART_After");
            var title = divider.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
            Assert.AreEqual(14, divider.FontSize);
            Assert.AreEqual(FontWeight.Normal, divider.FontWeight);
            Assert.AreEqual(DividerVariant.Dotted, before.Variant);

            divider.Content = null;
            host.Paint();
            Assert.IsFalse(divider.HasTitle || title.IsVisible);
            Assert.AreEqual(0, after.LayoutRect.Width, "Without a title one line fills the width.");

            divider.Content = "Vertical ignores the title";
            divider.Orientation = Orientation.Vertical;
            divider.Width = 1;
            divider.Height = 30;
            host.Paint();
            Assert.IsFalse(divider.HasTitle);
            Assert.AreEqual(new Size(1, 30), before.LayoutRect.Size);

            divider.Orientation = Orientation.Horizontal;
            divider.Width = 900;
            divider.Height = double.NaN;
            var model = new Item("Templated");
            divider.Content = model;
            divider.ContentTemplate = new DrawingDataTemplate(data => new DrawingButton { Content = ((Item)data!).Title });
            host.Paint();
            Assert.AreSame(model, ((DrawingButton)title.PresentedContent!).DataContext);
        });
    }

    [TestMethod]
    public void SpaceGapsWrapFlowDirectionAndAlignment()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            using var space = new DrawingSpace { Width = 300 };
            using var a = Box(40, 20);
            var b = Box(40, 40);
            var c = Box(40, 20);
            space.Children.Add(a);
            space.Children.Add(b);
            space.Children.Add(c);
            host.Scene.Children.Add(space);
            host.Paint();
            Assert.AreEqual(8, space.Spacing);
            Assert.AreEqual(48, b.LayoutRect.X, Tolerance);
            Assert.AreEqual(10, a.LayoutRect.Y, Tolerance, "Items are centered by default.");
            Assert.AreSame(space, a.LogicalParent);

            space.Size = DrawingSpacingSize.Large;
            host.Paint();
            Assert.AreEqual(64, b.LayoutRect.X, Tolerance);
            space.Spacing = 5;
            space.Size = DrawingSpacingSize.Medium;
            host.Paint();
            Assert.AreEqual(45, b.LayoutRect.X, Tolerance, "A local gap survives a preset change.");
            space.ColumnSpacing = 12;
            host.Paint();
            Assert.AreEqual(52, b.LayoutRect.X, Tolerance);
            b.IsVisible = false;
            host.Paint();
            Assert.AreEqual(52, c.LayoutRect.X, Tolerance, "A hidden item leaves no gap.");
            b.IsVisible = true;

            space.Wrap = true;
            space.Width = 100;
            space.ColumnSpacing = 8;
            space.RowSpacing = 13;
            host.Paint();
            Assert.AreEqual(0, c.LayoutRect.X, Tolerance);
            Assert.AreEqual(53, c.LayoutRect.Y, Tolerance);
            space.FlowDirection = DrawingFlowDirection.RightToLeft;
            host.Paint();
            Assert.IsTrue(a.LayoutRect.X > b.LayoutRect.X);

            space.FlowDirection = DrawingFlowDirection.LeftToRight;
            space.Wrap = false;
            space.Width = 300;
            space.Alignment = SpaceAlignment.Start;
            host.Paint();
            Assert.AreEqual(0, a.LayoutRect.Y, Tolerance);
            space.Alignment = SpaceAlignment.End;
            host.Paint();
            Assert.AreEqual(20, a.LayoutRect.Y, Tolerance);
            space.Orientation = Orientation.Vertical;
            space.RowSpacing = 7;
            space.Alignment = SpaceAlignment.Stretch;
            host.Paint();
            Assert.AreEqual(27, b.LayoutRect.Y, Tolerance);

            space.Children.Remove(a);
            Assert.IsNull(a.LogicalParent);
            Assert.IsFalse(a.IsDisposed, "A removed item still belongs to its creator.");
        });
    }

    [TestMethod]
    public void SpaceAlignsTheBaselinesOfDifferentTextSizes()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            using var space = new DrawingSpace { Width = 500, Alignment = SpaceAlignment.Baseline };
            var small = new DrawingTextBlock { Text = "small", FontSize = 14 };
            var large = new DrawingTextBlock { Text = "Large", FontSize = 28 };
            space.Children.Add(small);
            space.Children.Add(large);
            host.Scene.Children.Add(space);
            host.Paint();
            Assert.IsTrue(small.BaselineOffset > 0 && large.BaselineOffset > 0);
            Assert.AreEqual(large.LayoutRect.Y + large.BaselineOffset!.Value, small.LayoutRect.Y + small.BaselineOffset!.Value, Tolerance);
        });
    }

    [TestMethod]
    public void WrappedRowsHaveNoOuterSeparatorsAndRemovingTheTemplateDisposesThem()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            using var space = new DrawingSpace { Width = 105, Wrap = true, Spacing = 8, SeparatorTemplate = new DrawingDataTemplate(_ => Box(2, 14)) };
            DrawingElement[] items = [Box(40, 20), Box(40, 20), Box(40, 20)];
            foreach (var item in items) space.Children.Add(item);
            host.Scene.Children.Add(space);
            host.Paint();
            var separators = space.Children.Where(child => !items.Contains(child)).Cast<DrawingElement>().ToArray();
            Assert.AreEqual(2, separators.Length);
            Assert.AreEqual(1, separators.Count(value => value.LayoutRect.Width > 0), "The wrapped row has no leading separator.");
            Assert.AreEqual(58, items[1].LayoutRect.X, Tolerance);
            Assert.AreEqual(0, items[2].LayoutRect.X, Tolerance);
            space.SeparatorTemplate = null;
            host.Paint();
            Assert.IsTrue(separators.All(value => value.IsDisposed));
            Assert.AreEqual(48, items[1].LayoutRect.X, Tolerance);
        });
    }

    [TestMethod]
    public void GeneratedItemsKeepTheirContainersAndReleaseModelSubscriptions()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            var a = new Item("A");
            var b = new Item("B");
            var items = new ObservableCollection<Item> { a, b };
            using var space = new DrawingSpace { Width = 800, ItemsSource = items, ItemTextSelector = static data => ((Item)data!).Title };
            host.Scene.Children.Add(space);
            host.Paint();
            var first = space.ItemContainers[0];
            Assert.AreEqual((1, 1), (a.Handlers, b.Handlers));
            a.Title = "Updated A";
            host.Paint();
            Assert.AreSame(first, space.ItemContainers[0]);
            Assert.AreEqual("Updated A", ((DrawingTextBlock)first.TemplateRoot!).Text);
            items.Insert(0, new("Inserted"));
            Assert.AreSame(first, space.ItemContainers[1]);
            items.Move(1, 2);
            Assert.AreSame(first, space.ItemContainers[2]);
            items.Remove(a);
            Assert.IsTrue(first.IsDisposed);
            Assert.AreEqual(0, a.Handlers);
            space.ItemsSource = null;
            Assert.AreEqual(0, b.Handlers);
            space.ItemsSource = items;
            host.Paint();
            space.Dispose();
            Assert.AreEqual(0, b.Handlers);
        });
    }

    [TestMethod]
    public void DividerAndSpaceWorkWithoutAntDesign()
    {
        using var scene = new DrawingScene(null);
        scene.Resources[typeof(DrawingDivider)] = new DrawingControlTheme(typeof(DrawingDivider), template: new DrawingControlTemplate(
            _ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root)));
        using var divider = new DrawingDivider { Content = "Custom theme" };
        using var space = new DrawingSpace
        {
            ItemsSource = new[] { "A", "B" }, Spacing = 9,
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Orientation = Orientation.Vertical, Spacing = 11 }),
        };
        foreach (DrawingElement element in new DrawingElement[] { divider, space })
        {
            scene.Children.Add(element);
            element.Measure(400, 500);
            element.Arrange(new Rect(0, 0, 400, element.DesiredSize.Height));
        }
        Assert.AreEqual("Custom theme", ((DrawingTextBlock)((DrawingContentPresenter)divider.TemplateRoot!).PresentedContent!).Text);
        Assert.IsInstanceOfType<DrawingStack>(space.ItemsPanelRoot);
        Assert.AreEqual(2, space.ItemContainers.Count);
    }

    private sealed class Item(string title) : INotifyPropertyChanged
    {
        private string _title = title;
        private PropertyChangedEventHandler? _changed;
        internal int Handlers { get; private set; }
        public string Title { get => _title; set { _title = value; _changed?.Invoke(this, new(nameof(Title))); } }
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { _changed += value; Handlers++; }
            remove { _changed -= value; Handlers--; }
        }
    }
}
