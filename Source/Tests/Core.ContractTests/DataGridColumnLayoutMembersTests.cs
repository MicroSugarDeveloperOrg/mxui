using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TableViewColumn members on grid columns (ActualWidth, CanUserEffectivelyResize, HeaderTheme, the
/// owning grid) and Popup.OpenedPopups.</summary>
[TestClass]
public sealed class DataGridColumnLayoutMembersTests
{
    private sealed class Host : IDisposable
    {
        public DrawingScene Scene { get; } = new(null);
        private readonly IDisposable _styles;
        public DrawingDataGrid Grid { get; } = new() { Height = 300 };
        public DrawingDataGridTextColumn Fixed { get; } = new() { Header = "Fixed", Width = GridLength.Pixels(100) };
        public DrawingDataGridTextColumn Star { get; } = new() { Header = "Star", Width = GridLength.Star(1) };
        public DrawingDataGridTextColumn Hidden { get; } = new() { Header = "Hidden", Width = GridLength.Pixels(70), IsVisible = false };
        public Host()
        {
            _styles = AntDesignStyles.Attach(Scene);
            Grid.Columns.Add(Fixed); Grid.Columns.Add(Star); Grid.Columns.Add(Hidden);
            Grid.ItemsSource = new ObservableCollection<int>(Enumerable.Range(0, 20));
            Scene.Content = Grid; Scene.OnLoaded(); Layout(600);
        }
        public void Layout(double width) { Grid.Width = width; Scene.Measure(800, 400); Scene.Arrange(new Rect(0, 0, 800, 400)); Scene.UpdateLayout(); }
        public DrawingDataGridColumnHeader Header(int index) => DrawingTemplatedControl.EnumerateGeneratedTree(Grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter"))
            .OfType<DrawingDataGridColumnHeader>().First(header => header.SemanticColumnIndex == index);
        public void Dispose() { Grid.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void ZeroStarDataColumnHonorsItsMinimum()
    {
        using var host = new Host();
        var available = host.Fixed.ActualWidth + host.Star.ActualWidth;
        host.Fixed.MinWidth = 18;
        host.Fixed.Width = GridLength.Star(0);
        host.Layout(600);
        Assert.AreEqual(18d, host.Fixed.ActualWidth);
        Assert.AreEqual(available - 18, host.Star.ActualWidth, .01);
        host.Star.Width = GridLength.Star(0);
        host.Layout(600);
        Assert.AreEqual(18d, host.Fixed.ActualWidth);
        Assert.AreEqual(host.Star.MinWidth, host.Star.ActualWidth);
    }

    [TestMethod]
    public void ActualWidthIsTheLaidOutWidth()
    {
        using var host = new Host();
        Assert.AreEqual(100d, host.Fixed.ActualWidth);
        Assert.IsTrue(host.Star.ActualWidth > 300, $"Star takes the rest: {host.Star.ActualWidth}");
        Assert.AreEqual(0d, host.Hidden.ActualWidth);
        var wide = host.Star.ActualWidth;
        var changes = 0; host.Star.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingDataGridColumn.ActualWidth)) changes++; };
        host.Layout(500);
        Assert.AreEqual(wide - 100, host.Star.ActualWidth, 0.5, "Star width follows the grid.");
        Assert.AreEqual(1, changes, "One notification per change; publishing it never re-lays out the grid.");
        host.Hidden.IsVisible = true; host.Layout(500);
        Assert.AreEqual(70d, host.Hidden.ActualWidth);
    }

    [TestMethod]
    public void HeaderThemeOverridesTheGridsColumnHeaderTheme()
    {
        using var host = new Host();
        var gridTheme = new DrawingControlTheme(typeof(DrawingDataGridColumnHeader), new DrawingStyleSheet([]));
        var columnTheme = new DrawingControlTheme(typeof(DrawingDataGridColumnHeader), new DrawingStyleSheet([]));
        host.Grid.ColumnHeaderTheme = gridTheme; host.Layout(600);
        Assert.AreSame(gridTheme, host.Header(0).Theme);
        host.Fixed.HeaderTheme = columnTheme; host.Layout(600);
        Assert.AreSame(columnTheme, host.Header(0).Theme);
        Assert.AreSame(gridTheme, host.Header(1).Theme, "Other columns keep the grid's header theme.");
    }

    [TestMethod]
    public void AutoWidthMeasuresTheActualTemplatedHeaderWithNoRows()
    {
        using var host = new Host();
        host.Fixed.Width = GridLength.Auto;
        host.Fixed.HeaderTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 220, Height = 20 });
        host.Grid.ItemsSource = Array.Empty<int>();
        host.Layout(600);
        TestSnapshots.Capture(800, 400, drawing =>
        {
            host.Grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter").Draw(drawing);
            host.Layout(600);

            Assert.IsGreaterThanOrEqualTo(220d, host.Fixed.ActualWidth);
            Assert.AreEqual(host.Fixed.ActualWidth, host.Header(0).LayoutRect.Width, .01);
            host.Fixed.MaxWidth = 180;
            host.Layout(600);
            host.Grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter").Draw(drawing);
            host.Layout(600);
            Assert.AreEqual(180d, host.Fixed.ActualWidth);
        });
    }

    [TestMethod]
    public void AutoWidthUsesTheActualHeaderFont()
    {
        using var host = new Host();
        host.Fixed.Width = GridLength.Auto;
        host.Fixed.Header = "Inventory Number";
        host.Layout(600);
        var header = host.Header(0);
        header.FontSize = 30;
        TestSnapshots.Capture(800, 400, drawing =>
        {
            var context = (ITextLayoutContext)drawing;
            using var text = context.CreateTextLayout(new((string)header.Content!, header.EffectiveFont, new Size(double.PositiveInfinity, double.PositiveInfinity)));

            host.Grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter").Draw(drawing);
            host.Layout(600);
            Assert.IsGreaterThanOrEqualTo(Math.Floor(text.Metrics.Size.Width), host.Fixed.ActualWidth);
        });
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void WrappedHeaderDrawsMultipleLinesAtTheResolvedColumnWidth(bool auto, bool filter)
    {
        using var host = new Host();
        host.Grid.ColumnHeaderHeight = 64;
        host.Grid.CanUserFilterColumns = filter;
        host.Grid.ItemsSource = new[] { 1 };
        host.Fixed.Binding = new DrawingDataGridValueAccessor<int, int>(static item => item);
        host.Fixed.Width = auto ? GridLength.Auto : GridLength.Pixels(128);
        host.Fixed.MaxWidth = 128;
        host.Fixed.Header = "Stock level needs review";
        host.Fixed.HeaderTemplate = new DrawingDataTemplate(value => new HeaderTextProbe
        {
            Text = (string)value!, FontSize = 14, Wrapping = TextLayoutWrapping.Wrap, Foreground = Brushes.Magenta,
        });

        const int width = 800, height = 400;
        var lines = new List<int>();
        var raster = TestSnapshots.Capture(width, height, drawing =>
        {
            var surface = new HeaderRasterSurface(drawing, width, height);
            var renderer = host.Scene.CreateRenderer();
            renderer.Attach(surface);
            try
            {
                renderer.Resize(surface.Info);

                for (var frame = 0; frame < 6; frame++)
                {
                    host.Layout(600);
                    drawing.FillRectangle(new Rect(0, 0, width, height), Colors.White);
                    renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                    var header = host.Header(0);
                    var text = GetText(header);
                    lines.Add(text.Lines);
                    Console.WriteLine($"frame={frame} auto={auto} filter={filter} column={host.Fixed.ActualWidth} header={header.LayoutRect} text={text.LayoutRect} desired={text.DesiredSize} lastMeasure={text.LastMeasureWidth} drawWidth={text.DrawWidth} lines={text.Lines}");
                }
            }
            finally { renderer.Detach(); }
        }).CopyRgba32Pixels();
        var realized = host.Header(0);
        var block = GetText(realized);
        var bounds = DrawingVisualGeometry.GetBounds(host.Scene, block)!.Value;

        var inkRows = new List<int>();
        for (var y = (int)Math.Floor(bounds.Top); y < (int)Math.Ceiling(bounds.Bottom); y++)
        {
            for (var x = (int)Math.Floor(bounds.Left); x < (int)Math.Ceiling(bounds.Right); x++)
            {
                var pixel = (y * width + x) * 4;
                if (raster[pixel] < 180 || raster[pixel + 1] > 110 || raster[pixel + 2] < 180) continue;
                inkRows.Add(y);
                break;
            }
        }
        var inkSpan = inkRows.Count == 0 ? 0 : inkRows[^1] - inkRows[0] + 1;
        Console.WriteLine($"inkSpan={inkSpan} nonEmptyRows={inkRows.Count} actualBounds={bounds}");
        Assert.AreEqual(128d, host.Fixed.ActualWidth, .01);
        Assert.AreEqual(filter, realized.CanFilter);
        Assert.AreEqual(filter ? 80d : 106d, block.DrawWidth, .01, "Wrapping uses the slot less padding, resize grip and optional filter button.");
        Assert.IsTrue(lines.Skip(3).All(count => count >= 2), "The final frames consistently lay out multiple lines.");
        Assert.IsTrue(inkSpan > 14, "The arranged header pixels contain ink from more than one line.");

        static HeaderTextProbe GetText(DrawingDataGridColumnHeader header) =>
            (HeaderTextProbe)header.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter")!.PresentedContent!;
    }

    private sealed class HeaderRasterSurface(IDrawingContext context, int width, int height) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(width, height), width, height, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new BorrowedSession(context);

        private sealed class BorrowedSession(IDrawingContext drawing) : IDrawingSession
        {
            public IDrawingContext Context => drawing;
            public void Dispose() { }
        }
    }

    private sealed class HeaderTextProbe : DrawingTextBlock
    {
        public double LastMeasureWidth { get; private set; }
        public double DrawWidth { get; private set; }
        public int Lines { get; private set; }

        protected override Size MeasureOverride(Size constraint)
        {
            LastMeasureWidth = constraint.Width;
            return base.MeasureOverride(constraint);
        }

        protected override void OnTextLayoutPrepared(ITextLayoutContext context, TextLayout layout)
        {
            DrawWidth = layout.Request.Constraint.Width;
            Lines = layout.Metrics.LineCount;
        }
    }

    // an Auto column must fit its header text on one line plus the header's padding, separator
    // and optional filter button, for templated and plain headers alike ("Date of maintenance (long header)" needed
    // 246 but its text box got 225).
    [TestMethod]
    [DataRow(true, false, false)]
    [DataRow(true, true, false)]
    [DataRow(false, false, false)]
    [DataRow(false, true, false)]
    [DataRow(true, false, true)]
    [DataRow(false, false, true)]
    [DataRow(false, true, true)]
    public void AutoWidthFitsTheHeaderTextPlusTheHeaderChrome(bool templated, bool filter, bool styledText)
    {
        using var host = new Host();
        // An application text style makes the presented header text larger than the header's own font.
        var textStyle = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(),
            [new DrawingStyleSetter(DrawingTextBlock.FontSizeProperty, 16d)])]);
        if (styledText) host.Scene.Styles.Add(textStyle);
        host.Grid.CanUserFilterColumns = filter;
        host.Grid.ItemsSource = new[] { 1 };
        host.Fixed.Binding = new DrawingDataGridValueAccessor<int, int>(static item => item);
        host.Fixed.Width = GridLength.Auto;
        host.Fixed.Header = "Date of maintenance (long header)";
        if (templated)
            host.Fixed.HeaderTemplate = new DrawingDataTemplate(value => new HeaderTextProbe { Text = (string)value!, Wrapping = TextLayoutWrapping.Wrap });
        const int width = 800, height = 400;
        TestSnapshots.Capture(width, height, drawing =>
        {
            var surface = new HeaderRasterSurface(drawing, width, height);
            var renderer = host.Scene.CreateRenderer();
            renderer.Attach(surface);
            try
            {
                renderer.Resize(surface.Info);
                for (var frame = 0; frame < 4; frame++)
                {
                    host.Layout(600);
                    renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                }
            }
            finally { renderer.Detach(); }
            var header = host.Header(0);
            var presenter = header.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter")!;
            var text = (DrawingTextBlock)presenter.PresentedContent!;
            using var natural = ((ITextLayoutContext)drawing).CreateTextLayout(new(host.Fixed.Header!.ToString()!, text.EffectiveFont,
                new Size(double.PositiveInfinity, double.PositiveInfinity)));
            Console.WriteLine($"templated={templated} filter={filter} styled={styledText} column={host.Fixed.ActualWidth} header={header.LayoutRect} presenter={presenter.LayoutRect} text={text.LayoutRect} natural={natural.Metrics.Size.Width}");
            Assert.AreEqual(filter, header.CanFilter);
            Assert.IsGreaterThanOrEqualTo(natural.Metrics.Size.Width - .01, text.LayoutRect.Width, "The header text fits on one line.");
            Assert.AreEqual(1, Math.Round(text.LayoutRect.Height / natural.Metrics.Size.Height), "One line, not wrapped.");
        });
    }

    // as in WPF (ColumnHeaderHeight NaN by default), each header level grows to its tallest header,
    // at least the theme's MinColumnHeaderHeight; an explicit ColumnHeaderHeight wins; ColumnHeaderLevelHeights sets
    // single levels (levels size independently and can be set one by one).
    [TestMethod]
    public void AutoHeaderHeightGrowsToTheTallestHeaderAndExplicitHeightWins()
    {
        using var host = new Host();
        host.Grid.ItemsSource = new[] { 1 };
        host.Fixed.Binding = new DrawingDataGridValueAccessor<int, int>(static item => item);
        host.Fixed.Width = GridLength.Pixels(104);
        host.Fixed.Header = "Inventory validation status";
        host.Fixed.HeaderTemplate = new DrawingDataTemplate(value => new HeaderTextProbe { Text = (string)value!, FontSize = 14, Wrapping = TextLayoutWrapping.Wrap });
        const int width = 800, height = 400;
        TestSnapshots.Capture(width, height, drawing =>
        {
            var surface = new HeaderRasterSurface(drawing, width, height);
            var renderer = host.Scene.CreateRenderer();
            renderer.Attach(surface);
            try
            {
                renderer.Resize(surface.Info);
                Render();
                Assert.IsTrue(double.IsNaN(host.Grid.ColumnHeaderHeight), "Auto by default");
                Assert.AreEqual(36d, host.Grid.MinColumnHeaderHeight, "Ant Design control height");
                var text = (HeaderTextProbe)host.Header(0).TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter")!.PresentedContent!;
                Assert.IsGreaterThanOrEqualTo(3, text.Lines, "The 104 wide header wraps to three lines.");
                var grown = host.Grid.ActualColumnHeaderHeight;
                Assert.IsGreaterThan(36d, grown);
                Assert.IsGreaterThanOrEqualTo(text.LayoutRect.Height - .01, grown, "Every line fits.");
                Assert.IsLessThanOrEqualTo(text.LayoutRect.Bottom + .01, host.Header(0).LayoutRect.Height, "No line is clipped.");
                Assert.AreEqual(grown, host.Header(0).LayoutRect.Height, .01);
                Assert.AreEqual(grown, host.Grid.TotalColumnHeaderHeight, .01);

                host.Fixed.Header = "Name"; Render();
                Assert.AreEqual(36d, host.Grid.ActualColumnHeaderHeight, "One line keeps the theme height.");

                host.Fixed.Header = "Inventory validation status"; Render();
                const string groupCaption = "Stock";
                host.Fixed.HeaderGroups = host.Star.HeaderGroups = new[] { groupCaption }; Render();
                Assert.AreEqual(1, host.Grid.HeaderGroupDepth);
                Assert.AreEqual(36d, host.Grid.GetColumnHeaderLevelHeight(0), .01, "The one-line group level keeps the theme height.");
                Assert.AreEqual(grown, host.Grid.GetColumnHeaderLevelHeight(1), .01, "The wrapped column level grows on its own.");
                Assert.AreEqual(grown, host.Grid.ActualColumnHeaderHeight, .01);
                Assert.AreEqual(36d, host.Grid.GetColumnHeaderLevelTop(1), .01);
                Assert.AreEqual(36 + grown, host.Grid.TotalColumnHeaderHeight, .01);
                Assert.AreEqual(36d, host.Header(0).LayoutRect.Y, .01, "Column headers sit below the group level.");
                Assert.AreEqual(grown, host.Header(0).LayoutRect.Height, .01);

                host.Grid.ColumnHeaderLevelHeights = DoubleCollection.Parse("40,Auto"); Render();
                Assert.AreEqual(40d, host.Grid.GetColumnHeaderLevelHeight(0), "A level set on its own.");
                Assert.AreEqual(grown, host.Grid.GetColumnHeaderLevelHeight(1), .01, "Auto keeps measuring.");
                Assert.AreEqual(40 + grown, host.Grid.TotalColumnHeaderHeight, .01);
                host.Grid.ColumnHeaderLevelHeights = new DoubleCollection([60]); Render();
                Assert.AreEqual(36d, host.Grid.GetColumnHeaderLevelHeight(0), .01, "One value sets the column header level only.");
                Assert.AreEqual(60d, host.Grid.ActualColumnHeaderHeight);
                Assert.AreEqual(60d, host.Header(0).LayoutRect.Height, .01);
                host.Grid.ColumnHeaderLevelHeights = null;

                host.Grid.ColumnHeaderHeight = 56; Render();
                Assert.AreEqual(56d, host.Grid.ActualColumnHeaderHeight, "An explicit height wins, as in WPF.");
                Assert.AreEqual(56d, host.Grid.GetColumnHeaderLevelHeight(0));
                Assert.AreEqual(56d, host.Header(0).LayoutRect.Height, .01);
                host.Grid.ColumnHeaderLevelHeights = DoubleCollection.Parse("Auto,70"); Render();
                Assert.AreEqual(36d, host.Grid.GetColumnHeaderLevelHeight(0), .01, "A listed Auto level is automatic even with ColumnHeaderHeight set.");
                Assert.AreEqual(70d, host.Grid.ActualColumnHeaderHeight);
                host.Grid.ColumnHeaderLevelHeights = null;
                host.Grid.ColumnHeaderHeight = double.NaN; Render();
                Assert.AreEqual(grown, host.Grid.ActualColumnHeaderHeight, .01);

                // A group line taller than the theme minimum must grow only the group level. A font size
                // alone does not fix the line height across fonts and platforms.
                const double groupLineHeight = 54;
                var groupText = DrawingStyleSelector.ForType<DrawingTextBlock>()
                    .And(DrawingStyleSelector.PropertyEquals(DrawingTextBlock.TextProperty, groupCaption));
                host.Scene.Styles.Add(new DrawingStyleSheet([new DrawingStyleRule(groupText,
                    [new DrawingStyleSetter(DrawingTextBlock.LineHeightProperty, groupLineHeight)])]));
                Render();
                Assert.AreEqual(groupLineHeight, host.Grid.GetColumnHeaderLevelHeight(0), .01, "The group level fits the styled line.");
                Assert.AreEqual(groupLineHeight, host.Header(0).LayoutRect.Y, .01, "Column headers sit below the taller group level.");
                Assert.AreEqual(grown, host.Grid.ActualColumnHeaderHeight, .01, "The column level is unaffected.");
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => host.Grid.GetColumnHeaderLevelHeight(2));
                host.Grid.ColumnHeaderLevelHeights = new DoubleCollection([0]);
                Assert.IsNull(host.Grid.ColumnHeaderLevelHeights, "A non-positive level height is rejected, as other invalid values are.");
            }
            finally { renderer.Detach(); }

            void Render()
            {
                for (var frame = 0; frame < 4; frame++)
                {
                    host.Layout(600);
                    renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                }
            }
        });
    }

    [TestMethod]
    public void EffectiveResizeAndOwningGridFollowTheirInputs()
    {
        using var host = new Host();
        var column = host.Fixed;
        Assert.AreSame(host.Grid, column.DataGrid);
        Assert.IsTrue(column.CanUserEffectivelyResize);
        var raised = 0; column.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingDataGridColumn.CanUserEffectivelyResize)) raised++; };
        host.Grid.CanUserResizeColumns = false;
        Assert.IsFalse(column.CanUserEffectivelyResize); Assert.AreEqual(1, raised);
        host.Grid.CanUserResizeColumns = true; column.CanUserResize = false;
        Assert.IsFalse(column.CanUserEffectivelyResize); Assert.AreEqual(3, raised);
        host.Grid.Columns.Remove(column);
        Assert.IsNull(column.DataGrid); Assert.IsFalse(column.CanUserEffectivelyResize);
    }

    [TestMethod]
    public void OpenedPopupsListsPopupsOpenDirectlyInsideInOpeningOrder()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        var inner = new DrawingStack(); var first = new DrawingButton(); var second = new DrawingButton();
        inner.Children.Add(first); inner.Children.Add(second);
        using var outer = new DrawingPopup { PlacementTarget = anchor, Content = inner };
        outer.IsOpen = true;
        using var b = new DrawingPopup { PlacementTarget = second, Content = "b" };
        using var a = new DrawingPopup { PlacementTarget = first, Content = "a" };
        b.IsOpen = true; a.IsOpen = true;
        CollectionAssert.AreEqual(new[] { b, a }, outer.OpenedPopups.ToArray(), "In opening order.");
        Assert.AreEqual(0, b.OpenedPopups.Count);
        using var deeper = new DrawingPopup { PlacementTarget = b, Content = "deeper" };
        deeper.IsOpen = true;
        CollectionAssert.AreEqual(new[] { deeper }, b.OpenedPopups.ToArray(), "A deeper popup belongs to its own enclosing popup.");
        CollectionAssert.AreEqual(new[] { b, a }, outer.OpenedPopups.ToArray());
        deeper.Close(false);
        a.Close(false);
        CollectionAssert.AreEqual(new[] { b }, outer.OpenedPopups.ToArray());
        b.Close(false); outer.Close(false);
        Assert.AreEqual(0, outer.OpenedPopups.Count);
    }
}
