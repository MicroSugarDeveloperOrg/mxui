using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.IndependentGpu;
using System.Collections.Concurrent;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.AotSmoke;

public sealed record AotTintEffect(double Strength, Color Tint) : IDrawingEffect;

public static class AotEffectFactories
{
    public static AotTintEffect CreateTint(double strength, Color tint) => new(strength, tint);
}

internal static class Program
{
    private static bool InkEquals(Brush? brush, Color color)
        => brush is SolidColorBrush solid && solid.Color == color;

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0)
            {
                CssBindingSmoke.Program.Run();
                MxuiNativeTests.ThemeTokensTests.Run();
                MxuiNativeTests.IndependentTemplatesTests.Run();
                if (OperatingSystem.IsWindowsVersionAtLeast(10)) MxuiNativeTests.Direct2DTests.Run();
            }
            if (args.Length == 1 && args[0] == "--bindings")
            {
                VerifyGeneratedXamlObject(); VerifyGeneratedXamlSourceBindings();
                CssBindingSmoke.Program.VerifyArrayBindings();
                VerifyGeneratedBindingModes(); VerifyGeneratedXamlLiteralMarkup();
                Console.WriteLine("Generated nullable binding paths, converters and literal markup smoke passed."); return 0;
            }
            if (args.Length == 1 && args[0] == "--theme-algorithms")
            { ThemeAlgorithmSmoke.Verify(); Console.WriteLine("Typed theme algorithms, atomic variants, overrides, third-party extension and raster NativeAOT smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--datagrid")
            { VerifyGeneratedDataGrid(); Console.WriteLine("DataGrid static XAML/accessor smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--shapes")
            { VerifyGeneratedShapes(); Console.WriteLine("Shape/Geometry static XAML/CSS smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--geometry-clip")
            { VerifyGeneratedShapes(); VerifyGeometryClip(); Console.WriteLine("Geometry Clip static XAML/CSS, input, semantics and pixels passed."); return 0; }
            if (args.Length == 1 && args[0] == "--independent-composition")
            { VerifyIndependentCompositionNegotiation(); Console.WriteLine("Independent composition capability/fallback AOT smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--animation-offload")
            { VerifyAnimationOffloadAnalysis(); Console.WriteLine("Static XAML/CSS, transform analysis, subtree and automatic style dispatch AOT smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--translation-offload")
            { VerifyTranslationOffload(); Console.WriteLine("Generated translation, synchronized snapshot group and fallback AOT smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--gpu-composition-group")
            { VerifyGpuCompositionGroup(); Console.WriteLine("GPU worker atomic group, held values and conservative raster gate AOT smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--windows-composition-group")
            { WindowsCompositionGroupSmoke.Verify(); Console.WriteLine("DirectComposition HWND group, pause/resume, completion and cleanup AOT smoke passed."); return 0; }
            if (args.Length == 1 && args[0] == "--wasm-composition-group")
            { WasmCompositionGroupSmoke.Verify(); Console.WriteLine("Wasm fixed-schema group serialization AOT smoke passed (no browser runtime)."); return 0; }
            if (args.Length == 1 && args[0] == "--winui-composition-group")
            { WinUICompositionGroupSmoke.Verify(); Console.WriteLine("WinUI same-source group expressions/session AOT smoke passed (no WinUI runtime)."); return 0; }
            if (args.Length == 1 && args[0] == "--apple-composition-group")
            { AppleCompositionGroupSmoke.Verify(); Console.WriteLine("Apple same-source native-group transactions/lifetime AOT smoke passed (test doubles, no Apple runtime)."); return 0; }
            if (args.Length == 1 && args[0] == "--android-composition-group")
            { AndroidCompositionGroupSmoke.Verify(); Console.WriteLine("Android same-source native graph/group controls AOT smoke passed (test doubles, no Android runtime)."); return 0; }
            if (args.Length == 1 && args[0] == "--page-transitions")
            { VerifyPageTransitions(); Console.WriteLine("Shared page transitions static XAML, navigation and rendering AOT smoke passed."); return 0; }
            var errors = new List<Exception>();
            void Run(Action verify, string name)
            {
                try { verify(); }
                catch (Exception error) { errors.Add(new InvalidOperationException(name, error)); }
            }
            Run(VerifyStaticPropertyRegistration, nameof(VerifyStaticPropertyRegistration));
            Run(VerifyGeneratedDataGrid, nameof(VerifyGeneratedDataGrid));
            Run(VerifyGeneratedShapes, nameof(VerifyGeneratedShapes));
            Run(VerifyGeometryClip, nameof(VerifyGeometryClip));
            Run(VerifyDrawingTreeAndLayout, nameof(VerifyDrawingTreeAndLayout));
            Run(VerifyDrawingGridAndTextContracts, nameof(VerifyDrawingGridAndTextContracts));
            Run(VerifyDrawingImageContracts, nameof(VerifyDrawingImageContracts));
            Run(VerifyGeneratedImageContracts, nameof(VerifyGeneratedImageContracts));
            Run(VerifyVisualComposition, nameof(VerifyVisualComposition));
            Run(VerifyIndependentCompositionNegotiation, nameof(VerifyIndependentCompositionNegotiation));
            Run(VerifyAnimationOffloadAnalysis, nameof(VerifyAnimationOffloadAnalysis));
            Run(VerifyTranslationOffload, nameof(VerifyTranslationOffload));
            Run(VerifyGpuCompositionGroup, nameof(VerifyGpuCompositionGroup));
            Run(VerifyPageTransitions, nameof(VerifyPageTransitions));
            Run(VerifyRasterEffects, nameof(VerifyRasterEffects));
            Run(VerifyEffectRegistration, nameof(VerifyEffectRegistration));
            Run(VerifyRoutedEvents, nameof(VerifyRoutedEvents));
            Run(VerifyRoutedInput, nameof(VerifyRoutedInput));
            Run(VerifyFocusState, nameof(VerifyFocusState));
            Run(VerifyStyleIr, nameof(VerifyStyleIr));
            Run(VerifyGeneratedCssStyle, nameof(VerifyGeneratedCssStyle));
            Run(VerifyGeneratedXamlStyle, nameof(VerifyGeneratedXamlStyle));
            Run(VerifyGeneratedKeyframeStyles, nameof(VerifyGeneratedKeyframeStyles));
            Run(VerifyGeneratedXamlTheme, nameof(VerifyGeneratedXamlTheme));
            Run(VerifyGeneratedXamlResourceTheme, nameof(VerifyGeneratedXamlResourceTheme));
            Run(VerifyGeneratedXamlFactoryResourceTemplate, nameof(VerifyGeneratedXamlFactoryResourceTemplate));
            Run(VerifyGeneratedXamlObject, nameof(VerifyGeneratedXamlObject));
            Run(VerifyGeneratedXamlSourceBindings, nameof(VerifyGeneratedXamlSourceBindings));
            Run(VerifyGeneratedBindingModes, nameof(VerifyGeneratedBindingModes));
            Run(VerifyGeneratedXamlLiteralMarkup, nameof(VerifyGeneratedXamlLiteralMarkup));
            Run(VerifyGeneratedXamlObjectFailure, nameof(VerifyGeneratedXamlObjectFailure));
            Run(VerifyGeneratedXamlBorrowedObjects, nameof(VerifyGeneratedXamlBorrowedObjects));
            Run(VerifyGeneratedXamlTemplate, nameof(VerifyGeneratedXamlTemplate));
            Run(VerifyGeneratedXamlTemplateSourceBindings, nameof(VerifyGeneratedXamlTemplateSourceBindings));
            Run(VerifyGeneratedXamlTemplateLiteralMarkup, nameof(VerifyGeneratedXamlTemplateLiteralMarkup));
            Run(VerifyGeneratedXamlTemplateBorrowedObjects, nameof(VerifyGeneratedXamlTemplateBorrowedObjects));
            Run(VerifyGeneratedXamlTemplateBlueprintBorrowedObjects, nameof(VerifyGeneratedXamlTemplateBlueprintBorrowedObjects));
            Run(VerifyGeneratedXamlTemplateBlueprintDynamicResources, nameof(VerifyGeneratedXamlTemplateBlueprintDynamicResources));
            Run(VerifyGeneratedXamlTemplateBlueprintBindings, nameof(VerifyGeneratedXamlTemplateBlueprintBindings));
            Run(VerifyGeneratedXamlTemplateBlueprintFailure, nameof(VerifyGeneratedXamlTemplateBlueprintFailure));
            Run(VerifyStyleHost, nameof(VerifyStyleHost));
            Run(VerifyControlTemplate, nameof(VerifyControlTemplate));
            Run(VerifyAppliedTemplateOwnership, nameof(VerifyAppliedTemplateOwnership));
            Run(VerifyContentPresenter, nameof(VerifyContentPresenter));
            Run(VerifyItemsControl, nameof(VerifyItemsControl));
            Run(VerifyMarkupExtensions, nameof(VerifyMarkupExtensions));
            Run(VerifyGeneratedCommandControls, nameof(VerifyGeneratedCommandControls));
            if (errors.Count > 0) throw new AggregateException(errors);
            Console.WriteLine("DrawControls NativeAOT smoke test passed.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void VerifyPageTransitions()
    {
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        var page = new RenderSamplePageTransitions(); scene.Children.Add(page);
        var surface = new ClipSmokeSurface(new(new Size(500, 1000), 500, 1000, 1, 1, 1));
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            scene.OnLoaded(); page.Arrange(new Rect(0, 0, 500, 1000));
            var frames = TestSnapshots.Capture(500, 3000, context =>
            {
                surface.Live = context;
                surface.Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero));
                page.DrillMode.OnClick(); page.OpenDetails.OnClick();
                if (!page.IsTransitioning || page.CurrentPage != 1 || page.OverviewPage.IsVisible ||
                    !page.DetailsPage.IsVisible ||
                    DrawingComposition.GetElementVisual(page.DetailsPage).ScaleX != .92)
                    throw new InvalidOperationException("Generated page navigation/presentation failed.");
                surface.Render(renderer, new(2, TimeSpan.FromMilliseconds(160), TimeSpan.FromMilliseconds(160)));
                // Visibility changes are laid out on the next ordinary renderer frame.
                if (page.DetailsPage.LayoutRect.Width <= 0)
                    throw new InvalidOperationException("Generated page navigation did not lay out the incoming page on the next frame.");
                surface.Render(renderer, new(3, TimeSpan.FromMilliseconds(320), TimeSpan.FromMilliseconds(160)));
            }).CopyRgba32Pixels();
            surface.Live = null;
            var second = frames[(500 * 1000 * 4)..(500 * 2000 * 4)];
            if (!second.Where((_, index) => index % 4 == 3).All(alpha => alpha == 255))
                throw new InvalidOperationException("Transition did not produce an opaque shared frame.");
            if (page.IsTransitioning || page.DetailsPage.Opacity != 1 || !page.DetailsPage.RenderTransform.IsIdentity)
                throw new InvalidOperationException("Transition changed the model or did not finish.");
            page.DetailsAction.OnClick(); page.SlideMode.OnClick(); page.BackPage.OnClick();
            if (DrawingComposition.GetElementVisual(page.OverviewPage).OffsetX != -64)
                throw new InvalidOperationException("Back transition direction failed.");
            for (var index = 0; index < 40; index++) page.NavigateTo(1 - page.CurrentPage);
            if (page.BackStackCount > 32 || page.ActiveAnimationCount > 3)
                throw new InvalidOperationException("Rapid navigation accumulated history/animations.");
            page.PauseTransition.OnClick();
            if (!page.IsTransitionPaused) throw new InvalidOperationException("Owned transition pause failed.");
            page.FinishTransition.OnClick(); page.SuppressMode.OnClick(); page.NextPage.OnClick();
            if (page.IsTransitioning || !((string)page.DetailsAction.Content!).Contains("1", StringComparison.Ordinal))
                throw new InvalidOperationException("Suppress or retained page state failed.");
            page.EntranceMode.OnClick(); page.FirstPage.OnClick(); renderer.Detach();
            if (page.ActiveAnimationCount != 0) throw new InvalidOperationException("Detach retained page callbacks.");
        }
        finally { renderer.Detach(); scene.Children.Remove(page); page.Dispose(); }
    }

    private static void VerifyGeneratedCommandControls()
    {
        using var scene = new DrawingScene(null);
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        using var page = new RenderSampleCommands();
        scene.Children.Add(page);
        scene.Arrange(new Rect(0, 0, 700, 500)); page.Arrange(new Rect(0, 0, 700, 500)); scene.OnLoaded();
        if (page.InputBindings.Count != 1 || !page.InputBindings[0].TryInvoke(new KeyEventArgs(Key.K, ModifierKeys.Ctrl)) ||
            page.Status.Text?.Contains("page shortcut", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Generated nonvisual command binding is not AOT-ready.");
        if (page.Commands.TemplateRoot is null || page.Split.TemplateRoot is null)
            throw new InvalidOperationException("Command controls did not resolve their static lookless templates.");
        page.Split.OnClick();
        if (page.Status.Text?.Contains("split primary", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Split primary command failed.");
    }

    private static void VerifyGeneratedShapes()
    {
        using var scene = new DrawingScene(null);
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        var page = new RenderSampleShapes(); scene.Children.Add(page);
        try
        {
            page.Arrange(new Rect(0, 0, 700, 900));
            if (page.Ring.Data is null || page.Curves.Data is null || page.Polygon.Points.Values.Count != 4 ||
                page.Curves.Stroke is not LinearGradientBrush || page.ClipDemo.Clip is null || page.ClipDemo.ContainsClipPoint(new Point(140, 60)))
                throw new InvalidOperationException("Static shape resources/CSS/Clip failed.");
            page.Curves.OnPointerEntered();
            if (page.Curves.StrokeThickness != 8) throw new InvalidOperationException("Shape CSS state failed.");
            page.Curves.OnPointerExited();
            page.Ring.Arrange(new Rect(0, 0, 120, 120));
            if (page.Ring.ContainsPoint(new Point(60, 60)) || !page.Ring.ContainsPoint(new Point(10, 10)))
                throw new InvalidOperationException("Shape geometry hit testing failed.");
            var image = TestSnapshots.Capture(360, 140, context => page.Curves.Draw(context));
            if (!image.CopyRgba32Pixels().Where((_, i) => i % 4 == 3).Any(alpha => alpha != 0))
                throw new InvalidOperationException("Gradient shape stroke failed.");
            using var overlap = new DrawingPathShape { Data = DrawingGeometry.Parse("M10 10L70 70L10 70L70 10"),
                Stroke = new LinearGradientBrush(new[]
                { new GradientStop(0, Color.FromArgb(128, 255, 0, 0)), new GradientStop(1, Color.FromArgb(128, 0, 0, 255)) }),
                StrokeThickness = 16, StrokeLineJoin = DrawingLineJoin.Bevel };
            overlap.Arrange(new Rect(0, 0, 80, 80));
            var overlapImage = TestSnapshots.Capture(80, 80, context => overlap.Draw(context));
            if (overlapImage.CopyRgba32Pixels()[(40 * 80 + 40) * 4 + 3] != 128)
                throw new InvalidOperationException("Compound stroke fill multiplied alpha at an intersection.");
        }
        finally { scene.Children.Remove(page); page.Dispose(); }
    }

    private static void VerifyGeometryClip()
    {
        using var scene = new DrawingScene(null);
        // A painted scene itself participates in hit testing. Keep the white underlay visual-only.
        using var underlay = new DrawingPanel { Background = Brushes.White, IsHitTestVisible = false };
        scene.Children.Add(underlay);
        using var panel = new DrawingPanel { Width = 100, Height = 100, Background = Brushes.Red,
            Clip = DrawingGeometry.Parse("F0 M0 0H100V100H0Z M30 30H70V70H30Z") };
        using var button = new DrawingButton { Width = 100, Height = 100, Theme = null, AutomationName = "Clipped button" };
        scene.Children.Add(panel); panel.Children.Add(button);
        var surface = new ClipSmokeSurface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            underlay.Arrange(new Rect(0, 0, 150, 120));
            panel.Arrange(new Rect(0, 0, 100, 100)); button.Arrange(new Rect(0, 0, 100, 100));
            surface.Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero));
            var pixels = surface.Pixels!;
            if (pixels[(50 * 150 + 50) * 4 + 1] != 255 || pixels[(10 * 150 + 10) * 4 + 1] != 0 ||
                scene.HitTest(new Point(50, 50)) is not null || !ReferenceEquals(scene.HitTest(new Point(10, 10)), button))
                throw new InvalidOperationException("Geometry Clip pixels and input disagree.");
            using var semantics = new DrawingSemanticBridge(() => { }); semantics.SetRoot(scene);
            var node = semantics.Snapshot().Single();
            if (semantics.ContainsPoint(node.Id, new Point(50, 50)) || !semantics.ContainsPoint(node.Id, new Point(10, 10)))
                throw new InvalidOperationException("Geometry Clip semantic point query failed.");
            panel.Clip = DrawingGeometry.Parse(""); surface.Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
            if (surface.Pixels![(10 * 150 + 10) * 4 + 1] != 255 || semantics.Snapshot().Count != 0)
                throw new InvalidOperationException("Empty Geometry Clip did not suppress output/semantics.");
        }
        finally { renderer.Detach(); }
    }
    private sealed class ClipSmokeSurface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; }
        public ClipSmokeSurface(RenderSurfaceInfo? info = null)
            => Info = info ?? new(new Size(150, 120), 150, 120, 1, 1, 1);
        private int _band;
        public IDrawingContext? Live;
        public byte[]? Pixels;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        private IDrawingContext? _drawing;
        public IDrawingSession BeginDraw() => new SnapshotSession(_drawing!);
        public void Render(IRenderSurfaceRenderer renderer, RenderFrame frame)
        {
            if (Live is not null)
            {
                using var state = Live.Save();
                Live.ConcatTransform(DrawingTransform.Translation(0, _band++ * Info.PixelHeight));
                Live.ClipRectangle(new Rect(Info.LogicalSize));
                _drawing = Live;
                try { renderer.Render(frame); }
                finally { _drawing = null; }
                return;
            }
            Pixels = TestSnapshots.Create().Capture(Info, context =>
            {
                _drawing = context;
                try { renderer.Render(frame); }
                finally { _drawing = null; }
            }).CopyRgba32Pixels();
        }
    }

    private static void VerifyGeneratedDataGrid()
    {
        using var scene = new DrawingScene(null);
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        var page = new RenderSampleDataGrid(); scene.Children.Add(page);
        try
        {
            scene.Arrange(new Rect(0, 0, 700, 700)); page.Arrange(new Rect(0, 0, 700, 700)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
            var grid = page.Table; var model = (RenderSampleDataGridModel)page.DataContext!;
            if (grid.RealizedRowCount == 0 || grid.RealizedRowCount > 14 || grid.RealizedCellCount > 14 * 10 || grid.Columns.Count != 32)
                throw new InvalidOperationException("Static DataGrid columns/viewport realization failed.");
            grid.SelectedIndex = 0; grid.CurrentColumnIndex = 1;
            if (!grid.BeginEdit()) throw new InvalidOperationException("The generated typed DataGrid accessor is not writable.");
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            ((DrawingTextBox)part.FindCell(0, 1)!.Content!).Text = "AOT edited";
            if (!grid.CommitEdit() || model.Rows[0] is not RenderSampleDataGridRowModel row || row.Name != "AOT edited") throw new InvalidOperationException("Static cell editing failed.");
            grid.SortBy(grid.Columns[0], System.ComponentModel.ListSortDirection.Descending);
            grid.ScrollIntoView(19999, 31);
            if (grid.RealizedRowCount > 14 || grid.RealizedCellCount > 140) throw new InvalidOperationException("Far DataGrid scrolling generated offscreen containers.");
        }
        finally { scene.Children.Remove(page); page.Dispose(); }
    }

    private static void VerifyMarkupExtensions()
    {
        using var page = new RenderSampleControlLibrary();
        var header = (DrawingTextBlock)page.LibraryPanel.Children[0];
        if (header.Text is null || !header.Text.StartsWith("Markup / ", StringComparison.Ordinal))
            throw new InvalidOperationException("Source-discovered nested markup construction failed.");
        var initial = header.Foreground;
        page.LocalDark.IsChecked = true;
        if (ReferenceEquals(initial, header.Foreground))
            throw new InvalidOperationException("Markup resource expression did not update.");
    }

    private static void VerifyStaticPropertyRegistration()
    {
        var property = DrawingElement.WidthProperty;
        var resolved = BindableProperty.FindRegistered(typeof(DrawingButton), nameof(DrawingElement.Width));
        if (!ReferenceEquals(property, resolved))
            throw new InvalidOperationException("The statically referenced drawing property was not registered.");
    }

    private static void VerifyDrawingGridAndTextContracts()
    {
        using var grid = new DrawingGrid { ColumnSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)));
        using var label = new DrawingTextBlock
        {
            Text = "AOT text", TextStyle = new FontDescriptor(fontSize: 16),
            Wrapping = TextLayoutWrapping.Wrap, Foreground = Colors.Blue
        };
        using var button = new DrawingButton { Width = 30, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
        DrawingGrid.SetColumn(button, 1);
        grid.Children.Add(label);
        grid.Children.Add(button);
        grid.Measure(100, 25);
        grid.Arrange(new Rect(0, 0, 100, 25));
        if (label.Text != "AOT text" || button.LayoutRect.X != label.LayoutRect.Width + 4 ||
            button.LayoutRect.Width != 30 ||
            !ReferenceEquals(BindableProperty.FindRegistered(typeof(DrawingTextBlock), nameof(DrawingTextBlock.Text)),
                DrawingTextBlock.TextProperty))
            throw new InvalidOperationException($"DrawingGrid/TextBlock static contracts failed under NativeAOT. {label.LayoutRect} {button.LayoutRect} {label.Text}");
    }

    private static void VerifyDrawingImageContracts()
    {
        var sampleImage = RenderSampleImageResource.Loader.Load(RenderSampleImageResource.Source);
        if (sampleImage.PixelWidth != 240 || sampleImage.PixelHeight != 240)
            throw new InvalidOperationException("The shared RenderSample image is unavailable under NativeAOT.");
        using var image = new DrawingImageView
        {
            Source = ImageSource.FromBytes(new byte[] { 1 }),
            SourceLoader = new SmokeImageLoader(),
            Stretch = ImageStretch.UniformToFill,
            Sampling = ImageSampling.Nearest,
            AlternativeText = "AOT image"
        };
        image.Measure(40, 40);
        if (image.DesiredSize != new Size(2, 2) || !image.IsSemanticVisible ||
            image.SemanticRole != DrawingSemanticRole.Image ||
            !ReferenceEquals(BindableProperty.FindRegistered(typeof(DrawingImageView), nameof(DrawingImageView.Source)),
                DrawingImageView.SourceProperty))
            throw new InvalidOperationException("DrawingImageView static contracts failed under NativeAOT.");
        using var asynchronous = new DrawingImageView
        {
            Source = ImageSource.FromBytes(new byte[] { 2 }),
            SourceLoader = new SmokeAsyncImageLoader(),
            LoadAsynchronously = true,
            LoadDispatcher = new SmokeInlineDispatcher()
        };
        asynchronous.Measure(40, 40);
        asynchronous.LoadTask.GetAwaiter().GetResult();
        asynchronous.Measure(40, 40);
        if (asynchronous.DesiredSize != new Size(3, 4) || asynchronous.LoadError is not null)
            throw new InvalidOperationException("Async DrawingImageView failed under NativeAOT.");
    }

    private sealed class SmokeImageLoader : IDrawingImageSourceLoader
    {
        public DrawingImage Load(ImageSource source) => DrawingImage.FromRgba32(2, 2, new byte[16]);
    }

    private static void VerifyGeneratedImageContracts()
    {
        var source = ImageSource.FromAsset("assets/image-demo.png");
        var loader = new SmokeImageLoader();
        using var scene = GeneratedXamlImageSmoke.Create(loader);
        if (scene.Children[0] is not DrawingImageView image || image.Source != source ||
            !ReferenceEquals(scene.ImageSourceLoader, loader))
            throw new InvalidOperationException("Generated XAML image source/loader contract failed under NativeAOT.");
        image.Measure(300, 300);
        if (image.LoadState != DrawingImageLoadState.Ready || image.DesiredSize != new Size(2, 2))
            throw new InvalidOperationException("Generated image loading failed under NativeAOT.");
        using var css = GeneratedCssImageSmoke.Create().Attach(image);
        if (image.Source != source)
            throw new InvalidOperationException("Generated CSS image source failed under NativeAOT.");
    }

    private sealed class SmokeAsyncImageLoader : IAsyncDrawingImageSourceLoader
    {
        public DrawingImage Load(ImageSource source) => throw new NotSupportedException();
        public Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(DrawingImage.FromRgba32(3, 4, new byte[48]));
        }
    }

    private sealed class SmokeInlineDispatcher : IMxuiDispatcher
    {
        public bool IsInvokeRequired => false;
        public void Invoke(Action action) => action();
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); action(); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(action()); }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); return action(); }
    }

    private static void VerifyDrawingTreeAndLayout()
    {
        var context = new object();
        using var source = new DrawingStack { Spacing = 4, DataContext = context };
        using var destination = new DrawingStack();
        using var first = new DrawingButton { Width = 40, Height = 20 };
        using var second = new DrawingButton { Width = 30, Height = 10 };

        source.Children.Add(first);
        source.Children.Add(second);
        var nameScope = new DrawingNameScope();
        DrawingTree.SetNameScope(source, nameScope);
        nameScope.Register("first", first);
        second.SetSourceBinding(DrawingElement.HeightProperty,
            DrawingSourceReference.ElementName("first"), element => element.Width, nameof(DrawingElement.Width));
        source.Resources["dynamic-width"] = 31d;
        second.SetDynamicResource(DrawingElement.WidthProperty, "dynamic-width");
        source.Arrange(new Rect(0, 0, 100, 100));
        if (!ReferenceEquals(first.VisualParent, source) || second.LayoutRect.Y != 24 ||
            second.Width != 31 || second.Height != 40 ||
            !ReferenceEquals(first.DataContext, context))
            throw new InvalidOperationException("The drawing tree or stack layout contract failed before trimming.");

        DrawingTree.MoveVisual(first, destination.Children, 0);
        if (!ReferenceEquals(first.VisualParent, destination) || source.Children.Contains(first))
            throw new InvalidOperationException("The drawing tree move contract failed after NativeAOT publication.");
    }

    private static void VerifyRasterEffects()
    {
        var pixel = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var blur = DrawingRasterEffects.Blur(pixel, 1, 1_000_000);
        if (blur.OffsetX != -3 || blur.Image.PixelWidth != 7)
            throw new InvalidOperationException("Shared blur failed under NativeAOT.");
        var shadow = DrawingRasterEffects.DropShadow(pixel, 0, 2, 1,
            Color.FromArgb(128, 0, 0, 0), 1_000_000);
        if (shadow.Image.PixelWidth != 3 || shadow.Image.CopyRgba32Pixels()[23] != 128)
            throw new InvalidOperationException("Shared shadow failed under NativeAOT.");

        var rgba = new byte[20 * 20 * 4];
        for (var i = 0; i < rgba.Length; i += 4)
        { rgba[i] = 255; rgba[i + 3] = 255; }
        var source = DrawingImage.FromRgba32(20, 20, rgba);
        const long budget = 64L * 1024 * 1024;
        var largeBlur = DrawingRasterEffects.Blur(source, 80, budget);
        var blurPixels = largeBlur.Image.CopyRgba32Pixels();
        if (largeBlur.OffsetX != -240 || largeBlur.Image.PixelWidth != 500 ||
            blurPixels[(250 * 500 + 250) * 4 + 3] == 0)
            throw new InvalidOperationException("High-DPI shared blur failed under NativeAOT.");
        var largeShadow = DrawingRasterEffects.DropShadow(source, 80, 10, -6, Colors.Blue, budget);
        var shadowPixels = largeShadow.Image.CopyRgba32Pixels();
        var halo = ((10 - largeShadow.OffsetY) * largeShadow.Image.PixelWidth +
            30 - largeShadow.OffsetX) * 4;
        if (largeShadow.OffsetX != -230 || largeShadow.OffsetY != -246 ||
            shadowPixels[halo + 3] == 0 || shadowPixels[halo + 2] == 0)
            throw new InvalidOperationException("High-DPI shared shadow failed under NativeAOT.");
    }

    private sealed class AotEffect : IDrawingEffect { }
    private sealed class AotEffectHandler : DrawingEffectHandler<AotEffect>
    {
        public override int LayerCount => 0;
        public override bool IsRaster => false;
        protected override bool TryExpandBounds(AotEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = sourceBounds; return true; }
        protected override IDrawingState Push(AotEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds) => context.Save();
    }

    private sealed class AotTintEffectHandler : DrawingEffectHandler<AotTintEffect>
    {
        public override int LayerCount => 0;
        public override bool IsRaster => false;
        protected override bool TryExpandBounds(AotTintEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = sourceBounds; return true; }
        protected override IDrawingState Push(AotTintEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds) => context.Save();
    }

    private static void VerifyEffectRegistration()
    {
        using var scene = new DrawingScene();
        scene.EffectHandlers.Register<AotEffect>(new AotEffectHandler());
        scene.EffectHandlers.Register<AotTintEffect>(new AotTintEffectHandler());
        var effect = new AotEffect();
        var chain = DrawingEffectChain.From(new IDrawingEffect[] { effect });
        if (chain.Count != 1 || !ReferenceEquals(chain[0], effect))
            throw new InvalidOperationException("Custom effect chain failed under NativeAOT.");
        var handler = scene.EffectHandlers.Resolve(effect);
        if (!handler.TryExpandBounds(effect, new Rect(0, 0, 8, 8), out var bounds) ||
            bounds != new Rect(0, 0, 8, 8))
            throw new InvalidOperationException("Custom effect bounds failed under NativeAOT.");
        TestSnapshots.Capture(8, 8, context =>
        {
            using var state = handler.Push(effect, context, 1_000_000, bounds);
            context.FillRectangle(bounds, Colors.Red);
        });
        using var button = new DrawingButton();
        button.StyleClasses.Add("primary");
        using var generatedLease = GeneratedCssStyleSmoke.Create().Attach(button);
        button.OnGotFocus(EventArgs.Empty);
        if (button.Effects[3] is not AotTintEffect tint || tint.Strength != 0.25 ||
            scene.EffectHandlers.Resolve(tint) is not AotTintEffectHandler)
            throw new InvalidOperationException("Generated custom effect registration failed under NativeAOT.");
    }

    private static void VerifyAnimationOffloadAnalysis()
    {
        using var page = new RenderSampleComposition(); using var target = new DrawingBorder { IsHitTestVisible = false };
        var declarations = page.CreateOffloadDiagnosticRules();
        var plans = declarations.Select(rule => DrawingAnimationOffloadPlan.Analyze(rule.Animations, target,
            CompositionContentRequirements.None, DrawingAnimationControlRequirements.PauseResume)).ToArray();
        if (plans.Length != 3 || plans.Count(plan => plan.IsEligible) != 2 ||
            plans.Count(plan => plan.Entries[0].Reason == DrawingAnimationOffloadReason.InfiniteTimeline) != 1)
            throw new InvalidOperationException("Generated XAML/CSS offload metadata was trimmed or converted unsafely.");
        foreach (var plan in plans.Where(plan => plan.IsEligible))
        {
            if (plan.Requests[0].IterationCount != 1 || !plan.Requests[0].AutoReverse || plan.Baselines[0].Value != 1 ||
                plan.SelectBackend(null).Route != MicroSugar.Mxui.Rendering.Composition.IndependentCompositionRoute.Shared)
                throw new InvalidOperationException("Finite CSS/XAML alternate or baseline negotiation failed under AOT.");
            if (IndependentCompositionCapabilities.PlatformClock.SupportsExact(plan.Requests[0]) != (plan.Requests[0].Easing == CompositionEasing.Linear) ||
                !IndependentCompositionCapabilities.DedicatedGpuThread.SupportsExact(plan.Requests[0]))
                throw new InvalidOperationException("Approximate native easing was incorrectly declared equivalent under AOT.");
        }
        var linearDeclarations = declarations.First(rule => rule.Animations.Count > 0 &&
            DrawingAnimationOffloadPlan.Analyze(rule.Animations, target, CompositionContentRequirements.None).Requests
                .Any(request => request.Easing == CompositionEasing.Linear)).Animations;
        var feature = new AotLeaseFeature(); var paints = 0;
        var fixedPublication = new DrawingCompositionPublication(new Rect(0, 0, 8, 8), new Rect(0, 0, 8, 8),
            DrawingCompositionPlacement.SurfaceOverlay, DrawingCompositionSnapshotGuarantees.All);
        var fixedMetrics = new RenderSurfaceInfo(new Size(100, 100), 150, 150, 1.5, 1);
        var unknownPixels = new DrawingCompositionPublication(fixedPublication.Bounds, fixedPublication.InkBounds,
            DrawingCompositionPlacement.SurfaceOverlay);
        if (!fixedPublication.Analyze(target, fixedMetrics).IsEligible ||
            unknownPixels.Analyze(target, fixedMetrics).Reason != DrawingCompositionPublicationReason.UnprovenSnapshot)
            throw new InvalidOperationException("Publication snapshot eligibility failed under AOT.");
        if (!DrawingIndependentCompositionLease.TryStart(target, linearDeclarations, CompositionContentRequirements.None, feature,
            new Rect(0, 0, 8, 8), _ => paints++, out var nativeLease, out var reason, out var nativeError))
            throw new InvalidOperationException(reason, nativeError);
        using (nativeLease)
        {
            var revoked = 0; nativeLease!.Revoked += (_, _) => revoked++;
            nativeLease.Pause(); nativeLease.Resume(); target.InvalidateVisual();
            if (nativeLease.IsActive || !feature.Layer.IsDisposed || revoked != 1 || paints != 1)
                throw new InvalidOperationException("Publication lease observers or cleanup failed under AOT.");
        }
        var simple = declarations.First(rule => rule.Animations.Count > 0).Animations;
        using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4);
        target.SetBinding(DrawingElement.OpacityProperty, binding);
        var bound = DrawingAnimationOffloadPlan.Analyze(simple, target, CompositionContentRequirements.None);
        if (bound.IsEligible || bound.Entries[0].Reason != DrawingAnimationOffloadReason.LocalOrBinding || target.Opacity != .4)
            throw new InvalidOperationException("Offload analysis changed a live binding under AOT.");
        page.AnalyzeOffload.OnClick();
        if (!page.CompositionStatus.Text!.Contains("InfiniteTimeline")) throw new InvalidOperationException("Shared offload diagnostics did not report its fallback.");
        using var scene = new DrawingScene(null); using var publishedPage = new RenderSampleComposition();
        scene.Children.Add(publishedPage); scene.Arrange(new Rect(0, 0, 700, 1200)); scene.OnLoaded();
        var renderer = scene.CreateRenderer(); renderer.Attach(new ClipSmokeSurface(new(new Size(700, 1200), 700, 1200, 1, 1)));
        renderer.Resize(new(new Size(700, 1200), 700, 1200, 1, 1));
        try
        {
            using var overlay = new DrawingBorder { IsHitTestVisible = false };
            scene.Children.Add(overlay); overlay.Arrange(new Rect(10, 10, 20, 10));
            var targetPublication = new DrawingCompositionPublication(new Rect(10, 10, 20, 10), new Rect(0, 0, 20, 10),
                DrawingCompositionPlacement.TargetOverlay, DrawingCompositionSnapshotGuarantees.All);
            var overlayFeature = new AotLeaseFeature();
            if (!DrawingIndependentCompositionLease.TryStart(overlay, linearDeclarations, CompositionContentRequirements.None,
                overlayFeature, targetPublication, _ => { }, out var overlayLease, out reason, out nativeError))
                throw new InvalidOperationException(reason, nativeError);
            using (overlayLease)
            {
                using var later = new DrawingBorder { IsHitTestVisible = false };
                scene.Children.Add(later);
                if (overlayLease!.IsActive || !overlayFeature.Layer.IsDisposed)
                    throw new InvalidOperationException("Paint-slot membership did not revoke the publication under AOT.");
            }
            scene.Children.Remove(overlay);
            publishedPage.PublishDeclared.OnClick();
            if (!scene.Animations.HasActiveAnimations || !publishedPage.CompositionStatus.Text!.Contains("CSS 声明已回退共享"))
                throw new InvalidOperationException("Declarative publication did not run its shared fallback under AOT.");
        }
        finally { renderer.Detach(); }
        VerifyDecorationScheduler(linearDeclarations);
        VerifySubtreeSnapshotScheduler(linearDeclarations);
        VerifyAutomaticStyleDispatch();
        VerifyTransformAnimationAnalysis();
    }
    private static void VerifyGpuCompositionGroup()
    {
        using var host = new AotDecorationHost(); var presenter = new AotGroupPresenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = new GpuIndependentCompositionFeature(host, "AOT GPU worker fixture", () => presenter,
            (info, _) => new byte[checked(info.PixelWidth * info.PixelHeight * 4)], callbacks.Enqueue);
        void Wait(Func<bool> condition)
        { if (!SpinWait.SpinUntil(condition, 5000)) throw new InvalidOperationException("AOT GPU group worker timed out."); }
        Wait(() => feature.IsReady);
        var request = new IndependentCompositionAnimationGroup(new[] {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 12, TimeSpan.FromMilliseconds(100), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 24, TimeSpan.FromMilliseconds(100), holdFinalValue: true) }, new[] {
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3), new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 6) }, startsPaused: true);
        if (IndependentCompositionSelection.SelectExactTranslationGroup(feature, null, request.Animations).Route != IndependentCompositionRoute.Shared)
            throw new InvalidOperationException("GPU timing incorrectly advertised translation raster equivalence under AOT.");
        using var layer = feature.CreateLayer(new Rect(10, 10, 10, 10), _ => { });
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(request);
        Wait(() => presenter.Frames.Count > 0); Thread.Sleep(30);
        if (presenter.Last.OffsetX != 0 || !group.IsPaused) throw new InvalidOperationException("Paused group advanced under AOT.");
        group.Resume(); Wait(() => presenter.Last.OffsetX == 12);
        while (callbacks.TryDequeue(out var action)) action();
        if (!group.IsCompleted) throw new InvalidOperationException("GPU group completion was lost under AOT.");
        foreach (var frame in presenter.Frames)
            if (frame.OffsetY != frame.OffsetX * 2) throw new InvalidOperationException("Partial/common-phase GPU state under AOT.");
        group.Pause(); group.Resume(); group.Dispose(); Wait(() => presenter.Last.OffsetX == 3);
        if (presenter.Last.OffsetY != 6 || !group.IsCanceled) throw new InvalidOperationException("GPU group failed baseline restoration under AOT.");
        feature.Dispose(); Wait(() => feature.IsWorkerStopped);
    }
    private sealed class AotGroupPresenter : IGpuCompositionPresenter
    {
        private readonly object _gate = new(); private GpuCompositionLayerFrame _last;
        internal readonly ConcurrentQueue<GpuCompositionLayerFrame> Frames = new();
        internal GpuCompositionLayerFrame Last { get { lock (_gate) return _last; } }
        public void Initialize(RenderSurfaceInfo info) { }
        public void Resize(RenderSurfaceInfo info) { }
        public void Upload(int id, int width, int height, byte[] premultipliedBgra) { }
        public void Remove(int id) { }
        public void Present(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info)
        { if (count > 0) { lock (_gate) _last = layers[0]; Frames.Enqueue(layers[0]); } }
        public void Dispose() { }
    }
    private static void VerifyTranslationOffload()
    {
        using var page = new RenderSampleComposition();
        var translation = page.CreateTransformDiagnosticRules().SelectMany(rule => rule.Animations)
            .Single(animation => DrawingTransformAnimationAnalysis.Analyze(animation).Kind == DrawingTransformAnimationKind.Translation)
            .WithFillMode(DrawingAnimationFillMode.Both).WithPaused(false);
        using var host = new AotDecorationHost(); host.Feature.GroupsEnabled = true;
        using var scene = new DrawingScene(null);
        using var target = new DrawingCanvas { IsHitTestVisible = false, Background = MicroSugar.Mxui.Media.Brushes.Red };
        scene.Children.Add(target);
        var renderer = scene.CreateRenderer(); renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info);
        target.Arrange(new Rect(50, 10, 20, 20));
        scene.OnLoaded(); // Style animation dispatch belongs to mounted roots.
        try
        {
            var plan = DrawingTranslationOffloadPlan.Analyze(scene, target, new[] { translation });
            if (!plan.IsEligible || plan.Requests.Count != 3 || plan.MovementBounds.Left > 10)
                throw new InvalidOperationException("Generated translation lost its complete bounds under AOT: " + plan.Reason);
            using var playback = scene.Decorations.StartSubtree(target, new[] { translation }); playback.Pause();
            if (playback.State != DrawingDecorationState.AwaitingPresentation || host.Feature.LastLayer is not { GroupStarts: 0, Opacity: 0 })
                throw new InvalidOperationException("Translation started before shared submission under AOT: " + playback.Reason);
            ((AotDecorationSurface)host.Surface).Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero));
            if (playback.State != DrawingDecorationState.Native || host.Feature.LastLayer is not { GroupStarts: 1, Starts: 0, Group.StartsPaused: true } ||
                !target.RenderTransform.IsIdentity || target.Opacity != 1)
                throw new InvalidOperationException("Whole paused translation group was not installed atomically under AOT.");
            playback.Resume(); playback.Pause(); playback.Invalidate();
            // Retire the native layer only when the replacement shared frame is presented.
            if (host.Feature.NativeLayers.ActiveLayerCount != 1 || host.Feature.LastLayer.GroupHandle is not { IsCanceled: false })
                throw new InvalidOperationException("Translation layer retired before the replacement frame.");
            ((AotDecorationSurface)host.Surface).Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
            ((AotDecorationSurface)host.Surface).Render(renderer, new(3, TimeSpan.Zero, TimeSpan.Zero));
            if (playback.State != DrawingDecorationState.Shared || host.Feature.NativeLayers.ActiveLayerCount != 0 ||
                host.Feature.LastLayer.GroupHandle is not { IsCanceled: true } || !playback.IsPaused)
                throw new InvalidOperationException("Translation fallback retained a native group under AOT.");
            playback.Dispose();
            if (!target.RenderTransform.IsIdentity) throw new InvalidOperationException("Translation cancellation changed its model baseline under AOT.");
            using var css = RenderSampleComposition_PageStyle.Create().Attach(target);
            target.StyleClasses.Add("transform-translation"); ((AotDecorationSurface)host.Surface).Render(renderer, new(4, TimeSpan.Zero, TimeSpan.Zero));
            if (DrawingComposition.GetStyleAnimationDispatch(target)?.State != DrawingDecorationState.Native ||
                host.Feature.LastLayer is not { GroupStarts: 1, Starts: 0 } || !target.RenderTransform.IsIdentity)
                throw new InvalidOperationException("Actual generated CSS translation opt-in did not activate its complete snapshot group under AOT.");
            target.StyleClasses.Remove("transform-translation");
            ((AotDecorationSurface)host.Surface).Render(renderer, new(5, TimeSpan.Zero, TimeSpan.Zero));
            ((AotDecorationSurface)host.Surface).Render(renderer, new(5 + 1, TimeSpan.Zero, TimeSpan.Zero));
            if (host.Feature.NativeLayers.ActiveLayerCount != 0 || !target.RenderTransform.IsIdentity)
                throw new InvalidOperationException("Generated CSS translation withdrawal did not release the complete group under AOT.");
            foreach (var scaling in page.CreateTransformDiagnosticRules().SelectMany(rule => rule.Animations)
                .Where(animation => DrawingTransformAnimationAnalysis.Analyze(animation).Kind != DrawingTransformAnimationKind.Translation))
                if (DrawingTranslationOffloadPlan.Analyze(scene, target, new[] { scaling }).IsEligible)
                    throw new InvalidOperationException("Scaling was incorrectly promoted by the translation proof under AOT.");
        }
        finally { renderer.Detach(); }
    }
    private static void VerifyTransformAnimationAnalysis()
    {
        using var page = new RenderSampleComposition();
        var rules = page.CreateTransformDiagnosticRules();
        if (rules.Count != 2) throw new InvalidOperationException("Generated transform diagnostics were trimmed.");
        foreach (var rule in rules)
        {
            using var scene = new DrawingScene(null); using var target = new DrawingPanel { IsHitTestVisible = false };
            scene.Children.Add(target);
            var declaration = rule.Animations.Single().WithFillMode(DrawingAnimationFillMode.Both).WithPaused(false);
            var analysis = DrawingTransformAnimationAnalysis.Analyze(declaration);
            var plan = DrawingAnimationOffloadPlan.Analyze(new[] { declaration }, target, CompositionContentRequirements.None);
            if (!analysis.IsScalarCompatible || !analysis.TryGetSweptBounds(new Rect(-2, -3, 20, 10), new Point(10, 5), out _) ||
                plan.IsEligible || plan.Requests.Count != 0 || plan.Entries[0].Reason != DrawingAnimationOffloadReason.TransformPublicationRequired)
                throw new InvalidOperationException("Scalar compatibility was confused with native publication under AOT.");
            using var playback = declaration.Start(scene, target); scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
            if (Math.Abs(target.RenderTransform.M11 - (analysis.From.M11 + analysis.To.M11) / 2) > 1e-10 ||
                Math.Abs(target.RenderTransform.OffsetX - (analysis.From.OffsetX + analysis.To.OffsetX) / 2) > 1e-10)
                throw new InvalidOperationException("Static transform declarations lost shared matrix interpolation under AOT.");
            playback.Dispose();
            if (!target.RenderTransform.IsIdentity) throw new InvalidOperationException("Shared transform cancellation lost its baseline under AOT.");
        }
    }
    private static void VerifyAutomaticStyleDispatch()
    {
        using var host = new AotDecorationHost(); using var scene = new DrawingScene(null);
        using var target = new DrawingCanvas { IsHitTestVisible = false, Background = MicroSugar.Mxui.Media.Brushes.Red };
        using var page = new RenderSampleComposition(); scene.Children.Add(target);
        var renderer = scene.CreateRenderer(); renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info);
        target.Arrange(new Rect(10, 10, 20, 20));
        scene.OnLoaded(); // Style animation dispatch belongs to mounted roots.
        try
        {
            var sheets = new[] { RenderSampleComposition_PageStyle.Create(),
                page.Styles.OfType<DrawingStyles>().SelectMany(styles => styles.OfType<DrawingStyleSheet>()).First() };
            var classes = new[] { "auto-css", "auto-xaml" };
            for (var index = 0; index < sheets.Length; index++)
            {
                using var styles = sheets[index].Attach(target);
                target.StyleClasses.Add(classes[index]);
                if (DrawingComposition.GetStyleAnimationDispatch(target)?.State != DrawingDecorationState.Starting)
                    throw new InvalidOperationException("Generated CSS/XAML opt-in did not queue under AOT.");
                ((AotDecorationSurface)host.Surface).Render(renderer, new(index * 3 + 1, TimeSpan.Zero, TimeSpan.Zero));
                if (DrawingComposition.GetStyleAnimationDispatch(target)?.State != DrawingDecorationState.Native ||
                    host.Feature.LastLayer is not { Starts: 1 } || target.Opacity != 1)
                    throw new InvalidOperationException("Generated style dispatch failed native activation under AOT.");
                target.StyleClasses.Remove(classes[index]);
                ((AotDecorationSurface)host.Surface).Render(renderer, new(index * 3 + 2, TimeSpan.Zero, TimeSpan.Zero));
                ((AotDecorationSurface)host.Surface).Render(renderer, new(index * 3 + 2 + 1, TimeSpan.Zero, TimeSpan.Zero));
                if (host.Feature.NativeLayers.ActiveLayerCount != 0 || target.Opacity != 1)
                    throw new InvalidOperationException("Generated selector withdrawal did not restore the original tree under AOT.");
            }
            using var cssStyle = sheets[0].Attach(target); target.StyleClasses.Add("auto-css");
            ((AotDecorationSurface)host.Surface).Render(renderer, new(7, TimeSpan.Zero, TimeSpan.Zero));
            using var observer = new DrawingStyleSheet(new[] {
                new DrawingStyleRule(DrawingStyleSelector.PropertyEquals(DrawingElement.OpacityProperty, .6),
                    new[] { new DrawingStyleSetter(DrawingElement.BackgroundProperty, MicroSugar.Mxui.Media.Brushes.Blue) }) }).Attach(target);
            ((AotDecorationSurface)host.Surface).Render(renderer, new(8, TimeSpan.Zero, TimeSpan.Zero));
            ((AotDecorationSurface)host.Surface).Render(renderer, new(8 + 1, TimeSpan.Zero, TimeSpan.Zero));
            if (DrawingComposition.GetStyleAnimationDispatch(target)?.State != DrawingDecorationState.Shared ||
                host.Feature.NativeLayers.ActiveLayerCount != 0)
                throw new InvalidOperationException("AOT style selectors lost their animated model input or retained native pixels.");
            target.StyleClasses.Remove("auto-css");
        }
        finally { renderer.Detach(); }
    }
    private static void VerifySubtreeSnapshotScheduler(IReadOnlyList<DrawingStyleAnimation> declarations)
    {
        using var host = new AotDecorationHost(); using var scene = new DrawingScene(null);
        using var target = new DrawingPanel { IsHitTestVisible = false };
        using var child = new DrawingBorder { Background = MicroSugar.Mxui.Media.Brushes.Red, Opacity = .5,
            RenderTransform = DrawingTransform.Translation(1, 1) };
        target.Children.Add(child); scene.Children.Add(target);
        var renderer = scene.CreateRenderer(); renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info);
        target.Arrange(new Rect(10, 10, 20, 20)); child.Arrange(new Rect(2, 2, 8, 8));
        try
        {
            using var session = scene.Decorations.StartSubtree(target, declarations);
            if (session.State != DrawingDecorationState.AwaitingPresentation || host.Feature.LastLayer is not { Opacity: 0, Starts: 0 })
                throw new InvalidOperationException("AOT snapshot did not defer visibility and native clocks.");
            ((AotDecorationSurface)host.Surface).Render(renderer, new(1, TimeSpan.Zero, TimeSpan.Zero));
            if (session.State != DrawingDecorationState.Native || host.Feature.LastLayer.Starts != 1 || target.Opacity != 1 || !target.IsVisible)
                throw new InvalidOperationException("AOT snapshot publication changed the original model or failed activation.");
            child.Background = MicroSugar.Mxui.Media.Brushes.Blue;
            if (host.Feature.NativeLayers.ActiveLayerCount != 1)
                throw new InvalidOperationException("Snapshot retired before the replacement frame.");
            ((AotDecorationSurface)host.Surface).Render(renderer, new(2, TimeSpan.Zero, TimeSpan.Zero));
            ((AotDecorationSurface)host.Surface).Render(renderer, new(3, TimeSpan.Zero, TimeSpan.Zero));
            if (session.State != DrawingDecorationState.Shared || host.Feature.NativeLayers.ActiveLayerCount != 0)
                throw new InvalidOperationException("AOT subtree mutation did not restore shared painting.");
            renderer.Detach(); if (!session.IsDisposed) throw new InvalidOperationException("AOT snapshot lifecycle leaked.");
        }
        finally { renderer.Detach(); }
    }

    private static void VerifyDecorationScheduler(IReadOnlyList<DrawingStyleAnimation> declarations)
    {
        using var host = new AotDecorationHost(); using var scene = new DrawingScene(null);
        using var target = new DrawingBorder { IsHitTestVisible = false }; scene.Children.Add(target);
        var renderer = scene.CreateRenderer(); renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info);
        target.Arrange(new Rect(0, 0, 8, 8));
        var publication = new DrawingCompositionPublication(new Rect(0, 0, 8, 8), new Rect(0, 0, 8, 8),
            DrawingCompositionPlacement.TargetOverlay, DrawingCompositionSnapshotGuarantees.FixedDecoration);
        try
        {
            using var playback = scene.Decorations.Start(target, declarations, publication, _ => { });
            if (playback.State != DrawingDecorationState.Native || host.Feature.NativeLayers.ActiveLayerCount != 1 || scene.Animations.HasActiveAnimations)
                throw new InvalidOperationException("Framework decoration dispatch did not publish the native slot under AOT.");
            playback.Pause(); var position = playback.Position;
            using var external = host.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ =>
            {
                if (playback.State != DrawingDecorationState.Shared || host.Feature.NativeLayers.ActiveLayerCount != 0)
                    throw new InvalidOperationException("A raw publisher ran before managed layer retirement under AOT.");
            });
            if (!playback.IsPaused || playback.Position != position || host.Feature.NativeLayers.ActiveLayerCount != 1)
                throw new InvalidOperationException("Paused decoration handoff restarted its timeline under AOT.");
            playback.Resume(); using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4);
            target.SetBinding(DrawingElement.OpacityProperty, binding);
            if (playback.State != DrawingDecorationState.Suppressed || target.Opacity != .4 || scene.Animations.HasActiveAnimations)
                throw new InvalidOperationException("Shared decoration disposal overwrote a live binding under AOT.");
            playback.Dispose(); if (external.IsDisposed || scene.Decorations.ActiveCount != 0)
                throw new InvalidOperationException("Framework decoration ownership leaked into a caller's layer under AOT.");
            external.Dispose(); target.ClearValue(DrawingElement.OpacityProperty);
            IIndependentCompositionLayer? reentrant = null;
            using var rejected = scene.Decorations.Start(target, declarations, publication, _ =>
                reentrant = host.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { }));
            using (reentrant)
                if (rejected.State != DrawingDecorationState.Shared || host.Feature.NativeLayers.ActiveLayerCount != 1)
                    throw new InvalidOperationException("Reentrant publication inherited the managed native permit under AOT.");
            renderer.Detach(); if (!rejected.IsDisposed || scene.Decorations.ActiveCount != 0)
                throw new InvalidOperationException("Scene detach did not release decoration sessions under AOT.");
        }
        finally { renderer.Detach(); }
    }
    private sealed class AotDecorationHost : IRenderSurfaceHost
    {
        public AotRegisteredFeature Feature { get; }
        public IRenderSurface Surface { get; }
        public AotDecorationHost() { Feature = new(this); Surface = new AotDecorationSurface(Feature); }
        public IPlatformView PlatformView => null!; public bool IsVisible => true;
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public void RequestFrame() { } public void CancelFrame() { }
        public void SetFrame(Rect rect) => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Dispose() => StateChanged?.Invoke(this, EventArgs.Empty);
    }
    private sealed class AotDecorationSurface(AotRegisteredFeature feature) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true; public RenderSurfaceInfo Info => new(new Size(100, 100), 100, 100, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => feature as T ?? this as T;
        private IDrawingContext? _context;
        public IDrawingSession BeginDraw() => new SnapshotSession(_context!);
        public void Render(IRenderSurfaceRenderer renderer, RenderFrame frame)
        {
            TestSnapshots.Create().Capture(Info, context =>
            {
                _context = context;
                try { renderer.Render(frame); }
                finally { _context = null; }
            });
        }
    }
    private sealed class AotRegisteredFeature(AotDecorationHost host) : IRenderSurfaceIndependentCompositionFeature,
        IIndependentCompositionCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IIndependentCompositionGroupCapabilitiesProvider
    {
        public string Backend => "AOT registered dispatch";
        public IndependentCompositionCapabilities IndependentCapabilities => IndependentCompositionCapabilities.PlatformClock;
        internal bool GroupsEnabled;
        public IndependentCompositionGroupGuarantees GroupGuarantees => GroupsEnabled ? IndependentCompositionGroupGuarantees.ExactTranslation : IndependentCompositionGroupGuarantees.None;
        public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(host);
        public AotLeaseLayer? LastLayer { get; private set; }
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => NativeLayers.Publish(hidden =>
        {
            var layer = LastLayer = new AotLeaseLayer();
            try
            {
                if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0);
                TestSnapshots.Capture((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height), painter); return layer;
            }
            catch { layer.Dispose(); throw; }
        });
    }
    private sealed class AotLeaseFeature : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider
    {
        public string Backend => "AOT lifetime smoke";
        public IndependentCompositionCapabilities IndependentCapabilities => IndependentCompositionCapabilities.PlatformClock;
        public AotLeaseLayer Layer { get; } = new();
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) { painter(null!); return Layer; }
    }
    private sealed class AotLeaseLayer : IIndependentCompositionGroupLayer
    {
        internal double Opacity = 1; internal int Starts;
        internal int GroupStarts; internal IndependentCompositionAnimationGroup? Group; internal AotLeaseAnimation? GroupHandle;
        public bool IsDisposed { get; private set; } public long Generation => 1;
        public Rect Bounds => new(0, 0, 8, 8); public Exception? LastCallbackError => null;
        public void Update(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException();
        public void SetValue(CompositionProperty<double> property, double value) => Opacity = value;
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation) { Starts++; return new AotLeaseAnimation(); }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
        { GroupStarts++; Group = group; GroupHandle = new(); if (group.StartsPaused) GroupHandle.Pause(); return GroupHandle; }
        public void Dispose() => IsDisposed = true;
    }
    private sealed class AotLeaseAnimation : IIndependentCompositionAnimation
    {
        public bool IsCompleted => false; public bool IsCanceled { get; private set; } public bool IsPaused { get; private set; }
        public event EventHandler? Completed { add { } remove { } }
        public void Pause() => IsPaused = true; public void Resume() => IsPaused = false; public void Dispose() => IsCanceled = true;
    }

    private static void VerifyIndependentCompositionNegotiation()
    {
        var animation = new MicroSugar.Mxui.Rendering.Composition.IndependentDoubleAnimation(
            MicroSugar.Mxui.Rendering.Composition.CompositionVisual.OpacityProperty, 1, .4, TimeSpan.FromSeconds(1),
            MicroSugar.Mxui.Rendering.Composition.CompositionEasing.EaseInOut,
            TimeSpan.FromMilliseconds(50), 3, true, true);
        var caps = MicroSugar.Mxui.Rendering.Composition.IndependentCompositionCapabilities.PlatformClock;
        if (!caps.Supports(animation)) throw new InvalidOperationException("Typed independent capabilities were trimmed.");
        var selection = MicroSugar.Mxui.Rendering.Composition.IndependentCompositionSelection.Select(null, null, new[] { animation });
        if (selection.Route != MicroSugar.Mxui.Rendering.Composition.IndependentCompositionRoute.Shared ||
            selection.TryStart(new Rect(0, 0, 20, 20), _ => throw new InvalidOperationException("Fallback painted native pixels."), out var playback, out var error) ||
            playback is not null || error is not null)
            throw new InvalidOperationException("Conservative shared fallback failed under AOT.");
        using var scene = new DrawingScene(null); using var page = new RenderSampleComposition();
        scene.Children.Add(page); scene.Arrange(new Rect(0, 0, 700, 1000)); scene.OnLoaded();
        var renderer = scene.CreateRenderer();
        renderer.Attach(new ClipSmokeSurface()); renderer.Resize(new(new Size(700, 1000), 700, 1000, 1, 1));
        try
        {
            page.AnimateIndependent.OnClick();
            if (scene.Compositor?.HasActiveAnimations != true || !page.CompositionStatus.Text!.Contains("已回退共享"))
                throw new InvalidOperationException("Shared sample fallback did not start an animation under AOT.");
        }
        finally { renderer.Detach(); }
    }

    private static void VerifyVisualComposition()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 100, 60));
        using var front = new DrawingButton { ZIndex = 1, RenderTransform = DrawingTransform.Translation(20, 0) };
        using var back = new DrawingButton();
        front.Arrange(new Rect(0, 0, 40, 40));
        back.Arrange(new Rect(0, 0, 40, 40));
        scene.Children.Add(front);
        scene.Children.Add(back);
        scene.OnLoaded(); // A host mounts the root before it publishes native pointer input.
        if (!ReferenceEquals(scene.HitTest(new Point(25, 10)), front) ||
            !ReferenceEquals(scene.HitTest(new Point(5, 10)), back))
            throw new InvalidOperationException("Transformed Z-order hit testing failed under NativeAOT.");
        double? localX = null;
        front.PointerPressed += (_, e) => localX = e.X;
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 25, Y = 10, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = 25, Y = 10, Button = MouseButton.Left });
        if (localX != 5)
            throw new InvalidOperationException("Transformed pointer coordinates failed under NativeAOT.");
        front.Opacity = 0.5;
        var opacityProvider = new object();
        front.SetValueFromProvider(DrawingElement.OpacityProperty, 0d,
            MicroSugar.Mxui.Data.BindableValuePriority.Animation, opacityProvider);
        if (front.Opacity != 0 || !ReferenceEquals(scene.HitTest(new Point(25, 10)), front))
            throw new InvalidOperationException("Opacity or transparent hit testing failed under NativeAOT.");
        front.ClearValueFromProvider(DrawingElement.OpacityProperty, opacityProvider);
        if (front.Opacity != 0.5)
            throw new InvalidOperationException("Opacity provider withdrawal failed under NativeAOT.");
        front.Effects = new DrawingEffectChain(
            new DrawingOpacityEffect(0.5),
            new DrawingClipEffect(new Rect(0, 0, 10, 20)));
        if (!ReferenceEquals(scene.HitTest(new Point(25, 10)), front) ||
            !ReferenceEquals(scene.HitTest(new Point(35, 10)), back))
            throw new InvalidOperationException("Effect-chain clip hit testing failed under NativeAOT.");
        using var transition = scene.Animations.WatchTransition(back,
            DrawingElement.OpacityProperty, TimeSpan.FromMilliseconds(100));
        var transitionStyle = new object();
        back.SetValueFromProvider(DrawingElement.OpacityProperty, 0.5,
            MicroSugar.Mxui.Data.BindableValuePriority.Style, transitionStyle);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        if (Math.Abs(back.Opacity - 0.75) > 1e-12)
            throw new InvalidOperationException("Drawing transition failed under NativeAOT.");
        transition.Dispose();
        if (back.Opacity != 0.5)
            throw new InvalidOperationException("Drawing transition withdrawal failed under NativeAOT.");
        using var transformAnimation = scene.Animations.StartTransform(back,
            DrawingElement.RenderTransformProperty,
            new DrawingTransformTimeline(DrawingTransform.Identity,
                DrawingTransform.Translation(10, 0), TimeSpan.FromMilliseconds(100)));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        if (back.RenderTransform.OffsetX != 5)
            throw new InvalidOperationException("Transform animation failed under NativeAOT.");
        transformAnimation.Dispose();
        using var colorAnimation = scene.Animations.StartColor(back,
            DrawingButton.ForegroundProperty,
            new DrawingColorTimeline(Color.FromArgb(255, 0, 0, 0),
                Color.FromArgb(255, 200, 100, 0), TimeSpan.FromMilliseconds(100)));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        if (!InkEquals(back.Foreground, Color.FromArgb(255, 100, 50, 0)))
            throw new InvalidOperationException("Color animation failed under NativeAOT.");
        colorAnimation.Dispose();
        var visualStyle = new object();
        using var transformWatch = scene.Animations.WatchTransformTransition(back,
            DrawingElement.RenderTransformProperty, TimeSpan.FromMilliseconds(100));
        back.SetValueFromProvider(DrawingElement.RenderTransformProperty,
            DrawingTransform.Translation(20, 0),
            MicroSugar.Mxui.Data.BindableValuePriority.Style, visualStyle);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        if (back.RenderTransform.OffsetX != 10)
            throw new InvalidOperationException("Watched transform failed under NativeAOT.");
        transformWatch.Dispose();
        using var colorWatch = scene.Animations.WatchColorTransition(back,
            DrawingButton.ForegroundProperty, TimeSpan.FromMilliseconds(100));
        back.SetValueFromProvider(DrawingButton.ForegroundProperty, Color.FromArgb(255, 200, 100, 0),
            MicroSugar.Mxui.Data.BindableValuePriority.Style, visualStyle);
        scene.Animations.Tick(TimeSpan.Zero);
        if (!InkEquals(back.Foreground, Color.FromArgb(255, 200, 100, 0)))
            throw new InvalidOperationException("Nullable watched color failed under NativeAOT.");
        back.SetValueFromProvider(DrawingButton.ForegroundProperty, Color.FromArgb(255, 0, 0, 0),
            MicroSugar.Mxui.Data.BindableValuePriority.Style, visualStyle);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        if (!InkEquals(back.Foreground, Color.FromArgb(255, 100, 50, 0)))
            throw new InvalidOperationException("Watched color failed under NativeAOT.");
    }

    private static void VerifyGeneratedKeyframeStyles()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        using var css = GeneratedCssStyleSmoke.Create().Attach(button);
        using var xaml = GeneratedXamlStyleSmoke.Create().Attach(button);
        button.StyleClasses.Add("keyframe-css");
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        if (Math.Abs(button.Opacity - 0.5) > 1e-12 ||
            !InkEquals(button.Foreground, Color.FromArgb(255, 128, 0, 0)) ||
            button.RenderTransform.OffsetX != 10)
            throw new InvalidOperationException("Generated CSS keyframes failed under NativeAOT.");
        button.StyleClasses.Remove("keyframe-css");
        if (button.Opacity != 1 || button.Foreground is not null || !button.RenderTransform.IsIdentity)
            throw new InvalidOperationException("Generated CSS keyframes survived rule withdrawal.");
        button.StyleClasses.Add("keyframe-xaml");
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        if (Math.Abs(button.Opacity - 0.5) > 1e-12)
            throw new InvalidOperationException("Generated XAML keyframes failed under NativeAOT.");
        button.StyleClasses.Remove("keyframe-xaml");
        if (button.Opacity != 1)
            throw new InvalidOperationException("Generated XAML keyframes survived rule withdrawal.");
    }

    private static void VerifyRoutedEvents()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingButton();
        root.Children.Add(child);
        var routedEvent = DrawingRoutedEvent.Register<DrawingRoutedEventArgs>(
            "AotSmoke", typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
        var calls = 0;
        using var classHandler = DrawingTree.RegisterClassHandler<DrawingButton, DrawingRoutedEventArgs>(
            routedEvent, (_, args) =>
            {
                if (!ReferenceEquals(args.OriginalSource, child))
                    throw new InvalidOperationException("The routed event lost its original source.");
                calls++;
            });
        using var parentHandler = DrawingTree.AddHandler(root, routedEvent, (_, args) =>
        {
            if (!ReferenceEquals(args.Source, root))
                throw new InvalidOperationException("The routed event used the wrong current source.");
            calls++;
        });

        DrawingTree.RaiseEvent(child, routedEvent, new DrawingRoutedEventArgs());
        if (calls != 2) throw new InvalidOperationException("The routed event did not bubble under NativeAOT.");
    }

    private static void VerifyRoutedInput()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 100, 60));
        using var button = new DrawingButton();
        button.Arrange(new Rect(0, 0, 80, 40));
        scene.Children.Add(button);
        scene.OnLoaded(); // A host mounts the root before it publishes native pointer input.
        var clicks = 0;
        var bubbled = 0;
        button.Click += (_, _) => clicks++;
        using var handler = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerPressed,
            (_, args) =>
            {
                if (!ReferenceEquals(args.OriginalSource, button))
                    throw new InvalidOperationException("Routed input reported the wrong leaf.");
                bubbled++;
            });
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 10, Y = 10, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = 10, Y = 10, Button = MouseButton.Left });
        if (clicks != 1 || bubbled != 1)
            throw new InvalidOperationException("Routed input duplicated or lost a drawing button click.");
    }

    private static void VerifyFocusState()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 100, 60));
        using var panel = new DrawingPanel();
        panel.Arrange(new Rect(0, 0, 100, 60));
        using var button = new DrawingButton();
        button.Arrange(new Rect(0, 0, 80, 40));
        scene.Children.Add(panel);
        panel.Children.Add(button);
        DrawingFocus.SetIsFocusScope(panel, true);
        scene.OnGotFocus(EventArgs.Empty);
        if (!DrawingFocus.IsFocusWithin(panel) || !DrawingFocus.IsFocusVisible(button) ||
            !ReferenceEquals(DrawingFocus.GetFocusedElement(panel), button))
            throw new InvalidOperationException("Drawing focus state failed under NativeAOT.");
    }

    private static void VerifyStyleIr()
    {
        using var button = new DrawingButton { StyleId = "primary" };
        var rule = new DrawingStyleRule(
            DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForId("primary")),
            new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "AOT") });
        var sheet = new DrawingStyleSheet(new[] { rule });
        if (sheet.Match(button).Count != 1 || sheet.Match(button)[0].Specificity.Ids != 1)
            throw new InvalidOperationException("Generated-style IR matching failed under NativeAOT.");
        using var lease = sheet.Attach(button);
        if ((button.Content as string) != "AOT") throw new InvalidOperationException("Style contribution failed under NativeAOT.");
        button.StyleId = null;
        if (button.Content != null) throw new InvalidOperationException("Style withdrawal failed under NativeAOT.");
    }

    private static void VerifyGeneratedCssStyle()
    {
        using var button = new DrawingButton();
        button.StyleClasses.Add("primary");
        button.StyleClasses.Add("base");
        using var baseLease = GeneratedCssBaseStyleSmoke.Create().Attach(button);
        if (button.Width != 24)
            throw new InvalidOperationException("The second generated CSS file did not apply.");
        using var lease = GeneratedCssStyleSmoke.Create().Attach(button);
        if (button.Content is not null)
            throw new InvalidOperationException("Generated CSS state style applied too early.");
        button.OnGotFocus(EventArgs.Empty);
        if ((button.Content as string) != "focused" || button.Opacity != 0.75 ||
            button.Effects.Count != 4 || button.Effects[0] is not DrawingOpacityEffect ||
            button.Effects[2] is not DrawingBlurEffect ||
            button.Effects[3] is not AotTintEffect { Strength: 0.25 })
            throw new InvalidOperationException("Generated CSS style did not apply.");
        button.OnLostFocus(EventArgs.Empty);
        if (button.Content is not null || button.Opacity != 1 || button.Effects.Count != 0)
            throw new InvalidOperationException("Generated CSS style did not withdraw.");
        using var crossSheet = new DrawingButton();
        crossSheet.StyleClasses.Add("variable");
        using var crossSheetBase = GeneratedCssBaseStyleSmoke.Create().Attach(crossSheet);
        using var crossSheetOverride = GeneratedCssStyleSmoke.Create().Attach(crossSheet);
        if ((crossSheet.Content as string) != "cross-sheet")
            throw new InvalidOperationException("Generated CSS variable did not cross style sheets.");
        crossSheetOverride.Dispose();
        if (crossSheet.Content is not null)
            throw new InvalidOperationException("Cross-sheet CSS variable did not withdraw.");
        using var panel = new DrawingPanel();
        panel.StyleClasses.Add("form");
        using var direct = new DrawingButton();
        direct.StyleClasses.Add("base");
        panel.Children.Add(direct);
        using var nested = new DrawingPanel();
        using var descendant = new DrawingButton();
        descendant.StyleClasses.Add("deep");
        using var resourceButton = new DrawingButton();
        resourceButton.StyleClasses.Add("live");
        using var resourceVariable = new DrawingButton();
        resourceVariable.StyleClasses.Add("resource-variable");
        using var variableButton = new DrawingButton();
        variableButton.StyleClasses.Add("variable");
        using var templatedHost = new DrawingTemplatedControl();
        templatedHost.Template = new DrawingControlTemplate(_ =>
        {
            var part = new DrawingButton();
            part.StyleClasses.Add("css-template");
            return part;
        });
        panel.Children.Add(nested);
        panel.Children.Add(resourceButton);
        panel.Children.Add(resourceVariable);
        panel.Children.Add(variableButton);
        panel.Children.Add(templatedHost);
        nested.Children.Add(descendant);
        panel.Resources["caption"] = "Resource";
        panel.Resources["backup"] = "Backup";
        using var scope = GeneratedCssBaseStyleSmoke.Create().AttachScope(panel);
        if (templatedHost.TemplateRoot is not DrawingButton templatePart ||
            !InkEquals(templatePart.Foreground, Color.FromRgb(1, 2, 3)))
            throw new InvalidOperationException("Generated CSS template selector did not match the template part.");
        if ((direct.Content as string) != "nested" || (descendant.Content as string) != "nested" ||
            direct.Width != 24 || (resourceButton.Content as string) != "Resource" ||
            (resourceVariable.Content as string) != "Resource" ||
            (variableButton.Content as string) != "panel")
            throw new InvalidOperationException("Generated CSS list/combinator rules did not match.");
        if (!InkEquals(resourceVariable.Foreground, Color.FromArgb(68, 17, 34, 51)) ||
            resourceVariable.Background is not SolidColorBrush solid ||
            solid.Color != Color.FromArgb(128, 1, 2, 3) ||
            Math.Abs(resourceVariable.Width - 26.666666666666668d) > 0.000001d)
            throw new InvalidOperationException("Generated CSS color/calc values did not apply.");
        panel.Resources["caption"] = "Updated";
        if ((resourceButton.Content as string) != "Updated" || (resourceVariable.Content as string) != "Updated")
            throw new InvalidOperationException("Generated CSS resource rule did not update.");
        panel.Resources.Remove("caption");
        if (resourceButton.Content is not null || (resourceVariable.Content as string) != "Backup")
            throw new InvalidOperationException("Generated CSS resource rule did not withdraw when missing.");
        panel.Resources["backup"] = "Backup updated";
        if ((resourceVariable.Content as string) != "Backup updated")
            throw new InvalidOperationException("Generated CSS variable resource fallback did not update.");
        panel.Resources.Remove("backup");
        if (resourceVariable.Content is not null)
            throw new InvalidOperationException("Generated CSS variable resource fallback did not withdraw.");
        panel.StyleClasses.Remove("form");
        if (direct.Content is not null || descendant.Content is not null ||
            variableButton.Content is not null)
            throw new InvalidOperationException("Generated CSS relational rules did not withdraw.");
    }

    private static void VerifyGeneratedXamlStyle()
    {
        using var button = new DrawingButton();
        button.StyleClasses.Add("xaml");
        using var lease = GeneratedXamlStyleSmoke.Create().Attach(button);
        if (button.Width != 31 || (button.Content as string) != "XAML" || button.Opacity != 0.6 ||
            button.Effects.Count != 4 || button.Effects[1] is not DrawingClipEffect ||
            button.Effects[2] is not DrawingDropShadowEffect ||
            button.Effects[3] is not AotTintEffect { Strength: 0.4 })
            throw new InvalidOperationException("Generated XAML style did not apply.");
        button.StyleClasses.Remove("xaml");
        if (!double.IsNaN(button.Width) || button.Content is not null || button.Opacity != 1 || button.Effects.Count != 0)
            throw new InvalidOperationException("Generated XAML style did not withdraw.");
        using var nullButton = new DrawingButton();
        nullButton.StyleClasses.Add("xaml-null");
        using var nullLease = GeneratedXamlStyleSmoke.Create().Attach(nullButton);
        if (nullButton.Content is not null ||
            nullButton.GetValueSource(DrawingButton.ContentProperty) != ValueSource.StyleTrigger)
            throw new InvalidOperationException("Generated XAML x:Null style setter did not contribute an explicit null.");
        nullButton.Content = "Local";
        if ((nullButton.Content as string) != "Local")
            throw new InvalidOperationException("Local value did not override XAML x:Null style setter.");
        nullButton.ClearValue(DrawingButton.ContentProperty);
        if (nullButton.Content is not null ||
            nullButton.GetValueSource(DrawingButton.ContentProperty) != ValueSource.StyleTrigger)
            throw new InvalidOperationException("XAML x:Null style setter did not recover after local clear.");
        nullButton.StyleClasses.Remove("xaml-null");
        if (nullButton.GetValueSource(DrawingButton.ContentProperty) != ValueSource.Default)
            throw new InvalidOperationException("XAML x:Null style setter did not withdraw.");
        using var escapedButton = new DrawingButton();
        escapedButton.StyleClasses.Add("xaml-escaped");
        using var escapedLease = GeneratedXamlStyleSmoke.Create().Attach(escapedButton);
        if ((escapedButton.Content as string) != "{Binding Caption}")
            throw new InvalidOperationException("Generated XAML style did not preserve escaped markup text.");
        using var staticButton = new DrawingButton();
        staticButton.StyleClasses.Add("xaml-static");
        using var staticLease = GeneratedXamlStyleSmoke.Create().Attach(staticButton);
        if ((staticButton.Content as string) != SmokeStaticValues.Caption ||
            staticButton.GetValueSource(DrawingButton.ContentProperty) != ValueSource.StyleTrigger)
            throw new InvalidOperationException("Generated x:Static style setter did not contribute at Style priority.");
        staticButton.StyleClasses.Remove("xaml-static");
        if (staticButton.Content is not null)
            throw new InvalidOperationException("Generated x:Static style setter did not withdraw.");
        using var resourcePanel = new DrawingPanel();
        using var resourceButton = new DrawingButton();
        resourceButton.StyleClasses.Add("xaml-resource");
        resourcePanel.Children.Add(resourceButton);
        resourcePanel.Resources["caption"] = "Initial";
        using var resourceLease = GeneratedXamlStyleSmoke.Create().Attach(resourceButton);
        if ((resourceButton.Content as string) != "Initial")
            throw new InvalidOperationException("Generated XAML style resource did not resolve.");
        resourcePanel.Resources["caption"] = "Updated";
        if ((resourceButton.Content as string) != "Updated")
            throw new InvalidOperationException("Generated XAML style resource did not update.");
        resourcePanel.Resources.Remove("caption");
        if (resourceButton.Content is not null)
            throw new InvalidOperationException("Generated XAML style resource did not withdraw.");
        using var colorButton = new DrawingButton();
        colorButton.StyleClasses.Add("xaml-color");
        using var colorLease = GeneratedXamlStyleSmoke.Create().Attach(colorButton);
        if (!InkEquals(colorButton.Foreground, Color.FromArgb(68, 17, 34, 51)) ||
            colorButton.Background is not SolidColorBrush xamlBrush ||
            xamlBrush.Color != Color.FromArgb(128, 1, 2, 3))
            throw new InvalidOperationException("Generated XAML style color/brush values did not apply.");
        colorButton.StyleClasses.Remove("xaml-color");
        if (colorButton.Foreground is not null || colorButton.Background is not null)
            throw new InvalidOperationException("Generated XAML style color/brush values did not withdraw.");
    }

    private static void VerifyGeneratedXamlObject()
    {
        using var root = GeneratedXamlObjectSmoke.Create();
        var scope = DrawingTree.GetNameScope(root);
        if (root.Width != 200 || root.Children.Count != 10 ||
            root.Children[0] is not DrawingButton first || first.Width != 31 || (first.Content as string) != "Start" ||
            !first.StyleClasses.Contains("object-generated") ||
            first.Background is not LinearGradientBrush gradient || gradient.GradientStops.Count != 2 ||
            !InkEquals(first.Foreground, Colors.White) ||
            first.GetValue(SmokeAttachedProperties.TagProperty) != 7 ||
            root.Children[1] is not DrawingContentControl host ||
            host.Content is not DrawingButton nested || (nested.Content as string) != "Nested" || nested.Width != 47 ||
            host.Children.Count != 1 || host.Children[0] is not DrawingButton decoration ||
            (decoration.Content as string) != "Decoration" ||
            nested.GetValue(SmokeAttachedProperties.TagProperty) != 9 ||
            !ReferenceEquals(first.LogicalParent, root) || !ReferenceEquals(nested.LogicalParent, host))
            throw new InvalidOperationException("Generated XAML object tree did not construct local values and ownership.");
        if (!root.Resources.TryGetValue("tileBrush", out var tile) || tile is not DrawingBrush { TileMode: DrawingTileMode.FlipX, Opacity: 0.5, Drawing: DrawingGroup { Opacity: 0.8, Children.Count: 2 } group } ||
            group.Children[0] is not GeometryDrawing { Pen.Thickness: 2 } || group.Bounds.IsEmpty)
            throw new InvalidOperationException("Generated XAML DrawingBrush did not construct its vector content.");
        if (scope?.Find<DrawingButton>("elementSource") is not { Background: DrawingVisualBrush { TileMode: DrawingTileMode.Tile, Stretch: ImageStretch.Fill } visualBrush } ||
            !ReferenceEquals(visualBrush.Visual, root.Children[0]))
            throw new InvalidOperationException("Generated XAML DrawingVisualBrush did not resolve its named target.");
        if (!root.Resources.TryGetValue("sharedAction", out var stored) ||
            stored is not DrawingButton resourceButton || (resourceButton.Content as string) != "Resource" ||
            root.Children[2] is not DrawingContentControl resourceHost ||
            !ReferenceEquals(resourceHost.Content, resourceButton) ||
            !ReferenceEquals(resourceButton.LogicalParent, resourceHost))
            throw new InvalidOperationException("Generated object resource was not consumed as content.");
        if (root.Children[3] is not DrawingButton dynamic || dynamic.Content is not null ||
            !ReferenceEquals(scope?.Find("dynamic"), dynamic))
            throw new InvalidOperationException("Generated dynamic resource did not begin unresolved.");
        if (root.Children[4] is not DrawingButton bound || bound.Content is not null ||
            !ReferenceEquals(scope?.Find("bound"), bound))
            throw new InvalidOperationException("Generated typed binding did not begin unresolved.");
        if (root.Children[5] is not DrawingButton pathBound || (pathBound.Content as string) != "Missing")
            throw new InvalidOperationException("Generated path binding did not begin unresolved.");
        if (root.Children[6] is not DrawingButton converted || converted.Width != 5)
            throw new InvalidOperationException("Generated converter did not use fallback for an unresolved path.");
        if (root.Children[7] is not DrawingScrollViewer scrollHost ||
            scrollHost.Items is not DrawingVirtualizingItemsControl generatedItems)
            throw new InvalidOperationException("Generated object property did not attach virtualized items.");
        if (root.Children[8] is not DrawingButton elementTarget ||
            root.Children[9] is not DrawingButton elementSource || elementTarget.Width != 7 ||
            !ReferenceEquals(scope?.Find("elementSource"), elementSource))
            throw new InvalidOperationException("Generated object ElementName binding did not resolve a forward source.");
        elementSource.Content = "Longer";
        if (elementTarget.Width != 8)
            throw new InvalidOperationException("Generated object ElementName binding missed a source update.");
        root.Resources["converterOffset"] = 3d;
        if (elementTarget.Width != 9)
            throw new InvalidOperationException("Generated object ElementName converter parameter did not update.");
        root.Resources["converterOffset"] = 2d;
        elementSource.Content = null;
        if (elementTarget.Width != 0)
            throw new InvalidOperationException("Generated object ElementName TargetNullValue did not apply.");
        elementSource.Content = "Hello";
        var oldProfile = new SmokeBindingProfile { Caption = "Old profile" };
        var firstModel = new SmokeBindingSource { Caption = "Bound", Profile = oldProfile };
        root.DataContext = firstModel;
        if ((bound.Content as string) != "Bound" || (pathBound.Content as string) != "Old profile" || converted.Width != 13)
            throw new InvalidOperationException("Generated typed binding did not resolve DataContext.");
        var newProfile = new SmokeBindingProfile { Caption = "New profile" };
        firstModel.Profile = newProfile;
        oldProfile.Caption = "Stale profile";
        if ((pathBound.Content as string) != "New profile" || converted.Width != 13)
            throw new InvalidOperationException("Generated path binding retained an old intermediate source.");
        newProfile.Caption = "Updated profile";
        if ((pathBound.Content as string) != "Updated profile" || converted.Width != 17)
            throw new InvalidOperationException("Generated path binding missed a leaf notification.");
        root.Resources["converterOffset"] = 3d;
        if (converted.Width != 18)
            throw new InvalidOperationException("Generated dynamic ConverterParameter did not re-run conversion.");
        root.Resources["converterOffset"] = 2d;
        newProfile.Caption = null;
        if ((pathBound.Content as string) != "Empty" || converted.Width != 0)
            throw new InvalidOperationException("Generated TargetNullValue did not apply to a resolved null leaf.");
        root.Resources["nullWidth"] = 2d;
        if (converted.Width != 2)
            throw new InvalidOperationException("Generated dynamic TargetNullValue did not follow a resource change.");
        root.Resources["nullWidth"] = 0d;
        firstModel.Profile = null;
        if ((pathBound.Content as string) != "Missing" || converted.Width != 5)
            throw new InvalidOperationException("Generated FallbackValue did not apply to a missing intermediate.");
        root.Resources["fallbackWidth"] = 6d;
        if (converted.Width != 6)
            throw new InvalidOperationException("Generated dynamic FallbackValue did not follow a resource change.");
        root.Resources["fallbackWidth"] = 5d;
        firstModel.Caption = "Updated binding";
        if ((bound.Content as string) != "Updated binding")
            throw new InvalidOperationException("Generated typed binding did not track PropertyChanged.");
        var secondModel = new SmokeBindingSource { Caption = "Replacement", Profile = new SmokeBindingProfile { Caption = "Replacement profile" } };
        root.DataContext = secondModel;
        firstModel.Caption = "Stale binding";
        newProfile.Caption = "Stale profile again";
        if ((bound.Content as string) != "Replacement" || (pathBound.Content as string) != "Replacement profile" || converted.Width != 21)
            throw new InvalidOperationException("Generated typed binding did not follow DataContext replacement.");
        using var firstScope = new DrawingPanel();
        using var secondScope = new DrawingPanel();
        firstScope.Resources["liveCaption"] = "First";
        secondScope.Resources["liveCaption"] = "Second";
        firstScope.Children.Add(root);
        if ((dynamic.Content as string) != "First")
            throw new InvalidOperationException("Generated dynamic resource did not resolve an ancestor key.");
        firstScope.Resources["liveCaption"] = "Updated";
        if ((dynamic.Content as string) != "Updated")
            throw new InvalidOperationException("Generated dynamic resource did not follow resource changes.");
        DrawingTree.MoveVisual(root, secondScope.Children, 0);
        if ((dynamic.Content as string) != "Second")
            throw new InvalidOperationException("Generated dynamic resource did not follow reparenting.");
        firstScope.Resources["liveCaption"] = "Stale";
        if ((dynamic.Content as string) != "Second")
            throw new InvalidOperationException("Generated dynamic resource retained its old scope.");
        secondScope.Resources.Remove("liveCaption");
        if (dynamic.Content is not null)
            throw new InvalidOperationException("Generated dynamic resource did not withdraw on removal.");
        secondScope.Resources["liveCaption"] = "Restored";
        if ((dynamic.Content as string) != "Restored")
            throw new InvalidOperationException("Generated dynamic resource did not reappear.");
        if (scope is null || !ReferenceEquals(scope.Find("root"), root) ||
            !ReferenceEquals(scope.Find("first"), first) ||
            !ReferenceEquals(DrawingTree.FindName(nested, "first"), first) ||
            !ReferenceEquals(DrawingTree.FindName(nested, "nested"), nested))
            throw new InvalidOperationException("Generated XAML names were not registered in the tree scope.");
        root.Dispose();
        if (DrawingTree.GetNameScope(root) is not null || scope.Find("root") is not null ||
            scope.Find("first") is not null || scope.Find("nested") is not null || first.IsDisposed ||
            !resourceButton.IsDisposed || !decoration.IsDisposed || !generatedItems.IsDisposed ||
            root.Resources.ContainsKey("sharedAction") || root.Resources.ContainsKey("collectionAction") ||
            resourceHost.Content is not null)
            throw new InvalidOperationException("Generated XAML names survived root disposal or disposed borrowed content.");
        secondScope.Resources["liveCaption"] = "After disposal";
        if (dynamic.Content is not null)
            throw new InvalidOperationException("Generated dynamic resource retained the disposed root's scope.");
        secondModel.Caption = "After disposal";
        secondModel.Profile!.Caption = "After disposal";
        if (bound.Content is not null || (pathBound.Content as string) != "Missing" || !double.IsNaN(converted.Width))
            throw new InvalidOperationException($"Generated typed binding survived root disposal: bound={bound.Content}, path={pathBound.Content}, width={converted.Width}.");
        if (elementTarget.Width != 5 || scope.Find("elementSource") is not null)
            throw new InvalidOperationException("Generated object ElementName binding did not fall back after its generated name scope was removed.");
        elementSource.Content = "After disposal";
        if (elementTarget.Width != 5)
            throw new InvalidOperationException("Generated object ElementName binding retained a removed name-scope source.");
    }

    private static void VerifyGeneratedXamlSourceBindings()
    {
        using var root = GeneratedXamlSourceBindingSmoke.Create();
        if (root.Children.Count != 4 ||
            root.Children[0] is not DrawingButton target || target.Width != 12 ||
            root.Children[1] is not DrawingContentControl source ||
            source.Content is not DrawingButton initial ||
            root.Children[2] is not DrawingButton ancestor || ancestor.Width != 30 ||
            root.Children[3] is not DrawingButton self || self.Width != 4)
            throw new InvalidOperationException("Generated object source bindings did not initialize under NativeAOT.");
        initial.Width = 14;
        if (target.Width != 14)
            throw new InvalidOperationException("Generated ElementName path missed a leaf update.");
        using var replacement = new DrawingButton { Width = 22 };
        source.Content = replacement;
        if (target.Width != 22)
            throw new InvalidOperationException("Generated ElementName path missed an intermediate replacement.");
        initial.Width = 15;
        if (target.Width != 22)
            throw new InvalidOperationException("Generated ElementName path retained a stale leaf subscription.");
        source.Content = null;
        if (target.Width != 5)
            throw new InvalidOperationException("Generated ElementName path did not use its fallback.");
        root.Width = 31;
        self.Content = "Hello";
        if (ancestor.Width != 31 || self.Width != 7)
            throw new InvalidOperationException("Generated relative source bindings did not update.");
    }

    private static void VerifyGeneratedXamlTemplateSourceBindings()
    {
        using var owner = new DrawingContentControl { Width = 40 };
        owner.Template = GeneratedXamlTemplateSourceBindingSmoke.Create();
        if (owner.TemplateRoot is not DrawingPanel root ||
            owner.TemplateNameScope?.Find("pathTarget") is not DrawingButton target || target.Width != 12 ||
            owner.TemplateNameScope.Find("pathSource") is not DrawingContentControl source ||
            source.Content is not DrawingButton leaf ||
            owner.TemplateNameScope.Find("ancestorTarget") is not DrawingButton ancestor || ancestor.Width != 20 ||
            owner.TemplateNameScope.Find("selfTarget") is not DrawingButton self || self.Width != 4 ||
            owner.TemplateNameScope.Find("parentTarget") is not DrawingButton parent || parent.Width != 40 ||
            owner.TemplateNameScope.Find("firstPairHost") is not DrawingContentControl firstHost ||
            firstHost.Content is not DrawingPanel firstPair ||
            owner.TemplateNameScope.Find("secondPairHost") is not DrawingContentControl secondHost ||
            secondHost.Content is not DrawingPanel secondPair ||
            firstPair.Children[0] is not DrawingButton firstTarget || firstTarget.Width != 12 ||
            firstPair.Children[1] is not DrawingContentControl firstSource ||
            firstSource.Content is not DrawingButton firstLeaf ||
            firstPair.Children[2] is not DrawingButton firstAncestor || firstAncestor.Width != 7 ||
            firstPair.Children[3] is not DrawingButton firstParent || firstParent.Width != 40 ||
            secondPair.Children[0] is not DrawingButton secondTarget || secondTarget.Width != 12 ||
            !ReferenceEquals(DrawingTree.FindName(firstTarget, "pairSource"), firstSource) ||
            !ReferenceEquals(DrawingTree.FindName(secondTarget, "pairSource"), secondPair.Children[1]))
            throw new InvalidOperationException("Generated template source bindings did not initialize under NativeAOT.");
        leaf.Width = 14;
        firstLeaf.Width = 16;
        root.Width = 21;
        firstPair.Width = 8;
        owner.Width = 41;
        self.Content = "Hello";
        if (target.Width != 14 || firstTarget.Width != 16 || secondTarget.Width != 12 ||
            ancestor.Width != 21 || firstAncestor.Width != 8 || parent.Width != 41 ||
            firstParent.Width != 41 || self.Width != 7)
            throw new InvalidOperationException("Generated template source bindings did not remain instance-local or update.");
        target.Width = 99;
        if (target.Width != 99) throw new InvalidOperationException("Local value did not override a template source binding.");
        target.ClearValue(DrawingElement.WidthProperty);
        if (target.Width != 14) throw new InvalidOperationException("Template source binding did not recover after local clear.");
        owner.Template = null;
        if (!root.IsDisposed || !target.IsDisposed || !firstPair.IsDisposed || !secondPair.IsDisposed ||
            DrawingTree.GetNameScope(firstPair) is not null || DrawingTree.GetNameScope(secondPair) is not null)
            throw new InvalidOperationException("Generated template source bindings survived withdrawal.");
    }

    private static void VerifyGeneratedXamlLiteralMarkup()
    {
        using var root = GeneratedXamlLiteralMarkupSmoke.Create();
        if (root.Children.Count != 9 ||
            root.Children[0] is not DrawingButton escaped || (escaped.Content as string) != "{Binding Caption}" ||
            root.Children[1] is not DrawingButton nullPart || nullPart.Content is not null ||
            nullPart.GetValueSource(DrawingButton.ContentProperty) != ValueSource.Local ||
            root.Children[2] is not DrawingButton bound || bound.Content is not null ||
            root.Children[3] is not DrawingContentControl nullHost || nullHost.Content is not null ||
            root.Children[4] is not DrawingScrollViewer nullScroll || nullScroll.Items is not null ||
            root.Children[5] is not DrawingContentControl resourceHost ||
            resourceHost.Content is not DrawingButton stored || stored.Content is not null ||
            root.Children[6] is not DrawingButton staticPart || (staticPart.Content as string) != SmokeStaticValues.Caption ||
            staticPart.Width != SmokeStaticValues.Width || !staticPart.StyleClasses.Contains(SmokeStaticValues.Caption) ||
            root.Children[7] is not DrawingButton staticBound || staticBound.Width != SmokeStaticValues.Width ||
            root.Children[8] is not DrawingButton nullableParameter || nullableParameter.Content is not null ||
            !Equals(root.Resources["staticWidth"], SmokeStaticValues.Width))
            throw new InvalidOperationException("Generated literal markup did not initialize its scalar and object slots.");
        nullPart.SetStyleValue(DrawingButton.ContentProperty, "Style");
        if (nullPart.Content is not null)
            throw new InvalidOperationException("Explicit local x:Null did not mask style priority.");
        nullPart.ClearValue(DrawingButton.ContentProperty);
        if ((nullPart.Content as string) != "Style")
            throw new InvalidOperationException("Clearing local x:Null did not reveal style priority.");
        var model = new SmokeBindingSource();
        root.DataContext = model;
        if ((bound.Content as string) != "{x:Null}")
            throw new InvalidOperationException("Escaped Binding TargetNullValue was parsed as markup.");
        model.Caption = "AB";
        if ((bound.Content as string) != "[AB]" || (escaped.Content as string) != "{Binding Caption}" ||
            staticBound.Width != 4 || (nullableParameter.Content as string) != "Value:AB")
            throw new InvalidOperationException("Literal markup interfered with typed Binding updates.");
    }

    private static void VerifyGeneratedBindingModes()
    {
        using var root = GeneratedXamlBindingModesSmoke.Create();
        var first = new SmokeBindingSource { Caption = "Initial", Profile = new SmokeBindingProfile { Caption = "First" } };
        if (root.Children[5] is not DrawingButton sourceOnly)
            throw new InvalidOperationException("Generated source-only binding target is missing.");
        sourceOnly.Content = "Initial";
        root.DataContext = first;
        if (root.Children[0] is not DrawingButton twoWay || (twoWay.Content as string) != "First" ||
            root.Children[1] is not DrawingButton oneTime || (oneTime.Content as string) != "Initial" ||
            root.Children[2] is not DrawingButton source ||
            root.Children[3] is not DrawingButton treeTwoWay || (treeTwoWay.Content as string) != "Original" ||
            root.Children[4] is not DrawingButton convertedTwoWay || (convertedTwoWay.Content as string) != "PreFirst" ||
            root.Children[6] is not DrawingButton externalStatic || (externalStatic.Content as string) != "Wait" ||
            root.Children[7] is not DrawingButton externalDynamic || (externalDynamic.Content as string) != "Wait" ||
            root.Children[8] is not DrawingButton externalOneTime || (externalOneTime.Content as string) != "Wait")
            throw new InvalidOperationException("Generated binding modes did not initialize under NativeAOT.");
        var externalFirst = new SmokeBindingSource { Caption = "External first" };
        var externalSecond = new SmokeBindingSource { Caption = "External second" };
        root.Resources["vm"] = externalFirst;
        if ((externalStatic.Content as string) != "External first" || (externalDynamic.Content as string) != "External first" ||
            (externalOneTime.Content as string) != "External first")
            throw new InvalidOperationException("Generated resource Source did not resolve after attachment.");
        root.Resources["vm"] = externalSecond;
        externalDynamic.Content = "External edit";
        if ((externalStatic.Content as string) != "External first" || (externalDynamic.Content as string) != "External edit" ||
            (externalOneTime.Content as string) != "External first" || externalSecond.Caption != "External edit")
            throw new InvalidOperationException("Generated resource Source lost static/dynamic/OneTime identity semantics.");
        twoWay.Content = "Edited";
        treeTwoWay.Content = "Tree edited";
        if (first.Profile.Caption != "Edited" || (source.Content as string) != "Tree edited")
            throw new InvalidOperationException("Generated TwoWay accessors did not write the source.");
        convertedTwoWay.Content = "PreConverted";
        if (first.Profile.Caption != "Converted" || (twoWay.Content as string) != "Converted")
            throw new InvalidOperationException($"Generated reverse Converter did not write the model: model={first.Profile.Caption}, target={twoWay.Content}, converted={convertedTwoWay.Content}.");
        twoWay.Content = "Edited";
        sourceOnly.Content = "Source-only edit";
        if (first.Caption != "Source-only edit" || (oneTime.Content as string) != "Initial")
            throw new InvalidOperationException("Generated OneWayToSource or delayed OneTime binding failed.");
        var second = new SmokeBindingSource { Caption = "New", Profile = new SmokeBindingProfile { Caption = "Second" } };
        root.DataContext = second;
        twoWay.Content = "Second edited";
        first.Caption = "Later";
        if (second.Profile.Caption != "Second edited" || first.Profile.Caption != "Edited" ||
            (oneTime.Content as string) != "Initial")
            throw new InvalidOperationException("Generated binding modes retained a stale source or updated a snapshot.");
        second.Profile = null;
        twoWay.Content = "Disconnected";
        if (first.Profile.Caption != "Edited")
            throw new InvalidOperationException("A disconnected TwoWay path wrote to an old source.");
        second.Profile = new SmokeBindingProfile { Caption = "Reconnected" };
        twoWay.Content = "Reconnected edit";
        if (second.Profile.Caption != "Reconnected edit")
            throw new InvalidOperationException("A reconnected TwoWay path did not use the current leaf.");

        using var owner = new DrawingContentControl { DataContext = first };
        owner.Template = GeneratedXamlTemplateBindingModesSmoke.Create();
        if (owner.TemplateNameScope?.Find("twoWay") is not DrawingButton templateTwoWay ||
            owner.TemplateNameScope.Find("oneTime") is not DrawingButton templateOneTime ||
            owner.TemplateNameScope.Find("source") is not DrawingButton templateSource ||
            owner.TemplateNameScope.Find("treeTwoWay") is not DrawingButton templateTreeTwoWay ||
            owner.TemplateNameScope.Find("blueprintTwoWayHost") is not DrawingContentControl blueprintTwoWayHost ||
            blueprintTwoWayHost.Content is not DrawingButton blueprintTwoWay ||
            owner.TemplateNameScope.Find("blueprintOneTimeHost") is not DrawingContentControl blueprintOneTimeHost ||
            blueprintOneTimeHost.Content is not DrawingButton blueprintOneTime ||
            owner.TemplateNameScope.Find("blueprintSourceOnlyHost") is not DrawingContentControl blueprintSourceOnlyHost ||
            blueprintSourceOnlyHost.Content is not DrawingButton blueprintSourceOnly ||
            owner.TemplateNameScope.Find("convertedTwoWay") is not DrawingButton templateConverted ||
            owner.TemplateNameScope.Find("sourceOnly") is not DrawingButton templateSourceOnly ||
            owner.TemplateNameScope.Find("externalStatic") is not DrawingButton templateExternalStatic ||
            owner.TemplateNameScope.Find("externalDynamic") is not DrawingButton templateExternalDynamic ||
            owner.TemplateNameScope.Find("externalSnapshotHost") is not DrawingContentControl snapshotHost ||
            snapshotHost.Content is not DrawingButton templateExternalSnapshot ||
            (templateTwoWay.Content as string) != "Edited" || (templateOneTime.Content as string) != "Later")
            throw new InvalidOperationException("Generated template binding modes did not initialize under NativeAOT.");
        if ((templateExternalStatic.Content as string) != "Wait" || (templateExternalDynamic.Content as string) != "Wait" ||
            (templateExternalSnapshot.Content as string) != "Wait")
            throw new InvalidOperationException("Template external Source fallback was not applied.");
        var templateExternalFirst = new SmokeBindingSource { Caption = "Template first" };
        var templateExternalSecond = new SmokeBindingSource { Caption = "Template second" };
        owner.Resources["vm"] = templateExternalFirst;
        if ((templateExternalStatic.Content as string) != "Template first" || (templateExternalDynamic.Content as string) != "Template first" ||
            (templateExternalSnapshot.Content as string) != "Template first")
            throw new InvalidOperationException("Template external Source did not resolve after resource arrival.");
        owner.Resources["vm"] = templateExternalSecond;
        templateExternalDynamic.Content = "Template external edit";
        if ((templateExternalStatic.Content as string) != "Template first" ||
            (templateExternalSnapshot.Content as string) != "Template first" ||
            templateExternalSecond.Caption != "Template external edit")
            throw new InvalidOperationException("Template external Source did not preserve source identity semantics.");
        templateTwoWay.Content = "Template edited";
        templateTreeTwoWay.Content = "Template tree edited";
        blueprintTwoWay.Content = "Blueprint edited";
        if (first.Profile.Caption != "Blueprint edited" || (templateTwoWay.Content as string) != "Template edited" ||
            (templateSource.Content as string) != "Template tree edited" || (blueprintOneTime.Content as string) != "Later")
            throw new InvalidOperationException($"Generated template TwoWay accessors did not write the source: model={first.Profile.Caption}, part={templateTwoWay.Content}, tree={templateSource.Content}, snapshot={blueprintOneTime.Content}.");
        templateTwoWay.ClearValue(DrawingButton.ContentProperty);
        if ((templateTwoWay.Content as string) != "Blueprint edited")
            throw new InvalidOperationException("Template contribution did not recover after clearing the local edit.");
        first.Caption = "Changed";
        if ((templateOneTime.Content as string) != "Later" || (blueprintOneTime.Content as string) != "Later")
            throw new InvalidOperationException("Generated template OneTime binding did not freeze its snapshot.");
        templateConverted.Content = "PreReversed";
        templateSourceOnly.Content = "Visual source";
        blueprintSourceOnly.Content = "Blueprint source";
        if (first.Profile.Caption != "Reversed" || first.Caption != "Blueprint source" ||
            (templateOneTime.Content as string) != "Later" || (blueprintOneTime.Content as string) != "Later")
            throw new InvalidOperationException("Generated template reverse or source-only binding failed.");
        owner.Template = null;
        if (!templateTwoWay.IsDisposed || !templateOneTime.IsDisposed)
            throw new InvalidOperationException("Generated template binding modes did not dispose their parts.");
    }

    private static void VerifyGeneratedXamlTemplateLiteralMarkup()
    {
        using var owner = new DrawingContentControl();
        owner.Template = GeneratedXamlTemplateLiteralMarkupSmoke.Create();
        if (owner.TemplateRoot is not DrawingPanel root ||
            owner.TemplateNameScope?.Find("escaped") is not DrawingButton escaped || (escaped.Content as string) != "{Binding Caption}" ||
            owner.TemplateNameScope.Find("nullPart") is not DrawingButton nullPart || nullPart.Content is not null ||
            nullPart.GetValueSource(DrawingButton.ContentProperty) != ValueSource.Template ||
            owner.TemplateNameScope.Find("bound") is not DrawingButton bound || bound.Content is not null ||
            owner.TemplateNameScope.Find("nullHost") is not DrawingContentControl nullHost || nullHost.Content is not null ||
            owner.TemplateNameScope.Find("nullScroll") is not DrawingScrollViewer nullScroll || nullScroll.Items is not null ||
            owner.TemplateNameScope.Find("cloneHost") is not DrawingContentControl cloneHost ||
            cloneHost.Content is not DrawingButton clone || (clone.Content as string) != "{Binding Caption}" ||
            owner.TemplateNameScope.Find("boundCloneHost") is not DrawingContentControl boundCloneHost ||
            boundCloneHost.Content is not DrawingButton boundClone || boundClone.Content is not null ||
            owner.TemplateNameScope.Find("resourceHost") is not DrawingContentControl resourceHost ||
            resourceHost.Content is not DrawingButton stored || stored.Content is not null ||
            owner.TemplateNameScope.Find("staticPart") is not DrawingButton staticPart ||
            (staticPart.Content as string) != SmokeStaticValues.Caption || staticPart.Width != SmokeStaticValues.Width ||
            staticPart.GetValueSource(DrawingButton.ContentProperty) != ValueSource.Template ||
            owner.TemplateNameScope.Find("staticBound") is not DrawingButton staticBound ||
            staticBound.Width != SmokeStaticValues.Width ||
            owner.TemplateNameScope.Find("nullableParameter") is not DrawingButton nullableParameter ||
            nullableParameter.Content is not null ||
            owner.TemplateNameScope.Find("staticCloneHost") is not DrawingContentControl staticCloneHost ||
            staticCloneHost.Content is not DrawingButton staticClone ||
            (staticClone.Content as string) != SmokeStaticValues.Caption || staticClone.Width != SmokeStaticValues.Width ||
            !Equals(root.Resources["staticWidth"], SmokeStaticValues.Width))
            throw new InvalidOperationException("Generated template literal markup did not initialize independently.");
        nullPart.SetStyleValue(DrawingButton.ContentProperty, "Style");
        if (nullPart.Content is not null)
            throw new InvalidOperationException("Template x:Null did not mask style priority.");
        nullPart.Content = "Local";
        if ((nullPart.Content as string) != "Local")
            throw new InvalidOperationException("Local value did not override template x:Null.");
        nullPart.ClearValue(DrawingButton.ContentProperty);
        if (nullPart.Content is not null)
            throw new InvalidOperationException("Template x:Null did not recover after local clear.");
        var model = new SmokeBindingSource();
        owner.DataContext = model;
        if ((bound.Content as string) != "{x:Null}" || (boundClone.Content as string) != "{x:Null}")
            throw new InvalidOperationException("Template Binding x:Null options did not distinguish a resolved null.");
        model.Caption = "AB";
        if ((bound.Content as string) != "[AB]" || (boundClone.Content as string) != "[AB]" || (clone.Content as string) != "{Binding Caption}" ||
            staticBound.Width != 4 || (nullableParameter.Content as string) != "Value:AB")
            throw new InvalidOperationException("Template literal markup interfered with Binding updates.");
        owner.Template = null;
        if (!root.IsDisposed || !nullPart.IsDisposed || !clone.IsDisposed || !boundClone.IsDisposed ||
            !stored.IsDisposed || !nullScroll.IsDisposed || !staticClone.IsDisposed || !staticPart.IsDisposed)
            throw new InvalidOperationException("Template literal markup nodes survived template withdrawal.");
    }

    private static void VerifyGeneratedXamlTheme()
    {
        using var panel = new DrawingPanel();
        using var control = new DrawingContentControl();
        panel.Children.Add(control);
        panel.Resources[typeof(DrawingContentControl)] = GeneratedXamlThemeSmoke.Create();
        if (control.Width != 24 || control.TemplateRoot is null ||
            control.GetValueSource(DrawingElement.WidthProperty) != ValueSource.Theme)
            throw new InvalidOperationException("Generated implicit theme did not attach under NativeAOT.");
        control.StyleClasses.Add("active");
        if (control.Width != 32 ||
            control.GetValueSource(DrawingElement.WidthProperty) != ValueSource.ThemeTrigger)
            throw new InvalidOperationException("Generated theme class did not apply under NativeAOT.");
        control.Width = 40;
        if (control.Width != 40) throw new InvalidOperationException("Local value did not override the generated theme.");
        control.ClearValue(DrawingElement.WidthProperty);
        if (control.Width != 32) throw new InvalidOperationException("Generated theme did not recover after local clear.");
        panel.Resources.Remove(typeof(DrawingContentControl));
        if (!double.IsNaN(control.Width) || control.TemplateRoot is not null)
            throw new InvalidOperationException("Generated theme did not withdraw under NativeAOT.");
    }

    private static void VerifyGeneratedXamlResourceTheme()
    {
        using var panel = GeneratedXamlResourceThemeSmoke.Create();
        if (panel.Children.Count != 1 || panel.Children[0] is not DrawingContentControl control ||
            control.Width != 24 || control.TemplateRoot is null ||
            !panel.Resources.TryGetValue(typeof(DrawingContentControl), out var stored) ||
            stored is not DrawingControlTheme)
            throw new InvalidOperationException("Generated x:Type factory resource did not apply an implicit theme.");
        panel.Resources.Remove(typeof(DrawingContentControl));
        if (!double.IsNaN(control.Width) || control.TemplateRoot is not null)
            throw new InvalidOperationException("Generated factory resource withdrawal did not clear the theme.");
        panel.Resources[typeof(DrawingContentControl)] = stored;
        panel.Dispose();
        if (panel.Resources.ContainsKey(typeof(DrawingContentControl)))
            throw new InvalidOperationException("Generated shared resource entry survived owner disposal.");
    }

    private static void VerifyGeneratedXamlFactoryResourceTemplate()
    {
        using var control = new DrawingContentControl();
        control.Template = GeneratedXamlFactoryResourceTemplateSmoke.Create();
        if (control.TemplateRoot is not DrawingPanel root ||
            root.Resources["helper"] is not DrawingControlTheme)
            throw new InvalidOperationException("Generated template factory resource was not installed.");
        control.Template = null;
        if (root.Resources.ContainsKey("helper") || !root.IsDisposed)
            throw new InvalidOperationException("Generated template factory resource survived withdrawal.");
    }

    private static void VerifyGeneratedXamlTemplate()
    {
        using var first = new DrawingContentControl { Width = 25 };
        using var second = new DrawingContentControl { Width = 40 };
        using var borrowed = new DrawingButton { Content = "Borrowed" };
        var template = GeneratedXamlTemplateSmoke.Create();
        first.Content = borrowed;
        first.Template = template;
        second.Template = template;
        if (first.TemplateRoot is not DrawingPanel firstRoot ||
            second.TemplateRoot is not DrawingPanel secondRoot ||
            ReferenceEquals(firstRoot, secondRoot) ||
            !firstRoot.Resources.ContainsKey("caption") || !secondRoot.Resources.ContainsKey("caption") ||
            first.TemplateNameScope?.Find("part") is not DrawingButton firstPart || firstPart.Width != 25 ||
            (firstPart.Content as string) != "Template" || !firstPart.StyleClasses.Contains("template-generated") ||
            !InkEquals(firstPart.Background, Colors.DodgerBlue) || !InkEquals(firstPart.Foreground, Colors.White) ||
            firstPart.GetValue(SmokeAttachedProperties.TagProperty) != 7 ||
            second.TemplateNameScope?.Find("part") is not DrawingButton secondPart || secondPart.Width != 40 ||
            first.TemplateNameScope.Find("presenter") is not DrawingContentPresenter presenter ||
            !ReferenceEquals(presenter.PresentedContent, borrowed) ||
            first.TemplateNameScope.Find("resourceHost") is not DrawingContentControl resourceHost ||
            resourceHost.Content is not DrawingPanel resourcePanel ||
            resourcePanel.Children[0] is not DrawingButton resourceButton || (resourceButton.Content as string) != "Resource" ||
            first.TemplateNameScope.Find("inlineHost") is not DrawingContentControl inlineHost ||
            inlineHost.Children.Count != 1 || inlineHost.Children[0] is not DrawingButton templateDecoration ||
            (templateDecoration.Content as string) != "Template decoration" ||
            inlineHost.Content is not DrawingPanel inlinePanel ||
            inlinePanel.Children[0] is not DrawingContentControl nestedHost ||
            nestedHost.Content is not DrawingButton inlineButton || (inlineButton.Content as string) != "Inline" ||
            first.TemplateNameScope.Find("dynamicPart") is not DrawingButton dynamicPart || dynamicPart.Content is not null ||
            first.TemplateNameScope.Find("boundPart") is not DrawingButton boundPart || (boundPart.Content as string) != "Missing" || boundPart.Width != 5 ||
            first.TemplateNameScope.Find("scrollHost") is not DrawingScrollViewer templateScroll ||
            templateScroll.Items is not DrawingVirtualizingItemsControl templateItems ||
            first.TemplateNameScope.Find("freshHostOne") is not DrawingContentControl freshHostOne ||
            first.TemplateNameScope.Find("freshHostTwo") is not DrawingContentControl freshHostTwo ||
            freshHostOne.Children[0] is not DrawingButton freshActionOne ||
            freshHostTwo.Children[0] is not DrawingButton freshActionTwo ||
            (freshActionOne.Content as string) != "Template" || (freshActionTwo.Content as string) != "Template" ||
            freshActionOne.Width != 7 || freshActionTwo.Width != 7 ||
            !Equals(freshHostTwo.Resources["caption"], "Shadow") ||
            ReferenceEquals(freshActionOne, freshActionTwo) ||
            first.TemplateNameScope.Find("freshCompoundHostOne") is not DrawingContentControl freshCompoundHostOne ||
            first.TemplateNameScope.Find("freshCompoundHostTwo") is not DrawingContentControl freshCompoundHostTwo ||
            freshCompoundHostOne.Content is not DrawingContentControl freshCompoundOne ||
            freshCompoundHostTwo.Content is not DrawingContentControl freshCompoundTwo ||
            freshCompoundOne.Content is not DrawingButton freshCompoundActionOne ||
            freshCompoundTwo.Content is not DrawingButton freshCompoundActionTwo ||
            (freshCompoundActionOne.Content as string) != "Template" || (freshCompoundActionTwo.Content as string) != "Template" ||
            ReferenceEquals(freshCompoundOne, freshCompoundTwo) ||
            ReferenceEquals(freshCompoundActionOne, freshCompoundActionTwo) ||
            ReferenceEquals(freshCompoundActionOne, freshActionOne) ||
            first.TemplateNameScope.Find("freshScrollOne") is not DrawingScrollViewer freshScrollOne ||
            first.TemplateNameScope.Find("freshScrollTwo") is not DrawingScrollViewer freshScrollTwo ||
            freshScrollOne.Items is not DrawingVirtualizingItemsControl freshItemsOne ||
            freshScrollTwo.Items is not DrawingVirtualizingItemsControl freshItemsTwo ||
            ReferenceEquals(freshItemsOne, freshItemsTwo) ||
            firstRoot.Resources.ContainsKey("freshAction") || firstRoot.Resources.ContainsKey("freshItems") ||
            firstRoot.Resources.ContainsKey("freshCompound") ||
            second.TemplateNameScope?.Find("freshHostOne") is not DrawingContentControl secondFreshHost ||
            secondFreshHost.Children[0] is not DrawingButton secondFreshAction ||
            ReferenceEquals(secondFreshAction, freshActionOne) ||
            second.TemplateNameScope.Find("freshScrollOne") is not DrawingScrollViewer secondFreshScroll ||
            secondFreshScroll.Items is not DrawingVirtualizingItemsControl secondFreshItems ||
            ReferenceEquals(secondFreshItems, freshItemsOne) ||
            ReferenceEquals(resourcePanel, secondRoot.Resources["sharedAction"]))
            throw new InvalidOperationException("Generated template instances or content presentation failed under NativeAOT.");
        if (first.TemplateNameScope.Find("elementTarget") is not DrawingButton elementTarget ||
            first.TemplateNameScope.Find("elementSource") is not DrawingButton elementSource ||
            second.TemplateNameScope?.Find("elementTarget") is not DrawingButton secondElementTarget ||
            elementTarget.Width != 7 || secondElementTarget.Width != 7 ||
            elementTarget.GetValueSource(DrawingElement.WidthProperty) != ValueSource.Template)
            throw new InvalidOperationException("Generated template ElementName binding did not use an instance-local template contribution.");
        elementSource.Content = "Longer";
        if (elementTarget.Width != 8 || secondElementTarget.Width != 7)
            throw new InvalidOperationException("Generated template ElementName binding shared a source across instances.");
        firstRoot.Resources["converterOffset"] = 3d;
        if (elementTarget.Width != 9 || secondElementTarget.Width != 7)
            throw new InvalidOperationException("Generated template ElementName converter parameter did not update.");
        firstRoot.Resources["converterOffset"] = 2d;
        elementSource.Content = null;
        if (elementTarget.Width != 0)
            throw new InvalidOperationException("Generated template ElementName TargetNullValue did not apply.");
        elementTarget.Width = 42;
        if (elementTarget.Width != 42)
            throw new InvalidOperationException("Local value did not override template ElementName binding.");
        elementTarget.ClearValue(DrawingElement.WidthProperty);
        if (elementTarget.Width != 0)
            throw new InvalidOperationException("Template ElementName binding did not recover after local clear.");
        if (!firstPart.TryFindResource("sharedAction", out var firstLookup) ||
            !firstPart.TryFindResource("sharedAction", out var secondLookup) ||
            !ReferenceEquals(firstLookup, resourcePanel) || !ReferenceEquals(secondLookup, resourcePanel))
            throw new InvalidOperationException("A shared object resource changed identity across repeated runtime lookups.");
        var profile = new SmokeBindingProfile();
        var model = new SmokeBindingSource { Profile = profile };
        first.DataContext = model;
        if ((boundPart.Content as string) != "Empty" || boundPart.Width != 0)
            throw new InvalidOperationException("Template TargetNullValue did not resolve a null leaf.");
        firstRoot.Resources["nullWidth"] = 2d;
        if (boundPart.Width != 2)
            throw new InvalidOperationException("Generated template dynamic TargetNullValue did not update.");
        firstRoot.Resources["nullWidth"] = 0d;
        profile.Caption = "Bound";
        if ((boundPart.Content as string) != "Bound" || boundPart.Width != 7 ||
            second.TemplateNameScope?.Find("boundPart") is not DrawingButton secondBound ||
            (secondBound.Content as string) != "Missing" || secondBound.Width != 5)
            throw new InvalidOperationException("Template Binding did not stay instance-local.");
        firstRoot.Resources["converterOffset"] = 3d;
        if (boundPart.Width != 7)
            throw new InvalidOperationException("Generated static ConverterParameter changed after binding setup.");
        var replacement = new SmokeBindingProfile { Caption = "Replacement" };
        model.Profile = replacement;
        profile.Caption = "Stale";
        if ((boundPart.Content as string) != "Replacement" || boundPart.Width != 13)
            throw new InvalidOperationException("Template Binding retained an old intermediate source.");
        using var outer = new DrawingPanel();
        outer.Resources["liveCaption"] = "Live";
        outer.Children.Add(first);
        if ((dynamicPart.Content as string) != "Live")
            throw new InvalidOperationException("Generated template dynamic resource did not resolve an ancestor.");
        outer.Resources["liveCaption"] = "Changed";
        if ((dynamicPart.Content as string) != "Changed")
            throw new InvalidOperationException("Generated template dynamic resource did not follow changes.");
        outer.Resources.Remove("liveCaption");
        if (dynamicPart.Content is not null)
            throw new InvalidOperationException("Generated template dynamic resource did not withdraw.");
        outer.Resources["liveCaption"] = "Restored";
        dynamicPart.Content = "Local";
        if ((dynamicPart.Content as string) != "Local")
            throw new InvalidOperationException("Local value did not override template dynamic resource.");
        dynamicPart.ClearValue(DrawingButton.ContentProperty);
        if ((dynamicPart.Content as string) != "Restored")
            throw new InvalidOperationException("Template dynamic resource did not recover below local priority.");
        first.Width = 31;
        if (firstPart.Width != 31 || secondPart.Width != 40)
            throw new InvalidOperationException("Generated TemplateBinding did not track its own owner.");
        first.Template = null;
        replacement.Caption = "After replacement";
        outer.Resources["liveCaption"] = "After replacement";
        if (!firstRoot.IsDisposed || !firstPart.IsDisposed || borrowed.IsDisposed ||
            firstRoot.Resources.ContainsKey("caption") || firstRoot.Resources.ContainsKey("marker") ||
            firstRoot.Resources.ContainsKey("sharedAction") || firstRoot.Resources.ContainsKey("collectionAction") ||
            !resourcePanel.IsDisposed || !resourceButton.IsDisposed ||
            !templateItems.IsDisposed ||
            !freshActionOne.IsDisposed || !freshActionTwo.IsDisposed ||
            !freshCompoundOne.IsDisposed || !freshCompoundTwo.IsDisposed ||
            !freshCompoundActionOne.IsDisposed || !freshCompoundActionTwo.IsDisposed ||
            !freshItemsOne.IsDisposed || !freshItemsTwo.IsDisposed ||
            !inlinePanel.IsDisposed || !nestedHost.IsDisposed || !inlineButton.IsDisposed ||
            !templateDecoration.IsDisposed ||
            resourceHost.Content is not null || inlineHost.Content is not null ||
            dynamicPart.Content is not null ||
            boundPart.Content is not null || !double.IsNaN(boundPart.Width) ||
            !elementTarget.IsDisposed || !elementSource.IsDisposed || !double.IsNaN(elementTarget.Width) ||
            !secondRoot.Resources.ContainsKey("caption") ||
            secondFreshAction.IsDisposed || secondFreshItems.IsDisposed ||
            first.TemplateNameScope is not null || !ReferenceEquals(borrowed.LogicalParent, first))
            throw new InvalidOperationException("Generated template cleanup disposed borrowed content or leaked parts.");
        second.Template = null;
        if (!secondFreshAction.IsDisposed || !secondFreshItems.IsDisposed)
            throw new InvalidOperationException("Reusable resource clones survived the second template withdrawal.");
    }

    private static void VerifyGeneratedXamlObjectFailure()
    {
        using var borrowed = new DrawingButton();
        SmokeFailingPanel.BorrowedChild = borrowed;
        try { VerifyGeneratedXamlObjectFailureCore(borrowed); }
        finally { SmokeFailingPanel.BorrowedChild = null; }
    }

    private static void VerifyGeneratedXamlTemplateBorrowedObjects()
    {
        using var first = new DrawingContentControl();
        using var second = new DrawingContentControl();
        var items = new List<DrawingVirtualizingItemsControl>();
        var decorations = new List<DrawingButton>();
        var nestedDecorations = new List<DrawingButton>();
        var contents = new List<DrawingButton>();
        var nestedContents = new List<DrawingButton>();
        var template = GeneratedXamlTemplateBorrowedSmoke.Create(
            provide_externalDecoration: _ =>
            {
                var value = new DrawingButton();
                decorations.Add(value);
                return value;
            },
            provide_externalItems: _ =>
            {
                var value = new DrawingVirtualizingItemsControl();
                items.Add(value);
                return value;
            },
            provide_externalContent: _ =>
            {
                var value = new DrawingButton();
                contents.Add(value);
                return value;
            },
            provide_externalNestedContent: _ =>
            {
                var value = new DrawingButton();
                nestedContents.Add(value);
                return value;
            },
            provide_externalNestedDecoration: _ =>
            {
                var value = new DrawingButton();
                nestedDecorations.Add(value);
                return value;
            });
        first.Template = template;
        second.Template = template;
        if (items.Count != 2 || decorations.Count != 2 || nestedDecorations.Count != 2 ||
            contents.Count != 2 || nestedContents.Count != 2 ||
            first.TemplateRoot is not DrawingPanel firstRoot ||
            second.TemplateRoot is not DrawingPanel secondRoot ||
            firstRoot.Resources["sharedDecoration"] is not DrawingButton firstSharedDecoration ||
            secondRoot.Resources["sharedDecoration"] is not DrawingButton secondSharedDecoration ||
            first.TemplateNameScope?.Find("borrowedScroll") is not DrawingScrollViewer firstScroll ||
            second.TemplateNameScope?.Find("borrowedScroll") is not DrawingScrollViewer secondScroll ||
            !ReferenceEquals(firstScroll.Items, items[0]) || !ReferenceEquals(secondScroll.Items, items[1]) ||
            first.TemplateNameScope.Find("borrowedCollectionHost") is not DrawingContentControl firstHost ||
            second.TemplateNameScope.Find("borrowedCollectionHost") is not DrawingContentControl secondHost ||
            firstHost.Children.Count != 6 || secondHost.Children.Count != 6 ||
            firstHost.Children[0] is not DrawingButton firstBeforeDecoration || (firstBeforeDecoration.Content as string) != "Before" ||
            secondHost.Children[0] is not DrawingButton secondBeforeDecoration || (secondBeforeDecoration.Content as string) != "Before" ||
            !ReferenceEquals(firstHost.Children[1], firstSharedDecoration) ||
            !ReferenceEquals(secondHost.Children[1], secondSharedDecoration) ||
            firstHost.Children[2] is not SmokeTrackedPanel firstTrackedDecoration ||
            secondHost.Children[2] is not SmokeTrackedPanel secondTrackedDecoration ||
            firstHost.Children[3] is not DrawingContentControl firstMixedNestedHost ||
            secondHost.Children[3] is not DrawingContentControl secondMixedNestedHost ||
            firstMixedNestedHost.Children.Count != 2 || secondMixedNestedHost.Children.Count != 2 ||
            firstMixedNestedHost.Children[0] is not SmokeTrackedPanel firstMixedNestedTracked ||
            secondMixedNestedHost.Children[0] is not SmokeTrackedPanel secondMixedNestedTracked ||
            !ReferenceEquals(firstMixedNestedHost.Children[1], nestedDecorations[0]) ||
            !ReferenceEquals(secondMixedNestedHost.Children[1], nestedDecorations[1]) ||
            !ReferenceEquals(firstHost.Children[4], decorations[0]) ||
            !ReferenceEquals(secondHost.Children[4], decorations[1]) ||
            firstHost.Children[5] is not DrawingButton firstAfterDecoration || (firstAfterDecoration.Content as string) != "After" ||
            secondHost.Children[5] is not DrawingButton secondAfterDecoration || (secondAfterDecoration.Content as string) != "After" ||
            first.TemplateNameScope.Find("borrowedContentHost") is not DrawingContentControl firstContentHost ||
            second.TemplateNameScope.Find("borrowedContentHost") is not DrawingContentControl secondContentHost ||
            !ReferenceEquals(firstContentHost.Content, contents[0]) ||
            !ReferenceEquals(secondContentHost.Content, contents[1]) ||
            first.TemplateNameScope.Find("borrowedNestedContentHost") is not DrawingContentControl firstNestedHost ||
            second.TemplateNameScope.Find("borrowedNestedContentHost") is not DrawingContentControl secondNestedHost ||
            firstNestedHost.Content is not DrawingContentControl firstNestedOwned ||
            secondNestedHost.Content is not DrawingContentControl secondNestedOwned ||
            !ReferenceEquals(firstNestedOwned.Content, nestedContents[0]) ||
            !ReferenceEquals(secondNestedOwned.Content, nestedContents[1]))
            throw new InvalidOperationException("Generated template borrowed providers did not create isolated instance values.");
        first.Template = null;
        if (!firstSharedDecoration.IsDisposed || !firstBeforeDecoration.IsDisposed || !firstAfterDecoration.IsDisposed ||
            !firstTrackedDecoration.IsDisposed || !firstMixedNestedHost.IsDisposed || !firstMixedNestedTracked.IsDisposed ||
            secondSharedDecoration.IsDisposed || secondBeforeDecoration.IsDisposed || secondAfterDecoration.IsDisposed ||
            secondTrackedDecoration.IsDisposed || secondMixedNestedHost.IsDisposed || secondMixedNestedTracked.IsDisposed ||
            items[0].IsDisposed || items[0].VisualParent is not null ||
            decorations[0].IsDisposed || decorations[0].VisualParent is not null ||
            nestedDecorations[0].IsDisposed || nestedDecorations[0].VisualParent is not null ||
            contents[0].IsDisposed || contents[0].LogicalParent is not null ||
            nestedContents[0].IsDisposed || nestedContents[0].LogicalParent is not null ||
            !firstNestedOwned.IsDisposed ||
            items[1].IsDisposed || !IsHostedBy(items[1], secondScroll) ||
            decorations[1].IsDisposed || !ReferenceEquals(decorations[1].VisualParent, secondHost) ||
            nestedDecorations[1].IsDisposed || !ReferenceEquals(nestedDecorations[1].VisualParent, secondMixedNestedHost) ||
            contents[1].IsDisposed || !ReferenceEquals(contents[1].LogicalParent, secondContentHost) ||
            nestedContents[1].IsDisposed || !ReferenceEquals(nestedContents[1].LogicalParent, secondNestedOwned))
            throw new InvalidOperationException("Template replacement damaged borrowed values from either instance.");
        second.Template = null;
        if (!secondSharedDecoration.IsDisposed || !secondBeforeDecoration.IsDisposed || !secondAfterDecoration.IsDisposed ||
            !secondTrackedDecoration.IsDisposed || !secondMixedNestedHost.IsDisposed || !secondMixedNestedTracked.IsDisposed ||
            items[1].IsDisposed || items[1].VisualParent is not null ||
            decorations[1].IsDisposed || decorations[1].VisualParent is not null ||
            nestedDecorations[1].IsDisposed || nestedDecorations[1].VisualParent is not null ||
            contents[1].IsDisposed || contents[1].LogicalParent is not null ||
            nestedContents[1].IsDisposed || nestedContents[1].LogicalParent is not null ||
            !secondNestedOwned.IsDisposed)
            throw new InvalidOperationException("Template cleanup owned caller-provided values.");
        using var existingScroll = new DrawingScrollViewer();
        using var alreadyAttached = new DrawingVirtualizingItemsControl();
        existingScroll.Items = alreadyAttached;
        using var candidateDecoration = new DrawingButton();
        using var candidateNestedDecoration = new DrawingButton();
        using var candidateContent = new DrawingButton();
        using var candidateNestedContent = new DrawingButton();
        using var failingOwner = new DrawingContentControl();
        SmokeTrackedPanel.Created.Clear();
        var failingTemplate = GeneratedXamlTemplateBorrowedSmoke.Create(
            provide_externalDecoration: _ => candidateDecoration,
            provide_externalItems: _ => alreadyAttached,
            provide_externalContent: _ => candidateContent,
            provide_externalNestedContent: _ => candidateNestedContent,
            provide_externalNestedDecoration: _ => candidateNestedDecoration);
        try
        {
            failingOwner.Template = failingTemplate;
            throw new InvalidOperationException("Template accepted an already attached borrowed item.");
        }
        catch (InvalidOperationException error) when (error.Message != "Template accepted an already attached borrowed item.") { }
        if (failingOwner.TemplateRoot is not null || candidateDecoration.IsDisposed ||
            candidateDecoration.VisualParent is not null || alreadyAttached.IsDisposed ||
            !IsHostedBy(alreadyAttached, existingScroll) ||
            candidateContent.IsDisposed || candidateContent.LogicalParent is not null ||
            candidateNestedContent.IsDisposed || candidateNestedContent.LogicalParent is not null ||
            candidateNestedDecoration.IsDisposed || candidateNestedDecoration.VisualParent is not null ||
            SmokeTrackedPanel.Created.Count != 2 || SmokeTrackedPanel.Created.Any(element => !element.IsDisposed))
            throw new InvalidOperationException("Template initialization rollback damaged borrowed objects.");
        foreach (var value in items) value.Dispose();
        foreach (var value in decorations) value.Dispose();
        foreach (var value in nestedDecorations) value.Dispose();
        foreach (var value in contents) value.Dispose();
        foreach (var value in nestedContents) value.Dispose();
    }

    private static void VerifyGeneratedXamlTemplateBlueprintFailure()
    {
        using var owner = new DrawingContentControl();
        using var borrowed = new DrawingButton();
        owner.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var previousRoot = owner.TemplateRoot;
        SmokeFailingPanel.BorrowedChild = borrowed;
        try
        {
            for (var cleanupThrows = 0; cleanupThrows < 2; cleanupThrows++)
            {
                SmokeFailingPanel.LastCreated = null;
                SmokeTrackedPanel.Created.Clear();
                SmokeTrackedPanel.ThrowOnDispose = cleanupThrows != 0;
                try
                {
                    owner.Template = GeneratedXamlTemplateBlueprintFailureSmoke.Create();
                    throw new InvalidOperationException("The recursive blueprint template should have failed.");
                }
                catch (InvalidOperationException error) when (cleanupThrows == 0 &&
                    error.Message == "Object property assignment failed.") { }
                catch (AggregateException error) when (cleanupThrows != 0 &&
                    error.Flatten().InnerExceptions.Any(inner => inner.Message == "Object property assignment failed.") &&
                    error.Flatten().InnerExceptions.Any(inner => inner.Message == "Generated element cleanup failed.")) { }
                if (!ReferenceEquals(owner.TemplateRoot, previousRoot) || previousRoot is not { IsDisposed: false } ||
                    SmokeFailingPanel.LastCreated is not { IsDisposed: true } ||
                    SmokeTrackedPanel.Created.Count != 1 ||
                    SmokeTrackedPanel.Created.Any(element => !element.IsDisposed) ||
                    borrowed.IsDisposed || borrowed.VisualParent is not null)
                    throw new InvalidOperationException("Recursive blueprint initialization rollback leaked or disposed a borrowed object.");
            }
        }
        finally
        {
            SmokeTrackedPanel.ThrowOnDispose = false;
            SmokeFailingPanel.BorrowedChild = null;
        }
    }

    // Templated ScrollViewer (standard structure): the viewer is the logical parent, the viewport presenter the visual parent.
    private static bool IsHostedBy(DrawingElement element, DrawingScrollViewer viewer) =>
        ReferenceEquals(element.LogicalParent, viewer) &&
        element.VisualParent is DrawingScrollContentPresenter presenter && ReferenceEquals(presenter.ScrollOwner, viewer);

    private static void VerifyGeneratedXamlBorrowedObjects()
    {
        try
        {
            _ = GeneratedXamlBorrowedItemsSmoke.Create(null!);
            throw new InvalidOperationException("Borrowed object factory accepted null.");
        }
        catch (ArgumentNullException) { }
        using var externalItems = new DrawingVirtualizingItemsControl();
        var scroll = GeneratedXamlBorrowedItemsSmoke.Create(externalItems);
        if (!ReferenceEquals(scroll.Items, externalItems))
            throw new InvalidOperationException("Borrowed object property was not attached.");
        scroll.Dispose();
        if (externalItems.IsDisposed || externalItems.VisualParent is not null)
            throw new InvalidOperationException("Generated object property took ownership of a borrowed value.");

        using var externalDecoration = new DrawingButton();
        using var externalNestedDecoration = new DrawingButton();
        SmokeTrackedPanel.Created.Clear();
        var host = GeneratedXamlBorrowedCollectionSmoke.Create(
            borrowed_externalDecoration: externalDecoration,
            borrowed_externalNestedDecoration: externalNestedDecoration);
        if (host.Children.Count != 1 || host.Children[0] is not DrawingContentControl generated ||
            generated.Resources["sharedDecoration"] is not DrawingButton sharedDecoration ||
            generated.Children.Count != 6 ||
            generated.Children[0] is not DrawingButton beforeDecoration || (beforeDecoration.Content as string) != "Before" ||
            !ReferenceEquals(generated.Children[1], sharedDecoration) ||
            generated.Children[2] is not SmokeTrackedPanel trackedDecoration ||
            generated.Children[3] is not DrawingContentControl nestedMixedHost ||
            nestedMixedHost.Children.Count != 2 ||
            nestedMixedHost.Children[0] is not SmokeTrackedPanel nestedTrackedDecoration ||
            !ReferenceEquals(nestedMixedHost.Children[1], externalNestedDecoration) ||
            !ReferenceEquals(generated.Children[4], externalDecoration) ||
            generated.Children[5] is not DrawingButton afterDecoration || (afterDecoration.Content as string) != "After")
            throw new InvalidOperationException("Borrowed object collection item was not attached.");
        host.Dispose();
        if (!generated.IsDisposed || !sharedDecoration.IsDisposed ||
            !beforeDecoration.IsDisposed || !afterDecoration.IsDisposed || !trackedDecoration.IsDisposed ||
            !nestedMixedHost.IsDisposed || !nestedTrackedDecoration.IsDisposed ||
            externalDecoration.IsDisposed || externalDecoration.VisualParent is not null ||
            externalNestedDecoration.IsDisposed || externalNestedDecoration.VisualParent is not null)
            throw new InvalidOperationException("Generated collection cleanup took ownership of a borrowed descendant.");
        using var other = new DrawingPanel();
        other.Children.Add(externalDecoration);
        SmokeTrackedPanel.Created.Clear();
        try
        {
            _ = GeneratedXamlBorrowedCollectionSmoke.Create(
                borrowed_externalDecoration: externalDecoration,
                borrowed_externalNestedDecoration: externalNestedDecoration);
            throw new InvalidOperationException("Borrowed object factory accepted an already attached item.");
        }
        catch (InvalidOperationException error) when (error.Message != "Borrowed object factory accepted an already attached item.") { }
        if (externalDecoration.IsDisposed || !ReferenceEquals(externalDecoration.VisualParent, other) ||
            externalNestedDecoration.IsDisposed || externalNestedDecoration.VisualParent is not null ||
            SmokeTrackedPanel.Created.Count != 2 || SmokeTrackedPanel.Created.Any(element => !element.IsDisposed))
            throw new InvalidOperationException("Borrowed item changed owner after failed factory construction.");
        using var attachedItems = new DrawingVirtualizingItemsControl();
        using var existingScroll = new DrawingScrollViewer { Items = attachedItems };
        using var firstBorrowed = new DrawingButton();
        try
        {
            _ = GeneratedXamlBorrowedFailureSmoke.Create(firstBorrowed, attachedItems);
            throw new InvalidOperationException("Borrowed mixed-ownership factory should have failed.");
        }
        catch (InvalidOperationException error) when (error.Message != "Borrowed mixed-ownership factory should have failed.") { }
        if (firstBorrowed.IsDisposed || firstBorrowed.VisualParent is not null ||
            attachedItems.IsDisposed || !IsHostedBy(attachedItems, existingScroll))
            throw new InvalidOperationException("Factory rollback damaged attached or detached borrowed objects.");
    }

    private static void VerifyGeneratedXamlObjectFailureCore(DrawingButton borrowed)
    {
        SmokeTrackedPanel.Created.Clear();
        SmokeFailingPanel.LastCreated = null;
        try
        {
            _ = GeneratedXamlObjectFailureSmoke.Create();
            throw new InvalidOperationException("The generated factory should have failed.");
        }
        catch (InvalidOperationException error) when (error.Message == "Object property assignment failed.") { }
        if (SmokeFailingPanel.LastCreated is not { IsDisposed: true } ||
            SmokeFailingPanel.LastCreated.Resources.ContainsKey(typeof(DrawingContentControl)) ||
            SmokeTrackedPanel.Created.Count != 2 ||
            SmokeTrackedPanel.Created.Any(element => !element.IsDisposed) ||
            borrowed.IsDisposed || borrowed.VisualParent is not null)
            throw new InvalidOperationException("Generated factory failure leaked a created element.");

        SmokeTrackedPanel.Created.Clear();
        SmokeFailingPanel.LastCreated = null;
        SmokeTrackedPanel.ThrowOnDispose = true;
        try
        {
            try
            {
                _ = GeneratedXamlObjectFailureSmoke.Create();
                throw new InvalidOperationException("The generated factory should have failed.");
            }
            catch (AggregateException error)
            {
                if (error.InnerExceptions.Count != 3 ||
                    error.InnerExceptions[0].Message != "Object property assignment failed." ||
                    error.InnerExceptions.Skip(1).Any(inner => inner.Message != "Generated element cleanup failed."))
                    throw new InvalidOperationException("Generated factory lost the original or cleanup exceptions.", error);
            }
            if (SmokeFailingPanel.LastCreated is not { IsDisposed: true } ||
                SmokeFailingPanel.LastCreated.Resources.ContainsKey(typeof(DrawingContentControl)) ||
                SmokeTrackedPanel.Created.Count != 2 ||
                SmokeTrackedPanel.Created.Any(element => !element.IsDisposed) ||
                borrowed.IsDisposed || borrowed.VisualParent is not null)
                throw new InvalidOperationException("Generated factory stopped cleanup after a disposal exception.");
        }
        finally { SmokeTrackedPanel.ThrowOnDispose = false; }
    }

    private static void VerifyStyleHost()
    {
        using var scene = new DrawingScene();
        using var panel = new DrawingPanel();
        scene.Children.Add(panel);
        var outerRule = new DrawingStyleRule(DrawingStyleSelector.ForId("save"),
            new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "outer") });
        var innerRule = new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
            new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "inner") });
        using var innerHost = new DrawingStyleSheet(new[] { innerRule }).AttachScope(panel);
        using var host = new DrawingStyleSheet(new[] { outerRule }).AttachScope(scene);
        using var button = new DrawingButton { StyleId = "save" };
        panel.Children.Add(button);
        if ((button.Content as string) != "inner")
            throw new InvalidOperationException("A closer scope did not win under NativeAOT.");
        innerHost.Dispose();
        if ((button.Content as string) != "outer")
            throw new InvalidOperationException("Removing a style scope did not reveal the next rule under NativeAOT.");
        panel.Children.Remove(button);
        if (button.Content != null)
            throw new InvalidOperationException("A removed child kept its scoped style under NativeAOT.");
    }

    private static void VerifyControlTemplate()
    {
        using var control = new DrawingTemplatedControl();
        control.Width = 25;
        control.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
        {
            var button = (DrawingButton)context.Root;
            context.RegisterName("part", button);
            context.Set(button, DrawingButton.ContentProperty, "template");
            context.Bind(button, DrawingElement.WidthProperty, DrawingElement.WidthProperty);
        });
        var root = control.TemplateRoot;
        if (root is null || !ReferenceEquals(root.TemplatedParent, control) || root.LogicalParent is not null)
            throw new InvalidOperationException("Template visual ownership failed under NativeAOT.");
        if (root is not DrawingButton button || (button.Content as string) != "template" || button.Width != 25)
            throw new InvalidOperationException("Template contributions failed under NativeAOT.");
        var scope = control.TemplateNameScope;
        if (scope is null || !ReferenceEquals(scope.Find("part"), button) ||
            !ReferenceEquals(DrawingTree.FindName(button, "part"), button))
            throw new InvalidOperationException("Template NameScope failed under NativeAOT.");
        control.Width = 32;
        if (button.Width != 32)
            throw new InvalidOperationException("TemplateBinding did not update under NativeAOT.");
        control.Template = null;
        if (!root.IsDisposed || control.Children.Count != 0 || button.Content is not null || !double.IsNaN(button.Width))
            throw new InvalidOperationException("Template replacement cleanup failed under NativeAOT.");
        if (scope.Find("part") is not null || control.TemplateNameScope is not null)
            throw new InvalidOperationException("Template NameScope leaked after replacement under NativeAOT.");
    }

    private static void VerifyGeneratedXamlTemplateBlueprintBorrowedObjects()
    {
        using var control = new DrawingContentControl();
        var borrowed = new List<DrawingButton>();
        control.Template = GeneratedXamlTemplateBlueprintBorrowedSmoke.Create(
            provide_blueprintDecoration: _ =>
            {
                var value = new DrawingButton();
                borrowed.Add(value);
                return value;
            });
        if (borrowed.Count != 2 || ReferenceEquals(borrowed[0], borrowed[1]) ||
            control.TemplateRoot is not DrawingPanel root || root.Children.Count != 2 ||
            root.Children[0] is not DrawingContentControl firstHost ||
            root.Children[1] is not DrawingContentControl secondHost ||
            firstHost.Content is not DrawingContentControl firstWrapper ||
            secondHost.Content is not DrawingContentControl secondWrapper ||
            firstWrapper.Children.Count != 1 || secondWrapper.Children.Count != 1 ||
            !ReferenceEquals(firstWrapper.Children[0], borrowed[0]) ||
            !ReferenceEquals(secondWrapper.Children[0], borrowed[1]))
            throw new InvalidOperationException("Reusable blueprint did not request a fresh borrowed object per clone.");
        control.Template = null;
        if (!firstWrapper.IsDisposed || !secondWrapper.IsDisposed ||
            borrowed.Any(item => item.IsDisposed || item.VisualParent is not null))
            throw new InvalidOperationException("Blueprint withdrawal damaged borrowed objects.");
        foreach (var item in borrowed) item.Dispose();

        using var reused = new DrawingButton();
        using var failing = new DrawingContentControl();
        var calls = 0;
        var template = GeneratedXamlTemplateBlueprintBorrowedSmoke.Create(
            provide_blueprintDecoration: _ => { calls++; return reused; });
        try
        {
            failing.Template = template;
            throw new InvalidOperationException("Blueprint accepted a borrowed object reused across clones.");
        }
        catch (InvalidOperationException error) when (error.Message != "Blueprint accepted a borrowed object reused across clones.") { }
        if (calls != 2 || failing.TemplateRoot is not null || reused.IsDisposed || reused.VisualParent is not null)
            throw new InvalidOperationException("Failed blueprint clone did not detach the first borrowed object.");
    }

    private static void VerifyGeneratedXamlTemplateBlueprintDynamicResources()
    {
        using var control = new DrawingContentControl();
        control.Template = GeneratedXamlTemplateBlueprintDynamicSmoke.Create();
        if (control.TemplateRoot is not DrawingPanel root ||
            control.TemplateNameScope?.Find("firstHost") is not DrawingContentControl firstHost ||
            control.TemplateNameScope.Find("secondHost") is not DrawingContentControl secondHost ||
            firstHost.Content is not DrawingButton first || secondHost.Content is not DrawingButton second ||
            (first.Content as string) != "Inner" || (second.Content as string) != "Root" || first.Width != 7 || second.Width != 7 ||
            first.GetValueSource(DrawingButton.ContentProperty) != ValueSource.Binding)
            throw new InvalidOperationException("Blueprint dynamic resources did not resolve after attachment.");
        root.Resources["caption"] = "Changed";
        root.Resources["size"] = 12d;
        if ((first.Content as string) != "Inner" || (second.Content as string) != "Changed" || first.Width != 12 || second.Width != 12)
            throw new InvalidOperationException("Blueprint dynamic resources did not track their runtime scopes.");
        firstHost.Resources.Remove("caption");
        if ((first.Content as string) != "Changed")
            throw new InvalidOperationException("Blueprint dynamic resource did not reveal its parent scope.");
        second.SetStyleValue(DrawingButton.ContentProperty, "Style");
        root.Resources.Remove("caption");
        if (first.Content is not null || (second.Content as string) != "Style")
            throw new InvalidOperationException("Missing blueprint dynamic resource did not reveal the lower priority value.");
        root.Resources["caption"] = "Restored";
        if ((first.Content as string) != "Restored" || (second.Content as string) != "Restored")
            throw new InvalidOperationException("Blueprint dynamic resource did not regain precedence when restored.");
        control.Template = null;
        var afterDispose = first.Content;
        root.Resources["caption"] = "Stale";
        if (!first.IsDisposed || !second.IsDisposed || first.Content != afterDispose)
            throw new InvalidOperationException("Blueprint dynamic resource survived template withdrawal.");
    }

    private static void VerifyGeneratedXamlTemplateBlueprintBindings()
    {
        using var control = new DrawingContentControl();
        control.Template = GeneratedXamlTemplateBlueprintBindingSmoke.Create();
        if (control.TemplateNameScope?.Find("firstBoundHost") is not DrawingContentControl firstHost ||
            control.TemplateNameScope.Find("secondBoundHost") is not DrawingContentControl secondHost ||
            firstHost.Content is not DrawingButton first || secondHost.Content is not DrawingButton second ||
            ReferenceEquals(first, second) || (first.Content as string) != "Missing" || (second.Content as string) != "Missing")
            throw new InvalidOperationException("Blueprint binding clones were not created independently.");
        var firstCloneScope = DrawingTree.GetNameScope(first);
        var secondCloneScope = DrawingTree.GetNameScope(second);
        if (firstCloneScope is null || secondCloneScope is null ||
            ReferenceEquals(firstCloneScope, secondCloneScope) ||
            !ReferenceEquals(DrawingTree.FindName(first, "boundClone"), first) ||
            !ReferenceEquals(DrawingTree.FindName(second, "boundClone"), second) ||
            control.TemplateNameScope.Find("boundClone") is not null)
            throw new InvalidOperationException("Blueprint clones did not receive isolated name scopes.");
        if (control.TemplateNameScope.Find("firstNamedHost") is not DrawingContentControl firstNamedHost ||
            control.TemplateNameScope.Find("secondNamedHost") is not DrawingContentControl secondNamedHost ||
            firstNamedHost.Content is not DrawingContentControl firstGroup ||
            secondNamedHost.Content is not DrawingContentControl secondGroup ||
            firstGroup.Content is not DrawingPanel firstLeaf ||
            secondGroup.Content is not DrawingPanel secondLeaf ||
            firstLeaf.Children[0] is not DrawingButton firstLeafPart ||
            secondLeaf.Children[0] is not DrawingButton secondLeafPart ||
            ReferenceEquals(firstGroup, secondGroup) || ReferenceEquals(firstLeaf, secondLeaf) ||
            ReferenceEquals(firstLeafPart, secondLeafPart) ||
            ReferenceEquals(DrawingTree.GetNameScope(firstGroup), DrawingTree.GetNameScope(secondGroup)) ||
            ReferenceEquals(DrawingTree.GetNameScope(firstLeaf), DrawingTree.GetNameScope(secondLeaf)) ||
            !ReferenceEquals(DrawingTree.FindName(firstGroup, "group"), firstGroup) ||
            !ReferenceEquals(DrawingTree.FindName(secondGroup, "group"), secondGroup) ||
            !ReferenceEquals(DrawingTree.FindName(firstLeaf, "leaf"), firstLeaf) ||
            !ReferenceEquals(DrawingTree.FindName(secondLeaf, "leaf"), secondLeaf) ||
            !ReferenceEquals(DrawingTree.FindName(firstLeafPart, "leafPart"), firstLeafPart) ||
            !ReferenceEquals(DrawingTree.FindName(secondLeafPart, "leafPart"), secondLeafPart) ||
            DrawingTree.FindName(firstLeaf, "group") is not null ||
            control.TemplateNameScope.Find("group") is not null)
            throw new InvalidOperationException("Nested blueprint clones did not preserve independent name-scope boundaries.");
        if (control.TemplateNameScope.Find("firstElementPairHost") is not DrawingContentControl firstPairHost ||
            control.TemplateNameScope.Find("secondElementPairHost") is not DrawingContentControl secondPairHost ||
            firstPairHost.Content is not DrawingPanel firstPair ||
            secondPairHost.Content is not DrawingPanel secondPair ||
            firstPair.Children[0] is not DrawingButton firstTarget ||
            firstPair.Children[1] is not DrawingButton firstSource ||
            secondPair.Children[0] is not DrawingButton secondTarget ||
            secondPair.Children[1] is not DrawingButton secondSource ||
            firstTarget.Width != 7 || secondTarget.Width != 7 ||
            firstTarget.GetValueSource(DrawingElement.WidthProperty) != ValueSource.Binding ||
            !ReferenceEquals(DrawingTree.FindName(firstTarget, "source"), firstSource) ||
            !ReferenceEquals(DrawingTree.FindName(secondTarget, "source"), secondSource))
            throw new InvalidOperationException("Blueprint ElementName bindings did not resolve their own clone-local sources.");
        firstSource.Content = "Longer";
        if (firstTarget.Width != 8 || secondTarget.Width != 7)
            throw new InvalidOperationException("Blueprint ElementName bindings shared a source across clones.");
        firstPairHost.Resources["offset"] = 3d;
        if (firstTarget.Width != 9 || secondTarget.Width != 7)
            throw new InvalidOperationException("Blueprint ElementName dynamic converter parameter did not use each clone's site.");
        firstSource.Content = null;
        if (firstTarget.Width != 3 || secondTarget.Width != 7)
            throw new InvalidOperationException("Blueprint ElementName dynamic TargetNullValue did not apply.");
        firstPairHost.Resources.Remove("offset");
        if (firstTarget.Width != 2 || secondTarget.Width != 7)
            throw new InvalidOperationException("Blueprint ElementName dynamic option did not recover its ancestor scope.");
        firstSource.Content = "AB";
        if (firstTarget.Width != 4)
            throw new InvalidOperationException("Blueprint ElementName converter did not recover after null source value.");
        var firstPairScope = DrawingTree.GetNameScope(firstPair)!;
        if (!firstPairScope.Unregister("source", firstSource) || firstTarget.Width != 2 || secondTarget.Width != 7)
            throw new InvalidOperationException("Blueprint ElementName fallback did not apply after clone-local source withdrawal.");
        firstPairScope.Register("source", firstSource);
        if (firstTarget.Width != 4)
            throw new InvalidOperationException("Blueprint ElementName source did not recover after name registration.");
        if (control.TemplateNameScope.Find("staticConvertedHost") is not DrawingContentControl staticHost ||
            control.TemplateNameScope.Find("literalConvertedHost") is not DrawingContentControl literalHost ||
            control.TemplateNameScope.Find("dynamicConvertedHost") is not DrawingContentControl dynamicHost ||
            staticHost.Content is not DrawingButton staticButton ||
            literalHost.Content is not DrawingButton literalButton ||
            dynamicHost.Content is not DrawingButton dynamicButton)
            throw new InvalidOperationException("Blueprint converter clones were not created.");
        var converterProfile = new SmokeBindingProfile { Caption = "ABC" };
        var converterSource = new SmokeBindingSource { Profile = converterProfile };
        staticHost.DataContext = converterSource;
        literalHost.DataContext = converterSource;
        dynamicHost.DataContext = converterSource;
        if (staticButton.Width != 5 || literalButton.Width != 7 || dynamicButton.Width != 10 ||
            (staticButton.Content as string) != "Missing" || (dynamicButton.Content as string) != "Dynamic initial" ||
            converterProfile.PropertyChangedSubscriberCount != 3)
            throw new InvalidOperationException("Blueprint converter parameters did not use their typed declaration, literal, and use-site values.");
        dynamicHost.Resources["offset"] = 8d;
        dynamicHost.Resources["empty"] = "Dynamic updated";
        if (staticButton.Width != 5 || literalButton.Width != 7 || dynamicButton.Width != 11 ||
            (dynamicButton.Content as string) != "Dynamic updated" || (staticButton.Content as string) != "Missing")
            throw new InvalidOperationException("Blueprint dynamic converter parameter did not update at the use site.");
        converterProfile.Caption = "AB";
        if (staticButton.Width != 4 || literalButton.Width != 6 || dynamicButton.Width != 10)
            throw new InvalidOperationException("Blueprint converter clones did not track their source independently.");
        var firstProfile = new SmokeBindingProfile { Caption = "First" };
        var secondProfile = new SmokeBindingProfile { Caption = "Second" };
        firstHost.DataContext = new SmokeBindingSource { Profile = firstProfile };
        secondHost.DataContext = new SmokeBindingSource { Profile = secondProfile };
        if ((first.Content as string) != "First" || (second.Content as string) != "Second" ||
            first.GetValueSource(DrawingButton.ContentProperty) != ValueSource.Binding ||
            firstProfile.PropertyChangedSubscriberCount != 1 || secondProfile.PropertyChangedSubscriberCount != 1)
            throw new InvalidOperationException("Blueprint bindings did not inherit the clone's DataContext.");
        firstProfile.Caption = "Updated";
        if ((first.Content as string) != "Updated" || (second.Content as string) != "Second")
            throw new InvalidOperationException("Blueprint binding clones shared a source subscription.");
        firstProfile.Caption = null;
        secondProfile.Caption = null;
        if ((first.Content as string) != "First empty" || (second.Content as string) != "Root empty")
            throw new InvalidOperationException("Blueprint binding dynamic TargetNullValue used the wrong runtime scope.");
        firstHost.Resources["empty"] = "Updated empty";
        if ((first.Content as string) != "Updated empty" || (second.Content as string) != "Root empty")
            throw new InvalidOperationException("Blueprint binding dynamic TargetNullValue did not update.");
        var replacement = new SmokeBindingProfile { Caption = "Replacement" };
        firstHost.DataContext = new SmokeBindingSource { Profile = replacement };
        firstProfile.Caption = "Stale";
        if ((first.Content as string) != "Replacement" || firstProfile.PropertyChangedSubscriberCount != 0 ||
            replacement.PropertyChangedSubscriberCount != 1)
            throw new InvalidOperationException("Blueprint binding retained a replaced DataContext source.");
        control.Template = null;
        var withdrawn = first.Content;
        replacement.Caption = "After withdrawal";
        if (!first.IsDisposed || !second.IsDisposed || first.Content != withdrawn ||
            replacement.PropertyChangedSubscriberCount != 0 || secondProfile.PropertyChangedSubscriberCount != 0 ||
            converterProfile.PropertyChangedSubscriberCount != 0 ||
            !staticButton.IsDisposed || !literalButton.IsDisposed || !dynamicButton.IsDisposed ||
            firstCloneScope.Find("boundClone") is not null || secondCloneScope.Find("boundClone") is not null ||
            DrawingTree.GetNameScope(first) is not null || DrawingTree.GetNameScope(second) is not null ||
            !firstGroup.IsDisposed || !secondGroup.IsDisposed || !firstLeaf.IsDisposed || !secondLeaf.IsDisposed ||
            !firstLeafPart.IsDisposed || !secondLeafPart.IsDisposed ||
            DrawingTree.GetNameScope(firstGroup) is not null || DrawingTree.GetNameScope(firstLeaf) is not null ||
            !firstPair.IsDisposed || !secondPair.IsDisposed || !firstTarget.IsDisposed || !secondTarget.IsDisposed ||
            !firstSource.IsDisposed || !secondSource.IsDisposed ||
            DrawingTree.GetNameScope(firstPair) is not null || DrawingTree.GetNameScope(secondPair) is not null)
            throw new InvalidOperationException("Blueprint binding survived template withdrawal.");
    }

    private static void VerifyAppliedTemplateOwnership()
    {
        using var control = new DrawingTemplatedControl();
        using var borrowed = new DrawingButton();
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var root = (DrawingPanel)control.TemplateRoot!;
        var owned = new DrawingButton();
        control.OwnTemplateElement(owned);
        root.Children.Add(owned);
        root.Children.Add(borrowed);
        root.Children.Remove(owned);
        control.Template = null;
        if (!owned.IsDisposed || borrowed.IsDisposed || borrowed.VisualParent is not null)
            throw new InvalidOperationException("Post-application template ownership failed under NativeAOT.");
    }

    private static void VerifyContentPresenter()
    {
        using var control = new DrawingContentControl();
        using var content = new DrawingButton();
        control.Content = content;
        var template = new DrawingControlTemplate(_ => new DrawingContentPresenter(),
            context => context.PresentContent((DrawingContentPresenter)context.Root));
        control.Template = template;
        var first = (DrawingContentPresenter)control.TemplateRoot!;
        if (!ReferenceEquals(content.LogicalParent, control) || !ReferenceEquals(content.VisualParent, first))
            throw new InvalidOperationException("Borrowed content parent relationships failed under NativeAOT.");
        control.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(),
            context => context.PresentContent((DrawingContentPresenter)context.Root));
        if (!first.IsDisposed || content.IsDisposed ||
            !ReferenceEquals(content.VisualParent, control.TemplateRoot) ||
            !ReferenceEquals(content.LogicalParent, control))
            throw new InvalidOperationException("Borrowed content did not survive template replacement under NativeAOT.");
        control.Template = null;
        if (content.IsDisposed || content.VisualParent is not null || !ReferenceEquals(content.LogicalParent, control))
            throw new InvalidOperationException("Borrowed content was not detached from the template under NativeAOT.");
    }

    private static void VerifyItemsControl()
    {
        var items = new System.Collections.ObjectModel.ObservableCollection<int> { 1, 2 };
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item => new DrawingButton { Content = item?.ToString() }),
            ItemsSource = items
        };
        if (control.ItemContainers.Count != 2 ||
            control.ItemContainers[0].TemplateRoot is not DrawingButton first || (first.Content as string) != "1")
            throw new InvalidOperationException("Item container generation failed under NativeAOT.");
        items.Add(3);
        if (control.ItemContainers.Count != 3 || first.IsDisposed ||
            !ReferenceEquals(control.ItemContainers[0].TemplateRoot, first) ||
            control.ItemContainers[2].TemplateRoot is not DrawingButton third || (third.Content as string) != "3")
            throw new InvalidOperationException("Item collection rebuild failed under NativeAOT.");

        using var windowed = new DrawingItemsControl();
        windowed.SetRealizationWindow(10, 2);
        windowed.ItemTemplate = new DrawingDataTemplate(item => new DrawingButton { Content = item?.ToString() });
        windowed.ItemsSource = Enumerable.Range(0, 1000);
        if (windowed.ItemContainers.Count != 2 || !Equals(windowed.ItemContainers[0].Item, 10))
            throw new InvalidOperationException("Bounded item realization failed under NativeAOT.");
        var retained = windowed.ItemContainers[1];
        windowed.SetRealizationWindow(11, 2);
        if (!ReferenceEquals(windowed.ItemContainers[0], retained) || windowed.ItemContainers.Count != 2)
            throw new InvalidOperationException("Overlapping realization window lost its container under NativeAOT.");

        using var viewport = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item => new DrawingButton { Content = item?.ToString() }),
            ItemsSource = new System.Collections.ObjectModel.ObservableCollection<int>(Enumerable.Range(0, 100))
        };
        viewport.SetViewport(50, 25, 10);
        viewport.Arrange(new Rect(0, 0, 100, 25));
        if (viewport.TotalExtent != 1000 || viewport.RealizationStart != 4 ||
            viewport.ItemContainers.Count != 5 || viewport.ItemContainers[1].LayoutRect.Y != 0)
            throw new InvalidOperationException("Fixed-extent viewport mapping failed under NativeAOT.");
        var itemHeights = new double[100];
        Array.Fill(itemHeights, 10d);
        itemHeights[0] = 20;
        viewport.SetVariableViewport(25, 25, index => itemHeights[index], 0);
        if (viewport.TotalExtent != 1010 || viewport.RealizationStart != 1 ||
            viewport.GetItemOffset(1) != 20)
            throw new InvalidOperationException("Variable-extent viewport mapping failed under NativeAOT.");
        using var scroll = new DrawingScrollViewer { ItemExtentProvider = index => itemHeights[index] };
        scroll.Items = viewport;
        scroll.Arrange(new Rect(0, 0, 100, 25));
        scroll.ScrollTo(25);
        if (scroll.VerticalOffset != 25 || scroll.ExtentHeight != 1010)
            throw new InvalidOperationException("Drawing scroll host failed under NativeAOT.");
        var sparse = new Dictionary<int, double> { [0] = 20 };
        scroll.ItemExtentProvider = null;
        scroll.ItemExtent = 10;
        scroll.SparseItemExtents = sparse;
        if (scroll.ExtentHeight != 1010 || viewport.GetItemOffset(1) != 20)
            throw new InvalidOperationException("Sparse item extents failed under NativeAOT.");
        sparse.Clear();
        ((System.Collections.ObjectModel.ObservableCollection<int>)viewport.ItemsSource!).Clear();
        if (viewport.TotalExtent != 0 || viewport.VerticalOffset != 0 || viewport.ItemContainers.Count != 0)
            throw new InvalidOperationException("Viewport did not track a collection reset under NativeAOT.");
    }
}
