# Mxui 1.0.0-rc.4 发布说明

1.0 的第四个候选版，修复一个在实际应用迁移中发现的严重问题。从 rc.3 升级只要改版本号，不需要改代码。**在消息框、对话框的回调里关闭窗口或再打开对话框的应用，请尽快升级。**

## 版本

| 包 | 版本 |
|---|---|
| 基座的包，包括 `Mxui.Sdk`、模板和样式编译器 | `1.0.0-rc.4` |
| 扩展包（Skia、Vulkan、媒体、相机、截图、打印等） | `1.0.0-rc.4`。接口在 `1.0.0` 之前仍可能调整 |
| `Mxui.Interactivity`、`Mxui.Composition`、`Mxui.Composition.Mxui` | `1.0.0-rc.4` |
| 鸿蒙的包 `Mxui.HarmonyOS…`，包括扩展里的 | `0.1.0-preview.12`，接口仍可能变化 |

从 rc.3 升级时，把 `Mxui.Sdk`、`MxuiVersion` 和直接引用的扩展包都改成 `1.0.0-rc.4`。以前写过 `MxuiExtensionsVersion` 的应用，删掉它或改成 `1.0.0-rc.4`。

## 修复

- **在弹层的关闭回调里可以安全地关闭窗口，或再打开阻塞的对话框。** 带关闭动画的弹层（对话框、消息框、抽屉、菜单等）以前在绘制一帧的过程中触发 `Closed`。这时关闭窗口，WinForms 会抛出 `Cannot dispose the host during rendering`；如果应用没有处理 `Application.ThreadException`，系统的异常窗口开着期间，之后每个原生对话框都会一打开就关闭。现在关闭在这一帧画完之后才完成，先后顺序不变。为此加过的 `Dispatcher.Post` 可以去掉，留着也没有影响。
- **在绘制过程中调用 `Window.Close()`**（例如在动画完成的回调里）会推迟到这一帧画完再执行。
- **WinForms 的原生模态对话框不再偶尔停住。** 对话框打开时，后台线程投递给界面线程的更新以前偶尔要等到下一条消息（例如鼠标移动）才执行，现在总能及时执行。用 `Dispatcher.PushFrame` 等待的地方同样修复。
- **后台线程可以修改已绑定的属性。** 页面里的绑定以前会在那个线程抛出 `Render host must be accessed on its UI thread`，现在自动转到界面线程更新，与 WPF 相同。集合仍要在界面线程修改。
- **往已显示的页面逐个添加、移除子元素快了很多**，单个的耗时不再随总数增长。GTK 上逐个添加 4000 个从 1.2 秒降到 0.13 秒，逐个移除从 0.56 秒降到 0.09 秒。
- **布局或绘制出错时会写进日志，内容改正后画面自动恢复。** 以前应用没有订阅 `RenderFailed` 时，窗口停住、没有任何提示。现在异常写到 `Trace` 和标准错误，相同的异常连续出现只写一次；页面内容再有变化时自动重试，成功后 `LastRenderError` 清空。显卡设备丢失的处理不变。
- **行高、列宽可以是 `0*`**，与 WPF 相同，数据表格和树形表格的列也可以。以前会让整个窗口停住，写在页面里则编译不通过。
- **列表里新加入的条目不再停在不可用的样式。** `DrawingListBox` 使用非虚拟化面板时，显示之后加入的条目，里面的控件以前一直是 `:disabled` 样式。步骤条有同样的问题，也已修复。
- **行内文字的绑定可以使用页面资源里的转换器。** `DrawingRun` 等以前会在运行时抛 `KeyNotFoundException`。
- **没有资源管理器的 Windows 桌面上，WinUI 的对话框和浮层窗口也能打开**，例如只运行一个程序的专用设备。
- **表格表头的列宽拖动区域不再是一条粗灰条。** 平时只显示 1 像素细线，鼠标移上去和拖动时显示 2 像素的主题色线，可拖动的宽度不变；`DrawingDataGrid` 和树形表格相同。颜色可以用普通样式改：线的颜色是 `PART_ResizeThumb` 的 `BorderBrush`；`DrawingDataGrid` 的细线用表头的 `AreSeparatorsVisible` 关闭。
- **三种小号控件的文字不再被裁掉**：按钮样式的单选（`.button.small`）、显示文字的颜色选择和多选框，以前文字的底部会缺一截。小号多选框没有选择时的高度恢复为 24；它的标签和“+1”默认改用 12 号字，自己设了字号的不受影响。
- **软件渲染时，页面转场之后输入框能正常显示了。** 用带动画的 `DrawingTransitionContentControl` 切换页面后，里面的输入框以前停在旧文字、没有光标，改窗口大小才恢复；多行输入框会抛 `NotSupportedException`；渐变文字变成纯色。WinForms、GTK、macOS、iOS、安卓和浏览器都有，GPU 渲染没有。
- **手写的 `Binding` 在写回失败时不再让程序崩溃。** 绑定到 `int` 这类不可为空的值，转换器返回了错误的类型或抛出 `InvalidCastException` 时，例如清空数字，现在记为验证错误，与其他绑定一致。
- **树选择和级联选择点空白处也能打开下拉了**，以前只有文字那一块能点。边框只画一层，出错时显示红框，禁用时整框变灰。分页的上一页、下一页按钮不再带阴影。
- **菜单里的分隔线恢复成 1 像素细线**，以前画成一条粗的灰条。
- **绑定的 `AncestorType` 可以写页面自己的类型**，例如 `{x:Type m:MethodListView}`。以前编译报 MXUI1099，只能写 `DrawingUserControl`。

### 扩展包

- **Linux 的 GNOME X11 桌面上可以授权屏幕了**，`Mxui.Linux.Capture` 的截图、录屏和预览以前在这种桌面上都会失败。它现在也接受普通内存里的画面，能用显卡直接共享时仍然优先用。
- 在系统的授权窗口里点“取消”，现在返回空，以前会抛 `TaskCanceledException`。

### `Mxui.Composition`

- **等待 `CanCloseDialogAsync` 期间，视图模型的 `RequestClose` 不再丢失。** 以前会直接忽略：确认被拒绝时窗口不再关闭，确认通过时回调收到的是旧结果。

## 新增

- **输入框自动转换大小写**：`TextBox` 和 `DrawingTextBox` 增加 `CharacterCasing`，取值 `Normal`、`Lower`、`Upper`，与 WPF 相同，八个平台都支持。只转换用户输入的内容，包括打字、粘贴和输入法上屏；代码或绑定设置的 `Text`、已有的文字和密码不转换。输入法组字时显示原样，`Text` 里已经是转换后的结果。浏览器里有一个小限制：选中旧文字后用输入法替换，开头与旧文字相同的字母不转换。

- **输入框的默认右键菜单**：用 Ant 主题时，鼠标右键点 `DrawingTextBox` 出现剪切、复制、粘贴、全选；可选择文字的 `DrawingTextBlock` 有复制和全选。可以换成自己的菜单，或设 `ContextMenu="{x:Null}"` 关掉。新增 `DrawingControl.ContextMenuTemplate`，第一次请求时才创建菜单。
- **菜单项和按钮可以直接使用 `ApplicationCommands` 等路由命令**，目标的规则与 WPF 相同，菜单文字自动取框架的本地化文字。
- **页面写法**：`InputBindings` 支持 `PointerBinding`；`ControlTemplate` 可以直接写在元素的 `Template` 里；绑定的 `StringFormat` 可以写本地化标记，`Source` 可以写 `x:Reference`，`object` 里的字符串会转换成目标的枚举、布尔或数字。

### 扩展包

- **`Mxui.Fonts.LxgwWenKai`**：霞鹜文楷 Lite 1.530，三个字重，SIL OFL 1.1 许可，可以随应用分发。调用 `UseLxgwWenKaiFonts()` 就能使用。它没有粗体，请求粗体时使用 Medium。浏览器应用引用它会多下载约 43 MB。

## 行为变化

- **`Mxui.Composition`**：等待异步确认期间连续两次带结果地请求关闭时，以前采用第一个结果，现在采用最后一个。
- **外层容器设了 `ContextMenu`、里面有 `DrawingTextBox` 时**，右键点输入框，现在打开的是输入框自己的菜单，与 WPF 相同；以前打开的是外层的。输入框设 `ContextMenu="{x:Null}"` 可以恢复。
- **触摸长按的文字工具栏**没有配置本地化时，现在显示英文，与其他控件一致；以前写死了中文。
- **从 `Mxui.Composition.WinForms` 迁移时请留意**（rc.1 起就是这样，以前没有写明）：原生对话框在 `Close()` 之内就执行结果回调，与 WPF 相同；旧的 WinForms 包是 `Close()` 先返回，回调后执行。

## 已知限制

除上面已修复的，与 [1.0.0-rc.3](release-notes-1.0.0-rc.3.md) 相同。另外：

- **Linux 的截图和录屏只在 GNOME X11 桌面上实测过**，Wayland 还没有实测。4K 录屏约 26 帧/秒。
- **设了 `Trimming` 的文字不画下划线和 `Run` 的背景色**，文字没有被截断也一样。计划在 1.1.0 解决。
- **页面里写的 `KeyBinding`、`PointerBinding` 只能绑定自己的 `DataContext`**，不能写 `RelativeSource`、`ElementName`。数据模板里要执行页面的命令时，改用 `Mxui.Interactivity` 的 `EventCommands`。计划在 1.1.0 解决。
- **单行 `DrawingTextBox` 的 `TextAlignment` 设居中、靠右没有效果**，以前就是这样。改设 `HorizontalContentAlignment`。计划在 1.1.0 解决。
- **`DrawingPath.GetPointAtDistance` 传入 `GetLength()` 的返回值时可能抛异常**，以前就是这样。改用 `CreateGeometrySnapshot()` 得到的快照取点。计划在 1.1.0 解决。
