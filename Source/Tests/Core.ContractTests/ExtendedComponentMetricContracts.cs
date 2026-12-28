using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class ExtendedComponentMetricContracts
{
    [TestMethod]
    public void EditorsPaginationAndTabsObserveScopedMetricsAndKeepTheirTemplates()
    {
        var saved = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            var theme = new AntDesignTheme(); using var scene = new DrawingScene { AnimationsEnabled = false }; scene.Styles.Add(theme);
            var number = new DrawingNumericUpDown { Value = 12, Width = 180 };
            var date = new DrawingDatePicker { SelectedDate = new DateTime(2024, 6, 15), Width = 200 };
            var time = new DrawingTimePicker { SelectedTime = TimeSpan.FromHours(12), Width = 200 };
            var pagination = new DrawingPagination { TotalItems = 500, PageSize = 10, ShowSizeChanger = false };
            var tabs = new DrawingTabControl { Width = 600, Height = 180, ItemsSource = new[] { new DrawingTabItem { Header = "A", Content = "First" }, new DrawingTabItem { Header = "B", Content = "Second" } }, SelectedIndex = 0 };
            var root = new DrawingStack { Children = { number, date, time, pagination, tabs } }; scene.Content = root; Layout(); scene.OnLoaded();
            var templates = new[] { number.TemplateRoot, date.TemplateRoot, time.TemplateRoot, pagination.TemplateRoot, tabs.TemplateRoot };
            var custom = AntDesignComponentMetrics.Default.With(AntDesignComponentTokens.InputNumberHeight, 44d)
                .With(AntDesignComponentTokens.InputNumberFontSize, 18d).With(AntDesignComponentTokens.InputNumberRadius, new CornerRadius(10))
                .With(AntDesignComponentTokens.InputNumberPadding, new Thickness(16, 6)).With(AntDesignComponentTokens.InputNumberMotionDuration, TimeSpan.Zero)
                .With(AntDesignComponentTokens.PickerHeight, 40d).With(AntDesignComponentTokens.PickerFontSize, 18d)
                .With(AntDesignComponentTokens.PickerRadius, new CornerRadius(12)).With(AntDesignComponentTokens.PickerPadding, new Thickness(18, 2))
                .With(AntDesignComponentTokens.PaginationItemExtent, 40d).With(AntDesignComponentTokens.PaginationSpacing, 12d)
                .With(AntDesignComponentTokens.TabHeaderHeight, 54d).With(AntDesignComponentTokens.TabHeaderPadding, new Thickness(24, 16))
                .With(AntDesignComponentTokens.TabContentPadding, new Thickness(20)).With(AntDesignComponentTokens.TabVerticalWidth, 220d);
            theme.Seed = theme.Seed.WithMetrics(AntDesignMetrics.Default.WithComponents(custom)); Layout();
            Assert.AreEqual(44d, number.Height); Assert.AreEqual(18d, number.FontSize); Assert.AreEqual(new CornerRadius(10), number.CornerRadius);
            Assert.AreEqual(new Thickness(16, 6), number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox").Padding);
            Assert.AreEqual(18d * 22 / 14, number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox").LineHeight!.Value, 1e-8);
            Assert.AreEqual(40d, date.Height); Assert.AreEqual(40d, time.Height); Assert.AreEqual(new CornerRadius(12), date.CornerRadius);
            Assert.AreEqual(2d, date.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox").LayoutRect.Y);
            var page = Walk(pagination).OfType<DrawingPaginationPageButton>().First(); Assert.AreEqual(40d, page.Height);
            var header = Walk(tabs).OfType<DrawingTabHeader>().First(); Assert.AreEqual(54d, header.MinHeight); Assert.AreEqual(new Thickness(24, 16), header.Padding);
            Assert.AreEqual(new Thickness(20), tabs.TemplateNameScope!.Get<DrawingContentPresenter>("PART_SelectedContentHost").Padding);
            tabs.TabStripPlacement = Dock.Left; Layout(); Assert.AreEqual(220d, tabs.TemplateNameScope!.Get<DrawingGrid>("PART_HeaderStrip").Width);
            number.Height = 53; root.Resources.SetToken(AntDesignComponentTokens.InputNumberHeight, 48d); Assert.AreEqual(53d, number.Height);
            number.ClearValue(DrawingElement.HeightProperty); Assert.AreEqual(48d, number.Height);
            root.Resources.SetToken(AntDesignComponentTokens.PickerHeight, 46d); Assert.AreEqual(46d, date.Height);
            page.Height = 51; root.Resources.SetToken(AntDesignComponentTokens.PaginationItemExtent, 42d); Layout(); Assert.AreEqual(51d, page.Height);
            scene.RequestedThemeVariant = ThemeVariant.Dark; Layout();
            CollectionAssert.AreEqual(templates, new[] { number.TemplateRoot, date.TemplateRoot, time.TemplateRoot, pagination.TemplateRoot, tabs.TemplateRoot });
            scene.Content = null; scene.Content = root; Layout(); Assert.AreEqual(48d, number.Height); Assert.AreEqual(46d, date.Height);
            void Layout() { scene.Measure(1100, 1400); scene.Arrange(new(0, 0, 1100, 1400)); }
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }
    private static IEnumerable<IDrawingElement> Walk(IDrawingElement root)
    {
        var seen = new HashSet<IDrawingElement>(); var pending = new Stack<IDrawingElement>(); pending.Push(root);
        while (pending.Count > 0) { var node = pending.Pop(); if (!seen.Add(node)) continue; yield return node; foreach (var child in node.LogicalChildren) pending.Push(child); if (node is IDrawingContainer visual) foreach (var child in visual.Children) pending.Push(child); }
    }
}
