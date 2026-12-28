# TransitionContentControl 页面切换

`DrawingTransitionContentControl` 在 `Content` 改变时播放页面切换动画。它只负责内容投影和动效，
不管理路由、缓存、历史栈或页面异步加载。

Core 声明 `IDrawingTransitionContentControl`、`DrawingPageTransition` 和 `IDrawingTransitionLayer`；
控件和 `DrawingTransitionLayer` 位于 DrawControls，默认模板位于可选的 DrawControls.Styles。

## 使用

```csharp
var host = new DrawingTransitionContentControl
{
    PageTransition = DrawingPageTransition.Slide,
    SlideEffect = DrawingSlideNavigationTransitionEffect.FromRight,
    TransitionDuration = TimeSpan.FromMilliseconds(320)
};
// 使用应用已安装的控件主题，或者显式提供 Template。
host.Content = home;
host.IsTransitionReversed = false;
host.Content = details; // 下一次布局完成后开始进入动画。
host.IsTransitionReversed = true;
host.Content = home;
```

`PageTransition` 支持 None、Fade、Entrance、Slide、Drill、Flip、FlipVertical。
Flip 和 FlipVertical 分别绕垂直轴和水平轴翻页：旧页向中线收拢，新页再展开。它们用该方向上的缩放绘制，没有透视。
None 或零时长直接切换，可用于减少动效；默认 Entrance、320ms。
`SlideEffect` 选择滑入边缘，可选 FromRight、FromLeft、FromBottom；`IsTransitionReversed` 使用返回方向的动画。
可调用 `PauseTransition`、`ResumeTransition`、`CompleteTransition`。
`IsTransitioning` / `IsTransitionPaused` 为只读状态；`TransitionCompleted` 在自然完成、
显式完成或尺寸变化完成当前动效后触发。替换内容、改变策略、卸载和销毁静默取消，
避免旧导航通知污染新页面。事件不是导航完成或历史栈通知。

```xml
<DrawingTransitionContentControl xmlns="urn:mxui:drawing"
    PageTransition="Slide" SlideEffect="FromLeft" TransitionDuration="00:00:00.320" Padding="16">
  <DrawingTextBlock Text="当前页" />
</DrawingTransitionContentControl>
```

CSS 中边缘可以写 `FromLeft` 或 `from-left`：

```css
DrawingTransitionContentControl {
    page-transition: slide;
    slide-effect: from-left;
    transition-duration: time-span(00:00:00.320);
    is-transition-reversed: false;
}
```

XAML/CSS 在构建时生成强类型属性赋值、枚举和模板工厂，不增加运行期反射或动态代码。未知边缘会使构建失败，代码中的非法枚举值会被拒绝。

`DrawingNavigationView` 继承此控件，自动使用相同的策略与返回方向。

## 双页切换

默认模板含有 `PART_OutgoingPresenter` 退场部件，类型为 `IDrawingTransitionLayer`，默认实现是 `DrawingTransitionLayer`。
旧页的投影移交给退场层，到整个切换完成后才解绑；不会重新构建旧页，也不生成离屏截图。

- Slide：使用当前视口的完整宽度或高度同步推移。旧页从原位移出，新页从相反侧移入，两者使用同一曲线与时长，过程中保持不透明；返回时方向反转。
- Fade：旧页淡出，新页淡入。
- Entrance / Drill：旧页完成相应的位移/缩放和淡出。

退场层始终禁止输入，移交时原焦点和捕获失效，并保留旧页的数据上下文。
全局关闭动效、减少动效、策略改变、模板切换、尺寸变化、卸载或 Dispose 会撤销动画并清理退场内容。
快速 A/B/A 切换可以重新使用尚在退场的借用页面。

自定义模板可以直接使用 `DrawingTransitionLayer`，或自行实现 `IDrawingTransitionLayer`，无需引用 Styles。
**没有退场部件的模板只播放新页入场，旧页立即脱离。**

## 动画参数

没有退场部件时，入场动画如下：

| 配置 | 前进入场 | 返回入场 |
| --- | --- | --- |
| Entrance | 从下方 140 DIP 上滑并淡入 | 原位淡入 |
| Slide / FromRight（默认边缘） | 从右侧 200 DIP 滑入 | 从左侧 150 DIP 滑入 |
| Slide / FromLeft | 从左侧 200 DIP 滑入 | 从右侧 150 DIP 滑入 |
| Slide / FromBottom | 从下方 200 DIP 滑入 | 原位淡入 |
| Drill | 从 0.94 倍放大至原尺寸 | 从 1.06 倍缩小至原尺寸 |
| Fade / None | 原位淡入 / 立即切换 | 原位淡入 / 立即切换 |

有退场部件时，Slide 的距离改为视口的完整宽度或高度，其余位移和缩放幅度相同。

位移和前进缩放使用 cubic-bezier(0.1, 0.9, 0.2, 1)，返回 Drill 使用 cubic-bezier(0.12, 0, 0, 1)，
透明度使用 cubic-bezier(0.17, 0.17, 0, 1)。滑动与入场的淡入在前 1/3 完成，前进 Drill 为 40%、返回 Drill 为 90%；
返回 Entrance、返回底部 Slide 与 Fade 为全程。淡入提前结束时，位移和缩放继续到整组结束。

进入效果和导航方向参考 WinUI 的 [Page transitions](https://learn.microsoft.com/en-us/windows/apps/develop/motion/page-transitions)
与 [SlideNavigationTransitionEffect](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.animation.slidenavigationtransitioneffect?view=windows-app-sdk-1.8)，
时序按总时长归一化，不是 WinUI 原生时间轴的逐帧复刻。

## 生命周期与语义

- 只动画共享 Composition 的显示值，不改页面模型 Opacity、RenderTransform、可见性、布局或绑定；
  取消时恢复原有显示值，中心点只在由本控件改动且尚未被外部替换时恢复。
- 借用的 IDrawingElement 页面不由控件 Dispose，切换完成后只解绑；模板工厂生成的旧页在切换完成后释放。
  `DrawingNavigationView` 对已淘汰的工厂页面也延后到退场结束才 Dispose。
  可以保存两个页面并切换 Content，也可以配合 ContentTemplate 使用数据。
- 初始呈现、无宿主或隐藏时不播放；同帧多个内容赋值只呈现最新页。
  连续切换先撤销旧组，暂停/继续只操作自身句柄，不停止其他 Composition 动画。
- 模板替换、数据模板资源刷新、变更策略、隐藏、卸载、销毁、表面/DPI/代际变更都会撤销动画；
  动画中尺寸变化先稳定显示当前页。重新挂载不会重播过时动画。
- 命中和无障碍边界沿共享 Composition 的实际位置；旧页脱离时由场景清理焦点/捕获。
  **若希望焦点保持在导航栏，导航逻辑应先转移焦点。**

## 示例

共享示例「导航 / TransitionContentControl」提供各种切换方式、前进/返回、160/320/600ms、暂停/继续/完成和减少动效。
「高级 / Composition 页面切换」用于低层 Composition 对比。
