# Docking sample

独立的全平台自绘工作区，使用普通用户项目的 MXAML、代码后置和静态 MVVM 绑定。布局参考 Visual Studio，外观沿用可替换的 Ant Design 主题。

## 工程与文件

- `DockingSample.Shared/App.cs`：共享 Application，内部 UseAntDesignTheme / UseDocking / UseAntDesignDocking / UseDrawingStyles。
- `Window.mxaml` + `Window.cs`：窗口尺寸与宿主接线，一个正常尺寸 DrawingContentView，不做手动初始化／释放／绘制刷新。
- `Views/WorkspaceView.*`：工具栏、工作区、状态栏。`DrawingDockWorkspace` 的会话由代码后置从 VM 接入。
- `Views/*View.mxaml` + `*View.cs`：起始页、文档编辑、工具箱、解决方案、属性、输出、错误列表及布局 XML，每页一个用户控件。
- `ViewModels/`：文档文本、活动文档、布局命令和状态；文本／列表选择双向绑定，按钮通过 ICommand。
- `Views/PanelViews.cs`：稳定 panel ID 到惰性页面工厂的静态映射。扩展页面只需新增 VM、MXAML/CS 和一个定义。
- `Resources/Workspace.mxcss`：应用样式，使用动态 Ant Design 颜色 token，随主题变化。MXAML/MXCSS 自动纳管，无逐文件 OutputFile 配置。

## 平台

WinForms、WinUI、GTK3、GTK4、Wasm、Android、iOS、macOS 共用以上全部界面与模型。各入口只通过 Use 注册平台与绘制能力。

桌面可选 `software`、`native-gpu`、`skia-software`、`skia-gpu` 启动配置；浏览器支持 software / native-gpu / skia-gpu，Android 另有 hwui。软件和 GPU 由入口选定，Docking 不改变后端。Wasm 使用 `?mode=...`；Android 使用启动配置环境变量或 `mxui.docking.render` Intent extra。

推荐将 `DockingSample.WinForms` 设为启动项目，选择 software 后 F5。命令行：

```console
dotnet run --project Source/Samples/Docking/DockingSample.WinForms -- --mode=software
```

产物位于 `Binary/samples/<项目名>/<配置>/<TFM>/[RID/]`，例如 `Binary/samples/DockingSample.WinForms/Debug/net10.0-windows/win-x64/`。浏览器通过 SDK 生成的开发服务器入口运行，不能直接双击 HTML。Apple 原生包仍需对应 Mac / Xcode 环境。

## 交互

左侧工具箱，中间文档页签，右上解决方案、右下属性，底部输出／错误列表。拖动标签到目标中央合并，边缘拆分；分隔条提供拖动预览。页签右侧 − 自动隐藏、□ 桌面浮动、× 关闭。浮窗关闭后，面板按原页签位置返回各自的主窗口分组，并恢复仍可定位的分割分支；原锚点已不存在时回退到可用组，内容不丢失。多个页签回停只提交一笔布局历史，可整体否决。

页签复用系统级拖放通道，在主窗口与浮窗、两个浮窗之间合并／回停；目标几何预览由第三方主题的 Presenter 绘制。系统通道使用目标局部坐标，不依赖 GTK4／Wayland 的全局鼠标查询。没有原生拖出能力时保留捕获式窗口内拖动。仅当前会话的正在进行的令牌可移动面板；不同应用、不同会话和过期令牌被拒绝，嵌套编辑器不会插入令牌文本。

关闭工具面板后可重新显示，或使用默认布局；撤销／重做只操作布局。明暗切换由 Application 统一发布。移动端／浏览器等单窗口宿主默认使用紧凑页签布局，不伪造桌面浮动窗口；仍可点“默认布局”查看 VS 式分区。窄屏可点“紧凑布局”将全部面板合成单组页签。

布局 XML 面板可保存当前逻辑布局到文本、复制／修改／恢复；无效 XML 保留原布局并报告状态。快照只保存布局数据，不序列化 UI 或 VM，也不自动写磁盘。示例调用 Session.CaptureLayout()，自动包含实际移动／缩放后的浮窗位置；恢复时同步到现有或新建窗口。原有 manager.CaptureLayout() 仍可使用。布局格式写版本 2、兼容读取版本 1，包含回停分组、页签顺序及祖先分割锚点。

编辑器是普通 DrawingTextBox，文本来自文档 VM。构建按钮仅演示命令与输出，不调用外部编译器；保存文档仅清除示例的内存修改标记，不写用户源文件。

## 分隔条和整窗停靠（2026-10-23）

- 左右／上下分隔条是完整的 6 DIP 命中带，使用独立模板、先测量再排列。拖动显示分隔线预览，松手提交一次布局历史；取消不改变比例。通用 Thumb 的 24×24 主题尺寸不会影响它。
- 能报告原生位置与全局指针状态的桌面宿主，拖动浮窗标题栏时显示目标分组的十字块：中央合并全部页签，四个方向拆分。只有松手命中块才停靠；其他位置保持浮动。只读、文档布局版本变化、失焦与关闭会撤下提示。
- WinForms、GTK3、WinUI、macOS 提供可选 INativeWindowOverlayHost，使用真实绘制内容承载提示，不抢焦点、输入穿透，结束时释放。提示不截图业务面板，不回读 GPU 表面。颜色来自当前 Presenter 的主题资源；第三方可以实现可选 IDrawingDockGuidePresenter 或更换整个 Presenter。
- 浮窗页签栏增加 六点矢量手柄 整组手柄（AutomationName: Drag floating group），复用系统拖放，同样命中十字块后原子合并／拆分全部页签。保留原单页签拖放。
- GTK4／Wayland 当前没有原生窗口位置／全局指针映射，不能把系统标题栏移动伪装成已支持；使用 六点矢量手柄 手柄跨窗停靠，位置来自系统放置目标的局部 DIP。WinUI／macOS 的标题栏路径复用已有位置与指针能力，现已接入独立原生提示浮层。
- 空工作区也有中央落点；整个浮窗停靠、否决和撤销／重做都保持页签顺序、选中项及借用内容身份。

本次定向验证：Docking.Tests 32 项、样例测试 5 项、WinForms Owner／提示浮层 2 项通过，共 39 项。包含真实场景分隔条输入、五个精确落点、整组跨场景系统拖放、空工作区、原子否决与撤销；浮层测试确认前后台焦点不改变、内容在关闭后被分离且不被错误销毁。

完整 WinForms 软件示例保持正常 1360×900 配置，已实际拖动左右／上下分隔条，拖动浮窗标题栏完成中央合并与方向拆分，并验证撤销恢复真实浮窗。系统整组手柄的跨场景提交由定向测试覆盖；自动化工具限制拖动终点在源窗口原始矩形内，本轮未将其计作 GTK4／Linux 实机操作通过。没有缩小 DrawingContentView。完整实机／AOT 与性能优化仍延期。

## 此前验证记录

共享页面以及 WinForms、WinUI、GTK3、GTK4、Wasm 已定向构建；Android、iOS、macOS 执行托管 Compile，不等同于原生打包或实机验收。WinForms 使用完整 1360×900 配置的实际示例检查，不缩小 DrawingContentView。

本轮定向结果：

- Docking.Tests：27 项通过，覆盖原位回停、缺失锚点、整体否决、撤销、旧格式、跨场景系统拖放、取消／版本失效、嵌套编辑器载荷隔离和原生根表面到 DrawingContentView 路由。此前缺少原生测试初始化的 NativeMount 回归已补齐并通过。
- Docking.Sample.Tests：5 项通过，检查自绘页面、双向编辑、选择、关闭恢复、布局命令与无效 XML。
- WinForms 浮窗 Owner 映射：1 项定向测试通过；浮窗保持在所有者上方，Core 级联关闭仍由窗口登记册管理。
- 已有 Core.ContractTests 的 SystemDragSourceTests / DataTransferTests：使用已有测试程序集与当前框架 DLL 定向运行，31 项通过。当前 SDK 11 下该大测试工程重新编译被既有 MSBuild 11 / net10 引用与 CSS Syntax 链接问题阻挡，不计为本轮重新编译通过。

完整 WinForms 软件示例保持原始 1360×900 配置，通过真实鼠标验证了主窗口文档移入浮窗、两页签分别返回工具箱／文档分组、保存实际浮窗位置后恢复，以及最终放下后的预览清理。软件／GPU 后端由入口选择，以上不等于其他后端或平台的实机验收。

WinForms 拖动预览改由框架拥有的无激活、透传窗口承载，在 OLE 循环结束时确定释放，避免系统拖拽图像残留；图片仅来自逻辑预览，不回读面板 GPU 表面。通用 Thumb 补齐控件外释放契约；DrawingContentView 参与原生命中，使系统放置能到达已注册的自绘目标。

边界与延期记录：

- 单窗口平台不提供原生浮动窗口，保留窗口内停靠；不将浏览器多标签或跨进程视为同一会话。
- GTK4／Wayland 的系统放置已接入既有原生通道，Linux／Apple 实际窗口管理器、跨 DPI 与混合原生面板验证仍延期。Core.Owner 的原生 Z 序反馈目前只有 WinForms 实现，其余平台按自身窗口能力运行。
- 完整跨平台实机、完整 AOT 和性能优化按用户要求继续暂缓。
- 扩大检查已有 DrawingInputCompletionContractTests 旧程序集时，时间微调、日期弹层、键盘路由和日历模板共 7 项失败（76 项中 69 项通过，含上述传输用例）；未把这些计入 Docking 通过结果，也未在本轮改动日期／时间控件。日志在 Binary/ide/checks/docking-existing-input-wrapup.log，后续需在测试工程重新可编译后单独归因。

## WinUI／macOS 独立提示浮层与 GTK4 封送修复（2026-10-23）

- WinUI：真实独立 XAML Window 承载借用的自绘提示内容，tool window presenter 无标题栏／缩放按钮，AppWindow.Show(false) 显示。原生 HWND 增加无激活／工具窗／透明扩展样式；静态 UnmanagedCallersOnly 子类回调处理 HTTRANSPARENT 和 MA_NOACTIVATE。SWP_NOACTIVATE 置顶，避免被正在拖动的浮窗遮挡；不进入任务栏或窗口切换器。
- WinUI 坐标：目标窗口的 DPI 将客户端 DIP 换算成物理像素，再经 ClientToScreen；不根据外框猜测标题栏偏移。关闭／失败时先解除借用内容和子类回调，再关闭提示窗口；所有者或提示窗口原生关闭也会退休 lease。
- macOS：真实 NSPanel 使用 Borderless／NonactivatingPanel，IgnoresMouseEvents、浮动层级及 OrderFrontRegardless，不获取 key/main 焦点。矩形经当前内容宿主的翻转状态、ConvertRectToView 和 ConvertRectToScreen 转换；AppKit point 已是 DIP，不额外乘 Retina 像素倍率。使用 WillClose 通知清理，不替换主窗口 delegate。
- 两平台复用 IDrawingDockGuidePresenter 创建的内容与颜色，不添加平台专属皮肤，不截图或回读 GPU，不修改当前应用软件／GPU 后端配置。调用方仍使用现有 DockFloatingWindowManager，无需额外 Use 或示例生命周期补丁。
- GTK4：gdk_clipboard_read_async／gdk_drop_read_async 的 char** 参数改为 nint，显式创建 NULL 结尾 UTF-8 指针数组，并持有到 opening callback 完成。移除 CLR 不支持的 LPArray + LPUTF8Str 数组封送，修复 Api.Get<Start> 绑定即抛 MarshalDirectiveException 的问题。

定向证据：WinUI 平台原生互操作测试（同一源码，未启动 XAML 应用）验证了拥有关系、150% 换算、穿透／不激活消息、置顶、重复挂接与销毁清理；macOS 纯几何测试验证翻转与未翻转内容坐标；GTK4 测试使用真实生产 Start 委托绑定 unmanaged Cdecl 入口，验证 MIME 与 NULL 结尾。相关平台桥和 Docking 示例编译作为开发检查，macOS 为 Windows 上的托管 Compile。实机、跨屏拖动／实际窗口合成层级、各 GPU 后端及完整 NativeAOT 验收仍按用户要求暂缓，不能用上述测试替代。

本轮最终开发检查：WinUI 与 GTK4 平台桥及 DockingSample.WinUI／DockingSample.GTK4 构建均为 0 warning／0 error；macOS 平台桥与示例的托管 Compile 同样通过。新增 3 项定向测试和原有 32 项 Docking 回归通过，共 35 项；日志位于 Binary/ide/checks/docking-{winui-overlay,macos-overlay,gtk4-clipboard-abi,overlay-regression}-tests.log。本轮没有启动完整 XAML／AppKit 示例做实机验收，也没有完整 NativeAOT 发布验证。

API 依据：[AppWindow.Show(false)](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.windowing.appwindow.show)、[AppKit nonactivatingPanel](https://developer.apple.com/documentation/appkit/nswindow/stylemask-swift.struct/nonactivatingpanel)、[NSWindow.ReleaseWhenClosed](https://learn.microsoft.com/en-us/dotnet/api/appkit.nswindow.releasewhenclosed)。

## Ant Design 外观（2026-10-23）

- 工具栏区分品牌、主操作和辅助操作：构建使用 primary，保存保留文字；撤销／重做、默认／紧凑布局、XML、明暗切换使用矢量图标。
- 页签采用主题表面色、主色文字和底部 2 DIP 指示条；独立保留悬停和键盘焦点提示。单页签面板隐藏翻页箭头，标题过长显示省略号及完整提示。
- 停靠栏自动隐藏／固定、浮动、关闭和浮窗整组拖动均使用路径图标。辅助图标按钮默认无边框，悬停与按下使用主题填充，提供 Hover/Focus 提示和 AutomationName；复用 DrawingButton 的命令、禁用和键盘语义，不新增另一套按钮控件。
- 停靠页签直接复用 DrawingTabHeader 的隐式主题；Presenter 保留 HeaderBrush 作为页签条背景输入，不另造选中线条和文字颜色皮肤。Ant Design 映射位于 Mxui.DrawingDocking.Styles，示例外观位于 Resources/Workspace.mxcss；主题资源保持实时，应用本地值优先，第三方可以覆盖资源、样式或整个 Presenter。
- 参考 Ant Design 的 [Button](https://ant.design/components/button/) 与 [Tabs](https://ant.design/components/tabs/)；未引入网页组件或图标字体依赖。布局、浮窗与软件／GPU 入口保持原设计。

本轮先使用当前源码构建的完整 WinForms 软件示例（原始 1360×900 配置）查看了图标与页签。用户随后停止 Computer Use，本轮不再操作窗口；最终无边框外观与明暗交互未重新做视觉确认，由定向测试检查状态与资源绑定。其余平台实机和完整 AOT 验收继续延期。

编译与定向测试：共享 Docking、主题、MXAML／MXCSS 页面与 WinForms 示例构建为 0 warning / 0 error；Docking.Tests 33 项、Docking.Sample.Tests 6 项通过。后者保持 1360×900 场景并检查图标命令、主题切换、紧凑布局及撤销；未把契约测试计作最终界面视觉验收。

## 页签复用、主题 Switch 与拖动黑屏修复

- DockTab 继承 DrawingTabHeader，StyleKey 为 DrawingTabHeader。普通 TabControl 与 Docking 使用同一份 DrawingTabHeader.mxaml，包括选中／悬停指示、焦点 Adorner、禁用色和第三方模板覆盖；停靠层只补选择会话、页签拖放及无障碍选择归属。绘制内容／原生插槽仍由停靠宿主管理，不借 TabControl 重挂借用内容。
- 主题工具按钮改为现有 DrawingSwitch，CheckedContent 为月亮，UncheckedContent 为太阳。IsChecked 双向绑定 ShellViewModel.IsDarkTheme，其他命令和应用主题变更也同步开关；系统主题事件通过 UI Dispatcher 通知，使用弱引用避免应用发布者保留 ViewModel。图标颜色由 Workspace.mxcss 的动态主题资源提供。
- 对实际故障进程的只读诊断确认：WinForms 与 WinUI 都在 DrawingBorder.OnDraw → DrawingRoundedRectangle.GetPath → ValidateShapeBounds 抛出 ArgumentOutOfRangeException(bounds)，随后 RenderSurfaceController 标记 faulted。边框被压缩到内部宽／高为零时，不能创建圆角路径；现在使用 ClipRectangle(empty) 裁掉全部子内容，不忽略裁剪，也不吞渲染异常。此修复属于 DrawControls，所有后端共用。
- WinUI 另外补齐 PointerCaptureLost 取消，并传递真实 pointer ID；正常释放先清理捕获引用，避免重复取消或留下拖动状态。

本轮重新编译共享控件、Docking、样例 MXAML／MXCSS、WinForms、WinUI 与对应 WinUI Render 桥。定向用例覆盖空内区域裁剪、TabHeader 第三方模板替换、同场景页签拖动与一次撤销、非零 pointer ID 取消、主题 Switch 双向与外部更新、正常 1360×900 工作区分隔条拖动。

直接使用当前源码默认输出的完整 WinForms 与 WinUI 窗口测试了极窄面板和恢复；WinUI 另外最大化后压缩／恢复输出区高度。随后只读检查两个实际进程，RenderSurfaceController.faulted 均为 false。没有缩小 DrawingContentView。这里只确认本轮定向路径；其他平台实机、其他 GPU 配置与完整 AOT 验收仍延期。
