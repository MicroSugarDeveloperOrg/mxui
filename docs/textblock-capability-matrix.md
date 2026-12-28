# 文本控件的平台能力对比

`MicroSugar.Mxui.TextBlock`（`ITextBlock`）用平台的原生控件显示只读文本。本文说明它的属性在各平台上的支持情况。平台不支持的属性会被忽略，不报错。

## 1. 原生控件和测量方法

| 平台 | 原生控件 | 测量文本的方法 |
|---|---|---|
| WinForms | 继承 `System.Windows.Forms.Label` 的内部控件 | `TextRenderer.MeasureText`（GDI） |
| WinUI 3 | `Microsoft.UI.Xaml.Controls.TextBlock` | 不显示的同类控件的 `Measure` |
| Wasm | DOM `div` | 隐藏的 `div`，由浏览器排版 |
| GTK3 | `Gtk.Label` | Pango |
| GTK4 | `Gtk.Label` | Pango |
| Android | `Android.Widget.TextView` | `TextPaint` 和 `StaticLayout` |
| iOS | `UIKit.UILabel` | `NSString` 的尺寸计算 |
| macOS | `AppKit.NSTextField`，不可编辑 | 不显示的同类控件的单元格尺寸 |
| HarmonyOS | ArkUI Text 节点 | 系统排版（`OH_Drawing_Typography`） |

没有设置 `Width` 或 `Height` 时，框架用上面的方法计算尺寸。平台注册方法已经注册测量服务；没有注册时，没有设置的宽高按 0 处理。

## 2. 属性支持

图例：`✅` 支持，`⚠️` 部分支持，`❌` 不支持，设置后忽略。

| 属性 | WinForms | WinUI 3 | Wasm | GTK3、GTK4 | Android | iOS | macOS | HarmonyOS |
|---|---|---|---|---|---|---|---|---|
| **Text** | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **Foreground**（`null` 为平台默认） | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **Background**（只支持纯色） | ✅ | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **TextStyle** | ✅ | ✅ | ✅ | ✅ | ✅ | ⚠️ 斜体受限 | ⚠️ 斜体受限 | ✅ |
| **Wrapping** | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| **TextAlignment** | ✅ | ✅ | ✅ | ⚠️ 不随方向变化 | ✅ | ⚠️ 不随方向变化 | ⚠️ 不随方向变化 | ✅ |
| **Trimming** | ✅ 字符、单词两种 | ✅ 字符、单词两种 | ⚠️ 只有字符，强制单行 | ⚠️ 只有字符 | ⚠️ 只有字符，强制单行 | ⚠️ 只有字符 | ⚠️ 只有字符 | ⚠️ 只有字符 |
| **Direction** | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ | ⚠️ 只影响布局方向 | ✅ |
| **MaxLines** | ✅ | ✅ | ❌ | ⚠️ 只在省略时有效 | ✅ | ✅ | ✅ | ✅ |
| **LineHeight** | ❌ | ✅ | ✅ | ❌ | ✅ | ❌ | ❌ | ✅ |
| **Language** | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |

`TextStyle` 为默认值时，框架不修改原生控件的字体，显示和测量都使用平台或主题的默认字体。

WinUI 的 `TextBlock` 没有背景属性。需要背景时，把文本放在 `Border` 或 `Panel` 中。

## 3. 平台差异

- **WinForms**：
  - 换行时，放不下的长单词在字符处断开。`&` 原样显示，不当作快捷键标记。
  - 文字被省略时，悬停会显示全文。
  - `TextAlignment` 为 `Center` 时，文字在垂直方向也居中。
  - 测量使用进程启动时的系统缩放。多块屏的缩放不同时，测量和显示可能相差一个缩放比例。
- **Wasm 和 Android**：设置 `Trimming` 后只显示一行，`Wrapping` 不起作用。Wasm 的原因是 CSS `text-overflow` 只对单行有效。
- **GTK3、GTK4**：
  - `MaxLines` 对应 `Lines`，它只在开启省略时生效，所以要同时设置 `Trimming`。
  - 不要设置 `LineHeight`。它不改变显示的行距，但会改变测量出的高度。
  - `Xalign` 总是以左边为起点。文字方向从右到左时，`Start` 仍然靠左。
  - 在 Windows 的分数缩放下，GTK 的应用像素等于物理像素。字号以 pt 写入 CSS，由 Pango 按系统 DPI 换算；编写自己的处理器时，尺寸要用 `Dpi` 换算，否则文字和布局的比例会不一致。
- **iOS**：`Start` 总是靠左，`End` 总是靠右。系统字体没有带字重的斜体：粗斜体显示为粗体，其他字重的斜体显示为普通字重的斜体。指定字体族时使用该字体自带的样式。
- **macOS**：对齐规则与 iOS 相同。系统字体的斜体显示为正体；指定字体族时使用该字体自带的样式。`Direction` 对应 `UserInterfaceLayoutDirection`，它控制的是布局方向，不只是文字方向。

## 4. 编写平台处理器

1. 处理器映射 `ITextBlock` 的属性，并处理布局命令 `SetFrame`。Android 和 HarmonyOS 以 `MxuiPlatformCommands.Default` 为基础。
2. 在平台的 `ViewHandlerProvider` 中为 `ITextBlock` 返回这个处理器。
3. 实现 `IMeasureCapability<TextLayoutRequest>`，并用 `UseCapability<IMeasureCapability<TextLayoutRequest>, TextMeasurer>()` 注册。

测量服务要遵守以下规则：

- **测量和显示使用相同的字体和排版方法**，否则文字会被截断或留出空白。修改处理器的属性映射时，同时修改测量代码。
- 显示时不支持的属性，测量时也要忽略。显示时限制行数的平台，测量高度也按行数限制。
- 输入和输出都是逻辑像素。使用物理像素的平台要在两端用同一个系数换算。
- `Measure` 在布局过程中调用，必须同步返回，不能抛出异常。失败时返回 `Size.Zero`。
- WinUI 设置 `LineHeight` 时，要同时设置 `LineStackingStrategy.BlockLineHeight`，否则行高不准确。
