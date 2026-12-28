using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.RenderSample;

public enum RenderSamplePageTransition { Entrance, Slide, Drill, Suppress }

/// <summary>WinUI-inspired incoming-page transitions, using the shared interactive composition tree.
/// Not a Frame implementation, connected animation, or native fixed-pixel publication.</summary>
public partial class RenderSamplePageTransitions
{
    private readonly List<CompositionAnimationHandle> _animations = new();
    private readonly List<int> _history = new();
    private CompositionAnimationHandle? _completion;
    private EventHandler? _completed;
    private long _revision;
    private int _detailsClicks;
    public int CurrentPage { get; private set; }
    public int BackStackCount => _history.Count;
    public RenderSamplePageTransition Transition { get; private set; }
    public bool IsTransitioning => _animations.Any(animation => !animation.IsCanceled && !animation.IsCompleted);
    public bool IsTransitionPaused => IsTransitioning && _animations.All(animation => animation.IsPaused);
    public int ActiveAnimationCount => _animations.Count(animation => !animation.IsCanceled && !animation.IsCompleted);

    public RenderSamplePageTransitions()
    {
        InitializeModule();
        EntranceMode.Click += (_, _) => SelectTransition(RenderSamplePageTransition.Entrance);
        SlideMode.Click += (_, _) => SelectTransition(RenderSamplePageTransition.Slide);
        DrillMode.Click += (_, _) => SelectTransition(RenderSamplePageTransition.Drill);
        SuppressMode.Click += (_, _) => SelectTransition(RenderSamplePageTransition.Suppress);
        FirstPage.Click += (_, _) => NavigateTo(0);
        NextPage.Click += (_, _) => NavigateTo(1);
        OpenDetails.Click += (_, _) => NavigateTo(1);
        BackPage.Click += (_, _) => GoBack();
        DetailsAction.Click += (_, _) => DetailsAction.Content = "详情操作：" + ++_detailsClicks;
        PauseTransition.Click += (_, _) =>
        {
            if (!IsTransitioning) return;
            var resume = IsTransitionPaused;
            foreach (var animation in _animations.Where(item => !item.IsCanceled && !item.IsCompleted))
                if (resume) animation.Resume(); else animation.Pause();
            TransitionStatus.Text = resume ? "继续共享页面动画。" : "当前切换已暂停；其他 Composition 动画不受影响。";
        };
        FinishTransition.Click += (_, _) => FinishPlayback("当前页面已稳定显示。", true);
        ResetNavigation.Click += (_, _) =>
        {
            FinishPlayback(null, true); _history.Clear(); CurrentPage = 0; ShowCurrentPage();
            TransitionStatus.Text = "已回到首页并清空历史；详情操作计数保留。";
        };
        PageViewport.SizeChanged += (_, _) => FinishPlayback("视口变化：完成当前切换，按新尺寸绘制当前页。", true);
        Unloaded += (_, _) => FinishPlayback(null, true);
        Disposed += (_, _) => FinishPlayback(null, false);
    }

    public void SelectTransition(RenderSamplePageTransition transition)
    {
        if (!Enum.IsDefined(transition)) throw new ArgumentOutOfRangeException(nameof(transition));
        if (IsDisposed) return;
        FinishPlayback(null, true); Transition = transition;
        ModeDescription.Text = transition switch
        {
            RenderSamplePageTransition.Entrance => "当前：进入 · 上滑 + 淡入",
            RenderSamplePageTransition.Slide => "当前：同级滑动 · 前进 / 返回方向相反",
            RenderSamplePageTransition.Drill => "当前：深入 · 中心缩放 + 淡入，返回反向",
            _ => "当前：无动画 · 直接切换（也可用于减少动效）"
        };
    }

    public bool NavigateTo(int page)
    {
        if (page is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(page));
        if (IsDisposed || page == CurrentPage) return false;
        if (_history.Count == 32) _history.RemoveAt(0);
        _history.Add(CurrentPage);
        SwitchPage(page, back: false); return true;
    }
    public bool GoBack()
    {
        if (IsDisposed || _history.Count == 0) return false;
        var page = _history[^1]; _history.RemoveAt(_history.Count - 1);
        SwitchPage(page, back: true); return true;
    }
    private void SwitchPage(int page, bool back)
    {
        FinishPlayback(null, true);
        var direction = page > CurrentPage ? 1 : -1;
        var outgoing = CurrentPage == 0 ? OverviewPage : DetailsPage;
        // Keep keyboard focus on a stable toolbar, not a hidden outgoing descendant.
        if (DrawingFocus.IsFocusWithin(outgoing)) NextPage.Focus();
        CurrentPage = page; ShowCurrentPage();
        // Both pages fill PageViewport. Its already-arranged local size defines
        // the pivot even before the newly visible page's next layout frame.
        var incoming = page == 0 ? OverviewPage : DetailsPage;
        if (Transition == RenderSamplePageTransition.Suppress || PageViewport.LayoutRect.IsEmpty)
        { TransitionStatus.Text = "直接显示当前页；无动画或共享表面尚未挂载。"; return; }
        var visual = DrawingComposition.TryGetElementVisual(incoming);
        if (visual is null) { TransitionStatus.Text = "共享表面尚未挂载：直接显示当前页。"; return; }
        using var update = visual.Compositor.BeginUpdate();
        try
        {
            visual.CenterPoint = new Point(PageViewport.LayoutRect.Width / 2, PageViewport.LayoutRect.Height / 2);
            var duration = TimeSpan.FromMilliseconds(320);
            void Animate(CompositionProperty<double> property, double from, double to)
            {
                using var animation = visual.Compositor.CreateDoubleKeyFrameAnimation();
                animation.Duration = duration; animation.Easing = CompositionEasing.EaseOut;
                animation.InsertKeyFrame(0, from); animation.InsertKeyFrame(1, to);
                _animations.Add(visual.StartAnimation(property, animation));
            }
            switch (Transition)
            {
                case RenderSamplePageTransition.Entrance: Animate(CompositionVisual.OffsetYProperty, 28, 0); break;
                case RenderSamplePageTransition.Slide: Animate(CompositionVisual.OffsetXProperty, direction * 64, 0); break;
                case RenderSamplePageTransition.Drill:
                    var scale = back ? 1.08 : .92;
                    Animate(CompositionVisual.ScaleXProperty, scale, 1); Animate(CompositionVisual.ScaleYProperty, scale, 1); break;
            }
            Animate(CompositionVisual.OpacityProperty, 0, 1);
            var revision = _revision; _completion = _animations[^1];
            _completed = (_, _) =>
            {
                if (!IsDisposed && revision == _revision)
                    FinishPlayback("切换完成：当前页可交互；布局、模型透明度和绑定未改写。", true);
            };
            _completion.Completed += _completed;
            TransitionStatus.Text = $"{Transition} · {(back ? "返回" : "前进")} · 320ms，共享 Composition；可快速切换。";
        }
        catch (Exception error)
        {
            FinishPlayback(null, true);
            TransitionStatus.Text = "动画不可用，已直接显示当前页：" + error.Message;
        }
    }
    private void ShowCurrentPage()
    {
        OverviewPage.IsVisible = CurrentPage == 0; DetailsPage.IsVisible = CurrentPage == 1;
        BackPage.IsEnabled = _history.Count > 0;
    }
    private void FinishPlayback(string? status, bool restore)
    {
        _revision++;
        if (_completion is { } completion && _completed is { } completed) completion.Completed -= completed;
        _completion = null; _completed = null;
        var animations = _animations.ToArray(); _animations.Clear();
        foreach (var animation in animations) animation.Dispose();
        if (restore && !IsDisposed)
        {
            ShowCurrentPage();
            if (status is not null && animations.Length > 0) TransitionStatus.Text = status;
        }
    }
    // Detach releases callbacks even if the surface's compositor was already disposed.
    protected override void OnReleaseDrawingResources() { FinishPlayback(null, true); base.OnReleaseDrawingResources(); }
}
