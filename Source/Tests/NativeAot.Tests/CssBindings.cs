using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.CssBindingSmoke;

public sealed class SmokeRow(string caption) : INotifyPropertyChanged
{
    private string _caption = caption;
    public string Caption { get => _caption; set { _caption = value; PropertyChanged?.Invoke(this, new(nameof(Caption))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class SmokeState : INotifyPropertyChanged
{
    public ObservableCollection<SmokeRow> Items { get; } = [new("first")];
    public Dictionary<string, SmokeRow> Map { get; } = new() { ["primary"] = new("mapped") };
    private SmokeRow[]? _rows = [new("old")];
    public SmokeRow[]? Rows
    {
        get => _rows;
        set { _rows = value; PropertyChanged?.Invoke(this, new(nameof(Rows))); }
    }
    private bool _busy;
    public bool Busy { get => _busy; set { _busy = value; PropertyChanged?.Invoke(this, new(nameof(Busy))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
internal static class Program
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    internal static void VerifyArrayBindings()
    {
        var state = new SmokeState();
        using var view = SmokeView.CreateWithContext(state);
        var names = DrawingTree.GetNameScope(view)!;
        var length = names.Get<DrawingButton>("Length");
        var caption = names.Get<DrawingButton>("FirstCaption");
        Require(length.Content is 1 && caption.Content is "old", "Initial compiled array access failed.");
        state.Rows = [new("new"), new("second")];
        Require(length.Content is 2 && caption.Content is "new", "Array replacement did not refresh both paths.");
    }

    internal static void Run()
    {
        var state = new SmokeState(); using var view = SmokeView.CreateWithContext(state);
        var client = DrawingTree.GetNameScope(view)!.Get<DrawingBorder>("NativeBackground");
        client.Measure(400,200); client.Arrange(new(0,0,400,200));
        var clientBrush = (DrawingLayoutBrush)client.Background!;
        Require(clientBrush.Clip[0] == DrawingBrushBox.ContentBox && clientBrush.Origin[0] == DrawingBrushBox.PaddingBox &&
            clientBrush.Size[0].Width!.Value.Resolve(100) == 20 && clientBrush.Repeat[0].X == DrawingBrushRepeatMode.NoRepeat &&
            client.RenderTransform.OffsetX == 20 && ((SolidColorBrush)clientBrush.Paint).Color == Color.FromArgb(128,255,0,0), "Traditional MXAML declarations require no CSS sheet and retain legacy ARGB.");
        using (var session = new SmokeSurface().BeginDraw()) client.Draw(session.Context);
        using var styles = SmokeStyles.Create().AttachScope(view);
        var names = DrawingTree.GetNameScope(view)!;
        var editor = names.Get<DrawingTextBox>("Editor"); var echo = names.Get<DrawingTextBlock>("Echo");
        var ready = names.Get<DrawingButton>("Ready"); var paint = names.Get<DrawingBorder>("Paint");
        Require(editor.Text == "first" && echo.Text == "mapped", "Static index/key binding did not initialize.");
        editor.Text = "written"; Require(state.Items[0].Caption == "written", "TwoWay index binding did not write.");
        state.Items.Insert(0, new("inserted")); Require(editor.Text == "inserted", "Collection insertion did not refresh the index.");
        state.Items.Clear(); Require(editor.Text == "empty", "Missing index did not publish fallback.");
        state.Items.Add(new("restored")); Require(editor.Text == "restored", "Missing index did not recover.");
        state.Busy = true; Require(!ready.IsEnabled, "Boolean negation did not update.");
        Require(ReferenceEquals(state, names.Get<DrawingContentControl>("Identity").Content), "Empty Binding lost its source identity.");
        paint.Arrange(new Rect(0, 0, 300, 80));
        Require(paint.Background is LinearGradientBrush linear && linear.GradientStops[0].Color == Color.FromRgb(128, 0, 128), "CSS variable/currentColor mix did not produce the linear paint.");
        paint.Foreground = Brushes.Blue;
        Require(paint.Background is LinearGradientBrush updated && updated.GradientStops[0].Color == Colors.Blue, "Contextual color did not refresh.");
        paint.StyleClasses.Add("radial"); Require(paint.Background is RadialGradientBrush, "Radial CSS did not activate.");
        paint.StyleClasses.Add("extended"); Require(paint.Background is DrawingSampledGradientBrush, "Compiled repeating conic CSS did not activate.");
        paint.StyleClasses.Add("hints"); Require(paint.Background is DrawingSampledGradientBrush hinted && hinted.Sample(new(150, 40)).A == 255, "Compiled interpolation/hint CSS was trimmed.");
        Require(Color.ParseCss("color-mix(in srgb-linear, red, blue)") == Color.FromRgb(188, 0, 188), "Shared color syntax was trimmed.");
        paint.ClearValue(DrawingElement.WidthProperty);
        paint.StyleClasses.Add("layers");
        Require(paint.Background is DrawingLayeredBrush { Layers.Count: 4 }, "Compiled background layers must retain empty image slots and their final color.");
        var originalEmWidth = paint.Width;
        paint.FontSize = 20;
        Require(Math.Abs(paint.Width - (12 * 20 + view.FontSize + 4)) < .001 && paint.Width != originalEmWidth,
            "Compiled em/rem scalar length did not refresh.");
        Require(Color.ParseCss("color-mix(in hsl longer hue, red, blue)") == Colors.Lime, "Polar hue interpolation was trimmed.");
        paint.ClearValue(DrawingElement.HeightProperty); paint.StyleClasses.Add("constraints");
        paint.Measure(600, 400); paint.Arrange(new(0, 0, 600, 400));
        Require(Math.Abs(paint.LayoutRect.Width - 280) < .001 && Math.Abs(paint.LayoutRect.Height - 100) < .001, "Deferred percentage constraints were trimmed.");
        Require(paint.Padding == new Thickness(28, 20) && paint.CornerRadius == new CornerRadius(10, 14), "Relative box lengths were trimmed.");
        paint.StyleClasses.Add("boxes"); paint.Measure(600, 400); paint.Arrange(new(0, 0, 600, 400));
        Require(paint.Margin == new Thickness(12) && paint.Padding == new Thickness(50), "Percentage box spacing was trimmed.");
        Require(Math.Abs(paint.CornerRadius.TopLeft - paint.LayoutRect.Width * .5) < .001 && Math.Abs(paint.CornerRadius.TopLeftY - paint.LayoutRect.Height * .25) < .001, "Elliptical radius axes were trimmed.");
        Require(paint.Background is DrawingLayeredBrush { Layers.Count: 2 }, "Background longhand composition was trimmed.");
        var candidates = new ObservableCollection<SmokeRow> { new("alternative") };
        using var breadcrumb = new DrawingBreadcrumb { Theme = null, ItemsSource = state.Items, ItemMenuSourceSelector = _ => candidates };
        breadcrumb.Measure(600, 100);
        var route = (DrawingBreadcrumbItem)breadcrumb.ItemContainers[0].TemplateRoot!;
        Require(route.IsCurrent && route.HasMenu && route.IsEnabledEffective, "Current breadcrumb lost its independent menu.");
        route.MenuNavigateCommand!.Execute(candidates[0]);
        Require(ReferenceEquals(breadcrumb.SelectedMenuItem, candidates[0]), "Breadcrumb menu did not publish selection.");
        candidates.Clear(); Require(!route.HasMenu, "Observable menu removal did not refresh.");
        using var context = new DrawingScene(null) { FontSize = 10 };
        var staticBox = new DrawingBorder { Theme = null, FontSize = 20, Width = 100, Height = 40 };
        var animatedBox = new DrawingBorder { Theme = null, FontSize = 20, Width = 100, Height = 40 };
        staticBox.StyleClasses.Add("context-static"); animatedBox.StyleClasses.Add("context-motion");
        var paintMotion=new DrawingBorder {Width=100,Height=80,FontSize=20};paintMotion.StyleClasses.Add("background-list-motion");
        var paintTransition=new DrawingBorder {Width=100,Height=80,FontSize=20};paintTransition.StyleClasses.Add("background-list-transition");
        var closure=new DrawingBorder {Theme=null,Foreground=Brushes.Blue};closure.StyleClasses.Add("closure");context.Content=closure;
        context.Children.Add(staticBox); context.Children.Add(animatedBox); context.Children.Add(paintMotion); context.Children.Add(paintTransition); context.OnLoaded();
        using var contextStyles = SmokeStyles.Create().AttachScope(context);
        foreach (var box in new[] { staticBox, animatedBox, paintMotion, paintTransition }) { box.Measure(400, 200); box.Arrange(new(0, 0, 400, 200)); }
        Require(Math.Abs(staticBox.RenderTransform.OffsetX - 70) < .001 && staticBox.BoxShadow[0].OffsetX == 22, "Relative transform/shadow coefficients were trimmed.");
        Require(staticBox.RenderTransformOrigin.X == 70 && staticBox.Background is not null, "CSS origin/background layout declarations were trimmed.");
        var renderer = context.CreateRenderer(); var surface = new SmokeSurface();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.FromMilliseconds(500)));
            Require(closure.LayoutRect.Width==180 && closure.Height==20 && closure.RenderTransform.OffsetX==40,$"Compiled comparison/variable/viewport lengths were trimmed: width={closure.LayoutRect.Width}, height={closure.Height}, translate={closure.RenderTransform.OffsetX}, viewport={context.LayoutRect}.");
            Require(closure.GetValue(DrawingCssBackground.PositionProperty)[0].X.Resolve(100)==10 && closure.GetValue(DrawingCssBackground.PositionProperty)[0].Y.Resolve(100)==7,"Background axis cascade was trimmed.");
            Require(closure.BorderBrush is SolidColorBrush {Color:var ink} && ink==Color.FromRgb(128,0,128),"Dynamic color keyframes were trimmed.");
            closure.StyleClasses.Add("changed");
            var positions=paintMotion.GetValue(DrawingCssBackground.PositionProperty);var sizes=paintMotion.GetValue(DrawingCssBackground.SizeProperty);
            Require(positions.Count==6&&Math.Abs(positions[0].X.Resolve(100)-35)<.001&&sizes.Count==2&&sizes[0].Width!.Value.Resolve(100)==40,"Repeatable background position/size keyframes were trimmed.");
            Require(Math.Abs(animatedBox.RenderTransform.OffsetX - 65) < .001 && animatedBox.BoxShadow[0].OffsetX == 20, "Relative keyframe interpolation was trimmed.");
            Require(animatedBox.RenderTransformOrigin.X == 60 && animatedBox.RenderTransformOrigin.Y == 5, "Relative transform-origin interpolation was trimmed.");
            Require(animatedBox.Padding == new Thickness(20) && animatedBox.MinWidth == 20 && animatedBox.CornerRadius.TopLeft == 10 && animatedBox.CornerRadius.TopLeftY == 5, "Contextual scalar/box keyframes were trimmed.");
            paintTransition.StyleClasses.Add("moved");
            animatedBox.FontSize = 30; context.FontSize = 20;
            Require(Math.Abs(animatedBox.RenderTransform.OffsetX - 75) < .001, "Context changes restarted or froze relative keyframes.");
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.FromMilliseconds(500)));
            Require(closure.LayoutRect.Width==160 && closure.GetValue(DrawingCssBackground.SizeProperty)[0].Mode==DrawingBrushSizeMode.Cover,"Variable refresh/discrete transitions were trimmed.");
            Require(paintTransition.GetValue(DrawingCssBackground.PositionProperty)[0].X.Resolve(100)==10&&
                paintTransition.GetValue(DrawingCssBackground.SizeProperty)[0].Width!.Value.Resolve(100)==50,"Relative background shorthand transitions were trimmed.");
            animatedBox.Width = 200;
            animatedBox.Measure(400, 200); animatedBox.Arrange(new(0, 0, 400, 200));
            Require(Math.Abs(animatedBox.RenderTransform.OffsetX - 250) < .001, "Contextual forward fill was lost.");
            Require(animatedBox.RenderTransformOrigin.X == 230, "Relative transform-origin forward fill was lost.");
        }
        finally { renderer.Detach(); }
        Console.WriteLine("Traditional MXAML backgrounds, optional CSS paints/origin/animation, static bindings and independent breadcrumb menu: NativeAOT smoke passed.");
    }
    // Headless protocol surface: actual pixels are covered separately by GDI/Skia tests.
    private sealed class SmokeSurface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 200), 400, 200, 1, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session();
        private sealed class Session : IDrawingSession
        { public IDrawingContext Context { get; } = new Context(); public void Dispose() { } }
        private sealed class Context : IDrawingContext, IImageDrawingContext, IPathClipDrawingContext
        {
            public void DrawImage(DrawingImage image, Rect source, Rect destination) { }
            public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
            public IDrawingState Save() => new State();
            public void ConcatTransform(DrawingTransform transform) { }
            public void ClipRectangle(Rect bounds) { }
            public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
            public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
            public void FillRectangle(Rect bounds, Color color) { }
            public void FillEllipse(Rect bounds, Color color) { }
            public void DrawLine(Point start, Point end, Color color, double width = 1) { }
            private sealed class State : IDrawingState { public void Dispose() { } }
        }
    }
}
