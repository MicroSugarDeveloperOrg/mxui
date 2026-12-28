# Carousel 走马灯与 Expander 折叠面板

设计样式和交互语义参考 [Ant Design Carousel](https://ant.design/components/carousel/) 与
[Collapse](https://ant.design/components/collapse/)，绑定、命令、模板、场景帧时钟及动效开关使用 Mxui 自身的机制。

## Carousel

`DrawingCarousel` 使用单选模型，空源时 `SelectedIndex=-1`，非空源始终选择一项。
支持 `ItemsSource`、集合通知、`ItemTemplate`、普通 ViewModel 的静态类型绑定，以及双向 `SelectedIndex` / `SelectedItem`。
条目属性变化由模板内 `TypedBinding` 订阅，不通过反射读取业务模型。

| 属性或命令 | 默认值 / 行为 |
| --- | --- |
| `IsInfinite` | true，前后循环；false 时边界命令禁用 |
| `NextCommand` / `PreviousCommand` / `GoToCommand` | 公共 ICommand；GoTo 参数为源索引，空参数和错误参数安全拒绝 |
| `NavigateCommand` | 可选业务命令，以目标源索引检查 CanExecute，再执行；手动、自动、语义导航共用 |
| `AutoPlay` / `AutoPlayInterval` | false / 3 秒；至少 100ms |
| `PauseOnHover` / `PauseOnFocus` | true / true |
| `ShowDots` / `ShowArrows` | true / false；不足两页时导航隐藏 |
| `DotPlacement` | Bottom，可选 Top / Bottom / Start / End，逻辑方位支持 RTL |
| `Orientation` | Horizontal，可设 Vertical；独立于指示条方位 |
| `AdaptiveHeight` | false，取全部页面的最大自然高度；true 取当前页高度 |
| `AutoPlayProgress` | 只读、可绑定，0～1 |

直接修改绑定源的 SelectedIndex / SelectedItem 是模型状态同步，不通过 NavigateCommand 再次执行业务操作。
所有页面均以独立的生成容器呈现并保留条目内状态；这是面向有限页数的走马灯，不是大规模列表虚拟化。
源增删或模板替换会重新生成页面容器，不承诺保存被重建页面的局部 UI 状态。

样式层提供 `CarouselAssist.Effect`（Scroll / Fade）、`CarouselAssist.Duration`（500ms）及 `CarouselAssist.ShowProgress`。
指示条采用 16×3、当前项 24×3、间距 4 的设计尺寸，点击区域放大；箭头、圆角裁剪、进度和切换曲线均位于 Styles。

Scroll 在同一时刻绘制旧页退出和新页进入。内部轨道必须 `ClipToBounds=False`，外部视口保留圆角裁剪，避免提前裁掉退出页。
相邻切换、首尾循环及直接定位均遵循所选效果；Scroll 直接定位按索引距离滚动，循环模式选较短路径，途中可以经过中间页面，不会改成淡入。
Fade 同时保留旧、新两个视觉进行透明度交接。

自动播放使用场景共享帧时钟，不创建 Timer 或后台 Task。隐藏、卸载、根变更和 Dispose 清理订阅；隐藏期间不累计播放时间。
关闭应用/场景统一动效或启用减少动效时，自动播放停止、进度复位，手动切换立即完成。非循环模式在末页停止自动播放。
切页时旧页面失去输入和焦点，内部按钮等业务交互不会被导航遮挡。

## 模板扩展

布局与生成容器位于 DrawControls；`IDrawingCarouselPresenter` 扩展 `IDrawingListBoxPresenter`，可以自行实现。
`DrawingCarouselPresenter` 和 `DrawingCarouselNavigation` 不依赖 Styles。仅提供第三方模板即可运行：

```csharp
carousel.Template = new DrawingControlTemplate(
    _ => new DrawingCarouselPresenter(),
    context => context.RegisterName("PART_ItemsPresenter", context.Root));
```

第三方可用公开导航命令构建自己的指示条、箭头与布局，无需引用或注册 Ant Design。
`DrawingCarouselViewport` 只消费通用布局通知，动画与属性贡献随模板退休撤销。

## Expander

`DrawingExpander` 是单面板折叠控件，对应 Ant Design 的 Collapse 面板。它不是带 ItemsSource 的分组 Collapse。

| 项目 | 说明 |
| --- | --- |
| 箭头 | 位于逻辑起始侧的折线箭头，展开转 90°，200ms 样式动画 |
| 间距 | 标题 12px 上下 / 16px 左右，正文 16px，圆角 8px，并有正文分隔线 |
| 尺寸 | `CollapseAssist.Size` 提供 Small / Medium / Large |
| 外观 | `CollapseAssist.Variant` 提供 Outlined / Borderless / Ghost |
| 触发区域 | `Trigger` 提供 Header / Icon / Disabled；`ShowExpandIcon` 和 `IconPlacement` 可绑定 |
| MVVM | `IsExpanded` 双向绑定，`ToggleCommand` / `ToggleCommandParameter` 和 CanExecute |
| 键盘与语义 | Space / Enter；禁用触发及不可用图标触发不能从语义操作绕过 |

复杂标题和自定义按钮可以通过 Header / HeaderTemplate 表达，内部可交互控件不会被默认标题点击劫持。

默认模板的内层表面负责背景、边框内缩和圆角裁剪，最上层不参与命中的描边部件最后绘制外框，因此不透明的正文不会盖住圆角。
边框颜色、宽度和圆角通过 TemplateBinding 读取宿主值。分隔线随 Up / Left / Right 的展开方向移动到标题和正文之间。

不支持分组 ItemsSource、active keys、多开/手风琴、独立 Extra 插槽、按需生成/销毁策略。

## 示例

共享示例的 Carousel 页包含五个走马灯、普通 ViewModel、双向当前页、条目更新、源增项、命令和三个 Collapse 变体。
