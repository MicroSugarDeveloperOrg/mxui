# TextLayout 契约

`DrawText` 继续表示无需预先测量的单行即时绘制。需要测量、换行、对齐、截断或复用原生排版结果时，
使用 `TextLayoutRequest`、`TextLayoutMetrics` 和 `TextLayout`。三者不能由业务层用 `DrawText` 的估算结果代替。

## 请求与约束

`TextLayoutRequest` 是不可变值语义对象，也是布局缓存的完整键。键包含文字、字体首选项、宽高约束、
换行、对齐、截断、方向、最大行数、显式行高和语言。相等与哈希按这些字段逐项比较；它只适合当前
进程内缓存，不是可持久化哈希或跨版本序列化格式。

- 尺寸与字号使用逻辑像素。`PositiveInfinity` 表示该方向不受约束；0 是合法的折叠约束。有限宽度也是
  `Start`/`Center`/`End` 使用的布局盒宽度，不会在测量后收缩为最长可见行宽。
- `NoWrap` 只接受文字中的显式段落换行；`Wrap` 使用平台 Unicode 断行能力，并允许在单个过长文本运行内继续断开。
- `Start`/`End` 是解析段落方向后的首尾边，不等同于固定的左/右。
- `Auto` 方向交给平台 Unicode 双向算法；显式 LTR/RTL 用于业务已知段落方向的场景。
- `CharacterEllipsis` 与 `WordEllipsis` 只决定发生溢出时的呈现。`HasOverflow` 仍必须报告真实溢出。
- `MaxLines = null` 表示没有额外行数限制；高度约束仍可造成溢出。显式行高必须是正有限值。
- `Language` 是可选 BCP-47 首选项。首选字体不存在或缺少字形时仍由平台原生回退链处理。

## 测量结果

`TextLayoutMetrics.Size` 是实际布局盒尺寸，必须是有限非负值。`Lines` 是构造时复制的只读快照；每行包含：

- 原文字中的 `TextStart` 与 `TextLength`，单位是 .NET UTF-16 code unit，不是字素或 Unicode scalar；
- 相对布局左上角的 `Left`、`Top`、`Width`、`Height` 与 `Baseline`；对齐或未截断溢出可产生负 `Left`；
- `IsTrimmed`，说明该可见行是否使用了截断标记。

行范围按原文字顺序排列且不重叠。换行分隔符可以位于相邻范围之间，不要求计入任一可见行。
空文本可以返回零行和 `Size.Zero`；显式空段落也可以返回长度为 0 的行。`FirstBaseline`/`LastBaseline`
在没有行时为 0。`HasOverflow` 表示宽度、高度或最大行数造成内容不可见，不能从 `IsTrimmed` 反推，
因为 `Trimming.None` 也可能溢出。

基础布局阶段不从这些行指标推导墨迹边界、命中测试、插入光标、字素簇、双向视觉运行或逐字形位置。
后续已加入独立的可选 `ITextHitTestContext` 和 `ITextRangeGeometryContext`；它们由实际绘制布局提供光标、
命中及可能分成多段的选区矩形，不改变 `TextLayoutMetrics` 的行级语义。多行能力由
`IMultilineTextGeometryContext` 单独声明，已接入 WinForms、Win2D/WinUI、Skia、GTK3/GTK4、
Android、iOS/macOS 和 Wasm 三种模式。几何使用相同绘制引擎的保留行及字体；不承诺不同引擎
产生相同字形、塑形或抗锯齿像素。

### 多行几何与光标方向偏好（2026-10-09）

新能力使用 `IMultilineTextGeometryContext : ITextRangeGeometryContext`，不增加已有接口的必需成员。
仅检查 `ITextRangeGeometryContext` 不能推断多行能力；其他后端仍可以明确拒绝多行请求。

- `TextCaretPosition` 保存 UTF-16 索引及 `TextCaretAffinity`。Downstream 使用后一个逻辑文本元素的前沿，
  Upstream 使用前一个元素的后沿。自动换行共享同一索引时，两者分别指向下一行行首／上一行行尾；
  双向文字边界也可有两个不同 X。显式 CR/LF 段落分隔符不会被 affinity 越过。
- 光标与选区端点必须是原文 .NET 文本元素边界：代理对、组合字符以及 CRLF 的内部索引被拒绝，
  抛 `ArgumentOutOfRangeException`。原生塑形簇仍由后端处理，不保证每个合法索引拥有不同的 X。
- `HitTestText` 先按 Y 选择可见行，再查询实际绘制布局的视觉运行，返回位置、affinity、`LineIndex` 及
  `IsInside`。行外点夹到最近行／该行的文本位置；行间等距点选择前一行。`IsInside` 表示行的文字推进
  矩形，包含空格，不是墨迹命中，也不是整个请求宽度。空段落保留真实行索引；空文本使用虚拟行 -1。
- 旧整数 `GetCaretBounds` 在已扩展的后端等同 Downstream；旧整数命中结果仅保留索引，在自动换行处
  不保证能还原所命中的视觉行。需要保留视觉行的调用方应保存新的位置对象。
- 选区按各个可见行的交集查询原生文字区域；一行内的双向运行可以返回不连续矩形。跨行矩形不合并，
  无字形的段落分隔符／空段落不制造整行高亮。零长度合法选区返回空数组，但仍验证端点。
- 当前仅支持未截断、完整可见的行盒。配置 ellipsis、行盒被部分裁剪、查询被隐藏的文本位置或范围，
  抛 `NotSupportedException`；禁止给省略号或不可见文本伪造几何。水平溢出可以返回逻辑几何，调用方
  自行应用绘制裁剪。查询独立于绘制 transform 和 DPI，使用布局局部逻辑坐标。
- 布局宿主、设备、generation、线程及释放校验沿用绘制路径；新查询不会触发另一份文本排版。

```csharp
if (session.Context is IMultilineTextGeometryContext geometry)
{
    using var layout = geometry.CreateTextLayout(new TextLayoutRequest(
        "First line with wrapping\nSecond paragraph", constraint: new Size(140, 160),
        wrapping: TextLayoutWrapping.Wrap));
    var hit = geometry.HitTestText(layout, new Point(12, 30));
    var caret = geometry.GetCaretBounds(layout, hit.Position);
    var selection = geometry.GetTextRangeBounds(layout, 0, layout.Request.Text.Length);
    // caret / selection 为布局局部坐标；用绘制文字的相同 origin、transform 和 clip 呈现。
}
```

| 后端 | 多行几何来源 | 本轮证据／边界 |
| --- | --- | --- |
| Win2D（WinForms GPU、WinUI Render） | 保留的 CanvasTextLayout 原生 caret、hit test、character regions | 硬件 GPU、soft wrap、双向选区及 DPI 像素回归；WinUI 窗口交互仍待实测 |
| WinForms GDI+ | 同一 DrawString 行的 MeasureCharacterRanges，缓存托管坐标 | 原生离屏多行、CRLF、字素、跨帧 Graphics 释放回归；原生字素区域配合 Unicode 17 UAX #9 resolved level，覆盖中性字符、嵌套 override／isolate 与零宽边界 |
| Skia CPU | 保留 HarfBuzz 字形、cluster 推进与 GDEF caret；Unicode 17 UAX #9 视觉运行 | 阿拉伯语连接／连字、印地语、混合方向、RTL 对齐／省略和真实 DrawingTextBox 编辑回归；连字没有 GDEF 时在同一原生簇推进范围内分配字素光标 |
| GTK3 / GTK4 | Pango 实际 LayoutLine 的 IndexToX，UTF-8 到 UTF-16 映射 | 本机原生 Pango/Cairo 多行几何与文字绘制通过；Linux 窗口、跨屏 DPI 仍待实测 |
| Android | StaticLayout 的 selection path、原生 run 方向；NoWrap 每段保留同源 StaticLayout | Render 和 GLES 编译通过，设备输入／显示仍待实测 |
| iOS / macOS | CTLine 双向 caret offset、CTRun 位置和推进 | Render、Metal、Skia 编译通过；CoreText 设备执行仍待实测 |
| 原生 GL/GLES、Metal、Skia GPU | IMultilineDrawingGlyphRasterizer 转发同一保留原生布局 | 框架提供的字形服务全部接入；第三方旧服务不支持时明确抛 NotSupportedException |
| Wasm Canvas2D / WebGL2 / Skia GPU | 浏览器对每条保留视觉行的 DOM Range 查询，检查 DOM 与 Canvas 宽度一致 | Chromium 三种实际上下文、RTL、字素、DPR 2、绘制与释放回归；完整托管示例多行输入／视觉导航（DPR 1.5）通过；其他浏览器仍待实测 |

Wasm 只共享字体与布局契约，三种模式的绘制 context、缓存和资源生命周期仍独立。DOM Range 只用于
几何，临时节点在 finally 移除；不会成为输入目标。托管布局提供每段 Auto 基方向及每条保留视觉行的
UTF-16 resolved level，DOM 按真实字素区域和 level 奇偶决定前／后沿，不再用字符脚本或 collapsed
Range 的单一主光标猜测双向边界。缺少或不匹配的方向元数据、无浏览器文档、DOM／Canvas 字体推进
不一致均明确拒绝提供几何；缓存按方向元数据区分，布局释放清理几何及缓存键。

共享 Unicode 17 UAX #9 实现位于 `Source/Shared/ProjectTextBidiShared`，只由 Render 编译一次；GDI+、
Wasm 和 Skia 使用同一方向解析代码，保留各自原生塑形及字形坐标。GDI+ 和 DOM 原生绘制都是逐视觉行
进行，但方向级别保留整段解析结果，再切出每个视觉行并应用 L1 尾随空白／控制符重置。
原生测量、绘制与 DOM Range 重放换行前的显式 embedding／override／isolate 控制状态；FSI 按完整
isolate 的首个强字符规范为 LRI／RLI，避免首个强字符在后续行时改变方向。携带前缀只属于原生绘制文本，
公开 UTF-16 索引、请求文本及编辑选区保持原值；范围测量跳过前缀索引。截断先闭合携带的状态再绘制省略号，
截断布局仍拒绝提供编辑几何。硬段落（含 CRLF）独立解析，Skia 的段落级别和视觉行 L1／L2 流程继续保留。
DrawingTextBox 跨视觉行时按原段落流向进入相邻行的真实视觉边缘；逻辑行端可能位于重排运行中间，
不能作为视觉箭头的跨行落点。导航快照仍只存托管几何，保留两侧 affinity 和原编辑／选区语义。

浏览器正常段落的测量、绘制和 DOM 几何显式使用 `fontKerning: normal`。含 U+202A–202E 或 U+2066–2069
显式双向控制符的段落统一使用 `none`，避免 DOM 与 Canvas 在多个方向运行交界应用不同的字距调整；
该策略随保留行和 GPU 字形缓存键传递，保留原生塑形／连字能力。原生推进宽度仍需通过一致性检查。
本轮 Chromium DPR 2 在 Canvas2D／WebGL2／CanvasKit 的真实几何、嵌套方向、绘制与释放回归通过；
完整托管示例的新增混合多行键盘测试因焦点落入单行编辑器未完成，不能作为本轮已通过的证据。

### GPU 字形位图与物理像素

GL／GLES 和 Metal 使用实际物理位图尺寸计算采样区域，裁掉向上取整产生的尾部填充，避免把整张
位图压缩到未取整的逻辑尺寸。GL／GLES、Metal、Skia GPU、WebGL2 和 CanvasKit 在无旋转／错切、
累计变换恰等于宿主 DPI 时，把字形位图原点对齐物理像素，最大位移为半个物理像素。
文字布局、光标、选区和裁剪边界仍使用原始逻辑坐标；缓存及上下文继续按后端隔离。
额外缩放、旋转或错切保持原始坐标和线性采样，不强行对齐。字形位图现在按累计逻辑到物理变换的
轴向长度与斜切相关系数选择倍率；宿主 DPI 是下限，额外放大向上归入 1/8 物理倍率档位。按新倍率
切分物理分片、栅格化、上传与计算采样区域，避免继续放大原始 DPI 的旧字形位图。不同原生引擎的字体
回退、hinting 和透明位图抗锯齿仍可能不同，不承诺与 GDI+ 软件显示的像素完全一致。

字形缓存包含实际倍率；倍率变化淘汰同一布局（浏览器为同一字体／方向／塑形行）旧倍率的位图，命中
直接复用。宿主 DPI 变化即使 generation 未改变也清理字形，原生已释放布局的缓存在下一帧收回。
GL 淘汰前提交使用旧纹理的批次，Metal 沿用在途帧完成后释放，Skia 释放缓存 image。WebGL2 释放
空图集页；仍承载其他运行的页受四页上限约束，CanvasKit 删除旧 image。浏览器缓存按不可变内容持有
位图，不持有已释放布局；设备退出、尺寸代际／上下文丢失仍执行原有释放规则。缓存与软件绘制上下文独立，
既有物理分片、缓存容量与资源预算上限继续生效。

验证包含 GL／GLES 与 Skia GPU 真实硬件的放大条纹像素、倍率档位复用、同代际 DPI 更新和释放回归；
Chromium DPR 2 在 WebGL2／CanvasKit 上对照同物理倍率 Canvas2D 的 4 倍放大字形 alpha 覆盖。
原生 Metal／Skia Metal 已针对 iOS／macOS 编译，Apple／Android 设备的显示行为仍待实测。

透明度合成不再按整帧滤镜双缓冲估算：原生 Skia GPU 与 CanvasKit 使用当前设备裁剪区域的一张
RGBA 层。嵌套在用层逐个计入资源预约，上传／缓存准入也考虑这些预约；正常关闭与 Abort 均释放。
原生预算包含主表面、框架缓存和在用层，CanvasKit 的资源预算覆盖框架缓存和在用层；浏览器拥有的
屏幕 framebuffer 不计为框架缓存。这些是框架准入估算，不代表驱动的实际内存峰值。保留预算与
深度上限，软件／GPU 生命周期独立。有界原生 Skia GPU 与 CanvasKit 模糊／阴影按变换后的源区域、
3σ 支持范围及阴影位移并集估算物理面积，每像素 8 字节；无界滤镜仍保守整帧估算。源区域必须
覆盖完整子树及内层滤镜输出。CanvasKit 使用原生 ImageFilter，逻辑参数由原生矩阵一次缩放，并在
滤镜层重放显式矩形／路径源裁剪，保留宿主范围外源像素对可见阴影的贡献。

### 托管 Wasm 多行输入与编辑验证

浏览器输入代理在非组合、可取消的多段 `insertText` beforeinput 中提交完整文本，避免 Chromium
拆分 input 事件后逐次清空代理丢失段落换行；组合输入、重复回声及 AcceptsReturn 规则沿用原逻辑。
代理绑定释放时移除此监听。真实 Chromium DPR 1.5 的完整托管 Canvas2D／WebGL2／CanvasKit
回归明确点击多行绘制控件并确认焦点代理，覆盖换行、混合 RTL／LTR、跨软换行视觉导航、嵌套
双向状态、选区、组合字素删除和撤销／重做。具有相同 UTF-16 索引的两侧 affinity 按实际光标坐标
验证，不以索引不变误判视觉移动失败；此记录不代表其他浏览器或移动设备输入已验收。

### WinForms 输入法初始策略

SurfaceControl 显式使用标准控件默认值 `ImeMode.Inherit`，继承宿主策略；Form 默认为 `NoControl`。
绑定文字输入时不再强制 `On`，也不使用 `Off` 关闭输入法；释放绑定不覆盖期间用户／宿主的新设置。
该共同输入服务适用于 WinForms 软件、原生 GPU 和 Skia GPU 宿主。

Win2D 使用 [GetCaretPosition](https://microsoft.github.io/Win2D/WinUI3/html/M_Microsoft_Graphics_Canvas_Text_CanvasTextLayout_GetCaretPosition.htm)
和 [HitTest](https://microsoft.github.io/Win2D/WinUI3/html/M_Microsoft_Graphics_Canvas_Text_CanvasTextLayout_HitTest_5.htm)
查询原生文字运行；选区来自 [GetCharacterRegions](https://microsoft.github.io/Win2D/WinUI3/html/M_Microsoft_Graphics_Canvas_Text_CanvasTextLayout_GetCharacterRegions.htm)。

### Skia CPU 塑形（2026-10-09）

Skia CPU 的 TextLayout 和即时 DrawText 使用同一 HarfBuzz 链路。每个显式段落独立执行 Unicode 17
UAX #9，保留数字、括号、嵌入／隔离符的级别；视觉行沿用段落结果并执行 L1 空白复位和 L2 重排。
Start/End 根据段落方向决定首尾边，LTR-only 的 RTL 段落续行也不重新猜方向。字体候选仍按既有
FontFamilyResolver 与字体租约选择，以完整字素选字体，再按字体、script 和 bidi level 塑形。

每个可见行保留字形 ID、位置、推进和簇到 UTF-16 的映射；SKTextBlob 仅首次绘制创建并复用。
几何不再测量前缀。连字有 GDEF caret 时读取其原生位置；缺少此表时只均分该簇的原生推进，
因此簇内部光标不保证与系统文字引擎的语言规则相同。换行边界重新塑形，字形不跨视觉行连接。
HarfBuzz 负责 script 相关连接、连字及 mark 位置；相同字体仍不保证与 GDI/DirectWrite 的像素一致。

CharacterEllipsis 保留完整字素；WordEllipsis 当前使用空白词边界，不承诺 UAX #14 的语言定制断词。
省略号用段落方向隔离，保持在 RTL 的视觉左端，即使保留前缀以 LTR 数字结束。截断布局仍不开放编辑几何。
软换行使用现有字素／空白断行策略，尚无连字符、两端对齐或富文本。

HarfBuzzSharp 及显式 NativeAssets 的版本由 `HarfBuzzSharpVersion` 统一固定为 8.3.1.3。
公共 SkiaRender 只声明托管整形依赖，不再无条件声明 Linux NativeAssets；应用与测试配置匹配目标的原生资产。
桌面应用可导入 `Build/Mxui.Skia.NativeAssets.targets` 并设置 `MxuiSkiaUseHarfBuzzNativeAssets=true`，
由目标 RID 选择资源；没有 RID 时是显式的便携桌面资源集合。上游托管包自带的传递依赖仍遵循其 NuGet 规则。
其他运行目标必须保留匹配的 HarfBuzz NativeAssets，不将原生库缺失静默降级为未塑形文字。
字体、HarfBuzz face/font 和 text blob 均由布局拥有；Dispose 先释放 blob／shaper，再释放字体租约。
双向算法的隔离源码及许可证位于 Source/Shared/ProjectTextBidiShared/Bidi，不引入 RichTextKit UI 或 NuGet 依赖。

### DrawingTextBox 多行编辑

- 新增依赖属性 `AcceptsReturn`、`Wrapping`、`Direction`、`TextAlignment` 和 `LineHeight`，默认保持单行
  输入、NoWrap、Auto、Start 和原生行高。程序设置 Text 可以包含段落；AcceptsReturn 决定输入、粘贴、
  IME 和语义替换是否允许新增换行。Wrapping 决定是否按内容区域自动换行。
- 光标保留 `TextCaretPosition` 的 affinity，公开 Selection 仍是逻辑 UTF-16 范围。鼠标按 X/Y 查询实际行；
  跨行拖选、组合文本下划线及选区使用后端区域，不按前缀宽度模拟多行。
- Up/Down 与 PageUp/PageDown 保留首个垂直移动的 X；Home/End 移到视觉行首尾，Ctrl/Cmd Home/End
  移到文档首尾，Shift 扩展选区。软换行处 Left/Right 可在同一索引的两条视觉行之间切换。
- Left/Right 使用实际布局的两侧字素光标坐标按视觉方向移动，RTL 运行中的逻辑索引可以递减；
  双向交界优先保留刚刚穿过的字素的 affinity。同一 X 的不同逻辑边界作为视觉别名，零宽方向控制符
  不增加重复的原地按键步骤。Shift 保留逻辑锚点及其视觉侧；取消选区时选择两个端点中对应视觉方向的一端。
  软换行保留同一索引的上一行／下一行光标，显式 CRLF 整体跳过，行外按键不会循环到文档另一端。
- 导航缓存仅持有托管坐标，按当前字体、宽度、方向、换行和布局快照更新，不持有已结束绘制帧的原生上下文。
  已有快照可立即处理连续按键并供随后输入／删除使用；重排后的按键在下一绘制帧按新布局处理。
  此逻辑在共同 DrawingTextBox 层生效，软件／GPU 各模式仍从自身文字引擎读取几何；没有替换平台塑形服务。
  第三方旧单行后端缺少 IMultilineTextGeometryContext 时继续使用逻辑导航，不承诺双向视觉导航。
- 两轴滚动、边缘拖选自动滚动、光标滚入视口、换行重排与语义 ScrollIntoView 共用文字原点和裁剪。
  用户滚轮只改变视口，不改 Selection，也不强制滚回光标。多行默认顶部对齐；不换行时保留完整推进宽度。
- IME 使用实际行的 caret 高度与 Y。Android 输入连接报告多行状态，iOS Return 写入同一文档；
  浏览器无障碍编辑 peer 使用 textarea，程序同步选区产生的异步 select 回声不会反写旧光标。WinForms/WinUI UIA、GTK3 ATK、macOS 行范围读取视觉行快照，
  GTK4 多行 peer 使用 TextView 并显式退订／释放缓冲区；未绘制时仅回退显式段落。快照不持有原生布局，重排／行高变化会更新。
- 撤销／重做、只读、字素边界、粘贴异步版本校验沿用原有编辑文档；超过 4096 UTF-16 单元时仍省略
  完整无障碍几何快照以避免每个字素的无限查询，但值、编辑、光标、选区绘制与导航继续可用。
- 保留 sample、intrinsic、visual 和 placeholder 布局；模式、宿主 generation、字体／宽度变更或卸载时
  释放。未支持多行几何的第三方绘制后端明确拒绝多行编辑，不静默估算。

```csharp
var editor = new DrawingTextBox
{
    AcceptsReturn = true,
    Wrapping = TextLayoutWrapping.Wrap,
    Text = "First paragraph\nSecond paragraph",
    Height = 160
};
```

### 可重复的浏览器回归

`Source/Tests/Wasm.Render.Tests/browser-text-geometry.test.mjs` 在真实 Chromium 的三种 context 上查询
几何、绘制并验证释放。`browser-managed-textbox.test.mjs` 使用构建后的完整 .NET 示例，按绘制模式
分别点击绘制编辑器、输入 Return 与中文、验证 Up/Home 导航；等待真正的输入焦点和已发布选区，
不把启动／帧交接时序误当成编辑完成。后一测试需要 `MXUI_WASM_ASSET_MANIFEST` 指向
RenderSurface.Wasm 构建输出的 `RenderSurface.Wasm.staticwebassets.runtime.json`。

两个测试接受 `MXUI_PLAYWRIGHT_PATH` 和 `MXUI_CHROMIUM_PATH`；没有浏览器依赖或示例 manifest
时会标记 skip，不能计为运行通过。本轮以 Debug 非 AOT 示例完成这一功能回归，没有恢复暂缓的性能优化。

## 资源与缓存所有权

`TextLayout` 是测量完成后的抽象资源。具体后端可以持有 PangoLayout、DirectWrite/TextLayout、CoreText
framesetter 或浏览器侧缓存，但必须遵守以下边界：

1. 创建者拥有布局并负责 `Dispose`；释放幂等，释放后绘制必须抛 `ObjectDisposedException`。
2. 布局只属于创建它的后端实例和宿主 generation，不能跨窗口、渲染后端或重挂代次复用。
3. 后端缓存以完整 `TextLayoutRequest` 加后端身份、DPI/字体环境代次为键。请求相等不足以跨环境共享。
4. 缓存移除、字体环境变化、宿主销毁和异常路径都必须释放原生资源；业务层永远不接触原生句柄。
5. `FontDescriptor` 引用不可变的安装／嵌入字体候选及 Application/System 选择，不拥有原生字体句柄。
   `FontAsset` 复制并拥有托管字节，应用注册表在 Build 时封存。Application 请求经应用默认展开；
   缓存必须绑定当前注册表，不能只按同名资产 key 跨应用共享。布局持有其原生字体／私有文件租约，
   缓存淘汰不能释放活布局仍在使用的字体。

## 实施边界

`ITextLayoutContext` 是可选后端能力：`CreateTextLayout` 在当前绘制会话的 UI 线程创建并测量资源，
`DrawTextLayout` 绘制已经测量的布局。不同后端、不同宿主、过期 generation 和已经释放的布局必须明确拒绝，
不得重新测量或静默降级为单行绘制。

### 后端支持与验收矩阵

| 后端 | 逐段 `Auto` / RTL Start-End | 字符 / 单词省略 | 当前可重复证据 | 仍缺少的真实验收 |
| --- | --- | --- | --- | --- |
| Wasm | 托管 first-strong；每行保存方向 | 字素 / `Intl.Segmenter` 单词边界 | Node `drawing` 19/19、`render` 10/10；既有 Chromium 文字与生命周期验收 | 新增混合段落与 RTL 省略号视觉位置 |
| WinForms | 托管 first-strong；每行保存方向 | `StringInfo` 字素 / 空白单词边界 | 42/42 离屏回归；150% DPI 窗口通过 | 跨不同 DPI 显示器移动 |
| Skia CPU | Unicode 17 UAX #9；每行沿用段落 embedding levels | .NET 字素 / 空白单词边界；省略号方向隔离 | HarfBuzz 原生字形／编辑、字体租约／GC 和 Windows NativeAOT 回归 | 其他 OS 的 CPU 路径及窗口目视验收 |
| GTK3 | Pango `AutoDir`；显式 RTL 单独映射 Start/End | 两者均为 Pango End，部分支持 | 完整桥和测试源码编译通过 | Linux 离屏执行与真实窗口 |
| GTK4 | Pango `AutoDir`；显式 RTL 单独映射 Start/End | 两者均为 Pango End，部分支持 | 完整桥和测试源码编译通过 | Linux 离屏执行与真实窗口 |
| Android | Wrap 使用 `FIRSTSTRONG_LTR`；NoWrap 托管 first-strong | 两者均为 Android End，部分支持 | 完整桥针对 `net10.0-android` 引用程序集编译通过 | APK、设备/模拟器字形与 Surface 生命周期 |
| WinUI | 托管 first-strong；每行独立 DirectWrite 布局 | 字素 / 空白单词边界 | 源码编译与 DirectWrite 指标探针通过 | XAML 窗口、DPI、隐藏恢复和资源回收 |
| iOS | 托管 first-strong；CoreText 行方向 | cluster / Unicode line break | 实现、测试及示例源码编译通过 | iOS 设备或模拟器 |
| macOS | 托管 first-strong；CoreText 行方向 | cluster / Unicode line break | 实现、测试及示例源码编译通过 | macOS 原生窗口 |

“源码编译”只验证托管代码和绑定签名；“指标探针”只验证原生排版返回值；“离屏回归”验证像素或指标但不覆盖
窗口生命周期。只有最后一列对应平台窗口、浏览器或设备上的显示与资源行为。

Wasm 是首个实现：Canvas2D `measureText` 提供宽度与基线，`Intl.Segmenter` 提供 word/grapheme 分段，
缺少 Segmenter 时退化为 Unicode scalar 分段。布局保存浏览器侧不可变行快照，绘制时裁剪到布局盒；释放会清空
浏览器行引用并更新活动资源计数。`Auto` 使用 first-strong 对每个显式段落独立解析，解析结果随每一行保存；
测量、Start/End 对齐、截断和 `fillText` 都使用行方向。RTL 截断在中性省略号前加入 RLM，使它保持在视觉末端，
而公开 `TextLength` 仍只统计原文 UTF-16 范围。当前自动测试覆盖换行、显式段落、混合 LTR/RTL、补充平面
RTL 字符、逐行绘制方向、居中、RTL Start、字符省略、基线、重复释放和释放后拒绝。同源浏览器 harness
已验证实际字体指标、换行、省略、RTL 与复用；逐段 Auto 和 RTL 视觉末端省略仍需补浏览器画面验收。完整 .NET 示例
已验证移除时活动布局从 3 降为 0、重挂后仅新建 3 个布局。尚未实现连字符、两端对齐和富文本；多行命中测试见上文。嵌入字体已通过共同 FontAsset / FontFace 入口接入，字体资源契约见上文。

WinForms 是第二个实现：GDI+ `MeasureString(..., out charactersFitted, out linesFilled)` 决定原生换行位置，
`StringInfo` 保证回退拆分和字符省略不切断组合字素；布局持有 Font 与不可变行快照，并按宿主 token 和 generation
验证跨帧复用。GDI+ 不提供完整的语言定制断行接口，因此 `Language` 当前不改变 WinForms 的分词规则；单词省略
以空白运行作为边界。`Auto` 使用 first-strong 对每个显式段落独立解析，换行、测量、Start/End、截断和
`DrawString` 共用该段落方向；RTL 省略号前加入 RLM，且不会计入公开 `TextLength`。离屏测试覆盖混合
LTR/RTL 段落、补充平面 RTL、换行、字符省略、居中、RTL Start/End、显式段落范围、绘制、跨会话复用、
外来宿主、过期 generation 和释放后拒绝。150% DPI 真实窗口已验证绘制、重复重绘、隐藏恢复、
Detach/Reattach、资源计数和窗口缩放；跨不同 DPI 显示器移动仍待补充。

GTK3 与 GTK4 使用各自绑定中的 PangoLayout 和 PangoCairo，不跨桥共享原生对象。Pango 负责 Unicode 塑形、
双向文本、字体回退、语言首选项和换行；后端把 Pango 的 UTF-8 byte index 明确换算成契约要求的 .NET UTF-16
范围，并按原生 line iterator 返回基线与逻辑边界。有限盒在绘制时始终裁剪；`NoWrap + Trimming.None` 保持
原生段落行而不因有限宽度意外换行。布局可在同一宿主、同一 surface generation 的后续会话复用，外来宿主、
过期 generation、错误后端和已释放资源分别抛出明确异常。

`Auto` 保持 Pango `AutoDir`，由 Pango 对每个段落执行 Unicode first-strong 解析并自动交换 RTL 段落的物理
对齐。显式 RTL 会关闭 `AutoDir`，因此两个桥会把逻辑 Start/End 显式映射为 Right/Left，避免与 Auto 模式的
自动交换混淆。原生 `EllipsizeMode.End` 使用已解析段落方向决定视觉末端，不向业务文本插入方向控制字符。

Pango 只公开统一的末尾省略模式，无法分别承诺 `CharacterEllipsis` 与 `WordEllipsis` 的截断边界；GTK3/GTK4
当前将二者都映射到 `Pango.EllipsizeMode.End`，由 Pango 保证塑形簇安全。业务若依赖严格的“只在单词边界省略”
语义，必须把这两个后端视为部分支持。已加入换行、最大行数、UTF-16 范围、混合段落方向、补充平面 RTL、
显式 RTL Start/End、原生末端省略、绘制、跨会话复用及宿主/generation/释放拒绝用例；Linux 离屏与真实窗口验收仍待执行。
2026-09-26 的 Windows/MSYS2 mingw64 探针表明，PangoCairo 布局创建、字体设置和 `GetPixelSize` 可执行，
但绘制 `IH` 时测试宿主在原生调用中崩溃；绕过 GirCore 直接调用 `pango_cairo_show_layout` 也一样。
同一运行库的独立 `pango-view -q -t I -o <文件>` 成功，而改为 `-t IH` 返回 3 且只画出首字符；
因此不能将此环境下的文字绘制失败归因于 Mxui 的文本布局实现，也不能把单字符成功视为验收通过。
原生工具还报告 fontconfig 缓存目录不可写，但指向可写缓存后 `IH` 仍失败，尚不能认定缓存是根因。
应先在未受限的 Windows 终端复测原生工具，再分别验证 GirCore 解析器初始化与 GTK4 文字测试；
在此之前不加入只消除 `DllNotFoundException`、却让测试宿主崩溃的局部修补。

Android 使用 `StaticLayout` 完成 `Wrap` 的 Unicode 塑形、双向文本、字体回退、断行、对齐和逐行度量；
`NoWrap` 为每个显式段落保留同源 `StaticLayout`，测量、绘制与几何共用塑形结果，避免有限宽度触发隐式换行。Android 原生字符串索引就是
UTF-16 code unit，因此行范围可以直接映射到契约。语言首选项写入 `TextPaint.TextLocale`，有限布局盒在绘制时裁剪。
布局持有自己的 `TextPaint`、`Typeface` 和可选 `StaticLayout`，释放时一并销毁；宿主 token 与 Surface generation
保证资源只能在创建它的宿主同一代后续会话中复用。

Wrap 模式使用 `FIRSTSTRONG_LTR`，由 `StaticLayout` 对每个段落解析方向，`ALIGN_NORMAL`/`ALIGN_OPPOSITE`
分别表达逻辑 Start/End；指标通过 `GetParagraphDirection` 保存每行最终方向，并通过 `GetEllipsisStart` 只报告
省略前实际可见的原文 UTF-16 范围。NoWrap 模式在托管层逐段执行 first-strong（含补充平面 RTL 范围），
Start/End、测量和绘制共用该结果；截断文本在省略号前加入 LRM/RLM，方向标记和省略号不计入 `TextLength`。

Android 的 `TextUtils.TruncateAt.End` 同样不能表达本契约中严格区分的字符边界与单词边界省略，当前
`CharacterEllipsis` 和 `WordEllipsis` 都映射到该模式，应视为部分支持。Wrap 使用原生方向感知省略，NoWrap
在 `TextUtils.Ellipsize` 结果中固定中性省略号方向。桥接层全部源文件已针对
`net10.0-android`、最低 API 24 的真实引用程序集完成托管编译；字体、RTL、换行、省略、Surface 重建和资源释放
仍需在 Android 设备或模拟器上验收，编译结果不代表显示行为通过。

WinUI 使用 Win2D `CanvasTextLayout` 对接 DirectWrite。显式段落先分别执行 first-strong `Auto` 解析，再以各自方向
生成原生换行结果；最终每个可见行持有独立布局，使混合 LTR/RTL 段落的方向、Start/End 和资源释放互不干扰。
逐行 `CharacterCount` 直接对应 .NET UTF-16 范围，
`CanvasLineMetrics` 提供行高和基线，`GetCharacterRegions` 提供对齐后的行边界。适配层使用 Unicode 字素边界和
空白分隔的单词边界分别实现字符与单词省略；有限高度或最大行数隐藏后续内容时，最后一个可见行也会进入相同
省略流程。显式行高采用 DirectWrite Uniform line spacing，并以原生首行基线为基础
调整基线位置。需要截断时适配层按字符簇或单词边界寻找可见前缀，并在省略号前加入 LRM/RLM；方向标记和
省略号不计入公开 `TextLength`。

宿主持有一个 `CanvasDevice`，布局资源持有同设备的 `CanvasTextLayout`；绘制时按当前 CompositionScale 创建
`CanvasImageSource`，由本帧 XAML `Image` 持有。布局验证创建线程、宿主 token 和 generation，并在释放时销毁
原生布局。运行探针已覆盖有限高度、最大行数、字符/单词省略、显式行高、RTL、零宽和空文本；XAML 窗口中的
高 DPI 清晰度、隐藏恢复、设备丢失及长期资源释放仍需通过 `RenderSurface.WinUI` 示例验收。

iOS 与 macOS 共享托管的 CoreText 适配逻辑，但分别编译到各自平台桥。`CTTypesetter` 负责 Unicode 塑形、
原生断行和 UTF-16 范围，`CTLine` 保存每个可见行；适配层归一左上布局坐标、Start/End 对齐、显式行高，
并在绘制时裁剪布局盒。布局持有各行的 CoreText 资源，验证宿主 token 和 surface generation，释放时逐行销毁。
单行和段落绘制只在文字局部恢复 CoreText 的 y-up 基线坐标，不改变帧内其他 CoreGraphics 命令的方向。

CoreText 的 `CharacterEllipsis` 使用 cluster break，`WordEllipsis` 使用 Unicode line break；二者都保证
不会拆开塑形簇，而不可断开的超长运行仍可由 CoreText 按簇回退。截断行的 `TextLength` 只报告省略号前实际
保留的原文 UTF-16 范围，不包含 CR/LF、隐藏段落、方向标记或省略号。`Auto` 对每个显式段落独立执行
first-strong 方向解析，结果保存在该段落产生的每一行；续行和截断不会根据局部文字重新猜测方向。
RTL 截断在中性省略号前加入不可见 RLM，使省略号保持在段落的视觉末端。两个桥的全部源码已针对
.NET 10 iOS/macOS 引用程序集独立编译；文字方向、字体回退、DPI、隐藏恢复及长期资源释放仍需 Apple
设备或窗口验收。当前 .NET CoreText 绑定没有公开语言 run 属性，`Language` 仅保留在缓存键中，尚不改变
Apple 后端的断行和字体选择。

共享 Apple 契约测试覆盖 UTF-16/emoji 行范围、最大行数与有限高度溢出、宿主和 generation 隔离、幂等释放、
释放后拒绝、空文本、折叠约束、CRLF/连续空行/尾随空行、逐段 Auto 方向、补充平面 RTL 字符、RTL
Start/End 对齐，以及字符和单词省略的可见范围。CoreText 布局资源允许从清理线程释放；布局创建和绘制仍由 drawing session
限制在 UIKit/AppKit 主线程。当前 Windows 主机只完成测试源码编译，测试执行留给 Apple 运行环境。

## 2026-10-10 富文本与段落组合

`TextLayoutRequest.RichText` 指向不可变 `RichTextDocument`，其 Text 必须与请求完全一致。
每个 `RichTextRun` 的 `TextRunStyle` 可覆盖字体（含资源字体、字号、粗体／斜体）和颜色；null 继承默认值。
请求缓存按文档身份及段落选项匹配，文档无原生资源；65,536 UTF-16 字符、4,096 格式段为明确预算。

各平台软件与 GPU 会话均将带 RichText／ParagraphOptions 的请求交给 `AdvancedTextLayout`。
它保留原生单行排版结果，逐段落解析方向，续行保留 embedding／override／isolate 状态，按双向级别排列视觉段。
相同字体的颜色变化不拆开原生 shaping；颜色通过原生字素范围裁剪分配（跨颜色的连字沿范围边界着色）。
不同字体产生不同原生 shaping 段；测量、选区、点击、两侧光标和上下行导航均组合原生几何，不估算字宽。
布局保存自身的子布局与校验布局，不保存 session；释放会遍历全部资源并保留首个异常，创建失败也释放候选布局。

`TextParagraphOptions.Justify` 只扩展非末尾软换行内的普通空格，不拉伸字形／NBSP／硬换行末行。
基础断行包含空白、CJK 字符边界、软连字符，语言定制由 `ITextLineBreakProvider` 提供。
`DictionaryTextLineBreakProvider` 快照应用指定语言／词的连字符位置，不内置语言词库、不下载字典，也不宣称完整 UAX #14 语言规则。
显示连字符不改变源 UTF-16 偏移。超过 16,384 次 shaping 探测或原生段预算会明确失败。
高级组合支持 CharacterEllipsis／WordEllipsis：字符截断保留完整 .NET 字素；词截断使用段落断行机会（不采用词内连字符位置）。
省略号使用保留前缀末尾的字体／颜色，零保留文字时继承该行首个格式；它是独立原生排版段，不占源 UTF-16 索引。
混合字号按省略号字体区间搜索，避免误用全局宽度单调性。逐段落 Auto／Start／End 保持独立方向；省略号在
所有 embedding／override／isolate 外，LTR 放在视觉右端，RTL 放在左端，包括末尾保留 LTR 数字的情况。
宽度、MaxLines、有限高度隐藏后续行时标记对应行 IsTrimmed／HasOverflow；连省略号也放不下时该行可见范围为空。
有限宽高始终通过保存／恢复状态裁剪绘制；既有纯文本截断路径不变。高级组合仍沿用统一契约：所有配置了截断的
布局拒绝编辑光标、命中及选区查询，DrawingTextBox 的编辑布局保持无截断，不为省略号或隐藏文字伪造位置。

`DrawingTextBlock.RichText` 优先于 Text；`DrawingTextBox.RichText` 与 Text 同步。
编辑器的格式、替换、输入、IME 提交和撤销／重做共用不可变文档：空选区 ApplySelectionStyle 设置 TypingStyle，
有选区时格式变更独立入历史；外部 Text／RichText 替换清空历史。IME 预编辑仅创建显示快照，不进入历史。
跨格式边界新形成的组合字素或 CRLF 继承首字符格式。密码模式清除富文本并拒绝格式操作；剪贴板当前交换纯文本，粘贴继承插入格式。
显式 run 字号随 SystemTextScale 缩放，缓存每控件仅保留一份当前缩放文档；软件／GPU 原生字形缓存继续由各后端独立管理。

共享演示已加入 Typography 与 Input 页面，包含混合字号／颜色、RTL/LTR、字典连字符、两端对齐、选区格式与格式撤销。
这些是功能接入记录；各平台实机验收仍按原计划暂缓。
