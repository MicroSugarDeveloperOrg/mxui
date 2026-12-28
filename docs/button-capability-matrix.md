# 按钮的平台能力对比

本文说明原生按钮 `MicroSugar.Mxui.Button` 在各平台上支持什么，并列出各平台原生按钮自己的属性、方法和事件，供扩展平台处理器时参考。自绘按钮 `DrawingButton` 不使用原生按钮，不在本文范围内。

## 1. 框架支持的成员

| 平台 | 原生控件 |
|---|---|
| WinForms | `System.Windows.Forms.Button` |
| WinUI | `Microsoft.UI.Xaml.Controls.Button` |
| Wasm | DOM `<button>` |
| GTK3、GTK4 | `Gtk.Button` |
| Android | `Android.Widget.Button` |
| iOS | `UIKit.UIButton` |
| macOS | `AppKit.NSButton` |
| HarmonyOS | ArkUI Button 节点 |

以下成员在所有平台上都可用，另有说明的除外。

| 成员 | 类型 | 说明 |
|---|---|---|
| `Content` | `string?` | 按钮文字 |
| `IsEnabled` | `bool`，默认 `true` | 是否希望按钮可用 |
| `IsEnabledEffective` | `bool`，只读 | `IsEnabled` 与 `Command.CanExecute` 合成的结果，平台按它启用或禁用按钮 |
| `Click` | 事件 | 点击。先触发 `Click`，再在按钮可用时执行 `Command` |
| `Command`、`CommandParameter` | `ICommand?`、`object?` | 由框架实现，不使用平台自己的命令机制。它们在 `Button` 上，不在 `IButton` 接口上 |
| `Foreground` | `Color?` | 文字颜色。`null` 表示使用平台默认颜色 |
| `TextStyle` | `FontDescriptor` | 字体、字号、字重和斜体。默认值表示使用平台默认字体 |
| `Background` | `Brush?`，来自 `IView` | 原生按钮只支持纯色。渐变和图片按“未设置”处理，显示平台默认背景 |
| `Width`、`Height`、`Min*`、`Max*` | 来自 `IView` | 由框架布局计算，再写到原生按钮 |
| `Focusable` | `bool`，`Button` 默认 `true` | 只有 HarmonyOS 会写到原生按钮，其他平台保留原生按钮自己的焦点行为 |

没有设置宽度或高度时，框架向原生按钮查询合适的尺寸。WinForms 的处理器不提供这个尺寸，没有设置的一维按 0 处理，所以在 WinForms 上要设置尺寸，或由父容器拉伸。

macOS 设置 `Background` 后会关闭系统边框（`Bordered = false`），清空后恢复。

### 不支持的成员

- `Cursor`：原生按钮的处理器不处理光标，设置后没有效果。
- 内边距、内容对齐、图片、描边、圆角、默认按钮和取消按钮：`IButton` 没有对应成员。需要这些外观时使用自绘按钮。

## 2. 原生属性对比

本节和后两节列出**平台自己有什么**，不代表框架已经提供。

图例：`✅` 原生支持，`⚠️` 需要组合或间接实现，`❌` 不具备。

| 能力 | WinForms | WinUI 3 | Wasm | GTK3 | GTK4 | Android | iOS | macOS |
|---|---|---|---|---|---|---|---|---|
| **文字** | `Text` ✅ | `Content` ✅ | `textContent` ✅ | `Label` ✅ | `Label` ✅ | `Text` ✅ | `Title` ✅ | `Title` ✅ |
| **启用态** | `Enabled` ✅ | `IsEnabled` ✅ | `disabled` ✅ | `Sensitive` ✅ | `Sensitive` ✅ | `Enabled` ✅ | `Enabled` ✅ | `Enabled` ✅ |
| **可见性** | `Visible` ✅ | `Visibility` ✅ | `display` ✅ | `Visible` ✅ | `Visible` ✅ | `Visibility` ✅ | `Hidden` ✅ | `Hidden` ✅ |
| **背景填充** | `BackColor` ⚠️ | `Background` ✅ | `background` ✅ | CSS ✅ | CSS ✅ | `Background` ⚠️ | `BackgroundColor` ✅ | `CALayer`/`BezelStyle` ⚠️ |
| **背景渐变** | ❌ 需 GDI+ | `LinearGradientBrush` ✅ | CSS ✅ | CSS ✅ | CSS ✅ | ⚠️ 需 Drawable | `CAGradientLayer` ✅ | `CAGradientLayer` ✅ |
| **描边** | ❌ 需 GDI+ | `BorderBrush`+`BorderThickness` ✅ | CSS ✅ | CSS ✅ | CSS ✅ | ⚠️ 需 Drawable | `CALayer.BorderWidth/Color` ✅ | `CALayer.BorderWidth/Color` ✅ |
| **圆角** | ❌ 需 GDI+ | `CornerRadius` ✅ | CSS ✅ | CSS ✅ | CSS ✅ | ⚠️ 需 Drawable | `CALayer.CornerRadius` ✅ | `CALayer.CornerRadius` ✅ |
| **逐边不等宽描边** | ❌ | `Thickness` ✅ | CSS ✅ | CSS ✅ | CSS ✅ | ❌ | ❌ `CALayer` 只有单值 | ❌ `CALayer` 只有单值 |
| **逐角不同圆角** | ❌ | ✅ | CSS ✅ | CSS ✅ | CSS ✅ | ⚠️ 需自绘 | ❌ `CALayer` 只有单值 | ❌ |
| **前景/文字色** | `ForeColor` ✅ | `Foreground` ✅ | CSS `color` ✅ | CSS ✅ | CSS ✅ | `SetTextColor` ✅ | `SetTitleColor` ✅ | `ContentTintColor` ✅ |
| **字体** | `Font` ✅ | `FontFamily/Size/Weight/Style` ✅ | CSS ✅ | CSS ✅ | CSS ✅ | `SetTypeface`/`SetTextSize` ✅ | `TitleLabel.Font` ✅ | `Font` ✅ |
| **内边距** | `Padding` ✅ | `Padding` ✅ | CSS ✅ | CSS ✅ | CSS ✅ | `SetPadding` ✅ | `ContentEdgeInsets` ✅ | `ContentInsets` ✅ |
| **内容对齐** | `TextAlign` ✅ | `HorizontalContentAlignment` ✅ | CSS ✅ | `Label` 的 `Xalign` ✅ | `Label` 的 `Xalign` ✅ | `SetGravity` ✅ | `ContentHorizontalAlignment` ✅ | `Alignment` ✅ |
| **最小尺寸** | `MinimumSize` ✅ | `MinWidth/MinHeight` ✅ | CSS ✅ | `WidthRequest` ✅ | `WidthRequest` ✅ | `SetMinimumWidth/Height` ✅ | `Frame` ✅ | `Frame` ✅ |
| **最大尺寸** | `MaximumSize` ✅ | `MaxWidth/MaxHeight` ✅ | CSS ✅ | ❌ 无 | ❌ 无 | `SetMaxWidth/Height` ✅ | `Frame` ✅ | `Frame` ✅ |
| **图片** | `Image`+`ImageAlign` ✅ | `Content = ImageIcon` ✅ | `<img>` ✅ | `Gtk.Image` 子控件 ✅ | ✅ | `SetCompoundDrawables` ✅ | `SetImage` ✅ | `Image` ✅ |
| **默认按钮** | `IsDefault` ✅ | `Style = AccentButtonStyle` ⚠️ | ❌ | `HasDefault` ✅ | `HasDefault` ✅ | ❌ | ❌ | `KeyEquivalent` ✅ |
| **取消按钮** | `DialogResult` ✅ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| **自动尺寸** | `AutoSize`+`AutoSizeMode` ✅ | `Width=NaN` 即自动 ✅ | ✅ | ✅ | ✅ | `WrapContent` ✅ | `SizeToFit()` ✅ | `SizeToFit()` ✅ |
| **Tab 停靠** | `TabStop` ✅ | `IsTabStop` ✅ | `tabIndex` ✅ | `CanFocus` ✅ | `CanFocus` ✅ | `Focusable` ✅ | `CanBecomeFocused` ✅ | `RefusesFirstResponder` ✅ |
| **光标** | `Cursor` ✅ | `ProtectedCursor` ⚠️ | CSS ✅ | `Gdk.Cursor` ⚠️ | `Gdk.Cursor` ⚠️ | ⚠️ | ❌ | `NSCursor` ✅ |
| **工具提示** | `ToolTip` ✅ | `ToolTipService` ✅ | `title` ✅ | `TooltipText` ✅ | `TooltipText` ✅ | `TooltipText` ✅ | ❌ | `ToolTip` ✅ |
| **风格外观** | `FlatStyle`+`FlatAppearance` ⚠️ | `Style="{StaticResource ...}"` ⚠️ | ❌ | CSS ✅ | CSS ✅ | `Style` ⚠️ | `UIButtonType` ⚠️ | `BezelStyle` ⚠️ |

### 预置外观

除 Wasm 外，各平台都有预置外观，但可选值彼此不兼容：

| 平台 | 预置外观 | 可选值 |
|---|---|---|
| WinForms | `FlatStyle` | Standard / Flat / Popup / System |
| WinUI | `Style` 资源键 | DefaultButtonStyle / AccentButtonStyle |
| Wasm | 无 | 无 |
| GTK3/GTK4 | CSS class | `suggested-action` / `destructive-action` |
| Android | `Style` / Material 主题 | Widget.Material.Button / OutlinedButton / TextButton |
| iOS | `UIButtonType` | System / DetailDisclosure / InfoLight / ContactAdd / Close ... |
| macOS | `NSBezelStyle` | Rounded / RegularSquare / TexturedSquare / Circular ... |

这些值是各平台界面规范的一部分，没有共同含义，所以框架不提供统一的枚举。

## 3. 原生方法对比

| 能力 | WinForms | WinUI 3 | Wasm | GTK3 | GTK4 | Android | iOS | macOS |
|---|---|---|---|---|---|---|---|---|
| **用代码触发点击** | `PerformClick()` ✅ | `AutomationPeer.Invoke()` ⚠️ | `el.click()` ✅ | `Clicked()` emit ⚠️ | `EmitClicked()` ⚠️ | `PerformClick()` ✅ | `SendActionsForControlEvents` ⚠️ | `PerformClick()` ✅ |
| **设置文字** | `Text =` | `Content =` | `textContent` | `Label =` | `Label =` | `Text =` | `SetTitle` | `Title =` |
| **设启用态** | `Enabled =` | `IsEnabled =` | `disabled` | `Sensitive =` | `Sensitive =` | `Enabled =` | `Enabled =` | `Enabled =` |
| **主动重绘** | `Invalidate()` ✅ | `InvalidateArrange()` ✅ | 浏览器自动 ✅ | `QueueDraw()` ✅ | `QueueDraw()` ✅ | `Invalidate()` ✅ | `SetNeedsDisplay()` ✅ | `SetNeedsDisplay` ✅ |
| **按内容自适应尺寸** | `PerformLayout()` ⚠️ | 自动 ✅ | 自动 ✅ | 自动 ✅ | 自动 ✅ | 自动 ✅ | `SizeToFit()` ✅ | `SizeToFit()` ✅ |
| **加载图片** | `Image =` | `new BitmapIcon` | `<img>` | `Gtk.Image` | `Gtk.Image` | `SetCompoundDrawables` | `SetImage` | `Image =` |

用代码触发点击的含义不同：WinForms、Android、macOS 的 `PerformClick()` 和 Wasm 的 `el.click()` 会走完整的点击流程，并触发点击事件。WinUI 和 iOS 没有等价方法，只能借助自动化接口或发送控件事件。

## 4. 原生事件对比

| 事件 | WinForms | WinUI 3 | Wasm | GTK3 | GTK4 | Android | iOS | macOS |
|---|---|---|---|---|---|---|---|---|
| **Click** | `Click` ✅ | `Click` ✅ | `click` ✅ | `Clicked` ✅ | `Clicked` ✅ | `SetOnClickListener` ✅ | `TouchUpInside` ✅ | `Target/Action` ✅ |
| **按下** | `MouseDown` ✅ | `PointerPressed` ✅ | `pointerdown` ✅ | `ButtonPressEvent` ✅ | `GestureClick` ✅ | `Touch` ✅ | `TouchDown` ✅ | `MouseDown` ✅ |
| **抬起** | `MouseUp` ✅ | `PointerReleased` ✅ | `pointerup` ✅ | `ButtonReleaseEvent` ✅ | `GestureClick` ✅ | `Touch` ✅ | `TouchUpInside/Outside` ✅ | `MouseUp` ✅ |
| **进入/离开** | `MouseEnter/Leave` ✅ | `PointerEntered/Exited` ✅ | `mouseenter/leave` ✅ | `Enter/Leave` ✅ | `EventControllerMotion` ✅ | ⚠️ 需 OnTouchListener | `TouchDragEnter` ⚠️ | `MouseEntered/Exited` ✅ |
| **获得/失去焦点** | `GotFocus/LostFocus` ✅ | `GotFocus/LostFocus` ✅ | `focus/blur` ✅ | `FocusInEvent` ✅ | `EventControllerFocus` ✅ | `SetOnFocusChangeListener` ✅ | `EditingDidBegin/End` ✅ | `BecomeFirstResponder` ⚠️ |
| **键盘按下** | `KeyDown` ✅ | `KeyDown` ✅ | `keydown` ✅ | `KeyPressEvent` ✅ | `EventControllerKey` ✅ | `SetOnKeyListener` ✅ | ❌ 需自定义 | `KeyDown` ✅ |
| **双击** | `DoubleClick` ✅ | `DoubleTapped` ✅ | `dblclick` ✅ | ⚠️ 需计时器 | `GestureClick(n_press=2)` ✅ | `GestureDetector` ⚠️ | ⚠️ 需计时器 | `MouseDown` 判次数 ✅ |
| **长按** | ⚠️ 需计时器 | `Holding` ✅ | ⚠️ 需计时器 | ⚠️ 需计时器 | `GestureLongPress` ✅ | `SetOnLongClickListener` ✅ | `LongPressGesture` ✅ | ⚠️ 需计时器 |
| **右键/次键** | `MouseUp` 判键 ✅ | `RightTapped` ✅ | `contextmenu` ✅ | `ButtonPressEvent` 判键 ✅ | ✅ | `ContextClick` ✅ | ❌ | `RightMouseDown` ✅ |
| **文字变化** | `TextChanged` ✅ | 无直接事件 | MutationObserver | ⚠️ | ⚠️ | ❌ | ❌ | ❌ |

- 只有点击事件在各平台上含义一致，所以 `IButton` 只提供 `Click`。
- GTK4 用控制器和手势代替 GTK3 的输入信号，例如 `ButtonPressEvent` 改为 `GestureClick`。这是结构上的差别，不是改名。
- iOS 的 `UIControlEvents` 是可以组合的标志位，GTK 和 WinForms 是独立事件。拖到按钮外再抬起时，各平台的默认行为不同。
- 用空格或回车触发按钮由各平台的原生按钮处理，框架不另外提供按钮键盘事件。

## 5. 编写处理器时的注意事项

- 处理器拿不到 `Button` 类型。原生点击要调用 `IButton.OnClick`，由框架触发 `Click` 和执行命令。
- 启用状态读取 `IsEnabledEffective`，不要读取 `IsEnabled`。
- `Width`、`Height` 和布局命令 `LayoutCommands.SetFrame` 都会写原生尺寸，最后以布局结果为准。
- 按钮的尺寸由原生控件给出，所以改变文字或字体时，要先写到原生控件，再重新测量。处理器通过 `IIntrinsicSizeReporter` 提供尺寸。
- Android 和 HarmonyOS 的命令映射以 `MxuiPlatformCommands.Default` 为基础，它已经包含 `SetFrame`。
