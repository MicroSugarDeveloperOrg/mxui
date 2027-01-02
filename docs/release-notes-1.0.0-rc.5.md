# Mxui 1.0.0-rc.5 发布说明

1.0 的第五个候选版。之后还有一个 1.0.0-rc.6，用来解决这一版留下的问题，然后发布 `1.0.0`。新增蓝牙库，修复了迁移和使用中发现的问题。从 rc.4 升级只要改版本号，不需要改代码。

## 版本

**所有的包现在用同一个版本号 `1.0.0-rc.5`**，包括鸿蒙的包。鸿蒙的包以前是 `0.1.0-preview.12`，升级时请一起改。版本号统一不代表验证程度相同，每个平台实际验证过什么，见[支持的平台](supported-platforms.md)。

从 rc.4 升级时，把 `Mxui.Sdk`、`MxuiVersion` 和直接引用的扩展包都改成 `1.0.0-rc.5`。

## 新增

- **控件在触摸设备上更容易点中**：手机和平板上，多选框、按钮样式的单选组、开关按钮、分段控件、滑块、树选择、级联选择、可关闭的标签、分页按钮、微调按钮和纵向菜单项的点按范围不小于 44。宽屏时列表、表格和树的行高不变。
- **mxaml 的 `KeyBinding`、`PointerBinding` 可以用 `RelativeSource`、`ElementName` 和 `Source` 绑定**，与 WPF 相同。数据模板里可以直接执行页面的命令。
- **鸿蒙的扩展包可以自带 ArkTS 代码**：引用这样的包后，`Mxui.Sdk` 在构建时自动接好，不用手工复制文件。自己写扩展包的方法见[扩展的登记](application-extension-registration.md)。

### 扩展包

- **蓝牙（BLE）**：`Mxui.Bluetooth` 提供扫描、连接、读写和类似串口的通道，用来与带蓝牙模块的设备通讯。平台包有 `Mxui.Android.Bluetooth`、`Mxui.iOS.Bluetooth`、`Mxui.HarmonyOS.Bluetooth`、`Mxui.macOS.Bluetooth`、`Mxui.Windows.Bluetooth` 和 `Mxui.Linux.Bluetooth`，在平台入口调用对应的 `Use…Bluetooth()`。浏览器还不支持。
  **这几个包还没有与真实的蓝牙设备连接过**，接口可能根据实测的结果调整。用来控制会运动的设备时，设备端必须自己有超时停止和急停，不能只靠手机或电脑上的程序。

## 修复

- **高度小的单行输入框，文字不再被切掉。** 高度小于 28 时，文字以前向上偏，24 以下切掉顶部，默认行高的 `DrawingListBox` 里放输入框就会这样。现在保持垂直居中；内边距放不下时，文字可以画到边框内侧。高度足够的输入框不变。
- **在 VS 里调试时，清空绑定到数字的输入框不再停住。** 框架以前在内部抛出再接住一个 `FormatException`，打开“仅我的代码”时 VS 会停在应用的代码上。程序本来就不会退出，现在不再抛这个异常；验证错误、红框和源的值与以前相同。
- **单行 `DrawingTextBox` 的 `TextAlignment` 设居中、靠右现在有效。**
- **设了 `Trimming` 的文字也画下划线、装饰线和 `Run` 的背景色。**
- **`DrawingPath.GetPointAtDistance` 接受 `GetLength()` 返回的原值**，以前在终点可能抛 `ArgumentOutOfRangeException`。
- **树选择和级联选择有了下拉箭头**，占位文字是灰色，与下拉框一致。
- **GTK 中文环境下，小号分段控件的高度正确了。**
- **鸿蒙的软件渲染**：渐变文字和图片画刷不再画成一种颜色；使用颜色滤镜或像素特效时，不再整帧画不出来。

## 行为变化

- **从右到左的文字（阿拉伯文、希伯来文）在单行 `DrawingTextBox` 里现在靠右显示**，与 WPF 相同；以前靠左。
- **多行 `DrawingTextBox` 设了 `HorizontalContentAlignment="Center"` 时，每一行分别居中。**
- **`DrawingTextBoxPresenter.ClipToBounds` 的默认值从 `true` 改为 `false`**。文字由输入框自己裁切，画出来的范围不变，只有自己写输入框模板的应用需要留意。

## 已知限制

除上面已修复的，与 [1.0.0-rc.4](release-notes-1.0.0-rc.4.md) 相同。另外：

- **WinForms 软件渲染时，`g`、`y`、`p` 这类字母可能少最底一行像素**，以前就是这样。GPU 渲染没有这个问题。
- **浏览器里使用颜色滤镜**（`DrawingColorMatrixEffect`、`DrawingComponentTransferEffect`）时，除了 WebGL2（`NativeGpu`），这个元素和在它后面画的内容都不显示；DOM 模式（`Mxui.Wasm.Render.Dom`）下整个页面是空白，使用 `DrawingPixelEffect` 也一样。以前就是这样。下一个候选版 1.0.0-rc.6 解决。
- **鸿蒙的软件渲染**不画文字描边，也不支持边缘模式和文字选项，设置了没有效果，不会报错。**鸿蒙的 GPU 渲染**使用文字描边时会出错，那一帧是空白。高度在 24 左右的单行输入框里，`g`、`j`、`p`、`y` 会少最底一行像素。下一个候选版 1.0.0-rc.6 解决。
- **安卓的 Release 构建里，3D 的半透明材质画成不透明，自发光也不亮**。以 .NET 10 为目标时才有，.NET 11 没有这个问题。下一个候选版 1.0.0-rc.6 解决。
- **WinUI 的 GPU 渲染（`NativeGpu`）下，用 `UseRender3D()` 注册的 `DrawingViewport3D` 画不出来**，`RenderError` 是 `GPU resource type is not supported by this backend.`。引用 `Mxui.Render3D.Direct3D11`，给视口设 `SessionFactory = () => new Direct3D11Session()` 就正常。下一个候选版 1.0.0-rc.6 解决。
- **3D 场景里用 `Mesh3DContent` 的节点不理会 `Material3D` 的颜色、贴图和透明度**。创建网格时直接给 `color`、`texture` 和 `alphaMode`。下一个候选版 1.0.0-rc.6 解决。
- **3D 场景超过批次上限（默认 1024）以后，视口不会自己恢复**。换回小场景后调用 `RetryRendering()`；或者用 `new Scene3DGraph(Render3DSceneBudgets.Industrial)` 提高上限。下一个候选版 1.0.0-rc.6 解决。
