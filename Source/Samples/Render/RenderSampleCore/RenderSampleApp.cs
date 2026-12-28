using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>The single, platform-independent Render sample page.</summary>
public sealed partial class RenderSampleApp : MxuiApplication
{
    private Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? _drawingRendererDecorator;
    private bool _enableRasterEffects;
    private bool _enableTextEditor;
    private Action<Exception>? _renderFailure;
    private GpuViewportSampleScenario? _gpuViewportScenario;
    public RenderSampleApp() : this(null) { }
    internal void Configure(bool effects, bool editor, Action<Exception>? failure)
    { _enableRasterEffects = effects; _enableTextEditor = editor; _renderFailure = failure; }
    public RenderSampleApp(Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? drawingRendererDecorator = null,
        bool enableRasterEffects = false, Action<Exception>? renderFailure = null,
        bool enableTextEditor = false)
    {
        InitializeModule();
        var fontPath = Environment.GetEnvironmentVariable("MXUI_SAMPLE_FONT");
        if (!string.IsNullOrWhiteSpace(fontPath))
        {
            var family = Environment.GetEnvironmentVariable("MXUI_SAMPLE_FONT_FAMILY");
            if (string.IsNullOrWhiteSpace(family)) throw new InvalidOperationException("Set MXUI_SAMPLE_FONT_FAMILY to the font's internal family name.");
            Fonts.Register(FontAsset.FromFile("sample-body", family, fontPath,
                packagedUri: Environment.GetEnvironmentVariable("MXUI_SAMPLE_FONT_URI")));
            Fonts.DefaultFamily = FontFamily.Embedded("sample-body");
        }
        _drawingRendererDecorator = drawingRendererDecorator;
        _enableRasterEffects = enableRasterEffects;
        _enableTextEditor = enableTextEditor;
        _renderFailure = renderFailure;
    }
    private DrawingSurface? _drawing;
    private DrawingButton? _drawnButton;
    private DrawingScene? _buttonScene;
    private DrawingContentView? _buttonHost;
    private IDisposable? _appearanceLease;
    private RenderSampleUserControl? _markupControl;
    private RenderSampleControlLibrary? _controlLibrary;
    private DrawingScene? _controlLibraryScene;
    private DrawingContentView? _controlLibraryHost;

    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        if (Environment.GetEnvironmentVariable("MXUI_RENDER_SAMPLE") == "gpu-viewport")
        {
            _gpuViewportScenario = new(RenderSampleComposition.GpuDiagnosticProducerFactory, _drawingRendererDecorator);
            return Task.FromResult<IVirtualView?>(_gpuViewportScenario.CreateView());
        }
        if (Environment.GetEnvironmentVariable("MXUI_RENDER_SAMPLE") == "legacy") return CreateLegacyView();
        if (Environment.GetEnvironmentVariable("MXUI_RENDER_SAMPLE") == "multi-surface")
        {
            return Task.FromResult<IVirtualView?>(new RenderSampleMultiSurfaceWindow(_drawingRendererDecorator, _renderFailure));
        }
        return Task.FromResult<IVirtualView?>(new RenderSampleGalleryWindow(_drawingRendererDecorator, _renderFailure));
    }
    private Task<IVirtualView?> CreateLegacyView()
    {
        var renderer = new TextLayoutValidationRenderer();
        var drawing = _drawing = new DrawingSurface
        {
            Width = 640,
            Height = 360,
            Renderer = renderer
        };
        if (_renderFailure is not null)
            drawing.RenderFailed += (_, _) => { if (drawing.LastRenderError is { } error) _renderFailure(error); };
        var redraw = new Button { Content = "Request redraw", Width = 180, Height = 38 };
        redraw.Click += (_, _) => drawing.InvalidateVisual();

        var attachment = new Button { Content = "Detach drawing surface", Width = 190, Height = 38 };
        var attached = true;
        var surfaces = new StackPanel { Spacing = 8 };
        surfaces.Children.Add(drawing);
        attachment.Click += (_, _) =>
        {
            if (attached)
            {
                drawing.Renderer = null;
                surfaces.Children.Remove(drawing);
            }
            else
            {
                surfaces.Children.Add(drawing);
                drawing.Renderer = renderer;
            }
            attached = !attached;
            attachment.Content = attached ? "Detach drawing surface" : "Reattach drawing surface";
        };

        var diagnostics = new Button
        {
            Content = "Snapshot TextLayout resources",
            Width = 640,
            Height = 42
        };
        diagnostics.Click += (_, _) => diagnostics.Content = renderer.Diagnostics;

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(redraw);
        actions.Children.Add(attachment);
        var root = new StackPanel { Spacing = 8 };
        // Keep the drawn-control locals scoped to their diagnostics row.
        {
            var count = 0;
            var drawn = _drawnButton = new DrawingButton
            {
                Content = "Drawn button: 0", Cursor = MicroSugar.Mxui.Input.CursorShape.Hand,
                ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 220, 40)
            };
            var scene = _buttonScene = RenderSampleScene.Create();
            _appearanceLease = RenderSampleAppearance.Create().AttachScope(scene);
            drawn.StyleClasses.Add("sample-custom");
            // 简单名 Clipboard 在本类里解析成继承属性（IClipboardProvider，实现 ITextClipboard）——
            // 虚拟对象那条旧入口（Clipboard.Shared 单例）已于 2026-09-29 整体移除，这是唯一入口。
            if (_enableTextEditor) scene.TextClipboard = Clipboard;
            var buttonStack = new DrawingStack
            {
                Orientation = Orientation.Horizontal, Spacing = 10, ClipToBounds = false,
                LocalInkBounds = Rect.Zero
            };
            drawn.Width = 220; drawn.Height = 40;
            buttonStack.Children.Add(drawn);
            var sceneLayout = new DrawingStack { Margin = new Thickness(20), Spacing = 12 };
            scene.Content = sceneLayout; sceneLayout.Children.Add(buttonStack);
            DrawingFeatureSwatch? swatch = null;
            if (_enableRasterEffects)
            {
                swatch = new DrawingFeatureSwatch();
                swatch.Width = 460; swatch.Height = 48; swatch.HorizontalAlignment = HorizontalAlignment.Left; swatch.Margin = new Thickness(0, 12, 0, 0);
                sceneLayout.Children.Add(swatch);
            }
            var textGrid = new DrawingGrid
            {
                ColumnSpacing = 12,
                RowSpacing = 0
            };
            textGrid.StyleClasses.Add("theme-island");
            textGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            textGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)));
            textGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Pixels(44)));
            textGrid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1)));
            var label = new DrawingTextBlock
            {
                Text = "DrawingGrid",
                VerticalAlignment = VerticalAlignment.Center
            };
            label.StyleClasses.Add("grid-label");
            var description = new DrawingTextBlock
            {
                Text = "Auto + Star columns, backend-measured text; resize this surface to see wrapping.",
                Wrapping = TextLayoutWrapping.Wrap,
                MaxLines = 2,
                VerticalAlignment = VerticalAlignment.Center
            };
            DrawingGrid.SetColumn(description, 1);
            var image = new DrawingImageView
            {
                Source = RenderSampleImageResource.Source,
                SourceLoader = RenderSampleImageResource.Loader,
                AlternativeText = "Mxui render sample image",
                // The bundled icon is tiny: load it before the first frame so that every
                // platform's comparison scene contains the same image from startup.
                LoadAsynchronously = false,
                Width = 32, Height = 32,
                Stretch = ImageStretch.Fill,
                Sampling = ImageSampling.Linear,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            DrawingGrid.SetColumn(image, 2);
            textGrid.Children.Add(label);
            textGrid.Children.Add(description);
            textGrid.Children.Add(image);
            var contentCard = new DrawingContentControl { Content = textGrid };
            sceneLayout.Children.Add(contentCard);
            DrawingTextBox? textBox = null;
            if (_enableTextEditor)
            {
                textBox = new DrawingTextBox
                {
                    AutomationName = "Drawing text editor",
                    Placeholder = "Type; long-press for edit menu on mobile",
                };
                textBox.Height = 36; sceneLayout.Children.Add(textBox);
                var loadUnicodeText = new Button
                {
                    Content = "Load long Unicode text", Width = 220, Height = 38
                };
                loadUnicodeText.Click += (_, _) =>
                    textBox.Text = "A😀e\u0301中文 مرحبا | A😀e\u0301中文 مرحبا | " +
                        "A😀e\u0301中文 مرحبا | A😀e\u0301中文 مرحبا | A😀e\u0301中文 مرحبا";
                actions.Children.Add(loadUnicodeText);
                var undoText = new Button { Content = "Undo text", Width = 100, Height = 38 };
                undoText.Click += (_, _) => textBox.Undo();
                actions.Children.Add(undoText);
                var redoText = new Button { Content = "Redo text", Width = 100, Height = 38 };
                redoText.Click += (_, _) => textBox.Redo();
                actions.Children.Add(redoText);
            }
            buttonStack.Height = 40;
            contentCard.Height = 60; contentCard.Margin = new Thickness(0, _enableRasterEffects ? 1 : 12, 0, 0);
            var second = new DrawingButton
            {
                Content = "Second drawing button", Cursor = MicroSugar.Mxui.Input.CursorShape.Hand,
                ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 220, 40),
                RenderTransform = DrawingTransform.Translation(-24, 0), ZIndex = 1
            };
            second.Width = 220; second.Height = 40;
            var brushDemo = 0;
            var imageBrush = new DrawingImageBrush(DrawingImage.FromRgba32(2, 2, new byte[]
            {
                22, 72, 146, 255, 35, 91, 178, 255,
                35, 91, 178, 255, 22, 72, 146, 255
            }), ImageStretch.Fill);
            second.Click += (_, _) =>
            {
                brushDemo = (brushDemo + 1) % 3;
                switch (brushDemo)
                {
                    case 1:
                        second.Background = new LinearGradientBrush(
                            Color.FromArgb(255, 22, 119, 255), Color.FromArgb(255, 64, 150, 255));
                        second.Content = "Gradient Brush";
                        break;
                    case 2:
                        second.Background = imageBrush;
                        second.Content = "Image Brush";
                        break;
                    default:
                        second.ClearValue(DrawingElement.BackgroundProperty);
                        second.Content = "Default Brush";
                        break;
                }
            };
            buttonStack.Children.Add(second);
            var buttonHost = _buttonHost = new DrawingContentView(scene, _drawingRendererDecorator)
                { Width = 510, Height = (_enableRasterEffects ? 217 : 157) + (_enableTextEditor ? 40 : 0) };
            if (_renderFailure is not null)
                buttonHost.RenderFailed += (_, _) =>
                { if (buttonHost.LastRenderError is { } error) _renderFailure(error); };
            drawn.Click += (_, _) => drawn.Content = $"Drawn button: {++count}";
            var enable = new Button { Content = "Toggle drawn button enabled", Width = 260, Height = 40 };
            enable.Click += (_, _) => drawn.IsEnabled = !drawn.IsEnabled;
            var drawnActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            drawnActions.Children.Add(buttonHost);
            drawnActions.Children.Add(enable);
            root.Children.Add(drawnActions);

            var themeAction = new Button { Content = "Theme: system", Width = 150, Height = 38 };
            themeAction.Click += (_, _) =>
            {
                RequestedThemeVariant = RequestedThemeVariant.Key switch
                {
                    "default" => MicroSugar.Mxui.ThemeVariant.Light,
                    "light" => MicroSugar.Mxui.ThemeVariant.Dark,
                    _ => MicroSugar.Mxui.ThemeVariant.Default
                };
                themeAction.Content = $"Theme: {RequestedThemeVariant}";
            };
            var localThemeAction = new Button { Content = "Grid: inherited", Width = 155, Height = 38 };
            localThemeAction.Click += (_, _) =>
            {
                if (textGrid.GetValueSource(DrawingElement.ThemeVariantProperty) == MicroSugar.Mxui.Data.ValueSource.Local)
                {
                    textGrid.ClearValue(DrawingElement.ThemeVariantProperty);
                    localThemeAction.Content = "Grid: inherited";
                }
                else
                {
                    textGrid.ThemeVariant = textGrid.ThemeVariant == DrawingThemeVariants.Dark
                        ? DrawingThemeVariants.Light : DrawingThemeVariants.Dark;
                    localThemeAction.Content = $"Grid: {textGrid.ThemeVariant}";
                }
            };
            var fontAction = new Button { Content = "Font: system", Width = 130, Height = 38 };
            fontAction.Click += (_, _) =>
            {
                var installed = Equals(scene.Resources["body-font"], FontFamily.System);
                scene.Resources["body-font"] = installed ? FontFamily.Installed("Arial") : FontFamily.System;
                fontAction.Content = installed ? "Font: Arial*" : "Font: system";
            };
            actions.Children.Add(themeAction);
            actions.Children.Add(localThemeAction);
            actions.Children.Add(fontAction);

            // Explicit Theme replaces defaults; BasedOn opts back into the default values and states.
            var controlThemeAction = new Button { Content = "Button theme: inherited", Width = 210, Height = 38 };
            var controlThemeStep = 0;
            var replacementButtonTheme = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
                new DrawingStyleRule(DrawingStyleSelector.Any, [
                    new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Gold),
                    new DrawingStyleSetter(DrawingButton.ForegroundProperty, Brushes.Black),
                    new DrawingStyleSetter(DrawingElement.CornerRadiusProperty, new CornerRadius(12))])]),
                AntDesignButtonTemplate.Create());
            var derivedButtonTheme = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
                new DrawingStyleRule(DrawingStyleSelector.Any, [
                    new DrawingStyleSetter(DrawingElement.CornerRadiusProperty, new CornerRadius(12))])]),
                basedOn: AntDesignButtonTheme.Create());
            controlThemeAction.Click += (_, _) =>
            {
                controlThemeStep = (controlThemeStep + 1) % 3;
                if (controlThemeStep == 0) second.ClearValue(DrawingControl.ThemeProperty);
                else second.Theme = controlThemeStep == 1 ? replacementButtonTheme : derivedButtonTheme;
                controlThemeAction.Content = controlThemeStep switch
                {
                    1 => "Button theme: replacement",
                    2 => "Button theme: BasedOn",
                    _ => "Button theme: inherited"
                };
            };
            actions.Children.Add(controlThemeAction);

            var visualActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var opacity = new Button { Content = "Opacity: 100%", Width = 150, Height = 38 };
            opacity.Click += (_, _) =>
            {
                second.Opacity = second.Opacity == 1 ? 0.55 : 1;
                opacity.Content = second.Opacity == 1 ? "Opacity: 100%" : "Opacity: 55%";
            };
            var order = new Button { Content = "Second on top", Width = 170, Height = 38 };
            order.Click += (_, _) =>
            {
                second.ZIndex = second.ZIndex == 1 ? -1 : 1;
                order.Content = second.ZIndex == 1 ? "Second on top" : "First on top";
            };
            var effects = new Button
            {
                Content = _enableRasterEffects ? "Effects: on" : "Effects: unavailable",
                Width = 190, Height = 38
            };
            void SetEffects(bool enabled)
            {
                drawn.Effects = enabled
                    ? new DrawingEffectChain(new DrawingDropShadowEffect(1.5, 3, 4,
                        Color.FromArgb(160, 35, 45, 70)))
                    : DrawingEffectChain.Empty;
                second.Effects = enabled
                    ? new DrawingEffectChain(new DrawingBlurEffect(1.25))
                    : DrawingEffectChain.Empty;
                effects.Content = enabled ? "Effects: on" : "Effects: off";
            }
            if (_enableRasterEffects)
            {
                SetEffects(true);
                effects.Click += (_, _) => SetEffects(drawn.Effects.Count == 0);
            }
            visualActions.Children.Add(opacity);
            visualActions.Children.Add(order);
            visualActions.Children.Add(effects);
            root.Children.Add(visualActions);
        }
        root.Children.Add(actions);
        root.Children.Add(diagnostics);
        root.Children.Add(surfaces);
        var window = new RenderSampleWindow();
        _markupControl = new RenderSampleUserControl();
        window.Shell.Children.Add(_markupControl);
        var library = _controlLibrary = new RenderSampleControlLibrary();
        var libraryScene = _controlLibraryScene = new DrawingScene();
        libraryScene.Content = library;
        
        _controlLibraryHost = new DrawingContentView(_controlLibraryScene, _drawingRendererDecorator) { Width = 640, Height = 704 };
        if (_renderFailure is not null)
            _controlLibraryHost.RenderFailed += (_, _) => { if (_controlLibraryHost?.LastRenderError is { } error) _renderFailure(error); };
        window.Shell.Children.Insert(0, _controlLibraryHost);
        window.Shell.Children.Add(root);
        return Task.FromResult<IVirtualView?>(window);
    }

    private sealed class DrawingFeatureSwatch : DrawingElement
    {
        private static readonly DrawingPath AccentPath = new DrawingPathBuilder()
            .MoveTo(168, 4).LineTo(288, 4).LineTo(276, 44).LineTo(180, 44).Close().Build();
        private static readonly DrawingPath StrokePath = new DrawingPathBuilder()
            .MoveTo(352, 10).LineTo(440, 10).LineTo(440, 38).LineTo(352, 38).Close().Build();
        private static readonly DrawingImage Checker = DrawingImage.FromRgba32(2, 2,
        [
            56, 112, 210, 255, 230, 240, 255, 255,
            230, 240, 255, 255, 56, 112, 210, 255
        ]);

        protected override void OnDraw(IDrawingContext context)
        {
            if (context is not IBrushDrawingContext brushes ||
                context is not IImageBrushDrawingContext images ||
                context is not IStyledStrokeDrawingContext strokes)
                throw new NotSupportedException("The feature swatch requires gradient, image-brush and styled-stroke drawing.");
            brushes.FillRectangle(new Rect(0, 4, 148, 40),
                new LinearGradientBrush(Color.FromArgb(255, 36, 72, 154),
                    Color.FromArgb(255, 110, 205, 250)));
            brushes.FillPath(AccentPath, new Rect(168, 4, 120, 40),
                new RadialGradientBrush(Color.FromArgb(255, 255, 228, 130),
                    Color.FromArgb(255, 231, 93, 85)));
            images.FillRectangle(new Rect(302, 4, 38, 40),
                new DrawingImageBrush(Checker, ImageStretch.Uniform,
                    DrawingImageTileMode.Mirror, DrawingImageTileMode.Repeat));
            strokes.StrokePath(StrokePath, Color.FromArgb(255, 32, 95, 165),
                new DrawingStrokeStyle(3, dashPattern: [8, 5]));
        }
    }
}
