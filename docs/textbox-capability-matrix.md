# 文本框的平台能力对比

`MicroSugar.Mxui.TextBox`（`ITextBox`）用平台的原生控件编辑单行文本。本文说明它的属性和编辑方法在各平台上的支持情况。自绘文本框 `DrawingTextBox` 不使用原生控件，不在本文范围内。

## 1. 原生控件

| 平台 | 原生控件 | 文字变化的来源 |
|---|---|---|
| WinForms | `System.Windows.Forms.TextBox` | `TextChanged` |
| WinUI 3 | `Microsoft.UI.Xaml.Controls.TextBox` | `TextChanged` |
| Wasm | `<input>` | `input` 事件 |
| GTK3 | `Gtk.Entry` | `changed` |
| GTK4 | `Gtk.Entry` | `Gtk.Editable` 的 `changed` |
| Android | `Android.Widget.EditText` | `TextWatcher.AfterTextChanged` |
| iOS | `UIKit.UITextField` | `EditingChanged` |
| macOS | `AppKit.NSTextField` | `ControlTextDidChange` |
| HarmonyOS | ArkUI TextInput 节点 | 节点的文字变化事件 |

没有设置高度时，使用一行文字的高度。没有设置宽度时，使用 `Text` 和 `Placeholder` 中较宽的一个。

## 2. 属性支持

图例：`✅` 支持，`⚠️` 部分支持，`❌` 不支持，设置后忽略。

| 属性 | WinForms | WinUI 3 | Wasm | GTK3、GTK4 | Android | iOS | macOS | HarmonyOS |
|---|---|---|---|---|---|---|---|---|
| **Text**（双向） | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **Placeholder** | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **IsReadOnly** | ✅ | ✅ | ✅ | ✅ | ⚠️ | ✅ | ✅ | ✅ |
| **IsPassword** | ✅ | ❌ | ✅ | ✅ | ✅ | ✅ | ⚠️ 不能改回明文 | ✅ |
| **MaxLength**（0 为不限） | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ⚠️ 输入后再截断 | ✅ |
| **TextAlignment** | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **TextStyle** | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **Foreground**（`null` 为平台默认） | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |

**WinUI 不支持 `IsPassword`，设置后文字仍然以明文显示。** WinUI 的密码输入在另一个控件 `PasswordBox` 上，处理器不能在运行时更换控件。

`TextStyle` 为默认值时使用平台默认字体。iOS 和 macOS 的斜体限制与[文本控件](textblock-capability-matrix.md#3-平台差异)相同。

### 平台差异

- **WinForms**：
  - 不显示 `Placeholder`，但它仍然参与自然宽度的计算。
  - 原生文本框不支持半透明背景。半透明颜色会与默认底色混合成不透明颜色，完全透明时使用默认底色。
- **GTK3、GTK4**：设置背景时，框架同时清除主题的背景图片。
- **Android**：`IsReadOnly` 通过 `KeyListener = null` 阻止键盘输入，框架没有另外处理粘贴菜单。
- **iOS**：
  - 只读时阻止输入、剪切、粘贴和删除，仍然可以获得焦点、选择和复制。
  - 默认字体是 `UIFont.SystemFontSize` 大小的系统字体，不跟随 Dynamic Type。
- **macOS**：
  - AppKit 没有在修改前拦截的入口。超出 `MaxLength` 时先截断，再触发 `TextChanged`，所以应用不会收到超长的文字，但光标位置可能变化。
  - `IsPassword` 通过更换为 `NSSecureTextFieldCell` 实现，设为 `true` 后不能改回明文。
- **Wasm**：`<input>` 有浏览器自带的内边距，测量时不计算它，所以自动高度可能略小于浏览器需要的高度。

## 3. 用代码编辑

`TextBox` 提供与 WPF 一致的编辑成员：

- 选区：`SelectionStart`、`SelectionLength`、`SelectedText`、`CaretIndex`、`Select`、`SelectAll`、`SelectionChanged`
- 编辑：`ReplaceSelection`、`Copy`、`Cut`、`Paste`、`Undo`、`Redo`、`CanUndo`、`CanRedo`
- 查询：`IsEditingSupported`

位置和长度都以 UTF-16 码元计算。平台不支持的操作没有效果，对应的命令不可用。密码框不能复制和剪切。

**HarmonyOS 不支持这些编辑成员**，`IsEditingSupported` 返回 `false`。

| 操作 | WinForms | WinUI 3 | Wasm | GTK3 | GTK4 | Android | iOS | macOS |
|---|---|---|---|---|---|---|---|---|
| 读选区 | ✅ 不知道光标在哪一端 | ✅ 不知道光标在哪一端 | ✅ | ✅ | ✅ | ✅ | ✅ 不知道光标在哪一端 | ✅ |
| 设选区 | ✅ | ✅ 光标总在末端 | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| 替换选区，遵守 `MaxLength` | ✅ | ✅ | ✅ | ✅ 不能撤销 | ✅ 删除和插入分两步撤销 | ✅ | ✅ | ✅ |
| 复制、剪切、粘贴 | ✅ | ✅ | ⚠️ 需浏览器允许 | ✅ | ✅ | ✅ | ✅ 粘贴由系统处理 | ✅ 粘贴为纯文本 |
| 撤销 | ✅ 只有一级 | ✅ | ⚠️ 需要焦点 | ❌ | ✅ | ✅ | ✅ | ✅ |
| 重做 | ❌ | ✅ | ⚠️ 需要焦点 | ❌ | ✅ | ✅ | ✅ | ✅ |
| `CanUndo`、`CanRedo` | ✅ 只有撤销 | ✅ | ⚠️ 需要焦点 | ❌ | ❌ | ❌ | ✅ | ✅ |

- GTK4 和 Android 没有公开“能否撤销”的状态，所以 `CanUndo` 和 `CanRedo` 总是 `false`。
- macOS 只有在文本框正在编辑时才支持用代码编辑，查询不会抢走焦点。
- iOS 和 macOS 的撤销记录只属于当前的编辑过程。

编辑键是默认的按键绑定，由 `TextEditingGestures` 定义，并按 `KeyboardConventions` 区分 Windows/Linux 和 Apple 平台。平台自己的编辑键由原生控件执行；应用删除或修改后，原生控件不再收到原来的键；绑定到其他键的编辑命令使用上面的编辑成员执行。按字符、词、行和页移动光标由 `TextNavigation` 统一计算，所以各平台结果一致。

## 4. 编写平台处理器

1. 处理器映射 `ITextBox` 的属性，处理布局命令 `SetFrame`，并实现 `IForegroundSetter`。Android 和 HarmonyOS 以 `MxuiPlatformCommands.Default` 为基础。
2. 在平台的 `ViewHandlerProvider` 中为 `ITextBox` 返回这个处理器。
3. 用户修改文字时调用 `ITextBox.OnTextChanged`。许多原生控件在代码写入文字时也会触发变化事件，所以**上报前要与 `Text` 比较，相同就不上报**，否则会循环。
4. 用代码编辑由命令 `TextBoxEditRequest.Command` 触发。处理器执行 `TextBoxEditOperation` 指定的操作，并设置 `Handled`。没有设置 `Handled` 的操作表示平台不支持。
5. 选区变化后调用 `ITextBox.OnSelectionChanged()`，包括请求本身引起的变化。
6. 平台不能给出光标在选区的哪一端时，`CaretAtStart` 保持 `null`。

其他注意事项：

- **Wasm**：`readOnly` 等布尔属性不要写成字符串，因为 `"false"` 也会被当作真。使用添加或删除 attribute 的方法。输入内容是 `value` property，不是 attribute。
- **GTK**：`Gtk.Entry` 的位置以 Unicode 码点计算，要与 UTF-16 码元互相换算。GTK4 的 `Editable.DeleteSelection` 和 `InsertText` 不进入撤销记录，要使用 `Gtk.Text` 的 `delete-from-cursor` 和 `insert-at-cursor` 信号。
- **WinForms 和 WinUI**：用代码写入的文字不受 `MaxLength` 限制，处理器要自己截断，并且不能截断代理项对。
