using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>One shared example for native backends and optional UseSkiaRender.</summary>
public partial class RenderSampleComposition
{
    /// <summary>Optional platform sample producer. The shared page has no dependency on a GPU/3D engine.</summary>
    public static Func<IGpuSurfaceProducer>? GpuDiagnosticProducerFactory { get; set; }
    private readonly List<CompositionAnimationHandle> _animations = new();
    private readonly DrawingBorder _decoration;
    private readonly DrawingAdorner _adorner;
    private IDisposable? _layoutAnimation;
    private IGpuSurfaceProducer? _gpuProducer;
    private CompositionGpuSurfaceVisual? _gpuVisual;
    private int _contentVersion;
    private bool _alternate;
    private IndependentCompositionPlayback? _independentPlayback;
    private bool _independentPaused;
    private DrawingDecorationAnimation? _declaredAnimation;
    private DrawingDecorationAnimation? _subtreeAnimation;
    private IDisposable? _automaticStyle;
    private DrawingScene? _snapshotScene;
    private readonly DrawingCanvas _snapshotTree = new() { Width = 180, Height = 64, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 12, 0) };
    private readonly DrawingBorder _snapshotFirst = new() { Background = new SolidColorBrush(Color.FromRgb(22, 119, 255)) };
    private readonly DrawingBorder _snapshotSecond = new() { Background = new SolidColorBrush(Color.FromRgb(80, 180, 120)), Opacity = .6,
        RenderTransform = DrawingTransform.Translation(6, 2) };
    public RenderSampleComposition()
    {
        InitializeModule();
        _snapshotTree.Children.Add(_snapshotFirst); _snapshotTree.Children.Add(_snapshotSecond);
        _snapshotFirst.Width = 96; _snapshotFirst.Height = 44; DrawingCanvas.SetLeft(_snapshotFirst, 4); DrawingCanvas.SetTop(_snapshotFirst, 6);
        _snapshotSecond.Width = 92; _snapshotSecond.Height = 40; DrawingCanvas.SetLeft(_snapshotSecond, 76); DrawingCanvas.SetTop(_snapshotSecond, 14);
        SnapshotSubtree.Click += (_, _) => PublishSubtree();
        AutoCssAnimation.Click += (_, _) => ActivateAutomaticStyle(true);
        AutoXamlAnimation.Click += (_, _) => ActivateAutomaticStyle(false);
        StopAutoAnimation.Click += (_, _) =>
        {
            ReleaseAutomaticStyle();
            CompositionStatus.Text = "自动动画选择器已撤销；原树和原生资源已恢复 / 释放。";
        };
        ShowAutoAnimation.Click += (_, _) =>
        {
            var info = DrawingComposition.GetStyleAnimationDispatch(_snapshotTree);
            CompositionStatus.Text = info is null ? "没有激活的自动样式动画。" : $"自动样式 {info.State}; {info.Route}; {info.Reason}";
        };
        AnalyzeTransformOffload.Click += (_, _) =>
        {
            CompositionStatus.Text = string.Join("; ", CreateTransformDiagnosticRules().Select(rule =>
                DrawingTransformAnimationAnalysis.Analyze(rule.Animations.Single()).Explanation)) +
                " 通用数学分析不授予卸载资格；纯位移另需完整快照与精确整组协议，缩放仍共享。";
        };
        AutoTranslationAnimation.Click += (_, _) => ActivateAutomaticStyle(true, "transform-translation");
        AutoScaleAnimation.Click += (_, _) => ActivateAutomaticStyle(false, "transform-scale");
        RestoreSubtree.Click += (_, _) =>
        {
            ReleaseAutomaticStyle();
            _subtreeAnimation?.Dispose(); _subtreeAnimation = null;
            CompositionStatus.Text = "完整子树已恢复共享绘制；原树的可见性和模型透明度未改写。";
        };
        _decoration = new DrawingBorder { BorderBrush = new SolidColorBrush(Color.FromRgb(22, 119, 255)),
            BorderThickness = 1, CornerRadius = new CornerRadius(6), IsHitTestVisible = false };
        _adorner = new DrawingAdorner(CompositedButton) { Child = _decoration };
        CompositionAdornerScope.AdornerLayer.Add(_adorner);
        CompositedButton.Click += (_, _) => CompositionStatus.Text = "命中了显示位置的按钮；逻辑布局坐标未改写。";
        AnimatePresentation.Click += (_, _) => Animate();
        CancelPresentation.Click += (_, _) =>
        {
            foreach (var animation in _animations) animation.Dispose(); _animations.Clear();
            CompositionStatus.Text = "恢复动画开始前的值，没有覆盖绑定。";
        };
        PausePresentation.Click += (_, _) =>
        {
            if (Scene?.Compositor is { } compositor) { compositor.IsPaused = !compositor.IsPaused; CompositionStatus.Text = compositor.IsPaused ? "已暂停" : "继续"; }
        };
        AnimateLayout.Click += (_, _) =>
        {
            _layoutAnimation?.Dispose();
            if (Scene is { } scene)
            {
                var from = CompositedButton.LayoutRect.Width;
                CompositedButton.ClearValue(DrawingElement.WidthProperty);
                _layoutAnimation = scene.Animations.Start(CompositedButton, DrawingElement.WidthProperty,
                    new DrawingDoubleTimeline(from, from > 210 ? 200 : 260, TimeSpan.FromMilliseconds(600)));
            }
            CompositionStatus.Text = "Width 会参与 Measure/Arrange，仍使用 UI 布局动画。";
        };
        ChangeContent.Click += (_, _) => CompositedButton.Content = "内容版本 " + ++_contentVersion;
        ShowCompositionStats.Click += (_, _) =>
        {
            if (Scene is not { Compositor: { } compositor } scene) { CompositionStatus.Text = "等待表面挂载。"; return; }
            var caps = compositor.Capabilities;
            var independentDiagnostics = scene.GetRenderFeature<IRenderSurfaceIndependentCompositionDiagnosticsFeature>();
            CompositionStatus.Text = $"{caps.Backend}; direct={caps.DirectPresentation}; independent={caps.IndependentAnimations}; GPU={caps.GpuSurfaceImport}; " +
                $"native decoration={scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>()?.Backend ?? "unavailable"}; " +
                $"record/replay={scene.CompositionContentRecordCount}/{scene.CompositionContentReplayCount}; cache={scene.CompositionCacheBytes}; button OnDraw={CompositedButton.DrawCount}" +
                (independentDiagnostics is null ? "" : $"; native GPU ready={independentDiagnostics.IsReady}, presented={independentDiagnostics.PresentedFrames}, error={independentDiagnostics.RenderError?.Message ?? "none"}");
        };
        ShowGpuSurface.Click += (_, _) => ShowGpu();
        AnalyzeOffload.Click += (_, _) =>
        {
            var reports = CreateOffloadDiagnosticRules()
                .Select(rule => rule.Selector + " => " + DrawingAnimationOffloadPlan.Analyze(rule.Animations, _decoration,
                    CompositionContentRequirements.None, DrawingAnimationControlRequirements.PauseResume).Explanation);
            CompositionStatus.Text = string.Join("; ", reports) + "; 仅分析固定像素装饰声明，不卸载交互按钮或启动原生层。";
        };
        AnimateIndependent.Click += (_, _) => AnimateNativeDecoration();
        PublishDeclared.Click += (_, _) => PublishDeclaredDecoration();
        InvalidateDeclared.Click += (_, _) => _declaredAnimation?.Invalidate("发布方请求更新装饰像素。");
        CancelIndependent.Click += (_, _) => { ReleaseIndependent(); ReleaseDeclared(); };
        PauseIndependent.Click += (_, _) =>
        {
            if (_declaredAnimation is { IsDisposed: false } declared)
            { if (declared.IsPaused) declared.Resume(); else declared.Pause(); }
            if (_independentPlayback?.IsDisposed == false)
            {
                try
                {
                    if (_independentPaused) _independentPlayback.Resume(); else _independentPlayback.Pause();
                    _independentPaused = !_independentPaused;
                }
                catch (Exception error)
                {
                    try { ReleaseIndependent(); }
                    catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
                    FallbackIndependent(error.Message);
                }
            }
        };
        Unloaded += (_, _) => { ReleaseGpu(); ReleaseIndependent(); ReleaseDeclared(); ReleaseSubtree(); };
        Disposed += (_, _) =>
        {
            foreach (var animation in _animations) animation.Dispose(); _animations.Clear();
            _layoutAnimation?.Dispose(); ReleaseGpu(); ReleaseIndependent(); ReleaseDeclared();             ReleaseSubtree();         };
    }
    private void PublishSubtree()
    {
        if (Scene is not { SurfaceInfo: { } info } scene) { CompositionStatus.Text = "等待表面挂载。"; return; }
        ReleaseAutomaticStyle();
        ReleaseIndependent(); ReleaseDeclared(); _subtreeAnimation?.Dispose(); _subtreeAnimation = null;
        if (!ReferenceEquals(scene, _snapshotScene))
        {
            ReleaseSubtree(); _snapshotScene = scene;
            // Explicit final scene slot, not an arbitrary native insertion into the page.
            // Original descendants stay attached and use the very same drawing pipeline.
            AttachSnapshotScene(scene);
        }
        var declarations = CssDiagnosticRules().First(rule => rule.Animations.Count > 0).Animations;
        _subtreeAnimation = scene.Decorations.StartSubtree(_snapshotTree, declarations);
        _subtreeAnimation.StateChanged += SubtreeStateChanged; SubtreeStateChanged(_subtreeAnimation, EventArgs.Empty);
    }
    private void AttachSnapshotScene(DrawingScene scene)
    {
        scene.OverlayContent = _snapshotTree;
    }
    private void SubtreeStateChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _subtreeAnimation) && !IsDisposed && _subtreeAnimation is { } session)
            CompositionStatus.Text = $"完整子树 {session.State}; {session.Route}; {session.Reason}; 模型 Opacity={_snapshotTree.Opacity:0.##}";
    }
    private void ReleaseSubtree()
    {
        ReleaseAutomaticStyle();
        var session = _subtreeAnimation; _subtreeAnimation = null;
        if (session is not null) { session.StateChanged -= SubtreeStateChanged; session.Dispose(); }
        var scene = _snapshotScene; _snapshotScene = null;
        if (scene is not null && ReferenceEquals(scene.OverlayContent, _snapshotTree)) scene.OverlayContent = null;
    }
    private void ActivateAutomaticStyle(bool css, string? transformClass = null)
    {
        if (Scene is not { SurfaceInfo: { } } scene) { CompositionStatus.Text = "等待表面挂载。"; return; }
        ReleaseIndependent(); ReleaseDeclared(); ReleaseSubtree();
        _snapshotScene = scene; AttachSnapshotScene(scene);
        _snapshotTree.StyleClasses.Add(transformClass ?? (css ? "auto-css" : "auto-xaml"));
        var sheet = css ? RenderSampleComposition_PageStyle.Create() :
            Styles.OfType<DrawingStyles>().SelectMany(styles => styles.OfType<DrawingStyleSheet>())
                .First(candidate => candidate.Match(_snapshotTree).Count > 0);
        _automaticStyle = sheet.Attach(_snapshotTree);
        CompositionStatus.Text = $"{(css ? "CSS" : "XAML")} 选择器已激活。下个安全帧边界自动协商；点查看按钮读取实际状态。";

    }
    private void ReleaseAutomaticStyle()
    {
        _snapshotTree.StyleClasses.Remove("auto-css"); _snapshotTree.StyleClasses.Remove("auto-xaml");
        _snapshotTree.StyleClasses.Remove("transform-translation"); _snapshotTree.StyleClasses.Remove("transform-scale");
        var styles = _automaticStyle; _automaticStyle = null; styles?.Dispose();
    }
    private static IEnumerable<DrawingStyleRule> CssDiagnosticRules()
    {
        foreach (var rule in RenderSampleComposition_PageStyle.Create().Rules)
        {
            var declarations = rule.CssMotion?.CreatePlaybackDeclarations() ?? rule.Animations;
            if (declarations.Count > 0)
                yield return new DrawingStyleRule(rule.Selector, rule.Setters, rule.Priority, rule.Variables, declarations);
        }
    }
    /// <summary>Actual build-generated XAML and scoped CSS IR; never activates diagnostic classes.</summary>
    public IReadOnlyList<DrawingStyleRule> CreateOffloadDiagnosticRules()
        => Styles.OfType<DrawingStyles>().SelectMany(styles => styles.OfType<DrawingStyleSheet>())
            .SelectMany(sheet => sheet.Rules).Concat(CssDiagnosticRules())
            .Where(rule => rule.Animations.Count > 0 && !rule.Setters.Any(setter =>
                ReferenceEquals(setter.Property, DrawingComposition.PreferNativeStyleAnimationsProperty))).ToArray();
    /// <summary>Same statically generated transform declarations on every platform.</summary>
    public IReadOnlyList<DrawingStyleRule> CreateTransformDiagnosticRules()
        => Styles.OfType<DrawingStyles>().SelectMany(styles => styles.OfType<DrawingStyleSheet>())
            .SelectMany(sheet => sheet.Rules).Concat(CssDiagnosticRules())
            .Where(rule => rule.Animations.Count == 1 &&
                ReferenceEquals(rule.Animations[0].Property, DrawingElement.RenderTransformProperty)).ToArray();
    private void PublishDeclaredDecoration()
    {
        var scene = Scene;
        if (scene?.SurfaceInfo is null) { CompositionStatus.Text = "等待表面挂载。"; return; }
        ReleaseDeclared();
        // This is the actual generated finite CSS rule; the diagnostic class is never activated.
        var declarations = CssDiagnosticRules().First(rule => rule.Animations.Count > 0).Animations;
        // Explicit surface overlay, NOT a snapshot replacing the adorned button/tree slot.
        var publication = new DrawingCompositionPublication(new Rect(20, 90, 180, 60), new Rect(0, 0, 180, 60),
            DrawingCompositionPlacement.SurfaceOverlay, DrawingCompositionSnapshotGuarantees.FixedDecoration);
        _declaredAnimation = scene.Decorations.Start(_decoration, declarations, publication,
            context => context.FillRectangle(new Rect(0, 0, 180, 60), Color.FromRgb(22, 119, 255)));
        _declaredAnimation.StateChanged += DeclaredStateChanged;
        UpdateDeclaredStatus();
    }
    private void DeclaredStateChanged(object? sender, EventArgs e)
    { if (ReferenceEquals(sender, _declaredAnimation) && !IsDisposed) UpdateDeclaredStatus(); }
    private void UpdateDeclaredStatus()
    {
        if (_declaredAnimation is not { } playback) return;
        CompositionStatus.Text = playback.State switch
        {
            DrawingDecorationState.Native => "CSS 线性声明已发布为固定装饰层；框架管理原生槽、撤销和按进度回退。",
            DrawingDecorationState.Shared => "CSS 声明已回退共享场景动画：" + playback.Reason,
            DrawingDecorationState.Suppressed => "CSS 装饰发布已撤销，保留现有属性贡献：" + playback.Reason,
            _ => "框架已释放 CSS 装饰动画：" + playback.Reason
        };
    }
    private void ReleaseDeclared()
    {
        var playback = _declaredAnimation; _declaredAnimation = null;
        if (playback is not null) { playback.StateChanged -= DeclaredStateChanged; playback.Dispose(); }
    }
    private void AnimateNativeDecoration()
    {
        var scene = Scene;
        if (scene is null) { CompositionStatus.Text = "等待表面挂载。"; return; }
        try
        {
            ReleaseIndependent();
            var feature = scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>();
            var diagnostics = scene.GetRenderFeature<IRenderSurfaceIndependentCompositionDiagnosticsFeature>();
            // Query the alternative only if independent execution cannot satisfy this group;
            // Android may still be asynchronously creating its separate GPU target.
            var animations = new[]
            {
                new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 90,
                    TimeSpan.FromSeconds(2), CompositionEasing.EaseInOut, iterationCount: 3, autoReverse: true),
                new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .35,
                    TimeSpan.FromSeconds(2), CompositionEasing.EaseInOut, iterationCount: 3, autoReverse: true)
            };
            var selection = IndependentCompositionSelection.Select(feature, null, animations,
                requiredFeatures: IndependentCompositionAnimationFeatures.PauseResume, diagnostics: diagnostics);
            if (selection.Route == IndependentCompositionRoute.Shared)
                selection = IndependentCompositionSelection.Select(feature,
                    scene.GetRenderFeature<IRenderSurfaceNativeCompositionFeature>(), animations,
                    requiredFeatures: IndependentCompositionAnimationFeatures.PauseResume, diagnostics: diagnostics);
            // Surface-relative, noninteractive diagnostic decoration, not an offloaded button.
            Action<IDrawingContext> painter = context =>
            {
                context.FillRectangle(new Rect(0, 0, 180, 60), Color.FromRgb(22, 119, 255));
            };
            if (!selection.TryStart(new Rect(20, 20, 180, 60), painter, out _independentPlayback, out var failure))
            { FallbackIndependent(failure?.Message ?? selection.Reason); return; }
            CompositionStatus.Text = $"{selection.Backend}：装饰层不请求逐帧自绘。" +
                (selection.Route == IndependentCompositionRoute.NativeUiThread ? "原生动画仍依赖 UI Looper，并非独立合成线程。" : "由已声明的独立后端执行。") + "按钮命中、布局和绑定仍由共享路径处理。";
            _independentPlayback!.Completed += IndependentCompleted;
            // A backend may finish synchronously before TryStart returns.
            if (_independentPlayback.IsCompleted) IndependentCompleted(_independentPlayback, EventArgs.Empty);
        }
        catch (Exception error) { FallbackIndependent(error.Message); }
    }
    private void FallbackIndependent(string reason)
    { Animate(); CompositionStatus.Text = "已回退共享场景 UI 时钟动画：" + reason; }
    private void ReleaseIndependent()
    {
        var playback = _independentPlayback; _independentPlayback = null; _independentPaused = false;
        if (playback is not null) { playback.Completed -= IndependentCompleted; playback.Dispose(); }
    }
    private void IndependentCompleted(object? sender, EventArgs args)
    {
        if (!ReferenceEquals(sender, _independentPlayback)) return;
        try { ReleaseIndependent(); CompositionStatus.Text = "原生装饰动画已完成，临时图层及动画资源已移除。"; }
        catch (Exception error) { CompositionStatus.Text = "原生装饰层清理失败：" + error.Message; }
    }
    private DrawingScene? Scene
    {
        get { for (IDrawingElement? node = this; node is not null; node = node.VisualParent) if (node is DrawingScene scene) return scene; return null; }
    }
    private void Animate()
    {
        var visual = DrawingComposition.TryGetElementVisual(CompositedButton);
        if (visual is null) { CompositionStatus.Text = "等待表面挂载。"; return; }
        _animations.RemoveAll(handle => handle.IsCanceled);
        _alternate = !_alternate;
        using var update = visual.Compositor.BeginUpdate();
        Start(CompositionVisual.OffsetXProperty, _alternate ? 70 : 0);
        Start(CompositionVisual.OffsetYProperty, _alternate ? 46 : 0);
        Start(CompositionVisual.ScaleXProperty, _alternate ? 0.9 : 1);
        Start(CompositionVisual.ScaleYProperty, _alternate ? 0.9 : 1);
        Start(CompositionVisual.OpacityProperty, _alternate ? 0.65 : 1);
        CompositionStatus.Text = "保留内容；显示动画不写 Width/Margin/Opacity 的绑定值。运行中再次点击可重定向。";
        void Start(CompositionProperty<double> property, double target)
        {
            using var animation = visual.Compositor.CreateDoubleKeyFrameAnimation();
            animation.Duration = TimeSpan.FromMilliseconds(900); animation.Easing = CompositionEasing.EaseInOut;
            animation.HoldFinalValue = true; animation.InsertKeyFrame(1, target);
            _animations.Add(visual.StartAnimation(property, animation));
        }
    }
    private void ShowGpu()
    {
        ReleaseGpu();
        var scene = Scene;
        var device = scene?.GetRenderFeature<IRenderSurfaceGpuFeature>();
        if (device is null || GpuDiagnosticProducerFactory is null)
        { CompositionStatus.Text = "当前后端不提供 GPU 表面导入；共享/Skia CPU 路径仍可使用 2D 保留绘制。"; return; }
        var visual = DrawingComposition.GetElementVisual(GpuSurfaceSlot);
        var producer = GpuDiagnosticProducerFactory();
        try
        {
            producer.Attach(device);
            producer.Resize(new RenderSurfaceInfo(new Size(120, 60), 240, 120, 2, visual.Compositor.Generation));
            var surface = producer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
            var gpu = visual.Compositor.CreateGpuSurfaceVisual();
            gpu.PublishBounds(new Rect(4, 4, 120, 60)); gpu.Surface = surface;
            DrawingComposition.SetChildVisual(GpuSurfaceSlot, gpu); gpu.NotifyFrameAvailable();
            _gpuProducer = producer; _gpuVisual = gpu;
            CompositionStatus.Text = "GPU 生产 → 发布 → 同设备导入；没有真实 3D 引擎，也没有跨平台零拷贝承诺。";
        }
        catch { producer.Dispose(); throw; }
    }
    private void ReleaseGpu()
    { _gpuVisual?.Dispose(); _gpuVisual = null; _gpuProducer?.Dispose(); _gpuProducer = null; }
}

public sealed class CompositionCounterButton : DrawingButton
{
    public long DrawCount { get; private set; }
    protected override void OnDraw(IDrawingContext context) { DrawCount++; base.OnDraw(context); }
}
