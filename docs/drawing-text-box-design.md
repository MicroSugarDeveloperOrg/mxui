# DrawingTextBox 自绘文本框

`DrawingTextBox` 是自绘的文本编辑控件，支持单行、多行、富文本、密码和只读模式，不继承 native 控件，也没有 `IViewHandler`。本文说明它的编辑规则、文字输入服务、剪贴板、撤销、辅助功能和各平台的差异。

软键盘的用法见[自绘软键盘使用指南](drawing-soft-keyboard.md)，触摸选择、手柄、放大镜和工具栏见 [DrawingTextBlock、DrawingGrid 与文本选择](drawing-text-grid-design.md)，默认键位和命令见[文本编辑手势](text-editing-gestures.md)。

## 文字从哪里来

键盘事件只负责光标移动、选择与删除。文字由平台的文字服务通过 `TextInputEventArgs` 提交，控件不会把按键码换算成字符。IME 预编辑通过 `TextCompositionEventArgs` 单独上报：

- 预编辑只参与显示，不修改 `Text`。提交时一次性替换当前选区。
- 平台可以上报预编辑替换区相对光标的偏移。选择和绘制光标使用当前可见文本的坐标。
- 预编辑期间不能撤销或重做。

## 编辑功能

- 点按定位、按住指针拖拽选区、Shift+点击扩展选区；方向键、Home/End 移动，配合 Shift 扩选；全选、退格与 Delete；复制、剪切、粘贴；撤销与重做。
- 拖拽越过文字视口边缘时持续滚动，不需要继续移动指针。速度随越界距离增加并有上限。到达边界、松开、取消捕获、失焦、释放或脱离场景时停止。
- `IsReadOnly=true` 时可以选择和复制，不能修改文字，也不执行撤销和重做。
- 多行输入使用 `AcceptsReturn=true`，自动换行使用 `Wrapping`。单行输入会去掉粘贴内容里的 CR/LF。
- 所有选区和光标位置都是 UTF-16 偏移，并对齐到 Unicode 文本元素边界，不会拆开代理对、组合字符或 emoji。
- 文字样式 `TextStyle` 使用 Core 通用的 `FontDescriptor`。

### 密码

```csharp
var password = new DrawingTextBox { IsPassword = true, PasswordChar = '•' };
```

`IsPasswordRevealed` 控制是否显示原文。密码框不使用拼音候选，也不进入长按选词和放大镜。

### 撤销与重做

- 每次已提交的文字修改形成一条历史，记录文字、选区锚点和光标。输入、删除、剪切、粘贴和组合提交使用同一份历史，组合提交是独立的一步。
- 预编辑变化和单纯移动选区不进入历史。
- `UndoLimit` 默认 100 步，`IsUndoEnabled` 可以关闭历史。
- 外部设置 `Text` 会清空历史。撤销后再编辑会清空重做分支。
- 默认一次提交是一步。`UndoGroupingEnabled=true` 时合并连续输入，时间窗由 `UndoGroupingInterval` 设置，单位为毫秒，默认 1000。
- 代码可以使用 `CanUndo`、`CanRedo`、`Undo()`、`Redo()`。快捷键为 Ctrl/Cmd+Z、Ctrl/Cmd+Shift+Z、Ctrl/Cmd+Y。

### 剪贴板

`CopyAsync`、`CutAsync`、`PasteAsync` 与 Ctrl/Cmd+C/X/V 使用同一套规则：

- 只读时允许复制。剪切只在写入系统剪贴板成功后才删除选区。
- 等待异步结果期间，如果选区、文字、焦点或剪贴板服务发生变化，过期的结果会被拒绝。
- 控件默认使用应用的 `Clipboard`。需要替换时设置 `DrawingScene.TextClipboard`，类型为 `ITextClipboard`，显式设置的值优先。
- 异步完成需要 UI dispatcher。优先使用 `DrawingScene.TextClipboardDispatcher`，其次使用已初始化应用的 dispatcher。两者都没有时，只能应用同步完成的结果。

各平台系统剪贴板的能力见[剪贴板能力对比表](clipboard-capability-matrix.md)。

## 契约与分层

| 位置 | 内容 |
| --- | --- |
| Core `MicroSugar.Mxui.Input` | `TextSelection`、`TextEditBuffer`、提交/组合事件及 `ITextInputTarget`。`TextInputAction` 表达软键盘直接发出的周边范围删除，不伪造物理按键 |
| Core `TextEditingState` | 只读快照：可见文字、选区、光标、组合区和编辑者标识。`ITextCompositionRegionTarget` 可以把已有文字标记为组合区而不改变选区 |
| Core `IDrawingTextBox` | 自绘文本框的契约，包括剪贴板和撤销方法 |
| DrawControls `DrawingTextBox` | 编辑、焦点、选区、预编辑显示、滚动与光标绘制。`DrawingScene` 把提交和组合派给当前焦点控件 |
| Render `IRenderSurfaceTextInputFeature` | 可选的宿主文字服务，独立于指针和按键绑定。`ITextCaretSource` 提供场景坐标下的 IME 位置 |
| Render `IRenderSurfaceTextEditingFeature` | 可选，供需要查询周边文字和移动选区的后端使用。宿主只取 Core 快照，不保存第二份编辑缓冲 |

## 各平台的文字服务

| 平台 | 实现 |
| --- | --- |
| WinForms | `KeyPress` 提交文字，`WM_IME_COMPOSITION` 读取预编辑，`ImmSetCompositionWindow` 以自绘光标定位组合窗口。候选窗是否跟随该位置取决于实际的 IME |
| WinUI | 绘制表面内的透明 `TextBox` 只承担 XAML 文字服务，位置跟随自绘光标。焦点在表面与代理之间迁移时保留同一个 Core 焦点 |
| GTK3/GTK4 | 每个绘制表面持有独占的 `IMMulticontext`。只在编辑光标有效且表面有焦点时过滤原生键，`cursor-location` 锚定输入法 |
| Wasm | 表面关联一个透明、不参与指针命中的 `<textarea>`，用浏览器的 `input` 与 `composition*` 事件提交和预编辑，位置跟随光标 |
| iOS | 聚焦的 DrawingTextBox 使用以 Core 文档为准的 `UITextInput` 响应者，UIKit 不持有第二份文本。非语义的文字目标使用透明 `UITextField` |
| macOS | 绘制 `NSView` 内使用透明 `NSTextView` 取得 marked text 状态。物理删除沿窗口按键路由处理 |
| Android | `SurfaceView` 连接自定义的 `BaseInputConnection`，用 `CursorAnchorInfo` 报告光标位置 |

### Android 输入连接的规则

- 可以查询光标前后的文字、选中文字和整段提取文本，接受选区移动，并随编辑同步 `updateSelection`/`updateExtractedText`。
- 焦点切换到另一个编辑者时重启输入连接，旧连接失效。
- `setComposingText` 的 `newCursorPosition` 映射到预览光标。`finishComposingText` 把预览提交为正式文字并保持光标。空文字提交可以删除选区。
- `setComposingRegion` 可以标记已有文字而不改变选区，范围对齐到 Unicode 文本元素边界。已有组合区先完成，再重新标记。
- `deleteSurroundingText` 作用于可见文字：组合区内被删除的部分缩短预览，区外部分修改已提交的文字，组合区删空则清除标记。删除半个代理字符时扩展到完整的文本元素。

### iOS 输入响应者的规则

- 文本、位置、范围、选区、标记区、光标矩形和命中都访问 Core 的当前文档。位置和范围对象带编辑者标识，切换焦点后的旧对象不能写入新控件。
- `replaceRange` 可以在可见文档的任意字素边界原子替换并完成组合，撤销仍为一步，非法的半字符范围保持原状态。
- 点按自绘表面前先结束当前标记文本，避免丢失候选。
- UIKit 的富文本属性、内嵌图片字形和写作工具不会写入控件。

## 文字几何

光标、点按命中和选区矩形来自实际绘制所用的布局：后端用 `ITextHitTestContext` 提供命中，用 `ITextRangeGeometryContext` 提供选区矩形，一段选区可以返回多个矩形。没有这些能力的后端使用前缀宽度测量和单个矩形，这种情况下双向文字和连字的位置不精确。

WinUI 使用 DirectWrite，GTK3/GTK4 使用 Pango，iOS/macOS 使用 CoreText，Android 使用 `StaticLayout`。

## 编辑菜单

`ITextEditMenuSource`、`TextEditMenu` 和 `TextEditMenuAction` 描述一次短期的菜单请求。`DrawingScene` 只为当前命中且可用的输入框生成菜单，动作包括复制、剪切、粘贴、全选、撤销和重做。点击菜单时重新核对编辑版本、焦点与挂载场景，过期的菜单不能修改另一段文字。

iOS 和 Android 长按时，优先进入控件自己的选词和工具栏。来源不支持触摸选择时，iOS 显示 UIKit action sheet，Android 显示 `AlertDialog` 动作列表。原生菜单不包含系统编辑菜单的扩展项。

## 辅助功能

- `DrawingTextBox.AutomationName` 优先于占位文字作为名称。请给输入框明确命名。
- 语义元素 `IDrawingSemanticTextElement` 提供已提交的文字、选区、光标和只读状态，可以受控地设置文字与选区。设置完整文字会进入撤销历史，只读和组合期间会被拒绝。
- 可选的 `IDrawingSemanticTextRangeEditor` 按 UTF-16 字素边界原子替换指定范围。
- `TextScalarOffsets` 在 Unicode 标量偏移与 UTF-16 偏移之间转换。半个代理项会对齐到该标量的起点。
- 字符位置来自 `DrawingSemanticTextGeometry` 快照。内容、样式、尺寸、选区或表面资源变化后快照失效，这时位置查询返回空，不会用整个控件的边界代替。
- **超过 4096 个 UTF-16 单元的文本只提供值和选区语义，不提供逐字位置。**

| 平台 | 提供的能力 |
| --- | --- |
| WinForms | UIA ValuePattern 与 TextPattern，同时保留 MSAA。来自其他线程的 UIA 访问会封送到 UI 线程 |
| WinUI | UIA ValuePattern 与 TextPattern：文档、选区、搜索、可见范围、点到光标、屏幕矩形和水平滚动 |
| GTK3 | ATK `IText`/`IEditableText`，文字、选区和光标变化分别发出信号。`GetBoundedRanges` 只返回单个范围 |
| GTK4 | 透明 `Entry` 代理，同步文字和只读状态，编辑回传 Core |
| macOS | 值、字符数、选中文本与范围、子串、可见范围、字符屏幕矩形和点命中 |
| iOS | 可读写的值，以及“全选、左右移动光标、左右扩展选区”自定义动作。虚拟无障碍节点不提供任意文本范围和字符矩形 |
| Android | EditText 类、当前值、只读标记，SetText 与 SetSelection 动作 |
| Wasm | 不参与指针命中的 DOM `input` 语义代理，同步已提交值、只读和选区 |

WinForms 和 WinUI 的 TextPattern 只支持部分文本属性。WinUI 按词和按行移动使用简化的单行规则。
