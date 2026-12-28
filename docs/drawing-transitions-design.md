# Drawing 属性过渡

## 入口与职责

`DrawingElement.Transitions` 使用可替换的 `Transitions?` 集合。Native `View` 没有该外观属性。
声明由样式共享；实际状态、动画 token、计时和订阅按目标元素独立保存。
场景时钟是唯一帧驱动入口，各后端使用同一自绘树，不增加平台动画服务。

用法参考 [Avalonia control transitions](https://docs.avaloniaui.net/docs/graphics-animation/control-transitions)。
常用声明和属性过渡的生命周期与其一致，但不是完整的 Avalonia 动画类型/API 兼容。

```xml
<DrawingBorder.Transitions>
  <Transitions>
    <DoubleTransition Property="Opacity" Duration="0:0:0.2" />
    <BrushTransition Property="Background" Duration="0:0:0.15" Easing="QuadraticEaseOut" />
  </Transitions>
</DrawingBorder.Transitions>
```

Style/ControlTheme 可以直接使用 `<Setter Property="Transitions"><Transitions>…</Transitions></Setter>`，
也可显式包裹 `Setter.Value`。资源字典支持带 `x:Key` 的 Transitions。
页面/普通绘制元素 `.Styles` 复用 Application 的静态样式资产编译；不需要 CSS 才能声明样式。
CSS 是扩展入口，例如 `transitions: resource(SharedMotion);`，引用 XAML 资源中的声明。

`Property` 在编译期按目标类型解析为 BindableProperty 字段；支持 `d:DrawingBorder.Opacity` 等限定形式。
属性元素、模板部件、资源和 Setter 均生成直接构造代码，不引入运行时类型/成员搜索或 XAML 解析。
绑定/StaticResource/DynamicResource 走普通的属性贡献机制。

## 支持范围

| 声明 | 属性类型 | 插值与限制 |
| --- | --- | --- |
| DoubleTransition | double，包括 Opacity | 有限端点的凸组合；非有限端点直接切换 |
| IntegerTransition | int | 插值后四舍五入 |
| BoolTransition | bool | 过渡结束时才切换到新值 |
| ColorTransition | Color | 预乘 alpha，sRGB 通道插值 |
| BrushTransition | Brush | 两端都是 SolidColorBrush 时，与 ColorTransition 相同 |
| PointTransition、SizeTransition | Point、Size | 两个分量分别插值 |
| RelativePointTransition | RelativePoint | 单位相同时分别插值，单位不同时直接切换 |
| ThicknessTransition | Thickness | 四边分别插值 |
| CornerRadiusTransition | CornerRadius | 顺时针四角分别插值 |
| DrawingTransformTransition | DrawingTransform | Mxui 扩展；仿射系数插值，可能经过奇异矩阵的路径直接切换 |
| BoxShadowsTransition | DrawingBoxShadowCollection | 逐层插值，缺少的层从透明开始；内外阴影不对应时直接切换 |
| EffectsTransition | IDrawingEffectChain | 种类和顺序相同的模糊、投影和透明度分别插值，其他组合直接切换 |
| SpringTransition | double | 按频率和阻尼比做弹簧运动 |

Brush 的 null、渐变、图像和不同种类端点直接切换，保留目标 Brush。
第三方可在 C# 派生 `Transition<T>` 实现插值。

Duration/Delay 接受非负 TimeSpan（如 `0:0:0.2`），检查相加溢出。
Duration=0 表示立即切换。Easing 支持 LinearEasing、QuadraticEaseIn/Out/InOut 字符串，
C# 使用 DrawingEasing；不支持 Avalonia 的完整 IEasing 对象体系。

## 生命周期与属性优先级

- 加入 live DrawingScene 才建立监听；首次设置、重挂载与声明配置变化建立基线，不补播初始化动画。
- 监听非动画基础值：Theme/Style/Template/Trigger、本地值、绑定和继承变化都可触发。
  被本地值盖住的低优先级贡献变化不触发。
- 写入完成后安装 Animation 优先级 token，避免 Core 属性设置重入保护丢弃写入。
  Delay 期间保留起点；计时采用 Scene 帧 delta，与后端无关。
- 重定向从当前呈现值开始。结束、取消或移除声明撤销自己的 token，露出最新基础值；不永久持有结束值。
- 多个声明指向同一属性时最后一个生效。添加无关项保留正在运行的过渡；Clear/Remove/Replace/Move 更新获胜声明。
- 离开场景、关闭目标和释放时钟时撤销状态。集合/声明监听按目标解除，借用声明集合不会被清空。
  回调中移除过渡的 provider 清理推迟到属性写入保护解除后。
- 显式/CSS Animation 拒绝或让位于 Local/Binding；同属性显式动画优先于自动过渡。
  WatchTransition API 有自己的完成保持语义，不受自动过渡影响。
- TwoWay/OneWayToSource 回写观察基础值，不把每帧呈现值写入数据源；被动画盖住的真实目标修改仍可回写。

集合与声明为 UI-thread-only，可共享的只是声明，不是动画状态。布局属性可以过渡，但会逐帧使布局失效；
需要低成本移动时优先采用 RenderTransform。IsVisible=false 不暂停计时，实际进入帧取决于宿主提供帧。

## 示例

Ant Design `DrawingButton.mxaml` 的容器部件声明了 Background/BorderBrush 的 150ms 过渡。
共享示例 `RenderSampleTransitions` 展示 XAML 悬停、CSS + XAML 资源、本地值重定向及关闭/恢复过渡。
