using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DrawingGridTextBlockTests
{
    public TestContext TestContext { get; set; } = null!;
    [TestMethod]
    public void HostedNaturalSizeUpdatesReusedTemplateBeforeDrawing()
    {
        TestAppContext.EnsureInitialized();
        var template = new DrawingDataTemplate(_ => new DrawingTextBlock
        {
            Text = "abc", Theme = null, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Left
        });
        using var stack = new DrawingStack();
        using var leaf = (DrawingTextBlock)template.Create("first");
        stack.Children.Add(leaf);
        using var scene = new DrawingScene(null) { Content = stack };
        using var view = new MicroSugar.Mxui.Rendering.Hosting.DrawingContentView(scene);
        var context = new TextContext
        {
            ExposeTextMeasurement = true,
            MeasureSize = request => new Size(Math.Min(request.Text.Length * 10, request.Constraint.Width), 18)
        };
        var host = new TextHost(context);
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.OnLoaded();
        controller.InvalidateVisual();
        host.Draw();
        view.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new Size(30, 18), view.DesiredSize);

        stack.Children.Remove(leaf);
        leaf.DataContext = "reused";
        stack.Children.Add(leaf);
        view.Measure(double.PositiveInfinity, double.PositiveInfinity);
        leaf.Text = "abcdefghij";
        view.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new Size(100, 18), view.DesiredSize);
        var measured = context.Layouts.Last(layout => layout.Request.Text == "abcdefghij");
        Assert.AreEqual(0, measured.Disposals);

        // Repeating the same host measurement must reuse the current text layout.
        view.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreSame(measured, context.Layouts.Last(layout => layout.Request.Text == "abcdefghij"));
        Assert.IsNull(controller.LastError);
    }

    [TestMethod]
    public void TextMeasuredBeforeJoiningASceneReflowsItsParentOnceTheSceneCanShapeIt()
    {
        // a dialog body is measured to size its popup before it is shown (as WPF allows). Without a scene the
        // text has no shaping service and reports a provisional zero size; the row must not keep it afterwards.
        TestAppContext.EnsureInitialized();
        using var text = new DrawingTextBlock { Text = "abcdefghij", Theme = null, Foreground = Brushes.Black };
        using var icon = new DrawingBorder { Width = 32, Height = 32 };
        using var row = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 14 };
        row.Children.Add(icon); row.Children.Add(text);
        row.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new Size(46, 32), row.DesiredSize, "provisional size before the text can be shaped");

        using var root = new DrawingGrid();
        using var scene = new DrawingScene(null) { Content = root };
        var context = new TextContext
        {
            ExposeTextMeasurement = true,
            MeasureSize = request => new Size(Math.Min(request.Text.Length * 10, request.Constraint.Width), 18)
        };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            // The body joins a scene that has already drawn and is measured with the same constraint as before.
            root.Children.Add(row);
            row.Measure(double.PositiveInfinity, double.PositiveInfinity);
            Assert.AreEqual(new Size(146, 32), row.DesiredSize, "the same measure after joining the scene includes the shaped text");
            scene.UpdateLayout();
            Assert.AreEqual(100, text.LayoutRect.Width);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void EqualSizedTextChangeKeepsExplicitParentMeasureValid()
    {
        TestAppContext.EnsureInitialized();
        using var leaf = new DrawingTextBlock { Text = "one", Theme = null, Foreground = Brushes.Black };
        using var stack = new DrawingStack();
        stack.Children.Add(leaf);
        using var scene = new DrawingScene(null) { Content = stack };
        var context = new TextContext
        {
            ExposeTextMeasurement = true,
            MeasureSize = request => new Size(Math.Min(request.Text.Length * 10, request.Constraint.Width), 18)
        };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsTrue(stack.IsMeasureValid);
            leaf.Text = "two";
            scene.UpdateLayout();
            Assert.IsTrue(stack.IsMeasureValid);
            Assert.IsNotNull(scene.PendingDamage);
            var shaped = context.Layouts.Last(layout => layout.Request.Text == "two");
            var count = context.Layouts.Count;
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(count, context.Layouts.Count);
            Assert.AreSame(shaped, context.LastDrawn);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void WarmBoundedTextKeepsParentLayoutWhenOnlyIntrinsicWidthChanges(bool outsideFrame, bool useDerivedBlock)
    {
        TestAppContext.EnsureInitialized();
        using var leaf = useDerivedBlock ? new BoundedTextBlock() : new DrawingTextBlock();
        leaf.Text = "before";
        leaf.Theme = null;
        leaf.Foreground = Brushes.Black;
        using var stack = new DrawingStack();
        stack.Children.Add(leaf);
        using var scene = new DrawingScene(null) { Content = stack };
        var context = new TextContext
        {
            ExposeTextMeasurement = outsideFrame,
            MeasureSize = request => new Size(
                double.IsPositiveInfinity(request.Constraint.Width) ? request.Text.Length * 40 : request.Constraint.Width, 18)
        };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            var bounds = leaf.LayoutRect;

            leaf.Text = "updated";
            if (outsideFrame) scene.UpdateLayout();
            else Assert.IsFalse(leaf.PrepareRender(context));
            Assert.IsTrue(stack.IsMeasureValid);
            Assert.AreEqual(bounds, leaf.LayoutRect);
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual("updated", context.LastDrawn?.Request.Text);

            leaf.Measure(double.PositiveInfinity, double.PositiveInfinity);
            Assert.AreEqual(new Size(280, 18), leaf.DesiredSize);
        }
        finally { renderer.Detach(); }
    }
    private sealed class BoundedTextBlock : DrawingTextBlock
    {
        protected override bool CanReuseBoundedTextMeasure => true;
    }

    [TestMethod]
    public void ReusedTemplateTextExpandsBeyondItsPreviousDesiredWidth()
    {
        TestAppContext.EnsureInitialized();
        using var leaf = new DrawingTextBlock { Text = "Ready", Theme = null, Foreground = Brushes.Black, ClipToBounds = true };
        using var presenter = new DrawingContentPresenter { Content = leaf, HorizontalContentAlignment = HorizontalAlignment.Left };
        using var scene = new DrawingScene(null) { Content = presenter };
        var context = new TextContext
        {
            MeasureSize = request => new Size(
                double.IsPositiveInfinity(request.Constraint.Width) ? request.Text.Length * 10 : request.Constraint.Width, 18)
        };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(50d, leaf.LayoutRect.Width);

            leaf.Text = "Pending";
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));

            Assert.AreEqual(70d, leaf.LayoutRect.Width);
            Assert.AreEqual("Pending", context.LastDrawn?.Request.Text);
            Assert.AreEqual(70d, context.LastDrawn!.Request.Constraint.Width);
            Assert.IsFalse(context.Layouts.Any(layout => layout.Request.Text == "Pending" &&
                layout.Request.Constraint.Width == 50), "Preparing a recycled label must not shape it at the obsolete width.");
        }
        finally { renderer.Detach(); }
    }

    // Backends report a bounded layout's box (the constraint width) as its size so aligned
    // lines fit inside it. The text's desired width must still be its content width, the
    // same before and after the block has been painted (150.94 -> 1246).
    [TestMethod]
    [DataRow(true, TextLayoutWrapping.NoWrap)]
    [DataRow(true, TextLayoutWrapping.Wrap)]
    [DataRow(false, TextLayoutWrapping.NoWrap)]
    [DataRow(false, TextLayoutWrapping.Wrap)]
    public void DockedTextKeepsItsContentWidthAfterPaintingAndRemeasure(bool outsideFrame, TextLayoutWrapping wrapping)
    {
        TestAppContext.EnsureInitialized();
        using var text = new DrawingTextBlock { Text = "brand", Theme = null, Foreground = Brushes.Black, Wrapping = wrapping };
        using var fill = new Cell(1000, 18);
        using var dock = new DrawingDockPanel();
        DrawingDockPanel.SetDock(text, Dock.Left);
        dock.Children.Add(text);
        dock.Children.Add(fill);
        using var scene = new DrawingScene(null) { Content = dock };
        var info = new RenderSurfaceInfo(new Size(400, 100), 400, 100, 1, 1, 1);
        var context = new TextContext { Info = info, ExposeTextMeasurement = outsideFrame, MeasureSize = BoxSizedLayout };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            AssertDocked();

            // Any later measure pass (a popup opening, a sibling changing) re-measures the
            // docked text at the same remaining width it was first measured with.
            text.InvalidateMeasure();
            scene.UpdateLayout();
            AssertDocked();
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
            AssertDocked();
        }
        finally { renderer.Detach(); }

        void AssertDocked()
        {
            Assert.AreEqual(50d, text.DesiredSize.Width, "desired width");
            Assert.AreEqual(50d, text.LayoutRect.Width, "text width");
            Assert.AreEqual(350d, fill.LayoutRect.Width, "remaining width");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TextPaintedAtAFullSlotMeasuresItsContentWidthWhenDockedLater(bool outsideFrame)
    {
        TestAppContext.EnsureInitialized();
        using var text = new DrawingTextBlock { Text = "brand", Theme = null, Foreground = Brushes.Black };
        using var fill = new Cell(1000, 18);
        using var dock = new DrawingDockPanel();
        DrawingDockPanel.SetDock(text, Dock.Left);
        dock.Children.Add(text);
        using var scene = new DrawingScene(null) { Content = dock };
        var info = new RenderSurfaceInfo(new Size(400, 100), 400, 100, 1, 1, 1);
        var context = new TextContext { Info = info, ExposeTextMeasurement = outsideFrame, MeasureSize = BoxSizedLayout };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            // As the last child the text fills the panel and is shaped at the full width.
            Assert.AreEqual(400d, text.LayoutRect.Width);
            Assert.AreEqual(400d, context.LastDrawn?.Request.Constraint.Width);

            dock.Children.Add(fill);
            scene.UpdateLayout();
            Assert.AreEqual(50d, text.DesiredSize.Width);
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(50d, text.DesiredSize.Width);
            Assert.AreEqual(50d, text.LayoutRect.Width);
            Assert.AreEqual(350d, fill.LayoutRect.Width);
        }
        finally { renderer.Detach(); }
    }

    // A block that is not stretched is arranged at its content width. Centered, trailing and
    // right-to-left text must be shaped in that box; leading-edge text keeps the measured box.
    [TestMethod]
    [DataRow("Brand", HorizontalAlignment.Left, TextLayoutAlignment.Start, TextLayoutDirection.Auto)]
    [DataRow("品牌名称", HorizontalAlignment.Center, TextLayoutAlignment.Start, TextLayoutDirection.Auto)]
    [DataRow("ブランド名", HorizontalAlignment.Center, TextLayoutAlignment.Center, TextLayoutDirection.Auto)]
    [DataRow("Brand", HorizontalAlignment.Left, TextLayoutAlignment.End, TextLayoutDirection.Auto)]
    [DataRow("品牌名称", HorizontalAlignment.Right, TextLayoutAlignment.Center, TextLayoutDirection.Auto)]
    [DataRow("العلامة", HorizontalAlignment.Right, TextLayoutAlignment.Start, TextLayoutDirection.RightToLeft)]
    [DataRow("ブランド名", HorizontalAlignment.Stretch, TextLayoutAlignment.Center, TextLayoutDirection.Auto)]
    public void AlignedTextIsShapedInItsArrangedBox(string caption, HorizontalAlignment placement,
        TextLayoutAlignment alignment, TextLayoutDirection direction)
    {
        foreach (var outsideFrame in new[] { true, false })
        {
            TestAppContext.EnsureInitialized();
            using var text = new DrawingTextBlock
            {
                Text = caption, Theme = null, Foreground = Brushes.Black,
                HorizontalAlignment = placement, TextAlignment = alignment, Direction = direction
            };
            using var stack = new DrawingStack();
            stack.Children.Add(text);
            using var scene = new DrawingScene(null) { Content = stack };
            var info = new RenderSurfaceInfo(new Size(400, 100), 400, 100, 1, 1, 1);
            var context = new TextContext { Info = info, ExposeTextMeasurement = outsideFrame, MeasureSize = BoxSizedLayout };
            var renderer = scene.CreateRenderer();
            renderer.Attach(context);
            try
            {
                renderer.Resize(info);
                scene.OnLoaded();
                for (var frame = 1; frame <= 3; frame++) renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
                var content = caption.Length * 10d;
                var stretched = placement == HorizontalAlignment.Stretch;
                Assert.AreEqual(content, text.DesiredSize.Width, $"desired width, outside frame {outsideFrame}");
                Assert.AreEqual(stretched ? 400 : content, text.LayoutRect.Width);
                Assert.AreEqual(placement switch { HorizontalAlignment.Center => 200 - content / 2, HorizontalAlignment.Right => 400 - content, _ => 0d },
                    text.LayoutRect.X);
                var leading = alignment == TextLayoutAlignment.Start && direction != TextLayoutDirection.RightToLeft;
                Assert.AreEqual(stretched || leading ? 400 : content, context.LastDrawn?.Request.Constraint.Width,
                    $"drawn box, outside frame {outsideFrame}");

                // Stable frames reuse the drawn layout instead of alternating between boxes.
                var drawn = context.LastDrawn;
                var count = context.Layouts.Count;
                renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
                text.InvalidateVisual();
                renderer.Render(new(5, TimeSpan.Zero, TimeSpan.Zero));
                Assert.AreEqual(count, context.Layouts.Count, "stable frames must not reshape");
                Assert.AreSame(drawn, context.LastDrawn);
            }
            finally { renderer.Detach(); }
        }
    }

    // Host shaping and line offsets with Latin, CJK, Japanese, right-to-left and mixed text.
    [TestMethod]
    [DataRow("Mxui Preview")]
    [DataRow("打印预览与模板报表")]
    [DataRow("印刷プレビュー")]
    [DataRow("معاينة الطباعة")]
    [DataRow("Mxui 打印 プリント 2026")]
    public void MultilingualTextKeepsContentWidthAndAlignmentWithSkiaShaping(string caption)
    {
        TestAppContext.EnsureInitialized();
        TestSnapshots.Capture(600, 200, drawingContext =>
        {
            var font = new FontDescriptor("Arial", 20);
            double natural;
            using (var probe = ((ITextLayoutContext)drawingContext).CreateTextLayout(new(caption, font)))
                natural = probe.Metrics.Size.Width;
            Assert.IsTrue(natural > 0 && natural < 400, $"natural width {natural}");

            // Docked label: content width before and after painting and remeasure.
            foreach (var outsideFrame in new[] { true, false })
            {
                using var text = new DrawingTextBlock { Text = caption, Theme = null, Foreground = Brushes.Black, TextStyle = font };
                using var fill = new Cell(1000, 18);
                using var dock = new DrawingDockPanel();
                dock.Children.Add(text);
                dock.Children.Add(fill);
                Run(dock, outsideFrame, (context, renderer) =>
                {
                    Assert.AreEqual(natural, text.DesiredSize.Width, 0.01, $"docked, outside frame {outsideFrame}");
                    text.InvalidateMeasure();
                    renderer.Render(new(10, TimeSpan.Zero, TimeSpan.Zero));
                    renderer.Render(new(11, TimeSpan.Zero, TimeSpan.Zero));
                    Assert.AreEqual(natural, text.DesiredSize.Width, 0.01, $"docked after remeasure, outside frame {outsideFrame}");
                    Assert.AreEqual(500 - text.LayoutRect.Width, fill.LayoutRect.Width, 0.01);
                });
            }

            // Ink placement: centered block, centered text in a stretched block, and edge placement.
            foreach (var (placement, alignment, expectedCenter) in new[]
            {
                (HorizontalAlignment.Center, TextLayoutAlignment.Center, 250d),
                (HorizontalAlignment.Center, TextLayoutAlignment.Start, 250d),
                (HorizontalAlignment.Stretch, TextLayoutAlignment.Center, 250d),
                (HorizontalAlignment.Right, TextLayoutAlignment.Start, 500 - natural / 2),
                (HorizontalAlignment.Left, TextLayoutAlignment.End, natural / 2),
            })
            foreach (var outsideFrame in new[] { true, false })
            {
                using var text = new DrawingTextBlock
                {
                    Text = caption, Theme = null, Foreground = Brushes.Black, TextStyle = font,
                    HorizontalAlignment = placement, TextAlignment = alignment
                };
                using var stack = new DrawingStack();
                stack.Children.Add(text);
                Run(stack, outsideFrame, (context, _) =>
                {
                    var layout = context.LastDrawn!;
                    Assert.AreEqual(1, layout.Metrics.LineCount);
                    var line = layout.Metrics.Lines[0];
                    var center = text.LayoutRect.X + line.Left + line.Width / 2;
                    Assert.AreEqual(expectedCenter, center, 1,
                        $"{placement}/{alignment}, outside frame {outsideFrame}: ink {text.LayoutRect.X + line.Left}..{text.LayoutRect.X + line.Left + line.Width}");
                    Assert.IsTrue(line.Left >= -0.01 && line.Left + line.Width <= text.LayoutRect.Width + 0.5,
                        $"{placement}/{alignment}: ink must stay inside the block ({line.Left}+{line.Width} in {text.LayoutRect.Width})");
                });
            }

            void Run(DrawingElement content, bool outsideFrame, Action<PlatformTextContext, IRenderSurfaceRenderer> check)
            {
                using var scene = new DrawingScene(null) { Content = content };
                var info = new RenderSurfaceInfo(new Size(500, 100), 500, 100, 1, 1, 1);
                var context = new PlatformTextContext(drawingContext) { Info = info, ExposeTextMeasurement = outsideFrame };
                var renderer = scene.CreateRenderer();
                renderer.Attach(context);
                try
                {
                    renderer.Resize(info);
                    scene.OnLoaded();
                    for (var frame = 1; frame <= 3; frame++) renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
                    check(context, renderer);
                }
                finally { renderer.Detach(); }
            }
        });
    }
    private sealed class PlatformTextContext(IDrawingContext drawingContext) : TextContext
    {
        public override TextLayout CreateTextLayout(TextLayoutRequest request) =>
            ((ITextLayoutContext)drawingContext).CreateTextLayout(request);
    }

    // Matches Skia, GTK, DirectWrite, Win2D and Android: an unbounded layout is as wide as its
    // ink; a bounded one reports the constraint (the alignment box) as its width.
    private static Size BoxSizedLayout(TextLayoutRequest request)
    {
        var ink = request.Text.Length * 10d;
        if (double.IsPositiveInfinity(request.Constraint.Width)) return new Size(ink, 18);
        var lines = request.Wrapping == TextLayoutWrapping.Wrap && request.Constraint.Width > 0
            ? Math.Max(1, Math.Ceiling(ink / request.Constraint.Width)) : 1;
        return new Size(request.Constraint.Width, 18 * lines);
    }

    [TestMethod]
    [DataRow("shorter")]
    [DataRow("wrapped")]
    [DataRow("bound")]
    public void ExplicitLayoutMeasuresChangedCaptionBeforeDrawing(string scenario)
    {
        TestAppContext.EnsureInitialized();
        var initial = scenario == "shorter" ? "abcdefghij" : "abc";
        var updated = scenario == "shorter" ? "abc" : "abcdefghij";
        using var leaf = new DrawingTextBlock
        {
            Theme = null,
            HorizontalAlignment = HorizontalAlignment.Left,
            Wrapping = scenario == "wrapped" ? TextLayoutWrapping.Wrap : TextLayoutWrapping.NoWrap,
            Text = initial
        };
        var model = new CaptionModel(initial);
        if (scenario == "bound")
            leaf.SetBinding(DrawingTextBlock.TextProperty,
                new TypedBinding<CaptionModel, string>(model, static item => item.Text, nameof(CaptionModel.Text)));
        using var stack = new DrawingStack();
        stack.Children.Add(leaf);
        using var scene = new DrawingScene(null) { Content = stack };
        var width = scenario == "wrapped" ? 40 : 200;
        var info = new RenderSurfaceInfo(new Size(width, 200), width, 200, 1, 1, 1);
        var context = new TextContext
        {
            Info = info,
            ExposeTextMeasurement = true,
            MeasureSize = request =>
            {
                var inkWidth = request.Text.Length * 10d;
                var layoutWidth = Math.Min(inkWidth, request.Constraint.Width);
                var lines = request.Wrapping == TextLayoutWrapping.Wrap && layoutWidth > 0 ? Math.Ceiling(inkWidth / layoutWidth) : 1;
                return new Size(layoutWidth, 18 * lines);
            }
        };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            var original = leaf.DesiredSize;
            if (scenario == "bound") model.Change(updated);
            else leaf.Text = updated;
            Assert.AreEqual(updated, leaf.Text);
            scene.UpdateLayout();
            var immediate = leaf.DesiredSize;
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
            var painted = leaf.DesiredSize;
            TestContext.WriteLine($"{scenario} original={original} immediate={immediate} afterpaint={painted}");
            Assert.AreEqual(scenario == "wrapped" ? new Size(40, 54) : new Size(updated.Length * 10, 18), immediate);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void ColdZeroWidthMeasurementDefersBoundedShapingOnAnAttachedSurface()
    {
        using var scene = new DrawingScene(null);
        using var text = new DrawingTextBlock { Theme = null, Text = "fresh caption" };
        var context = new TextContext
        {
            ExposeTextMeasurement = true,
            MeasureSize = request => new Size(Math.Min(80, request.Constraint.Width), 18)
        };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            using var update = scene.BeginUpdate();
            scene.Children.Add(text);
            Assert.AreSame(scene, text.VisualRoot);
            Assert.IsNotNull(scene.TextLayoutOutsideFrame);
            Assert.HasCount(0, context.Layouts);
            var thread = Environment.CurrentManagedThreadId;
            var deferred = 0;
            using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
            {
                if (sample.ThreadId == thread && sample.Stage == "Text.Layout.DeferZeroWidth") deferred++;
            });
            text.Measure(0, 100);
            Assert.AreEqual(1, deferred);
            Assert.HasCount(1, context.Layouts);
            Assert.IsTrue(double.IsPositiveInfinity(context.Layouts[0].Request.Constraint.Width));
            text.Measure(200, 100);
            Assert.HasCount(2, context.Layouts);
            Assert.AreEqual(200d, context.Layouts[1].Request.Constraint.Width);
            Assert.AreEqual(new Size(80, 18), text.DesiredSize);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void SynchronousSizeChangeStillPreparesSelectionHitTestingAndBaseline()
    {
        TestAppContext.EnsureInitialized();
        using var leaf = new MeasuringTextBlock
        {
            Theme = null, Text = "abc", IsSelectable = true, Foreground = Brushes.Black, SelectionBrush = Brushes.Blue
        };
        using var peer = new Cell(20, 25);
        DrawingSpace.SetBaseline(peer, 16);
        using var row = new DrawingSpace
        {
            Theme = null, Alignment = SpaceAlignment.Baseline, ColumnSpacing = 0
        };
        row.Children.Add(leaf);
        row.Children.Add(peer);
        using var scene = new DrawingScene(null) { Content = row };
        var context = new SelectionTextContext { ExposeTextMeasurement = true };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            scene.OnGotFocus(EventArgs.Empty);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(16d, leaf.LayoutRect.Top + leaf.BaselineOffset);
            leaf.Text = "abcdefgh";
            scene.UpdateLayout();
            var resized = context.Layouts.Last(layout => layout.Request.Text == "abcdefgh");
            Assert.AreEqual(20d, leaf.BaselineOffset);
            Assert.AreEqual(leaf.LayoutRect.Top + 20, peer.LayoutRect.Top + 16);
            Assert.IsFalse(leaf.IsPreparedClean, "Session-dependent preparation must remain pending after synchronous shaping.");

            var bounds = leaf.LayoutRect;
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10));
            scene.OnPointerReleased(Pointer(PointerPhase.Released, 30));
            var preparations = leaf.Preparations;
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsGreaterThan(preparations, leaf.Preparations);
            Assert.AreEqual("bc", leaf.SelectedText);
            Assert.AreSame(resized, context.HitLayout);
            Assert.AreSame(resized, context.RangeLayout);
            Assert.AreEqual(new Rect(10, 0, 20, 26), context.SelectionInk);

            PointerEventArgs Pointer(PointerPhase phase, double x) => new(phase, PointerDeviceType.Mouse)
            {
                X = bounds.X + x, Y = bounds.Y + 8, Button = MouseButton.Left, PointerId = 1
            };
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    [DataRow("device")]
    [DataRow("dpi")]
    [DataRow("reattach")]
    public void OutsideFrameTextLayoutIsRetiredBeforeRenderingToChangedSurface(string change)
    {
        TestAppContext.EnsureInitialized();
        using var leaf = new DrawingTextBlock { Theme = null, Text = "before", Foreground = Brushes.Black };
        using var scene = new DrawingScene(null) { Content = leaf };
        var context = new TextContext { ExposeTextMeasurement = true };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            leaf.Text = "before reset";
            scene.UpdateLayout();
            var previous = context.Layouts.Last(layout => layout.Request.Text == "before reset" && !layout.IsDisposed);
            if (change == "reattach")
            {
                renderer.Detach();
                context = new TextContext { ExposeTextMeasurement = true };
                renderer.Attach(context);
            }
            else if (change == "dpi") context.Info = new(new Size(200, 100), 300, 150, 1.5, 1.5, context.Info.Generation);
            else context.Info = new(new Size(200, 100), 200, 100, 1, 1, context.Info.Generation + 1);
            renderer.Resize(context.Info);
            Assert.AreEqual(1, previous.Disposals);
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsNotNull(context.LastDrawn);
            Assert.AreNotSame(previous, context.LastDrawn);
            Assert.IsFalse(context.LastDrawn.IsDisposed);
            Assert.AreEqual("before reset", context.LastDrawn.Request.Text);
        }
        finally { renderer.Detach(); }
    }

    private sealed class CaptionModel(string initial) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Text { get; private set; } = initial;
        public void Change(string next)
        {
            Text = next;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }

    [TestMethod]
    [DataRow("scene", false)]
    [DataRow("scene", true)]
    [DataRow("stack", false)]
    [DataRow("stack", true)]
    [DataRow("auto-grid", false)]
    [DataRow("auto-grid", true)]
    [DataRow("unbounded-view", false)]
    [DataRow("unbounded-view", true)]
    public void ExplicitLayoutUsesChangedTextSizeBeforeDrawing(string entry, bool bypassDeferral)
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null);
        using var leaf = bypassDeferral ? new MeasuringTextBlock() : new DrawingTextBlock();
        leaf.Text = "abc";
        leaf.Theme = null;
        leaf.HorizontalAlignment = HorizontalAlignment.Left;
        using var parent = entry == "auto-grid" ? (DrawingElement)new DrawingGrid() : new DrawingStack();
        if (parent is DrawingGrid grid) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        ((IDrawingContainer)parent).Children.Add(leaf);
        scene.Content = parent;
        using var view = new MicroSugar.Mxui.Rendering.Hosting.DrawingContentView(scene);
        var context = new TextContext
        {
            ExposeTextMeasurement = true,
            MeasureSize = request => new Size(Math.Min(request.Text.Length * 10, request.Constraint.Width), 18)
        };
        var renderer = scene.CreateRenderer();
        renderer.Attach(context);
        try
        {
            renderer.Resize(context.Info);
            scene.OnLoaded();
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            double Measure()
            {
                if (entry == "scene")
                {
                    scene.UpdateLayout();
                    return leaf.LayoutRect.Width;
                }
                if (entry == "unbounded-view")
                {
                    view.Measure(double.PositiveInfinity, double.PositiveInfinity);
                    return view.DesiredSize.Width;
                }
                parent.Measure(200, 100);
                parent.Arrange(new Rect(0, 0, 200, 100));
                return leaf.DesiredSize.Width;
            }
            var oldWidth = Measure();
            leaf.Text = "abcdefghij";
            var synchronousWidth = Measure();
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
            var paintedWidth = Measure();
            TestContext.WriteLine($"entry={entry} bypass={bypassDeferral} before={oldWidth} sync={synchronousWidth} afterpaint={paintedWidth}");
            Assert.AreEqual(100d, synchronousWidth);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void ColdZeroWidthPreparationPublishesIntrinsicMetricsBeforeCreatingBoundedInk()
    {
        using var text = new DrawingTextBlock { Theme = null, Text = "fresh text" };
        var context = new TextContext { MeasureSize = request => new(double.IsPositiveInfinity(request.Constraint.Width) ? 80 : Math.Min(80, request.Constraint.Width), 18) };
        text.Measure(0, 100);
        Assert.IsTrue(text.PrepareRender(context));
        Assert.AreEqual(1, context.Layouts.Count); Assert.IsTrue(double.IsPositiveInfinity(context.Layouts[0].Request.Constraint.Width));
        text.Measure(200, 100); text.Arrange(new Rect(0, 0, 200, 18)); text.PrepareRender(context);
        Assert.AreEqual(2, context.Layouts.Count); Assert.AreEqual(200d, context.Layouts[^1].Request.Constraint.Width);
        Assert.IsFalse(text.PrepareRender(context));
        using var zero = new DrawingTextBlock { Theme = null, Text = "zero viewport" };
        zero.Measure(0, 100); zero.PrepareRender(context); zero.PrepareRender(context);
        Assert.AreEqual(0d, context.Layouts[^1].Request.Constraint.Width);
        Assert.IsFalse(zero.PrepareRender(context), "A genuinely empty viewport must settle rather than request frames forever.");
        using var direct = new DrawingTextBlock { Theme = null, Text = "direct draw" };
        direct.Measure(0, 100); direct.Draw(context);
        Assert.AreEqual("direct draw", context.Layouts[^1].Request.Text);
        Assert.AreEqual(0d, context.Layouts[^1].Request.Constraint.Width);
    }

    [TestMethod]
    public void IntrinsicMetricChangeSurvivesFailedBoundedLayoutEvenWhenBoundedSizeStaysEqual()
    {
        using var text = new MeasuringTextBlock { Text = "before" };
        var context = new TextContext { MeasureSize = request =>
            new Size(double.IsPositiveInfinity(request.Constraint.Width) && request.Text == "after" ? 80 : 40, 18) };
        text.Measure(40, double.PositiveInfinity); text.Arrange(new Rect(0, 0, 40, 18)); text.Draw(context);
        text.Measure(40, double.PositiveInfinity);
        var retained = context.Layouts.Last();
        text.Text = "after"; text.Measure(40, double.PositiveInfinity);
        var measures = text.Measures;
        context.FailBoundedCreation = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => text.Draw(context));
        Assert.AreEqual(0, retained.Disposals);
        context.FailBoundedCreation = false; text.Draw(context); text.Measure(40, double.PositiveInfinity);
        Assert.AreEqual(measures + 1, text.Measures, "Retry must publish the pending intrinsic size change even when clipped dimensions match.");
        Assert.AreEqual(1, retained.Disposals);
        text.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(80d, text.DesiredSize.Width);
    }
    [TestMethod]
    public void DerivedTextPreparationRunsAfterWarmMeasureInvalidation()
    {
        TestAppContext.EnsureInitialized();
        using var text = new MeasuringTextBlock { Theme = null, Text = "abc", Foreground = Brushes.Black };
        using var scene = new DrawingScene(null) { Content = text };
        var surface = new SelectionTextContext { ExposeTextMeasurement = true };
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            scene.OnLoaded();
            for (var frame = 1; frame <= 3; frame++)
                renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));

            var preparations = text.Preparations;
            text.InvalidateMeasure();
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));

            Assert.IsGreaterThan(preparations, text.Preparations);
        }
        finally { renderer.Detach(); }
    }

    private sealed class MeasuringTextBlock : DrawingTextBlock
    {
        public int Measures;
        public int Preparations;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
        public override bool PrepareRender(IDrawingContext context)
        {
            Preparations++;
            return base.PrepareRender(context);
        }
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void ResourceRetirementKeepsProvisionalGeometryButRefreshesBackendMetricsBeforePainting(bool changedMetrics)
    {
        using var text = new DrawingTextBlock { Theme = null, Text = "fallback 中文" };
        var context = new TextContext();
        text.Measure(200, double.PositiveInfinity); text.Arrange(new(0, 0, 200, 18)); text.Draw(context);
        text.Measure(200, double.PositiveInfinity); Assert.AreEqual(new Size(40, 18), text.DesiredSize);
        var old = context.Layouts.ToArray(); text.ReleaseDrawingResources();
        Assert.IsTrue(old.All(layout => layout.IsDisposed));
        text.InvalidateMeasure(); text.Measure(200, double.PositiveInfinity);
        Assert.AreEqual(new Size(40, 18), text.DesiredSize, "Retiring a backend must not collapse previously measured logical rows to zero.");
        if (changedMetrics) context.MeasureSize = _ => new Size(80, 24);
        Assert.AreEqual(changedMetrics, text.PrepareRender(context), "Fresh resources only reflow changed metrics.");
        Assert.AreEqual(old.Length + 2, context.Layouts.Count, "Natural and bounded layouts must both be recreated, even for equal requests.");
        text.Measure(200, double.PositiveInfinity);
        Assert.AreEqual(changedMetrics ? new Size(80, 24) : new Size(40, 18), text.DesiredSize);
        Assert.IsFalse(text.PrepareRender(context)); Assert.AreEqual(old.Length + 2, context.Layouts.Count);
    }
    [TestMethod]
    public void ChangedTextWithEqualBackendDimensionsReplacesInkWithoutExtraLayoutPasses()
    {
        using var scene = new DrawingScene(null); using var stack = new DrawingStack();
        using var text = new DrawingTextBlock { Text = "before" };
        scene.Content = stack; stack.Children.Add(text);
        var context = new TextContext(); var renderer = scene.CreateRenderer();
        renderer.Attach(context); renderer.Resize(context.Info);
        scene.OnLoaded();
        var previous = RenderPerformanceDiagnostics.Sink; var passes = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Scene.Layout") passes++; };
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsFalse(scene.HasPendingDamage, "The cold text preparation frame must settle before replacing its ink.");
            var old = context.Layouts.Last(); var oldBounds = text.LayoutRect;
            text.Text = "after"; passes = 0;
            Assert.IsNotNull(scene.PendingDamage, "Replacing prepared text must retain local ink damage until its new metrics are known.");
            Assert.IsLessThan(context.Info.LogicalSize.Height, scene.PendingDamage.Value.Height);
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, passes, "Equal metrics require the normal initial layout pass, not extra prepare/reflow passes.");
            Assert.AreEqual(oldBounds, text.LayoutRect); Assert.AreEqual(1, old.Disposals);
            Assert.AreEqual("after", context.Layouts.Last().Request.Text);

            context.MeasureSize = _ => new Size(60, 30);
            text.Text = "larger metrics";
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(30d, text.LayoutRect.Height, "A backend metric change must still reflow its parent.");
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; renderer.Detach(); }
    }
    [TestMethod]
    public void DataGridPixelWheelBurstsRealizeOncePerFrameAndKeepRetainedTextLayouts()
    {
        var source = new DrawingDataGridContractTests.IndexedRows(20000);
        using var mounted = new DrawingDataGridContractTests.Mounted(source, 1);
        var grid = mounted.Grid; var part = mounted.Part; var scene = mounted.Scene;
        var context = new TextContext { Info = new(new Size(700, 500), 700, 500, 1, 1) };
        var renderer = scene.CreateRenderer(); renderer.Attach(context); renderer.Resize(context.Info);
        var previous = RenderPerformanceDiagnostics.Sink; var realizations = 0;
        var stages = new Dictionary<string, int>();
        RenderPerformanceDiagnostics.Sink = (stage, _, _) =>
        {
            if (stage == "DataGrid.Realize") realizations++;
            stages.TryGetValue(stage, out var calls); stages[stage] = calls + 1;
        };
        try
        {
            void Paint() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            void Wheel(double delta) => scene.OnPointerWheelChanged(new(MicroSugar.Mxui.Input.PointerPhase.WheelChanged, MicroSugar.Mxui.Input.PointerDeviceType.Mouse)
            { X = 10, Y = grid.ActualColumnHeaderHeight + 8, DeltaY = -delta });
            grid.ScrollTo(0, 180.4); Paint(); Paint();
            Assert.IsGreaterThan(0, context.PathClips, "The recording context must retain the template's rounded clipping path.");
            var layouts = context.Layouts.Count; var slots = part.RealizedRows.Select(row => row.LayoutRect).ToArray();
            source.Reads = 0; realizations = 0; stages.Clear();
            for (var input = 0; input < 30; input++) Wheel(.01);
            Assert.AreEqual(0, realizations, "Input bursts must queue visual work, not bind and paint every event.");
            Paint();
            Assert.AreEqual(1, realizations); Assert.AreEqual(0, source.Reads);
            Assert.IsFalse(stages.ContainsKey("DataGrid.Row.Enter"));
            Assert.AreEqual(1, stages["Scene.Prepare"]);
            Assert.AreEqual(1, stages["Scene.Traverse"], "Traversal scope is per root, not per node.");
            Assert.AreEqual(1, stages["Drawing.Session.Begin"]);
            Assert.AreEqual(1, stages["Drawing.Session.End"]);
            Assert.AreEqual(layouts, context.Layouts.Count, "Pixel scrolling must reuse the retained backend text layouts.");
            CollectionAssert.AreEqual(slots, part.RealizedRows.Select(row => row.LayoutRect).ToArray());
            Assert.AreEqual(180.7, part.VerticalOffset, .001);
            realizations = 0; stages.Clear();
            for (var input = 0; input < 3; input++) Wheel(grid.RowHeight / 3);
            Assert.AreEqual(0, realizations); Paint();
            Assert.AreEqual(1, realizations); Assert.AreEqual(1, source.Reads, "A coalesced one-row move fetches one entering row.");
            Assert.AreEqual(1, stages["DataGrid.Row.Enter"]);
            Assert.AreEqual(1, stages["DataGrid.Realize.Layout"]);
            Assert.IsTrue(grid.RealizedRowCount < 15);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; renderer.Detach(); }
    }
    [TestMethod]
    public void GridResolvesAutoPixelStarSpacingAndAlignment()
    {
        using var grid = new DrawingGrid { ColumnSpacing = 5, RowSpacing = 3 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Pixels(30)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(2)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1)));
        using var first = new Cell(20, 12);
        using var second = new Cell(5, 8);
        using var third = new Cell(4, 6) { HorizontalAlignment = HorizontalAlignment.Center };
        DrawingGrid.SetColumn(second, 1);
        DrawingGrid.SetColumn(third, 3);
        DrawingGrid.SetRow(third, 1);
        grid.Children.Add(first); grid.Children.Add(second); grid.Children.Add(third);
        grid.Measure(200, 100);
        grid.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(new Rect(0, 0, 20, 12), first.LayoutRect);
        Assert.AreEqual(new Rect(25, 0, 30, 12), second.LayoutRect);
        Assert.AreEqual(175.5d, third.LayoutRect.X, 0.001);
        Assert.AreEqual(15d, third.LayoutRect.Y, 0.001);
        Assert.AreEqual(4d, third.LayoutRect.Width, 0.001);
        Assert.AreEqual(85d, third.LayoutRect.Height, 0.001);
    }

    [TestMethod]
    public void AttachedPlacementAndDefinitionsInvalidateLayout()
    {
        using var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(30));
        grid.ColumnDefinitions.Add(new ColumnDefinition(40));
        using var child = new Cell(10, 10);
        grid.Children.Add(child);
        grid.Arrange(new Rect(0, 0, 100, 30));
        Assert.AreEqual(0d, child.LayoutRect.X);
        DrawingGrid.SetColumn(child, 1);
        grid.UpdateLayout();
        Assert.AreEqual(30d, child.LayoutRect.X);
        grid.ColumnDefinitions[0].Width = GridLength.Pixels(45);
        grid.UpdateLayout();
        Assert.AreEqual(45d, child.LayoutRect.X);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingGrid.SetColumn(child, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingGrid.SetRowSpan(child, 0));
    }

    [TestMethod]
    public void GridAutoSpanAndUnboundedStarRemainFinite()
    {
        using var grid = new DrawingGrid { ColumnSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        using var child = new Cell(44, 10);
        DrawingGrid.SetColumnSpan(child, 2);
        grid.Children.Add(child);
        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(44d, grid.DesiredSize.Width, 0.001);
        grid.Arrange(new Rect(0, 0, 44, 10));
        Assert.AreEqual(44d, child.LayoutRect.Width, 0.001);
        using var unbounded = new DrawingGrid();
        using var starChild = new Cell(27, 9);
        unbounded.Children.Add(starChild);
        unbounded.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new Size(27, 9), unbounded.DesiredSize);
    }

    [TestMethod]
    public void TextBlockUsesBackendMetricsThenReflowsAndReleasesLayout()
    {
        using var block = new DrawingTextBlock { Text = "hello", Wrapping = TextLayoutWrapping.Wrap };
        var surface = new TextContext();
        block.Measure(80, double.PositiveInfinity);
        Assert.AreEqual(Size.Zero, block.DesiredSize);
        block.Arrange(new Rect(0, 0, 80, 0));
        block.Draw(surface);
        var drawings = surface.Layouts.Where(layout => !double.IsInfinity(layout.Request.Constraint.Width)).ToList();
        Assert.HasCount(1, drawings);
        Assert.AreEqual(80d, drawings[0].Request.Constraint.Width);
        Assert.AreEqual(1, surface.Layouts.Single(layout => double.IsInfinity(layout.Request.Constraint.Width)).Disposals);
        block.Measure(80, double.PositiveInfinity);
        Assert.AreEqual(new Size(40, 18), block.DesiredSize);
        block.Arrange(new Rect(0, 0, 80, 18));
        block.Draw(surface);
        Assert.HasCount(1, surface.Layouts.Where(layout => !double.IsInfinity(layout.Request.Constraint.Width)));
        block.Foreground = Colors.Red;
        block.Draw(surface);
        Assert.HasCount(1, surface.Layouts.Where(layout => !double.IsInfinity(layout.Request.Constraint.Width)));
        block.Text = "changed";
        block.Draw(surface);
        drawings = surface.Layouts.Where(layout => !double.IsInfinity(layout.Request.Constraint.Width)).ToList();
        Assert.HasCount(2, drawings);
        Assert.AreEqual(1, drawings[0].Disposals);
        block.ReleaseDrawingResources(); block.ReleaseDrawingResources();
        Assert.AreEqual(1, drawings[1].Disposals);
        block.Draw(surface);
        Assert.HasCount(3, surface.Layouts.Where(layout => !double.IsInfinity(layout.Request.Constraint.Width)));
    }

    [TestMethod]
    public void AutoColumnCanGrowFromFirstBackendMeasurement()
    {
        using var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        using var block = new DrawingTextBlock { Text = "intrinsic" };
        grid.Children.Add(block);
        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(0d, grid.DesiredSize.Width);
        grid.Arrange(new Rect(0, 0, 100, 20));
        block.Draw(new TextContext());
        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(40d, grid.DesiredSize.Width);
    }

    [TestMethod]
    public void TextLayoutCreationFailureRetainsPreviousLayoutAndRetries()
    {
        using var block = new DrawingTextBlock { Text = "first" };
        var surface = new TextContext();
        block.Arrange(new Rect(0, 0, 80, 20));
        block.Draw(surface);
        var original = surface.Layouts.Last();
        block.Text = "second";
        surface.FailCreation = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => block.Draw(surface));
        Assert.IsFalse(original.IsDisposed);
        surface.FailCreation = false;
        block.Draw(surface);
        Assert.AreEqual(1, original.Disposals);
    }

    [TestMethod]
    public void GridIgnoresHiddenChildrenAndRejectsInvalidTracks()
    {
        using var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        using var child = new Cell(25, 10);
        grid.Children.Add(child);
        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(25d, grid.DesiredSize.Width);
        child.IsVisible = false;
        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(0d, grid.DesiredSize.Width);
        grid.ColumnDefinitions[0].Width = GridLength.Star(-1);
        Assert.ThrowsExactly<InvalidOperationException>(() => grid.Measure(100, 20));
        grid.ColumnDefinitions[0].Width = GridLength.Auto;
        grid.ColumnSpacing = -1;
        Assert.AreEqual(0d, grid.ColumnSpacing); // The shared property setter rejects invalid values.
    }

    [TestMethod]
    public void NewDrawingContractsRemainInCore()
    {
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(IDrawingGrid).Assembly);
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(IDrawingTextBlock).Assembly);
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(TextLayoutRequest).Assembly);
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(FontDescriptor).Assembly);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void StableTextDrawsReuseRequestsButInheritedFontsContributorsAndVirtualTextStayLive()
    {
        using var parent = new DrawingPanel { FontSize = 28 };
        using var block = new LiveText { Content = "first" };
        parent.Children.Add(block);
        block.Arrange(new Rect(0, 0, 100, 30));
        var surface = new TextContext(); block.Draw(surface);
        var first = surface.Layouts.Last();
        Assert.AreEqual(28d, first.Request.Style.FontSize);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1000; index++) block.Draw(surface);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.IsTrue(bytes < 50000, $"Stable draws must not allocate new request/font pairs: {bytes}B.");
        Assert.AreSame(first, surface.Layouts.Last());
        // Equal stored default descriptor, different effective default-vs-local font.
        block.TextStyle = new FontDescriptor(); block.Draw(surface);
        Assert.AreEqual(14d, surface.Layouts.Last().Request.Style.FontSize);
        block.ClearValue(DrawingTextBlock.TextStyleProperty); block.Draw(surface);
        Assert.AreEqual(28d, surface.Layouts.Last().Request.Style.FontSize);
        parent.FontSize = 22; block.Draw(surface);
        Assert.AreEqual(22d, surface.Layouts.Last().Request.Style.FontSize);
        block.Content = "virtual second"; block.Draw(surface);
        Assert.AreEqual("virtual second", surface.Layouts.Last().Request.Text);
        block.Wrapping = TextLayoutWrapping.Wrap; block.Language = "zh-CN"; block.Draw(surface);
        Assert.AreEqual("zh-CN", surface.Layouts.Last().Request.Language);
        Assert.AreEqual(TextLayoutWrapping.Wrap, surface.Layouts.Last().Request.Wrapping);
        block.ReleaseDrawingResources(); block.Draw(surface);
        Assert.AreEqual("virtual second", surface.Layouts.Last().Request.Text);
    }
    private sealed class LiveText : DrawingTextBlock
    {
        public string Content = string.Empty;
        protected override string DisplayText => Content;
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void StableCellTextRequestsDoNotAllocateFontPairsButContentFontAndAlignmentRemainLive()
    {
        using var parent = new DrawingPanel { FontSize = 28 };
        using var cell = new DrawingDataGridCellPresenter { Content = "first", Foreground = Brushes.Black };
        parent.Children.Add(cell); cell.Arrange(new Rect(0, 0, 120, 30));
        var context = new TextContext(); cell.Draw(context);
        var layout = context.Layouts.Single();
        Assert.AreEqual(28d, layout.Request.Style.FontSize);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 1000; frame++) cell.Draw(context);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        TestContext.WriteLine($"Stable DataGrid cell: 1,000 draws, {bytes} allocated bytes, one retained backend layout. Not a device FPS measurement.");
        Assert.AreEqual(1, context.Layouts.Count);
        Assert.IsTrue(bytes < 50000, $"Retained cells must not allocate request/font pairs per draw: {bytes}B.");
        parent.FontSize = 22; cell.Draw(context);
        Assert.AreEqual(22d, context.Layouts.Last().Request.Style.FontSize);
        cell.FontSize = 14; cell.Draw(context);
        Assert.AreEqual(14d, context.Layouts.Last().Request.Style.FontSize);
        cell.ClearValue(DrawingElement.FontSizeProperty); cell.Draw(context);
        Assert.AreEqual(22d, context.Layouts.Last().Request.Style.FontSize);
        cell.Content = "中文"; cell.HorizontalContentAlignment = HorizontalAlignment.Center; cell.Draw(context);
        Assert.AreEqual("中文", context.Layouts.Last().Request.Text);
        Assert.AreEqual(TextLayoutAlignment.Center, context.Layouts.Last().Request.Alignment);
        context.FailCreation = true; parent.FontSize = 31;
        Assert.ThrowsExactly<InvalidOperationException>(() => cell.Draw(context));
        context.FailCreation = false; cell.Draw(context);
        Assert.AreEqual(31d, context.Layouts.Last().Request.Style.FontSize);
        var count = context.Layouts.Count; cell.ReleaseDrawingResources(); cell.Draw(context);
        Assert.AreEqual(count + 1, context.Layouts.Count);
    }

    [TestMethod]
    public void TextPreparationReusesTopologyButHiddenTextFontsAndCommittedMovesStayLive()
    {
        using var scene = new DrawingScene(null);
        using var first = new DrawingStack { FontSize = 20 };
        using var second = new DrawingStack { FontSize = 32 };
        using var text = new DrawingTextBlock { Text = "initial", IsVisible = false };
        var leaves = Enumerable.Range(0, 1000).Select(_ => new Cell(1, 1)).ToArray();
        foreach (var leaf in leaves) first.Children.Add(leaf);
        first.Children.Add(text); scene.Children.Add(first); scene.Children.Add(second);
        var context = new TextContext(); var renderer = scene.CreateRenderer(); renderer.Attach(context); renderer.Resize(context.Info);
        var previous = RenderPerformanceDiagnostics.Sink; var builds = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Scene.Prepare.Tree") builds++; };
        try
        {
            void Paint() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Paint(); Assert.AreEqual(1, builds); Assert.AreEqual(0, context.Layouts.Count);
            for (var frame = 0; frame < 25; frame++) { first.InvalidateVisual(); Paint(); }
            Assert.AreEqual(1, builds, "Paint invalidation must not rediscover 1,000 non-text leaves.");
            text.IsVisible = true; Paint();
            Assert.AreEqual(1, builds, "A hidden part remains in the topology plan.");
            Assert.AreEqual(20d, context.Layouts.Last().Request.Style.FontSize);
            DrawingTree.MoveVisual(text, second.Children, 0);
            Assert.AreSame(second, text.LogicalParent);
            Paint(); Assert.AreEqual(2, builds);
            Assert.AreEqual(32d, context.Layouts.Last().Request.Style.FontSize);
            second.FontSize = 24; text.Text = "changed"; Paint();
            Assert.AreEqual(2, builds); Assert.AreEqual("changed", context.Layouts.Last().Request.Text);
            Assert.AreEqual(24d, context.Layouts.Last().Request.Style.FontSize);
            text.Dispose(); Paint(); Assert.AreEqual(3, builds);
        }
        finally
        {
            RenderPerformanceDiagnostics.Sink = previous; renderer.Detach();
            foreach (var leaf in leaves) leaf.Dispose();
        }
    }
    [TestMethod]
    public void PopupTopologyChangesReusePagePreparationButPageChangesStillRebuild()
    {
        using var scene = new DrawingScene(null);
        using var page = new DrawingPanel { Theme = null };
        using var anchor = new DrawingButton { Theme = null, Width = 100, Height = 40 };
        using var text = new DrawingTextBlock { Theme = null, Text = "page" };
        using var popup = new DrawingPopup { Theme = null, PlacementTarget = anchor, Width = 100, Height = 60 };
        using var popupText = new DrawingTextBlock { Theme = null, Text = "popup" };
        page.Children.Add(anchor); page.Children.Add(text); scene.Children.Add(page);
        // Explicit visuals keep this contract independent of theme/template factories.
        popup.Children.Add(popupText);
        var context = new TextContext(); var renderer = scene.CreateRenderer();
        var previous = RenderPerformanceDiagnostics.Sink; var branches = 0;
        try
        {
            renderer.Attach(context); renderer.Resize(context.Info); scene.OnLoaded();
            page.Arrange(new Rect(context.Info.LogicalSize));
            anchor.Arrange(new Rect(0, 0, 100, 40));
            text.Arrange(new Rect(0, 80, 100, 30)); popupText.Arrange(new Rect(0, 0, 100, 30));
            RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Scene.Prepare.Branch") branches++; };
            void Paint() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Paint(); Assert.AreEqual(1, branches);
            popup.IsOpen = true; Paint();
            Assert.AreEqual(2, branches, "Only the new popup layer needs discovery; the page branch is reusable.");
            Assert.IsTrue(context.Layouts.Any(layout => layout.Request.Text == "popup"));
            popup.Close(false); Paint(); Assert.AreEqual(2, branches);
            text.FontSize = 24; Paint(); Assert.AreEqual(2, branches);
            Assert.IsTrue(context.Layouts.Any(layout => layout.Request.Text == "page" && layout.Request.Style.FontSize == 24));
            popup.IsOpen = true; Paint(); Assert.AreEqual(3, branches);
            text.Dispose(); Paint(); Assert.AreEqual(4, branches, "Changing the page must still invalidate its branch.");
            popup.Close(false); Paint(); Assert.AreEqual(4, branches);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; renderer.Detach(); }
    }

    private sealed class CallbackPreparation : DrawingElement, IDrawingRenderPreparation
    {
        public Action? Callback;
        public int Preparations;
        public bool PrepareRender(IDrawingContext context)
        { Preparations++; Callback?.Invoke(); return false; }
    }

    [TestMethod]
    public void PreparationRechecksSceneVisibilityAfterEachCallbackAndAfterRestore()
    {
        using var scene = new DrawingScene(null);
        using var first = new CallbackPreparation();
        using var second = new CallbackPreparation();
        scene.Children.Add(first); scene.Children.Add(second);
        first.Callback = () => scene.IsVisible = false;
        var context = new TextContext(); var renderer = scene.CreateRenderer();
        try
        {
            renderer.Attach(context); renderer.Resize(context.Info);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, first.Preparations);
            Assert.AreEqual(0, second.Preparations, "A preceding callback can hide the scene.");
            first.Callback = null; scene.IsVisible = true;
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(2, first.Preparations);
            Assert.AreEqual(1, second.Preparations, "Restoring visibility must not use a stale hidden result.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void PreparationRechecksParticipantAncestorsAfterEarlierCallback()
    {
        using var scene = new DrawingScene(null);
        using var first = new CallbackPreparation();
        using var group = new DrawingPanel { Theme = null };
        using var hidden = new CallbackPreparation();
        using var last = new CallbackPreparation();
        group.Children.Add(hidden);
        scene.Children.Add(first); scene.Children.Add(group); scene.Children.Add(last);
        first.Callback = () => group.IsVisible = false;
        var context = new TextContext(); var renderer = scene.CreateRenderer();
        try
        {
            renderer.Attach(context); renderer.Resize(context.Info);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(0, hidden.Preparations);
            Assert.AreEqual(1, last.Preparations, "Hiding one group must not suppress unrelated participants.");
            first.Callback = null; group.IsVisible = true;
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, hidden.Preparations);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void ForeignTextCollectionsAreRediscoveredEvenWithoutFrameworkRevision()
    {
        using var scene = new DrawingScene(null);
        using var owner = new ForeignTextPanel();
        using var first = new DrawingTextBlock { Text = "first" };
        using var second = new DrawingTextBlock { Text = "later" };
        scene.Children.Add(owner); owner.Add(first);
        var context = new TextContext(); var renderer = scene.CreateRenderer();
        renderer.Attach(context); renderer.Resize(context.Info);
        var previous = RenderPerformanceDiagnostics.Sink; var builds = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Scene.Prepare.Tree") builds++; };
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            var initial = builds;
            owner.Add(second); // Does not update DrawingElementCollection's scene revision.
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsTrue(builds > initial);
            Assert.IsTrue(context.Layouts.Any(layout => layout.Request.Text == "later"));
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; renderer.Detach(); }
    }
    private sealed class ForeignTextPanel : DrawingElement, IDrawingContainer
    {
        private sealed class Parts : System.Collections.ObjectModel.Collection<IDrawingElement>, IDrawingElementCollection { }
        private readonly Parts _parts = new();
        public IDrawingElementCollection Children => _parts;
        public void Add(DrawingTextBlock text)
        {
            DrawingTree.AttachVisual(text, this); DrawingTree.AttachLogical(text, this);
            _parts.Add(text); text.OnAncestryChanged();
            text.Arrange(new Rect(0, 0, 100, 30));
        }
    }
    private sealed class Cell(double width, double height) : DrawingElement
    {
        protected override Size MeasureOverride(Size constraint) =>
            new(Math.Min(width, constraint.Width), Math.Min(height, constraint.Height));
    }

    private sealed class TextHost(TextContext surface) : IRenderSurfaceHost
    {
        public IRenderSurface Surface => surface;
        public bool IsVisible => true;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new object(), 0, () => { });
        public event EventHandler? StateChanged;
        public void ChangeState() => StateChanged?.Invoke(this, EventArgs.Empty);
        public event EventHandler? Frame;
        public void Draw() => Frame?.Invoke(this, EventArgs.Empty);
        public void SetFrame(Rect rect) { }
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void Dispose() => PlatformView.Dispose();
    }

    private sealed class SelectionTextContext : TextContext, ITextRangeGeometryContext
    {
        public TextLayout? HitLayout, RangeLayout;
        public Rect SelectionInk;
        public override TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            var width = Math.Min(request.Text.Length * 10, request.Constraint.Width);
            var baseline = request.Text.Length > 3 ? 20 : 12;
            var height = baseline + 6;
            var line = new TextLineMetrics(0, request.Text.Length, 0, 0, width, height, baseline);
            var layout = new Layout(request, new TextLayoutMetrics(new Size(width, height), new[] { line }));
            Layouts.Add(layout);
            return layout;
        }
        public Rect GetCaretBounds(TextLayout layout, int textPosition) => new(textPosition * 10, 0, 1, layout.Metrics.Size.Height);
        public int HitTestTextPosition(TextLayout layout, Point point)
        {
            HitLayout = layout;
            return Math.Clamp((int)Math.Round(point.X / 10), 0, layout.Request.Text.Length);
        }
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
        {
            RangeLayout = layout;
            return new[] { new Rect(start * 10, 0, length * 10, layout.Metrics.Size.Height) };
        }
        public override void FillRectangle(Rect bounds, Color color)
        {
            if (color == Colors.Blue) SelectionInk = bounds;
        }
    }

    private sealed class RetainingContext : TextContext, IDetachedLayoutSource, IRetainedLineTarget
    {
        public TextLayout? Retained;
        public bool TryDrawLine(TextLayout layout, int index, Point paragraphOrigin, Color color)
        {
            Retained = layout;
            return true;
        }
        public override TextLayout CreateTextLayout(TextLayoutRequest request) =>
            new RetainedLayout(request);

        private sealed class RetainedLayout(TextLayoutRequest request)
            : TextLayout(request, new TextLayoutMetrics(new Size(8, 12), new[] { new TextLineMetrics(0, 1, 0, 0, 8, 12, 9) }))
        {
            protected override ITextGeometry CreateGeometryCore() =>
                new TextGeometry(Request, Metrics, _ => new[] { new TextGeometryCell(0, 1, 0, 8) }, _ => 0, 12);
            protected override void DisposeCore() { }
        }
    }

    [TestMethod]
    public void DetachedSourceReusesParagraphAndRejectsOldGeneration()
    {
        using var scene = new DrawingScene(null);
        var renderer = scene.CreateRenderer();
        var surface = new RetainingContext { ExposeTextMeasurement = true };
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            Assert.IsTrue(scene.TryGetTextLayoutProvider(out var provider));
            var request = new TextLayoutRequest("x");
            using var formatter = provider!.CreateRetainedFormatter(request);
            using var line = formatter.FormatLine(0, 80);
            line!.Draw(surface, default);
            Assert.IsNotNull(surface.Retained);
            Assert.IsNull(surface.LastDrawn);
            surface.Info = new(new Size(200,100),200,100,1,2);
            Assert.ThrowsExactly<InvalidOperationException>(() => provider!.CreateTextLayout(request));
        }
        finally { renderer.Detach(); }
    }

    private class TextContext : ITextLayoutContext, IPathClipDrawingContext, IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceTextLayoutFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(200, 100), 200, 100, 1, 1);
        public bool ExposeTextMeasurement { get; init; }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature =>
            typeof(T) == typeof(IRenderSurfaceTextLayoutFeature) && !ExposeTextMeasurement ? null : this as T;
        public IDrawingSession BeginDraw() => new Session(this);
        private sealed class Session(TextContext context) : IDrawingSession
        { public IDrawingContext Context => context; public void Dispose() { } }
        public List<Layout> Layouts = new();
        public bool FailCreation;
        public bool FailBoundedCreation;
        public int PathClips;
        public Func<TextLayoutRequest, Size>? MeasureSize;
        public virtual TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            if (FailCreation || FailBoundedCreation && !double.IsPositiveInfinity(request.Constraint.Width)) throw new InvalidOperationException("injected layout creation failure");
            var layout = new Layout(request, MeasureSize?.Invoke(request) ?? new Size(40, 18)); Layouts.Add(layout); return layout;
        }
        public TextLayout? LastDrawn { get; private set; }
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) => LastDrawn = layout;
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) { PathClips++; }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public virtual void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        public sealed class Layout(TextLayoutRequest request, TextLayoutMetrics metrics) : TextLayout(request, metrics)
        {
            public Layout(TextLayoutRequest request, Size size) : this(request, new TextLayoutMetrics(size, Array.Empty<TextLineMetrics>())) { }
            public int Disposals;
            protected override void DisposeCore() => Disposals++;
        }
        private sealed class State : IDrawingState { public void Dispose() { } }
    }
}
