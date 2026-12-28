# 共享 2D 动画、变换与过渡

自绘控件的动画由场景的帧时钟推进：时间线、变换、缓动、样式关键帧和属性过渡都在同一套共享路径上运行。
共享路径不依赖 Skia，由场景的 `RenderFrame.Delta` 推进，不在独立的 GPU 线程运行。

默认全部使用共享播放。要让平台的独立合成层播放动画，见[样式动画的自动调度](drawing-style-animation-dispatch.md)；
独立播放不影响下文共享动画的完整控制能力。属性过渡的声明见 [Drawing 属性过渡](drawing-transitions-design.md)。

## 能力概览

| 层级 | 能力 | 边界 |
| --- | --- | --- |
| Core 通用类型 | RelativePoint；BindableObject 派生的 Translate/Scale/Rotate/Skew/MatrixTransform、TransformGroup；公共播放和缓动契约 | Core 不依赖 DrawControls 或 Render；矩阵必须有可表示的逆 |
| Drawing 变换 | RenderTransformOrigin、活的 RenderTransformSource；DrawingLayoutTransformControl；绘制/命中/损伤/语义共用坐标链 | 与 RenderTransform 矩阵 API 并存；不是透视/3D |
| 场景动画 | Double/Color/Transform 与泛型关键帧；角度旋转；有限/无限重复、往返、反向、延迟；暂停/继续/Seek/倍速；组、完成事件/Task、填充 | 使用属性优先级，显式动画不覆盖 Local/Binding |
| 缓动 | 四种基本曲线、CubicBezierEasing、SpringEasing、StepsEasing、逐段曲线；Transitions.EasingFunction | 通用缓动采样钳在 [0,1]，保护 Opacity 和矩阵可逆路径；SpringEasing 是有界弹簧曲线，不是动力学模拟器 |
| 共享 Composition | 标量动画支持单句柄播放控制/无限循环/逐段缓动/完成等待；二维 Offset/Scale/CenterPoint 组；强类型表达式 | UI 帧时钟；表达式不通过字符串查找属性，不能当作原生表达式卸载 |
| 静态 XAML/CSS | 连续 2D transform 函数、原点、对象变换；Style.Animations/KeyFrame/Setter；几何/整数/布尔动画；命名 @keyframes 与动画选项 | 构建期生成强类型代码；具体语法边界见下文 |

## 1. 变换的坐标与布局语义

DrawingTransform 的 Rotation/Skew 参数为弧度；RotateTransform.Angle、SkewTransform.AngleX/Y 为度数。
CSS rotate/skew 支持 deg/rad/turn，未写单位沿用弧度；对象属性沿用度数。
正角在默认 y 向下坐标系中顺时针。

RenderTransform 不改变布局占位。RenderTransformOrigin 接受像素坐标或双百分比：
`RenderTransformOrigin="50%,50%"`。默认仍是 TopLeft，保持已有矩阵、Viewbox、Adorner 行为；
这与 Avalonia 的默认 Center 不同，需要绕中心变换时请明确设置 Center。

RenderTransformSource 借用活的对象；对象变化仅失效视觉，替换/销毁时解除 Changed 订阅。
变换组合为：原有矩阵 × 对象源，围绕原点应用，然后叠加独立的 presentation transform。
TransformGroup 按声明顺序执行矩阵乘法，禁止自身/间接循环和重复子项，每组至多 256 项。
共享对象不会由控件销毁；使用者仍负责它自己的外部绑定/订阅生命周期。

```xml
<DrawingBorder RenderTransformOrigin="50%,50%">
  <DrawingBorder.RenderTransformSource>
    <TransformGroup>
      <RotateTransform Angle="12" />
      <TranslateTransform X="8" Y="0" />
    </TransformGroup>
  </DrawingBorder.RenderTransformSource>
</DrawingBorder>
```

RenderTransform 属性元素也接受这些对象，但为兼容原有矩阵类型，生成其 Value 快照。
需要后续修改对象时使用 RenderTransformSource；对象叶的 XAML 属性只接受静态字面量，
不支持叶内的 Binding/资源表达式。对象本身是 BindableObject，可在 C# 中绑定。

DrawingLayoutTransformControl 使用私有视觉节点包裹 Child，不覆盖 Child.RenderTransform；
变换后的包围盒参与 Measure，有限约束反推局部最大面积矩形，Arrange 消除包围盒负原点。
它是布局变换宿主，不给所有元素增加会破坏现有布局契约的 LayoutTransform 属性。

控件缓存解析后的 model transform，仅在矩阵/原点/对象源/布局尺寸变化时重新计算；
无障碍快照是自顶向下一次 O(n) 遍历，不重走各节点祖先链。
旋转的语义边界为轴对齐包围盒，输入使用同一矩阵的逆。

## 2. 时间线与播放控制

`IAnimationController` 在 Core 中统一 Pause、Resume、Seek、SpeedRatio、Position、
IsPaused/IsCompleted/IsCanceled、Completion 和 Dispose。Drawing 两类句柄及 Composition
句柄都实现它；AnimationGroup 借用已经同时启动的句柄并拥有其取消租约。

- SpeedRatio 必须有限且在 (0,1000]，细分 tick 的小数余量会保留。
- Seek 使用含 Delay 的时间轴；允许暂停时定位，负值拒绝，有限动画超范围钳到结尾。
- 完成后不通过 Seek 重启；再次 Start 获得新句柄。完成值是否保留由 FillMode/租约控制。
- RepeatCount/IterationCount 为 0 表示无限。无限句柄不完成，Dispose 取消 Completion。
- Pause 不继续推进，也不持续请求动画帧；Resume 请求下一帧；完成/取消停止连续帧。
- 句柄均属于 UI 线程。启动、推进、定位、取消和完成回调不在后台线程修改控件。
- 完成通知在本帧所有属性采样之后发生；挂载场景通过 dispatcher 延后，避免渲染回调重入。
  Task continuation 使用 RunContinuationsAsynchronously；取消/场景销毁清除完成回调。
- Clock 的 Tick 快照和 Composition 的动画遍历缓冲复用；完成队列只在实际完成时分配。

DrawingDouble/Transform/ColorKeyframeTimeline 保存不可变关键帧数组，2–256 帧，
位置严格递增且首尾为 0/1。关键帧检索为二分查找。
DrawingKeyframe<T>.Easing 描述到达该帧的段；泛型 DrawingKeyframeTimeline<T>
提供强类型插值/校验扩展点，没有反射或运行时字符串属性解析。
DrawingInterpolators 提供 Point、Size、Thickness、CornerRadius、Integer 和离散值。

DrawingRotationTimeline 插值角度，StartRotation 写入 RenderTransform 的动画贡献；
0→360° 不会经过矩阵系数插值的奇异中点。矩阵时间线仍检查每段行列式曲线，
**任意 180° 的矩阵直线插值不是安全路径**，旋转请用 DrawingRotationTimeline。

颜色/Brush 默认插值是 solid straight-alpha sRGB 通道，非任意渐变/图像/路径形变。
自定义值可通过泛型时间线提供插值器；必须遵守目标属性验证。

## 3. 样式、填充与自动 Transition

显式时间线及 compact Style Animation 默认保留起始/结束值（Both），
直到租约撤销；None/Forward/Backward/Both 可通过句柄 FillMode 或声明 WithFillMode 配置。
不填充时撤销的是该 provider，不 Dispose 完成句柄，避免样式仍命中时不断重启动画。

标准 KeyFrame/Setter XAML 未写 FillMode 时为 None；CSS 命名动画未写时也为 none。
AnimationGroup.Completion 等待所有成员，成员取消则组任务取消；Dispose 尝试释放全部成员。

Local/Binding 优先于 Animation，这与 WPF 的动画优先级不同。
本地/绑定贡献变化、脱离场景、规则失配和场景销毁撤销相应句柄，不删除调用方的值。
完成后底层主题/资源目标变化会重新计算动画，不永久压住旧资源。

WatchTransition/Transform/Color 观察底层贡献，样式目标更新时重新定向。
公开 IDrawingTransitionWatch 租约不暴露 ProcessPending。
Transitions 声明可以共享，运行状态属于每个元素；EasingFunction 支持公共自定义曲线。
不支持的插值端点（null、非 solid Brush、奇异矩阵路径）立即采用底层值。

## 4. 静态 XAML 与 CSS

```xml
<Style Selector="DrawingBorder.motion">
  <Style.Animations>
    <Animation Duration="0:0:1" IterationCount="Forever"
               PlaybackDirection="Alternate" FillMode="Both"
               Easing="cubic-bezier(0.42,0,0.58,1)">
      <KeyFrame Cue="0%"><Setter Property="Opacity" Value="1" /></KeyFrame>
      <KeyFrame Cue="100%" Easing="EaseIn">
        <Setter Property="Opacity" Value="0.35" />
      </KeyFrame>
    </Animation>
  </Style.Animations>
</Style>
```

KeyFrame 支持 Cue 百分比或 0–1 数字，同帧可写多个 Setter；
每个被动画属性必须有完整 0/1 端点，不隐式推断缺失的起止值。
Duration/Delay 支持 TimeSpan 或 ms/s。方向为 Normal/Reverse/Alternate/AlternateReverse。
标准 IterationCount 按单程计数（Alternate 的 2 次是去/回各一次），
RepeatCount+AutoReverse 按完整去回周期计数；0/Forever/infinite 表示无限。

```css
@keyframes pulse {
  from { opacity: 1; }
  to   { opacity: 0.45; }
}
DrawingBorder.motion {
  animation: pulse 0.8s ease-in-out infinite alternate both;
  render-transform: translate(8px,0px) rotate(12deg) scale(0.95);
  render-transform-origin: 50%,50%;
}
```

CSS 命名动画支持 `animation` 和 name/duration/delay/iteration-count/direction/timing-function/
fill-mode/play-state 八个单项属性。单项属性分别参与级联，`animation` 按书写顺序重置它们。
一条声明可以列出多个动画，也可以使用负延迟、零次或小数重复次数，播放方式与 CSS 一致。
CSS 帧内 animation-timing-function 应用于之后的段，编译器转换为统一的目标帧曲线。
paused 为声明启动状态；程序化暂停/恢复用句柄；切换整条样式声明不保留进度。

紧凑写法 `animation-opacity: keyframes(100ms, repeat=2, reverse=true, 0%=1, 100%=0)`
和 XAML 的 `Animation Property / Keyframe Position Value` 同样可用。
两种前端都支持线性/二次、cubic-bezier、spring(frequency,damping)、steps(count,start/end)。
transform 支持 none、matrix、translate/X/Y、scale/X/Y、rotate、skew/X/Y 和连续函数；
矩阵/逆/偏移溢出在编译期报错。

## 5. 共享 Composition

CompositionDoubleKeyFrameAnimation 在 StartAnimation 时冻结；支持自定义及逐段缓动、
IterationCount=0（无限循环）和单句柄 Pause/Resume/Seek/SpeedRatio/Completion。
CompositionPointKeyFrameAnimation 同时启动两个标量 provider，支持 Offset/Scale/CenterPoint；
先验证两轴再替换。CenterPoint 普通赋值会取消它的两轴动画。

CompositionExpressionAnimation 接受静态 delegate 和显式 CompositionScalarReference；
共享 compositor 内所有输入先快照，再统一求值，表达式链读取的是该批快照，而非隐式拓扑排序。
表达式应为纯计算，结果经过数值/Opacity/Scale 验证；依赖 visual 销毁立即取消并恢复目标基值。
表达式暂停后不请求连续帧，Dispose 清理 delegate/输入引用；不解析 WinUI 字符串表达式。
表达式是共享 UI 计算，不能卸载到原生后端；CompositionFrame 发布已采样的 visual 状态。

## 6. 显式发布到独立合成层

应用可以用 `DrawingIndependentCompositionLease` 显式发布装饰层。发布过程中的变更可以回滚；
内容、祖先、属性贡献、场景 DPI 或表面代次变化以及卸载都会撤销原生层。
生成的 CSS 声明可以显式发布，也可以回退到共享播放；新的绑定和本地贡献继续保留。

Windows 上由 DirectComposition 承担，Android 和 GTK 的 X11 环境使用独立的 EGL/GLES 呈现线程，GTK 的 Wayland 环境使用子表面。
独立装饰层不等同于 3D 的同设备纹理导入。

## 7. 示例

共享示例的 `RenderSampleTransitions` 页面包含角度与透明度组合、暂停/定位/倍速/取消、XAML 循环、
CSS 命名关键帧、对象变换和布局变换。循环只在点击或悬停后启用，退出时取消。
