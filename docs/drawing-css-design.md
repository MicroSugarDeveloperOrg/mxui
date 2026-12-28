# 自绘控件的 CSS

自绘控件可以用 CSS 写样式。它是为自绘控件设计的受控语法，不是浏览器 CSS 的兼容层。

`.mxcss` 只在构建时解析，并生成静态 `DrawingStyleSheet` 工厂；运行时不解析文本，也不反射查找成员。XAML Style 与 CSS 共用 Setter 和资源生命周期，但 XAML 不使用 CSS specificity。类型、属性及值类型在构建期从源码和引用程序集中自动发现；symbols JSON 只是可选的显式扩展。

## 选择器与作用域

- 选择器列表用 `,` 分隔，每一项独立计算 specificity；支持已登记的类型、`*`、`#id`、`.class`、`:state`、后代空格和直接子级 `>`，可在复合选择器中组合。
- 支持 `:not(...)`、`:nth-child(An+B)`、`:nth-last-child(An+B)`（含 odd/even/整数）。nth 按逻辑兄弟顺序而非绘制顺序匹配。
- `:template` 是模板内部专用条件：仅匹配实例化模板视觉树中的节点（含其后代），不匹配模板宿主或投影进模板的普通逻辑内容。它按 class 级 specificity 计分，但不把规则升级为 `StyleTrigger`；同时含状态伪类时仍使用 `StyleTrigger`。
- 关系匹配沿 `StyleParent`，模板视觉根以 `TemplatedParent` 回退。附着时给出的 scope 是硬边界；`AttachScope(root)` 将样式表附着到子树中的每个内建自绘控件，`Attach(target)` 只作用于目标，不隐式扩散到后代。
- 不提供浏览器文档根、DOM、伪元素或 `@media` 语义；`[Property=Value]` 是强类型 BindableProperty 条件，不是 DOM 属性查询。未知选择器构建失败。

## 属性值

| symbols `kind` | 支持的 CSS 整值 | 生成值 |
| --- | --- | --- |
| `String` | 双引号字符串 | `string` |
| `Boolean` | `true`、`false` | `bool` |
| `Double` | 有限数字，固定或相对单位，`calc()`、`min()`、`max()`、`clamp()` | `double`（绘制逻辑单位） |
| `Opacity` | 0–1 无单位数或 0–100% | `double`（组透明度） |
| `Effects` | `none` 或空格分隔的 `opacity(...)` / `clip(x,y,width,height)` / `blur(sigma)` / `drop-shadow(sigma,x,y,color)` | 不可变 `DrawingEffectChain` |
| `Color` | CSS 颜色 | `MicroSugar.Mxui.Media.Color` |
| `Brush` | CSS 颜色；`linear-gradient()`、`radial-gradient()`、`conic-gradient()` 及其 `repeating-` 形式 | `SolidColorBrush` 或渐变画笔 |
| `FontFamily` | `system` 或双引号包围的已安装字族名 | Core `FontFamily` |
| `FontWeight` / `FontStyle` | `normal`/`bold` 与 `normal`/`italic` | Core 字重/斜体枚举 |
| `Transform` | `translate(x,y)`、`scale(x,y)`、`matrix(m11,m12,m21,m22,dx,dy)` | 可逆 `DrawingTransform` |

颜色使用 `#rgb`、`#rgba`、`#rrggbb`、`#rrggbbaa`（**alpha 在最后**）、148 个 CSS 命名色及 transparent、现代／旧式 RGB/HSL、HWB、Lab/LCH、OKLab/OKLCH，以及预定义 `color()` 色彩空间。静态字面量在构建期转换为 sRGB8，广色域输入使用 Local MINDE 映射；`currentColor` 的 Setter／自定义属性值在消费控件上观察前景色。`Color.FromHtml` 和既有 XAML 的四／八位顺序继续为 ARGB，CSS 标准 darkgray 与既有 C#／XAML DarkGray 调色板值分别保留。图像画笔使用 XAML 对象或资源。

同一显式 `Color`/`Brush` 符号也能在 XAML Style 的直接字面量 Setter 中生成相同的 Style IR。对象树 XAML 的 `.Resources` 另支持带 `x:Key` 的 `<Color>`、`<Brush>`、`<FontFamily>` 标量资源，以及静态构造的 `SolidColorBrush`、`LinearGradientBrush`、`RadialGradientBrush` 对象；Binding 的标量类型范围不因此扩大。

`Double` 的无单位数字与 `px`、`dp` 都是绘制逻辑单位。固定换算采用 CSS 的 96 px/in：`pt=96/72`、`in=96`、`cm=96/2.54`、`mm=96/25.4`。`calc(...)` 支持一元正负号、括号及 `+ - * /`；加减要求两侧同为长度或同为无单位数，长度不能彼此相乘，也不能作除数，除零和溢出报错。`%`、`em`、`rem`、`vw`、`vh` 和 `var()` 可以写进 `calc()`，也可以用 `min()`、`max()`、`clamp()`；它们在布局时求值，其余在构建期算好。

`Effects` 的函数按书写顺序从外到内作用于整棵子树。`opacity(...)` 采用上述透明度数值范围；`clip(...)` 的四个参数是有限的裸数字，宽高非负。`blur(sigma)` 和 `drop-shadow(sigma,x,y,color)` 的数字采用绘制逻辑单位，可用 `px` 和常量 `calc(...)`；sigma 为 0–64，颜色使用 CSS 色值。效果函数内部不解析变量或资源，未知函数在构建期报错。XAML Style/Object/Template 的 `effects` 字面量使用相同函数形式。WinForms、GTK3/GTK4、iOS/macOS 和 Android 使用离屏效果路径；WinUI 使用 Win2D 的效果；Wasm 在浏览器支持时使用 Canvas2D 滤镜。

## 自定义属性与资源

### 边距和圆角

Thickness/CornerRadius 除一/二/四项逗号语法外，CSS 支持一到四项空白简写，分量使用固定或相对长度。圆角可以用 `/` 分开水平和垂直半径，得到椭圆圆角。Thickness 的空白写法按上/右/下/左展开，再映射到 Core Left/Top/Right/Bottom；CornerRadius 按左上/右上/右下/左下。逗号语法使用公共构造函数的参数顺序。示例 `margin: 4px 8px` 等于 Core `new Thickness(8,4)`；`corner-radius: 1px 2px 3px` 等于四角 1/2/3/2。`thickness(...)`/`corner-radius(...)` 变量、回退和显式构造参数共用字面量实现。同一规则用两个别名声明同一 BindableProperty 在构建期拒绝。

### 变量

前置的 `:root` 块定义样式表默认变量；普通规则可声明 `--name`。值可为上述标量、颜色、`var(--other[, fallback])` 或 `resource(key)`。变量声明按 scope 距离、specificity、附着顺序和声明顺序合并；每个祖先节点先计算变量，再将结果沿 `StyleParent` 继承。`:root` 对其他变量的引用保留为运行时静态 IR，不在构建期替换，因此能看到局部和跨样式表的覆盖。无回退的 `:root` 直接引用环在构建期拒绝；运行时的动态缺失或循环使用回退，仍无值则撤销 Setter。

`var()` 仅支持整值替换，缺失时可使用嵌套 `var()`、字面量或 `resource(key)` 回退。颜色自定义属性保留为 `Color`，消费目标是 `Brush` 时在应用处包装为 `SolidColorBrush`。其他不匹配的类型抛错，不做任意字符串转换。变量中的资源在声明节点求值并以计算值继承；Setter 直接 `resource(key)` 与 `var()` 资源回退在消费节点求值。资源遮蔽、更新、移除和重挂载都重新求值；会话撤销时解除订阅并恢复较低优先级的贡献。

对象树 XAML 可在 `<DrawingScene.Resources>` 等资源节中声明 `<ThemeDictionary Variant="light">` / `dark`，字典内使用带 `x:Key` 的 `x:String`、`x:Double`、`x:Boolean`、`Color`、`Brush`、`FontFamily`，以及静态构造的三种 Brush 对象。编译器为每个主题字典生成静态赋值，重复 Variant、重复键及无效字面量在构建期报错。CSS 的 `resource(key)` 在消费节点按有效 `ThemeVariant` 解析；根主题变化或子树局部覆盖不需要重建控件。`FactoryResource` 和自绘控件对象资源仍限于普通资源节。

## 诊断与代码生成

注释、引号中的 `; : { }` 及嵌套函数括号在构建期扫描；规则块不能嵌套。编译错误携带原 `.mxcss` 文件、行列和稳定的 `MXUI1001` 语法、`MXUI1002` 选择器或 `MXUI1003` 声明错误码；颜色、数值表达式及选择器尽量指向错误 token。生成代码直接引用注册的类型、属性与值构造器，NativeAOT 不需动态代码。

## 关键帧动画声明

规则内可声明 `animation-<已登记属性名>: keyframes(时长, 位置=值, ...);`。位置为 0–100%，必须从 0% 到 100% 严格递增，至少两帧；时长和可选 `delay` 使用 `ms` 或 `s`。可选 `repeat` 为正整数，`reverse` 为布尔值，`easing` 为 `Linear`、`EaseIn`、`EaseOut` 或 `EaseInOut`。例：`animation-opacity: keyframes(100ms, delay=10ms, repeat=2, reverse=true, 0%=1, 50%=0.5, 100%=1);`。只允许 Double/Opacity、Color 和 Transform 符号；颜色帧不接受 null，矩阵帧逐段验证可逆。声明生成静态 `DrawingStyleAnimation`，选择器失配或租约撤销会释放动画贡献。同属性多条命中规则由样式优先级与级联顺序选出唯一胜者。XAML Style 的 `<Animation>`/`<Keyframe>` 使用同一套动画，详见[动画](drawing-animation-design.md)。

也支持标准 CSS 的 `@keyframes`、animation／transition 长写法和简写、无限次数和逐段缓动。上面的紧凑 keyframes 语法是框架扩展。

## 限制

这不是完整的 Web CSS。`@container` 支持按容器宽高筛选规则，例如 `@container (max-width: 400px) { ... }`。`@import`、媒体查询、CSSOM、运行时解析样式及未登记属性都不支持，遇到时会报错，不会静默忽略。

## CSS 与 XAML 的颜色写法不同

MXAML／XAML 颜色属性与资源按 `#ARGB`／`#AARRGGBB` 解析（alpha 在前），与 Core Color 一致；CSS 仍按 `#RGBA`／`#RRGGBBAA` 解析。两者在编译期转换为同一颜色值 IR。XAML 渐变色标、颜色动画和类型明确的绑定回退值也遵守 alpha-first；内嵌的 CSS effects 表达式保留 CSS 语法。
