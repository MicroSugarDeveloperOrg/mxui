using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void ThemeSwitchAfterIdleKeepsThumbRailAndIconTransitions()
    {
        var app = new GallerySampleApp();
        using var f = new InputRasterFixture();
        f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel { IsDarkTheme = true, SelectedKey = "button" };
        var shell = new GalleryShell(); shell.Attach(vm); f.Scene.Content = shell;
        f.ReleaseManualRenderer();
        using var host = new OnDemandRasterHost(f);
        host.Tick();
        f.Scene.IsReducedMotionPreferred = false;
        for (var i = 0; i < 32 && host.Pending; i++) host.Tick();
        Assert.IsFalse(host.Pending, $"Initial presentation must settle: {host.Controller.LastError}");
        var control = SelectWalk(shell).OfType<DrawingSwitch>().Single(s => s.AutomationName == "深色主题");
        var part = control.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch");
        var rail = control.TemplateNameScope.Get<DrawingBorder>("PART_Rail");
        var checkedContent = control.TemplateNameScope.Get<DrawingContentPresenter>("PART_CheckedContent");
        var uncheckedContent = control.TemplateNameScope.Get<DrawingContentPresenter>("PART_UncheckedContent");
        // A real on-demand host has no frames while idle. This interval used to
        // become the first animation delta and immediately finish the switch.
        Thread.Sleep(240);
        f.Click(control); f.Scene.RequestedThemeVariant = ThemeVariant.Light;
        host.Tick();
        Assert.AreEqual(TimeSpan.Zero, host.LastDelta);
        Assert.AreSame(part, control.TemplateNameScope.Get<AntDesignSwitchPresenter>("PART_Switch"));
        Assert.AreEqual(1d, part.ThumbPosition);
        Assert.IsTrue(part.IsAnimating); Assert.IsFalse(vm.IsDarkTheme);
        Thread.Sleep(16); host.Tick();
        Assert.IsTrue(part.ThumbPosition > 0 && part.ThumbPosition < 1);
        Assert.IsTrue(checkedContent.Opacity > 0 && checkedContent.Opacity < 1);
        Assert.IsTrue(uncheckedContent.Opacity > 0 && uncheckedContent.Opacity < 1);
        Assert.AreNotEqual(control.Background, rail.Background, "The rail color also interpolates.");
        var current = part.ThumbPosition;
        f.Click(control); f.Scene.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(current, part.ThumbPosition, .0001, "Reversal starts at the current position.");
        f.Scene.AnimationsEnabled = false; host.Tick();
        Assert.AreEqual(1d, part.ThumbPosition); Assert.IsFalse(part.IsAnimating);
        Assert.AreEqual(1d, checkedContent.Opacity); Assert.AreEqual(0d, uncheckedContent.Opacity);
        Assert.AreEqual(control.Background, rail.Background);
        f.Click(control); host.Tick();
        Assert.AreEqual(0d, part.ThumbPosition); Assert.IsFalse(part.IsAnimating);
        f.Scene.AnimationsEnabled = true; f.Scene.IsReducedMotionPreferred = true;
        f.Click(control); host.Tick();
        Assert.AreEqual(1d, part.ThumbPosition); Assert.IsFalse(part.IsAnimating);
        Assert.IsNull(host.Controller.LastError);
    }

    [TestMethod]
    public void ButtonWaveOverflowsLayoutPanelsButHonorsExplicitAndViewportClips()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        foreach (var panel in new DrawingPanel[] { new DrawingStack { Orientation = Orientation.Horizontal }, new DrawingWrapPanel(), new DrawingGrid(), new DrawingDockPanel(), new DrawingSpace() })
        {
            panel.Width = 100; panel.Height = 32;
            var button = new DrawingButton { Width = 100, Height = 32, Content = "Wave", FocusIndicatorBrush = Brushes.Transparent };
            panel.Children.Add(button);
            var border = new DrawingBorder { Width = 148, Height = 80, Padding = new Thickness(24), Margin = new Thickness(40), Child = panel, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            f.Scene.Content = border; f.Paint();
            var part = button.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_Container");
            part.ShadowBrush = Brushes.Transparent;
            f.Paint(); using var before = (Bitmap)f.Bitmap.Clone();
            button.OnClick(); for (var i = 0; i < 5; i++) f.Paint();
            var rect = SwitchWaveSceneRect(button);
            Assert.IsTrue(WaveInkChanged(f.Bitmap, before, rect, -3, true), panel.GetType().Name + " left wave");
            Assert.IsTrue(WaveInkChanged(f.Bitmap, before, rect, 2, false), panel.GetType().Name + " right wave");
            Assert.IsFalse(panel.ClipToBounds);
            panel.ClipToBounds = true; f.Paint(); using var clipped = (Bitmap)f.Bitmap.Clone();
            button.OnClick(); for (var i = 0; i < 5; i++) f.Paint();
            Assert.IsFalse(WaveInkChanged(f.Bitmap, clipped, rect, -3, true), "Explicit left clip remains effective.");
            Assert.IsFalse(WaveInkChanged(f.Bitmap, clipped, rect, 2, false), "Explicit right clip remains effective.");
            panel.ClearValue(DrawingElement.ClipToBoundsProperty);
            border.Child = null;
            var viewport = new DrawingScrollViewer { Width = 100, Height = 32, Content = panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            border.Child = viewport; f.Paint(); using var scrolled = (Bitmap)f.Bitmap.Clone(); rect = SwitchWaveSceneRect(button);
            button.OnClick(); for (var i = 0; i < 5; i++) f.Paint();
            Assert.IsTrue(viewport.ClipToBounds);
            Assert.IsFalse(WaveInkChanged(f.Bitmap, scrolled, rect, -3, true));
            Assert.IsFalse(WaveInkChanged(f.Bitmap, scrolled, rect, 2, false));
            f.Scene.Content = null;
        }
    }
    private static bool WaveInkChanged(Bitmap after, Bitmap before, Rect rect, double offset, bool left)
    {
        var x = (int)Math.Round(((left ? rect.Left : rect.Right) + offset) * 1.25);
        for (var y = (int)((rect.Top + 12) * 1.25); y < (int)((rect.Bottom - 12) * 1.25); y++)
            if (after.GetPixel(x, y) != before.GetPixel(x, y)) return true;
        return false;
    }

    private sealed class OnDemandRasterHost : IRenderSurfaceHost
    {
        private readonly InputRasterFixture _fixture;
        public RenderSurfaceController Controller { get; }
        public IRenderSurface Surface => _fixture;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new object(), 0, () => { });
        public bool IsVisible => true;
        public bool Pending { get; private set; }
        public TimeSpan LastDelta { get; private set; }
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame;
        public OnDemandRasterHost(InputRasterFixture fixture)
        {
            _fixture = fixture;
            Controller = new RenderSurfaceController(this) { Renderer = new RecordingRenderer(fixture.Scene.CreateRenderer(), delta => LastDelta = delta) };
            fixture.Scene.Invalidated += Invalidated;
        }
        private void Invalidated(object? sender, EventArgs e) => Controller.InvalidateVisual();
        public void Tick() { if (Pending) { Pending = false; Frame?.Invoke(this, EventArgs.Empty); } }
        public void RequestFrame() => Pending = true;
        public void CancelFrame() => Pending = false;
        public void SetFrame(Rect rect) { }
        public void Dispose() { _fixture.Scene.Invalidated -= Invalidated; Controller.Dispose(); }
        private sealed class RecordingRenderer(IRenderSurfaceRenderer inner, Action<TimeSpan> record) : IRenderSurfaceRenderer
        {
            public void Attach(IRenderSurface surface) => inner.Attach(surface);
            public void Resize(RenderSurfaceInfo info) => inner.Resize(info);
            public void Render(RenderFrame frame) { record(frame.Delta); inner.Render(frame); }
            public void Detach() => inner.Detach();
        }
    }
}
