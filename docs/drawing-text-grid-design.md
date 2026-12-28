# DrawingTextBlock、DrawingGrid 与文本选择

`DrawingTextBlock` 显示只读文本，`DrawingGrid` 按行列排列子元素。两者都是纯自绘控件，实现在 `DrawControls`，接口在 `Core`，不使用 `IViewHandler`，也不依赖 native 的 `Controls.Grid`。本文还说明 DrawingTextBlock 与 DrawingTextBox 共用的文本选择、手柄、放大镜和工具栏。

## DrawingTextBlock

- 公开 `Text`、`RichText`、`Foreground`、`TextStyle`、`Wrapping`、`TextAlignment`、`Trimming`、`Direction`、`MaxLines`、`LineHeight` 和 `Language`。
- 排版由后端的 `ITextLayoutContext` 完成，包括字体回退、Unicode 塑形、换行和省略。框架不估算字宽。后端不提供此能力时，绘制会明确失败。
- 字体使用 Core 的 `MicroSugar.Mxui.Typography.FontDescriptor`、`FontWeight` 和 `FontStyle`。
- 文字尺寸来自后端测量。还没有后端测量结果时，首次 `Measure` 可能返回 0，得到自然尺寸后父容器会重新布局，`DrawingGrid` 的 Auto 列也会随之增长。
- 切换文本、字体或约束会重建布局，只改颜色会复用布局。布局资源跟随所在的绘制宿主释放，移除或重新挂载后不复用旧布局。
- 它不提供文本编辑和 IME，需要编辑时使用 [DrawingTextBox](drawing-text-box-design.md)。

## DrawingGrid

- 行列定义使用 Core 的 `RowDefinition`、`ColumnDefinition` 和 `GridLength`，支持 Pixel、Auto、Star。
- 未声明而被子节点引用的轨道隐式为 `1*`。无界约束下 Star 按 Auto 处理。
- 用附加属性 `DrawingGrid.SetRow/SetColumn/SetRowSpan/SetColumnSpan` 定位子节点，默认 0/0/1/1。不可见的子节点不占布局。
- 每轴最多 4096 个轨道，非法定义在布局时明确失败。
- 带跨度的子节点把不足的部分分摊给所跨的 Auto 轨道。随后按实际列宽重新测量高度，再结算行高。
- 有限约束下 Star 分剩余空间。行列的 `Min`/`Max` 在分配后才限制，不会重新分配，因此可能越界或留白。
- 子节点得到完整的单元格，自身的 `Width`、`Height` 和对齐属性决定最终占位。

## 只读文本的选择与复制

`IsSelectable` 默认 false，设为 true 后可以选择和复制。它与 `SelectionBrush` 都可以通过代码、Style、XAML／CSS 配置，契约为 `IDrawingSelectableTextBlock`。

- 代码可以使用 `Selection`、`SelectedText`、`SelectText`、`SelectAll`、`CopyAsync`。
- 用户可以鼠标拖选，使用 Shift+方向键、Home／End、Ctrl/Cmd+A/C 和平台文字菜单。菜单只有全选和复制。
- 复制富文本时，纯文本内容是它显示的文档文本；剪贴板支持多种格式时还会带上富文本内容。选区对齐 Unicode 文本元素边界，文本更新会缩小越界的选区。
- 选区位置来自实际的后端布局，支持混合 RTL/LTR 和软换行。
- 后端不提供省略布局的位置信息时，仍可全选并复制源文字，但鼠标定位和高亮受限。
- 未开启选择时不订阅指针和键盘事件，按钮和模板中的文字不会抢占输入。

Ant Design 使用动态的 `antd.selection` 资源绘制高亮。焦点与 IBeam 光标的优先级低于用户和第三方的 Style。

自定义编辑器可以用 `ITextEditMenuBoundary` 声明当前是否负责菜单，并用 `SupportsTextSelection=false` 保留自己的编辑状态。

## 触摸选择

`IsSelectable=true` 的 DrawingTextBlock 和 DrawingTextBox 都支持长按选词。

- Android 和 iOS 把原生长按交给控件，契约为 `ITextTouchSelectionSource`。其他提供触摸指针的平台由场景识别长按，时间为 600 ms。
- 移动超过阈值、释放、多指或取消会取消等待。应用显式设置的 ContextMenu 优先。
- 普通触摸滑动留给父 ScrollViewer，只有按住选区手柄才会拖动选区。
- 拉丁、阿拉伯、希伯来等字母和数字的连续段作为一个词。中日韩文字、标点和 emoji 按单个文本元素选择，不做中文分词。组合字符、代理对和 ZWJ emoji 不拆分。
- 手柄可以跨行、跨 RTL/LTR，也可以越过另一端。
- 密码框（包括显示原文时）和输入法组合期间不进入选词。

## 边缘自动滚动

鼠标拖选或拖动选区手柄进入内容视口边缘 24 DIP 的区域时，DrawingTextBlock 通过 `IDrawingContentScrollViewer` 请求祖先滚动。速度随距离增长，最高 700 DIP/s。指针停住不动时仍会继续滚动，并选中刚显露的文字。

- 嵌套视口由最近的可滚动祖先分别处理水平和垂直方向，到达边界后外层接续。
- 回到视口内部、到达最终边界、松手、取消、键盘接管、禁用、文档变更、隐藏、卸载或释放时停止。
- 只支持承载普通内容的视口。虚拟化列表回收的文本节点不支持跨项选择。
- 旋转后的裁剪按外接矩形判断边缘。

## 选区手柄

| 属性 | 默认值 | 说明 |
| --- | --- | --- |
| `IsSelectionHandlesEnabled` | true | 是否显示手柄 |
| `SelectionHandleBrush` | null | null 时隐藏手柄，选区和工具栏仍可使用。Ant Design 绑定到 `antd.primary` |
| `SelectionHandleSize` | 10 DIP | 有限正数 |
| `SelectionHandleHitTestPadding` | 四向 14 DIP | 触摸目标的扩展距离，类型为 Thickness，可以为零 |
| `SelectionHandlePresenter` | null | 自定义手柄形状，null 使用默认圆形 |

两类控件的属性相同，契约为 `IDrawingTextSelectionHandleStyle`。非法值会被拒绝并保留当前值。应用的本地值优先于主题，清除本地值后恢复动态资源。两个手柄的触摸目标重叠时选择最近的一端。渐变和图片画刷的效果取决于后端的画刷能力。

### 自定义手柄形状

继承 `DrawingTextSelectionHandlePresenter` 并重写 Draw，或直接实现 `IDrawingTextSelectionHandlePresenter.Draw(context, frame)`。`IDrawingTextSelectionHandleFrame` 提供 Bounds、CaretAnchor、Brush 与 IsStartHandle，坐标为控件本地 DIP。

- 绘制会裁剪到手柄的 Bounds。选区、触摸命中、拖动和滚动仍由控件负责。
- **不要保存 frame 或绘制上下文。** frame 只在 Draw 回调期间有效，过期后访问数据会抛出 ObjectDisposedException，可以用 IsActive 检查。
- Presenter 可以由多个控件共享，由创建者管理生命周期，控件不会 Dispose 它。
- 在主题中用 `{x:Static d:DrawingTextSelectionHandlePresenter.Default}` 引用实例，也可以引用自己的 public static 实例，或通过 C# 主题 Setter／资源字典提供。MXAML 不支持在 Setter 中直接构造 Presenter。

## 放大镜

`IsSelectionMagnifierEnabled` 默认 false，Ant Design 主题会打开它，应用可以用本地值 false 关闭。放大镜只在触摸拖动选区手柄时显示，鼠标拖选、普通触摸定位和滚动都不显示。

- 外观由 `DrawingTextMagnifier` 的模板决定，Ant Design 模板为 148×64 DIP，颜色使用 `antd.surface`／`antd.border`／`antd.primary`。
- `ZoomFactor` 默认 1.8，`ContactGap` 默认 20 DIP。尺寸、边框、圆角、倍率和间距都可以由主题或 Style 覆盖。
- 顶部空间不足时翻到手指下方，并限制在视口内。
- 它是场景内不可命中的非模态弹层，不影响其他弹层，也不创建原生窗口。
- 第三方模板用 `PART_MagnifierPresenter` 接入 `IDrawingTextMagnifierPresenter`。`IDrawingTextMagnifierSource` 在同一个绘制宿主内重绘已经排好的文字，不重新排版，也不读取 GPU 像素。
- 松手、取消、失焦、禁用、文档变更、隐藏、卸载或释放时关闭。

## 选择工具栏

`DrawingTextSelectionToolbar` 是可替换模板的场景内 Popup，按钮不取得焦点。

- 只读文本提供复制和全选，可编辑的 DrawingTextBox 另有剪切和粘贴。
- 模板部件 `PART_CopyButton` 与 `PART_SelectAllButton` 必需，`PART_CutButton` 与 `PART_PasteButton` 可选。文案可以用 `CopyText`、`SelectAllText`、`CutText`、`PasteText` 覆盖。
- 默认主题用只读的 `CanCut`／`CanPaste` 决定是否显示剪切和粘贴，窄屏时按钮换行。
- 默认模板使用 `DrawingTextSelectionButton` 保持文本焦点。自定义模板也应让按钮保持文本焦点。
- 拖动手柄时隐藏，松开后重新显示。
- 工具栏跟随可见的选区，空间不足时翻转并限制在场景内。选区完全不可见时关闭，恢复可见后不会自动打开，需要再次长按。
- 旋转或非矩形裁剪时按外接矩形定位。

自定义弹层可以实现 `IDrawingPopupAnchorBounds`，按目标的一个局部矩形定位。
