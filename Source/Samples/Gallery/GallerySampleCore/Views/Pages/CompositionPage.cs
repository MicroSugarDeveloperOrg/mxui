using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.GallerySample;

public partial class CompositionPage
{
    private string? _activeClass;
    private string _activeContentClass = "composition-primary";
    private string _activeSecondaryContentClass = "composition-secondary";
    private string _springClass = "composition-spring";
    private static readonly BindableProperty<CompositionPage, string> SpringSelectionProperty =
        BindableProperty<CompositionPage, string>.Create("SpringSelection", "composition-spring", propertyChanged: static (page, _, value) =>
        { page.NativeSpringTarget.StyleClasses.Remove(page._springClass); page.NativeSpringTarget.StyleClasses.Add(value); page._springClass = value; });
    private static readonly BindableProperty<CompositionPage, string> ContentSelectionProperty =
        BindableProperty<CompositionPage, string>.Create("ContentSelection", "composition-primary",
            propertyChanged: static (page, _, value) => page.ApplyContentSelection(value));
    private static readonly BindableProperty<CompositionPage, string> AnimationSelectionProperty =
        BindableProperty<CompositionPage, string>.Create("AnimationSelection", "composition-target",
            propertyChanged: static (page, _, value) => page.ApplySelection(value));
    public CompositionPage(CompositionPageViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeModule();
        AddMixedDrawing();
        ConnectedHost.Child = new ConnectedAnimationExample();
        // Classes is a collection, so project the selection through a typed view binding.
        // Binding subscriptions and animation lifetime remain framework-owned.
        this[!AnimationSelectionProperty] = TypedBinding.Create(viewModel, static model => model.AnimationClasses, nameof(viewModel.AnimationClasses));
        this[!ContentSelectionProperty] = TypedBinding.Create(viewModel, static model => model.ContentClasses, nameof(viewModel.ContentClasses));
        this[!SpringSelectionProperty] = TypedBinding.Create(viewModel, static model => model.SpringClasses, nameof(viewModel.SpringClasses));
        viewModel.ReadDiagnostics = () => Describe("装饰图形", AnimationTarget) + "\n" + Describe("真实按钮", InteractiveTarget) + "\n" + Describe("移动编辑器", EditorMotionTarget) +
            "\n样式弹簧：" + (DrawingComposition.GetTransitionDispatch(NativeSpringTarget, DrawingElement.OpacityProperty)?.Reason ?? "尚未切换目标") +
            "\n惯性滚动：" + (IndependentScrollTarget.IsIndependentScrollActive ? "Independent；" : "Shared / Stopped；") + (IndependentScrollTarget.IndependentScrollReason ?? "尚未触摸拖动") + DescribeClock();
    }
    private void AddMixedDrawing()
    {
        var palette = new MixedPalette { Width = 218, Height = 50, ZIndex = -1 };
        var presses = 0;
        palette.PointerPressed += (_, args) =>
        {
            if (args.Device == PointerDeviceType.Mouse && args.Button != MouseButton.Left) return;
            MixedStatus.Text = $"自绘命中 {++presses} 次";
            args.Handled = true;
        };
        MixedSurface.Children.Insert(0, palette);
        var popup = new DrawingPopup
        {
            PlacementTarget = MixedTrigger,
            TakesFocusFromNativeControl = true,
            Content = new DrawingButton { Content = "弹层内按钮", Width = 132 }
        };
        MixedTrigger.LogicalOnlyChildren.Add(popup);
        MixedTrigger.Command = new Command(() => popup.IsOpen = !popup.IsOpen);
    }

    private sealed class MixedPalette : DrawingElement
    {
        protected override void OnDraw(IDrawingContext context)
        {
            context.FillRectangle(new Rect(-30, 0, 245, 46), Color.FromRgb(14, 130, 112));
            context.FillRectangle(new Rect(12, 10, 32, 26), Color.FromRgb(245, 193, 74));
        }
    }

    private string DescribeClock() => VisualRoot is DrawingScene scene && scene.GetRenderFeature<IRenderSurfaceFrameClockFeature>() is { } clock
        ? $"\n宿主帧源：{clock.FrameClock}；刷新同步：{clock.IsDisplaySynchronized}" + (clock.SynchronizationError is { } error ? "；" + error.Message : "")
        : "\n宿主未提供帧源诊断；不据此推断独立动画能力。";
    private void ApplySelection(string selection)
    {
        if (_activeClass is not null)
        {
            AnimationTarget.StyleClasses.Remove(_activeClass);
            InteractiveTarget.StyleClasses.Remove(_activeClass);
            EditorMotionTarget.StyleClasses.Remove(_activeClass);
        }
        _activeClass = selection.Split(' ').FirstOrDefault(name => name.StartsWith("motion-", StringComparison.Ordinal));
        if (_activeClass is not null)
        {
            if (!selection.Contains("editor-only"))
            { AnimationTarget.StyleClasses.Add(_activeClass); InteractiveTarget.StyleClasses.Add(_activeClass); }
            EditorMotionTarget.StyleClasses.Add(_activeClass);
        }
    }
    private void ApplyContentSelection(string selection)
    {
        if (_activeContentClass == selection) return;
        ContentTarget.StyleClasses.Remove(_activeContentClass);
        ContentTarget.StyleClasses.Add(selection); _activeContentClass = selection;
        var secondary = selection == "composition-primary" ? "composition-secondary" : "composition-primary";
        SecondaryContentTarget.StyleClasses.Remove(_activeSecondaryContentClass);
        SecondaryContentTarget.StyleClasses.Add(secondary); _activeSecondaryContentClass = secondary;
    }
    private static string Describe(string label, DrawingControl target)
        => (DrawingComposition.GetPresentedGeometry(target) is { } sample ? $"采样 {sample.Source}；帧 {sample.Frame}；内容 v{sample.ContentVersion}\n" : "") +
            (DrawingComposition.GetStyleAnimationDispatch(target) is { } info
            ? $"{label}：请求 {info.Mode}；{info.State} / {(info.State == DrawingDecorationState.Rejected ? "未播放，无共享回退" : info.Route.ToString())}；{info.Reason}" +
                (info.LastError is { } error ? $"；{error.Message}" : "")
            : $"{label}：请求 {DrawingComposition.GetAnimationMode(target)}；未建立独立分派或未激活动画。");
}
