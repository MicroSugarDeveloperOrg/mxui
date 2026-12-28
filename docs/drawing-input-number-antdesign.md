# InputNumber 数字输入框

`DrawingNumericUpDown` 是数字输入框，值类型为 `decimal?`，编辑内容在提交时才写入 `Value`。默认主题的尺寸、外观、状态与步进交互参考 [Ant Design InputNumber](https://ant.design/components/input-number/)。

## 使用

```xml
<DrawingNumericUpDown Minimum="0" Maximum="10000" Increment="0.25"
    Precision="2" CultureName="zh-CN" Placeholder="请输入金额"
    a:InputNumberAssist.Prefix="¥" a:InputNumberAssist.Suffix="CNY" />
```

`a` 对应 `using:MicroSugar.Mxui.DrawControls.Styles`。`ValueProperty` 默认双向绑定；示例 `RenderSampleInputNumbers` 将其绑定到普通 `INotifyPropertyChanged` ViewModel 的 `decimal? Value`，同时展示业务命令赋值、清空和控件步进命令。

| 核心属性/操作 | 行为 |
| --- | --- |
| `Value` | 可空 decimal；空输入提交为 null，保持 decimal 精度，不经 double 计算 |
| `Minimum / Maximum / Increment` | 范围与正步长；值收敛到范围内，溢出到达对应端点 |
| `Precision` | null 保持原精度；0–28 位小数，使用 AwayFromZero 舍入后按范围收敛 |
| `FormatString / CultureName` | 格式与文化配置；默认 G，设置 Precision 后默认显示对应位数；示例另含 de-DE/N2 |
| `Text / HasInvalidText` | Text 是编辑草稿；Enter、失焦或步进提交，无效输入保留已提交 Value 并进入错误状态 |
| `IsReadOnly / Placeholder` | 可绑定只读和占位文字 |
| `IsKeyboardEnabled` | 默认 true，控制 ↑/↓、Enter、Esc；不关闭普通文本编辑 |
| `IsWheelEnabled` | 默认 false；启用后仅聚焦且指针在编辑器内时滚轮步进，修饰键滚轮不修改值 |
| `IncreaseCommand / DecreaseCommand` | 支持 CanExecute，结合范围、只读、禁用与 IME 状态执行 |
| `CommitCommand / CancelCommand` | 提交草稿或恢复已提交值；无草稿时不截获 Esc |

格式与解析使用十进制数值语义；金额/百分比标签可通过 Prefix/Suffix 展示，数值本身保持 ViewModel 定义的单位。不支持任意字符串大数、JS formatter/parser 和独立水平 spinner 模式。

## 外观与分层

`InputNumberAssist` 提供 Size（Small/Medium/Large，对应 24/32/40）、Variant（Outlined/Filled/Borderless/Underlined）、Status（None/Error/Warning）、Prefix、Suffix、ShowControls、AlwaysShowControls。默认悬停或聚焦时展开右侧上下箭头；AlwaysShowControls=true 时常显，ShowControls=false 时关闭按钮。只读及禁用隐藏步进按钮。错误草稿及绑定验证错误优先于手动状态。

`AntDesignInputNumberLayout` 仅负责主题属性、前后缀、22px 按钮区及共享文字视口。布局使用框架逻辑坐标，RTL 只镜像一次。外观贡献采用 provider 优先级，应用本地值优先；模板卸载时撤销贡献和订阅，用户提供的前后缀内容按借用关系处理。默认模板拥有边框绘制，核心不重复绘制一层边框。

数值解析、提交、范围、舍入、键盘、滚轮、命令和焦点行为均在 DrawControls；核心不依赖 DrawControls.Styles。第三方模板只需提供名为 `PART_TextBox` 的 `IDrawingTextEditorPart`，无需继承或包装 DrawingTextBox。`PART_IncreaseButton / PART_DecreaseButton` 可选，控件响应它们的 Click；**不要对这两个命名部件再绑定同一个步进命令**。模板其他按钮可独立使用公开命令。

键盘顺序访问编辑器一次；直接 Focus/辅助功能焦点转交当前功能编辑器。箭头使用 DrawingRepeatButton 和宿主帧时钟，释放后停止，不额外产生一次 Click。长按是功能输入，统一关闭外观动效后仍可使用。颜色过渡和焦点光晕在 Styles 层，遵守全局动效/减少动态效果设置。

## InputNumber 动效

参考 [官方样式定义](https://github.com/ant-design/ant-design/blob/master/components/input-number/style/index.ts) 的交互：按钮区在 200ms 内渐显并从 0 展开到 22px，移出且失焦后淡出收起；悬停上、下按钮分别平滑调整为 60%/40% 与 40%/60%。按钮文字色和悬停/按下背景也使用 200ms 过渡。后缀位置和编辑器预留区域直接使用同一个宽度采样，RTL 同步镜像，文字、选择区、光标、输入法几何使用统一视口。

几何过渡使用宿主 DrawingScene 动画时钟，颜色使用声明式 BrushTransition，无私有计时器；状态稳定后不再运行几何动画。中途切换悬停方向从当前显示位置继续。关闭全局动效或启用减少动态效果时直接到目标状态；只读/禁用、卸载、更换模板或视觉根时取消当前几何过渡并清理资源。应用本地属性优先。

共享示例有带后缀的自动显隐与始终显示对照。

## 密码框的显隐按钮

密码框的眼睛按钮不抢焦点，一次指针点击只改变一次 IsPasswordRevealed；焦点切换到其他控件时自动隐藏密码。
自定义外置显隐按钮时也应设置 `Focusable=False`，**否则点击会先让密码框失焦并隐藏密码，随后命令又把它显示出来**。
`DrawingButton.Focusable` 的类型默认值为 true，模板中的 False 可以生效，应用显式本地设置优先。
