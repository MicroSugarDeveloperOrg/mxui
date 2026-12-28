using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleTransitionContent
{
    private readonly DrawingStack[] _pages = new DrawingStack[2];
    private int _page, _mode, _speed = 1;
    private bool _reduced;
    private static readonly (DrawingPageTransition Transition, DrawingSlideNavigationTransitionEffect Edge, string Label)[] Modes =
    [
        (DrawingPageTransition.Entrance, DrawingSlideNavigationTransitionEffect.FromRight, "Entrance · 入场"),
        (DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromLeft, "Slide · 从左侧"),
        (DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromRight, "Slide · 从右侧"),
        (DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromBottom, "Slide · 从底部"),
        (DrawingPageTransition.Drill, DrawingSlideNavigationTransitionEffect.FromRight, "Drill · 深入 / 返回"),
        (DrawingPageTransition.Fade, DrawingSlideNavigationTransitionEffect.FromRight, "Fade · 淡入"),
        (DrawingPageTransition.None, DrawingSlideNavigationTransitionEffect.FromRight, "Suppress · 无动画")
    ];
    private static readonly int[] Durations = [160, 320, 600];
    public RenderSampleTransitionContent()
    {
        InitializeModule();
        for (var i = 0; i < _pages.Length; i++)
        {
            var page = _pages[i] = new DrawingStack { Spacing = 16 };
            page.Children.Add(new DrawingTextBlock { Text = i == 0 ? "首页" : "详情页", FontSize = 24, Foreground = Brushes.Blue });
            page.Children.Add(new DrawingTextBlock { Text = "原生入口不传递页面；这里完全复用共享控件的 Content、模板和 Composition。", Wrapping = MicroSugar.Mxui.Rendering.TextLayoutWrapping.Wrap });
            var action = new DrawingButton { Content = "当前页交互按钮" }; var clicks = 0;
            action.Click += (_, _) => action.Content = "当前页点击次数：" + ++clicks;
            page.Children.Add(action);
        }
        PageHost.Content = _pages[0];
        Previous.Click += (_, _) => Navigate(0);
        Next.Click += (_, _) => Navigate(1);
        ChangeMode.Click += (_, _) => { _mode = (_mode + 1) % Modes.Length; ApplyMode(); };
        var selectors = new[] { EntranceMode, LeftSlideMode, RightSlideMode, BottomSlideMode, DrillMode, FadeMode, SuppressMode };
        for (var index = 0; index < selectors.Length; index++)
        { var mode = index; selectors[index].Click += (_, _) => { _mode = mode; ApplyMode(); }; }
        PreviewForward.Click += (_, _) => Navigate(1 - _page, false);
        PreviewBack.Click += (_, _) => Navigate(1 - _page, true);
        ChangeDuration.Click += (_, _) =>
        {
            _speed = (_speed + 1) % Durations.Length;
            PageHost.TransitionDuration = TimeSpan.FromMilliseconds(Durations[_speed]);
            ChangeDuration.Content = "时长：" + Durations[_speed] + "ms"; ShowStatus();
        };
        ReduceMotion.Click += (_, _) => { _reduced = !_reduced; ReduceMotion.Content = "减少动效：" + (_reduced ? "开" : "关"); ApplyMode(); };
        Pause.Click += (_, _) => { if (PageHost.IsTransitionPaused) PageHost.ResumeTransition(); else PageHost.PauseTransition(); };
        Finish.Click += (_, _) => PageHost.CompleteTransition();
        PageHost.TransitionCompleted += (_, _) => ShowStatus();
        ApplyMode();
    }
    private void Navigate(int page, bool? reversed = null)
    {
        if (page == _page) return;
        if (DrawingFocus.IsFocusWithin(_pages[_page])) (page == 0 ? Previous : Next).Focus();
        PageHost.IsTransitionReversed = reversed ?? page < _page;
        _page = page; PageHost.Content = _pages[page]; ShowStatus();
    }
    private void ApplyMode()
    {
        PageHost.PageTransition = _reduced ? DrawingPageTransition.None : Modes[_mode].Transition;
        PageHost.SlideEffect = Modes[_mode].Edge; ShowStatus();
    }
    private void ShowStatus() => Status.Text = (_page == 0 ? "首页" : "详情页") + " · " +
        (_reduced ? "减少动效 · 无动画" : Modes[_mode].Label) + " · " +
        (PageHost.IsTransitionReversed ? "返回" : "前进") + " · " + Durations[_speed] + "ms";
}
