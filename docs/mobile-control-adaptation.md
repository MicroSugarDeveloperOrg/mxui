# 移动端与折叠屏适配

手机、平板和窄窗口使用同一套控件、模板和绑定模型：

- 容器可用宽度决定换列和溢出。
- 窗口可用高度决定弹层位置与键盘避让。
- 设备形态用于附加的呈现策略。
- 触摸偏好用于尺寸，当前指针设备用于手势判定。

视口窄、横屏或检测到触摸设备，都不足以推断折叠姿态。

## 折叠屏

窗口通过 `WindowEnvironmentSnapshot.LayoutFeatures` 发布分隔、遮挡和可用的折叠姿态，坐标是逻辑窗口坐标。该字段为 null 表示来源不可用，空列表表示已观察到没有区域。系统键盘遮挡由 InputPane 字段独立报告。

开启 `DrawingScene.AvoidWindowLayoutFeatures` 可以让根内容就地重排到一个可用区域。场景内的 Popup 跟随触发器所在区域，并为覆盖该区域底边的键盘留出空间。切换姿态时复用页面、编辑器和已打开的 Popup。

### 平台差异

| 来源 | 宿主读取的内容 | 布局如何使用 |
|---|---|---|
| Android | 用 Jetpack WindowManager 的 `WindowInfoTracker.windowLayoutInfo` 绑定活动窗口，读取 `FoldingFeature` 的边界、方向、`isSeparating` 和遮挡类型。原生窗口像素转为当前内容坐标的逻辑单位。Activity 重建时撤销旧订阅并重新观察。 | 有物理分隔时将主要内容分配到对应区域；只在平台报告遮挡时排除障碍区。零宽折线同样可以分隔布局。 |
| iOS | iPhone Duo 按 `UIWindowScene` 和实际宿主视图的 bounds、safe area、display scale 重新布局。使用 iOS 27.1 和相应 SDK 时，读取 UIKit 的 `UIViewReservedRegion` 中活动的 division 和 occlusion。API 较早时依据实际视口及安全区。 | 分隔线用来划分可用区域，相机和窗口控制的遮挡按其独立区域避让。UIKit 返回的区域已含其 margin。完整展开仍可按宽度采用双列。 |
| Web | 读取 `window.viewport.segments`、`navigator.devicePosture` 和 `VirtualKeyboard.boundingRect`。视口、姿态或键盘几何变化后重新查询。 | 分隔、姿态和键盘遮挡各自独立发布。浏览器未报告姿态时，横向布局按可用区域与焦点决定位置。 |

- Android 按 Activity 注册 Jetpack 监听，撤销窗口观察时解除订阅。Dialog 使用自己的窗口尺寸和安全区。
- iOS 需要 .NET 11 桥和 iOS 27.1 或更高系统才能读取保留区域。区域变更时 UIKit 重新触发约束更新，因此尺寸相同的姿态变化也会刷新环境。分隔使用系统含边距的矩形，遮挡单独报告。.NET 10 桥和较早系统使用视口与安全区。
- 没有窗口分段、设备姿态和虚拟键盘几何 API 的浏览器（例如 Firefox 和 WebKit）按普通窗口宽度布局。

相关平台文档：[WindowInfoTracker](https://developer.android.com/reference/androidx/window/layout/WindowInfoTracker)、[FoldingFeature](https://developer.android.com/reference/androidx/window/layout/FoldingFeature)、[iPhone Duo 准备指南](https://developer.apple.com/iphone-duo/prepare/)、[ReservedRegion 指南](https://developer.apple.com/documentation/uikit/uiview/reservedregion)、[Device Posture API](https://w3c.github.io/device-posture/)、[VirtualKeyboard API](https://www.w3.org/TR/virtual-keyboard/)、[Viewport Segments API](https://developer.chrome.com/blog/viewport-segments-api-shipped)。

## 弹层与软键盘

**独立原生 Popup** 打开期间按触发器所在窗格重新测量和定位。横竖分隔与覆盖窗格底边的软键盘共同限制可用大小，展开后恢复平台原有的定位范围。Android 和 Wasm 将可用区域转换到平台定位坐标，iOS 通过 UIKit 的[弹层边距](https://developer.apple.com/documentation/uikit/uipopoverpresentationcontroller/popoverlayoutmargins)限制位置，WinForms 和 WinUI 的独立 Popup 使用同一定位区域。关闭时，Esc 和空白处点击可将焦点交还触发器。启用点击穿透时，外部编辑器可直接接收点击和焦点。

**多级原生菜单** 使用父级表面的实际定位结果，将同一个可用窗格换算到每一级的本地坐标。改变折叠姿态或键盘遮挡时，已打开的子菜单一起更新定位。按下并松开 Esc 关闭一级并回到该级触发项；点整个菜单族外的空白处关闭所有层级并返回根触发项。

**Drawer 和嵌套 Modal** 按最外层触发项选择同一个窗格。触发项滚出视口时，使用其最近的可视容器识别窗格。抽屉的滑入、滑出和遮罩渐变照常执行，移动中的面板只在窗格内绘制和响应点击。遮罩覆盖整个场景并阻止其他窗格抢走焦点。Esc 或启用轻关闭后的遮罩点击只关闭最上层，并把焦点交还该层触发项。

**软键盘** 按平台实际报告的每块遮挡区域避让。浮动或分裂键盘的各块之间保留可用空间。锚定 Popup 优先使用距触发位置最近的无遮挡区域，Drawer 和 Modal 在触发器窗格内使用最大的无遮挡区域。键盘移动或收起时重新定位并恢复布局空间。滚动视口缩小时，当前焦点项或插入点会移回可见范围。

## 控件在窄窗格中的行为

### Cascader

Cascader 按弹层实际可用的内容宽度选择布局。宽度不足以容纳三列时，只显示当前一级。点击父项、按 Enter 或按逻辑前进方向键进入下一级；返回按钮和逻辑后退键将焦点交还给上一层的父项。懒加载的分支在子项到达后才切换。选中叶项通过双向绑定提交完整路径。

宽窗显示多列。弹层打开时跨断点切换会复用已打开的各级虚拟列表，并保留焦点和浏览路径。关闭后重开继续使用原有路径和各级滚动位置。方向键随从右到左布局镜像。

### TreeSelect

默认主题将 TreeSelect 弹层树行的缩进限制在行可用宽度的三分之一，给展开按钮和标签预留空间。缩进跟随书写方向，宽度足够时按原有层级深度缩进。默认节点标签和已选值采用单行省略显示，完整名称仍可用于搜索、选择和无障碍读取。自定义节点模板沿用自身的文字排版设置。

### DataGrid 和 TreeDataGrid

默认表格按实际视口宽度计算冻结区。存在未冻结列、内容需要横向滚动，且剩余滚动区不足 48 个逻辑像素（极窄视口取其一半）时，原冻结列随其它列一起滚动。视口恢复后按配置重新冻结，并让正在编辑的列保持可见。

DataGrid 将冻结列成组移动，合并单元格和活动编辑器保留原实例。TreeDataGrid 在横向偏移变化时同步更新已实现的表头和单元格位置。

## 示例：Gallery 导航

Gallery 演示了上述能力。

- 可用布局宽度达到 600 逻辑像素时，组件导航显示在页面左侧。较窄时，顶栏的菜单按钮打开左侧模态抽屉。两种布局共用搜索结果和当前路由。选择页面、按 Esc 或点按遮罩均可关闭抽屉，恢复宽布局时自动收回。
- 遇到竖向分隔时，导航留在左侧，顶栏和页面放在右侧，并按各自可用区域避让遮挡。已打开的导航抽屉把焦点交给双窗格中的选中项，正在使用的页面编辑器保留焦点、文本和选区。
- 横向分隔时优先使用焦点所在的区域。横向半折时，操作内容移到上半屏，停靠式自绘键盘使用下半屏。

## 示例：窗口重建后恢复状态

[mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的扩展示例演示了窗口重建后恢复状态。

- 新窗口构造前恢复当前组件、搜索和侧栏偏好。表单恢复输入内容；订单示例按稳定 ID 恢复选中记录和未保存草稿；Popup 示例恢复输入文本和选项。取消编辑后仍显示原值。
- 原生宿主使用应用数据目录，浏览器使用同源、按应用标识隔离的状态存储。输入后短延时合并保存，应用退到后台或停止时补做检查点。
- 在浏览器中，状态变更时同步更新恢复快照，文档退出回调也可同步保存最终状态。快照绑定到对应的检查点，新文档构造前先读取有效快照。普通检查点合并保存，并使用 Web Locks 协调写入；较早的检查点完成时保留更新的快照。进入浏览器往返缓存时保留现有应用实例。
- 普通检查点或恢复快照已被另一个同源标签页更新时，旧标签页显示保存冲突的原因，暂停自动保存，不覆盖较新的状态。本地草稿可以从提示中复制；剪贴板不可用时，可以从只读文本框手动选中并复制。关闭提示后，页面上的“处理保存冲突”可重新打开提示，“加载最新状态”恢复另一标签页保存的页面和草稿。

## 布局性能

- 两轴轨道尺寸都能从分配约束确定时，原生 Grid 跳过无约束预测量。Auto 和无界星号轨道仍然测量内容的自然尺寸。
- 界面变化时，静止鼠标的悬停和光标查询推迟到下一帧布局稳定后进行。真实指针事件和失效的焦点、捕获仍即时处理。
- 已请求打开的 Popup 在目标页的样式结算后挂载，取消打开仍在同一批更新内生效。
