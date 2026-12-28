# 样式动画的自动调度

样式动画默认由共享场景时钟播放。目标显式选择后，框架可以把符合条件的整组动画交给平台的独立合成层，
条件不满足时自动回到共享播放。CSS、XAML 和 C# 使用同一套规则。

## 播放方式

附加属性 `DrawingComposition.AnimationMode` 决定播放方式，不继承，默认 `Shared`：

| 值 | 行为 |
| --- | --- |
| `Shared` | 使用共享场景时钟 |
| `Auto` | 整组动画符合条件时独立播放，否则共享播放 |
| `IndependentRequired` | 必须独立播放；不能独立播放时不以原生 UI 线程或共享时钟替代，恢复真实内容并报告 `Rejected` |

`Auto` 下，实际播放时间不超过 0.3 秒的动画直接用共享播放，不创建图层，`Reason` 里写明原因。
重复和往返计入时间，延迟不计；无限循环不算短；一组动画按最长的判断；弹簧按稳定时间判断。
惯性滚动、`Shared` 和 `IndependentRequired` 不受影响。带 `DrawingAnimationMode` 参数的 `Start`、`StartSubtree` 遵守同一规则，
带 `DrawingDecorationMode` 的不受影响。

`DrawingComposition.PreferNativeStyleAnimations` 是较早的开关，默认 `False`，不继承。
没有显式设置 `AnimationMode` 时，`True` 相当于 `Auto`。

`DrawingComposition.Rasterization` 默认 `Exact`。设为 `CachedPixels` 后，通过完整几何与整组时序协商的非交互固定内容
可以使用纹理位移／缩放。保留显示句柄的子树不当作固定像素；运行中创建句柄会先撤回已有快照。

## 使用

应用不需要提供 painter、创建 `DrawingIndependentCompositionLease`、隐藏原树或拥有动画句柄。
普通样式选择器负责启动/撤销；框架管理全部原生资源及回退。

```xml
<Style Selector="DrawingPanel.fade">
  <Setter Property="DrawingComposition.PreferNativeStyleAnimations" Value="True" />
  <Style.Animations>
    <Animation Duration="0:0:1" FillMode="Both" Easing="Linear">
      <KeyFrame Cue="0%"><Setter Property="Opacity" Value="1" /></KeyFrame>
      <KeyFrame Cue="100%"><Setter Property="Opacity" Value="0.35" /></KeyFrame>
    </Animation>
  </Style.Animations>
</Style>
```

也可在对象上设置 `DrawingComposition.PreferNativeStyleAnimations="True"`，或使用 CSS：

```css
@keyframes fade { from { opacity: 1; } to { opacity: 0.35; } }
DrawingPanel.fade {
  DrawingComposition.PreferNativeStyleAnimations: true;
  animation: fade 1s linear both;
}
```

附加属性在构建期生成静态 BindableProperty 引用，运行时没有解析器、程序集扫描、动态代码或反射查找。
C# 可调用 `DrawingComposition.SetPreferNativeStyleAnimations(target, true)`。

`DrawingComposition.GetStyleAnimationDispatch(target)` 返回只读状态/Route/Reason/LastError 快照；默认未启用且
未建立调度器、或没有胜出动画组时返回 null。Starting 表示等待安全帧边界，Native 表示快照已激活，
Shared 表示共享播放，Suppressed 表示保留同目标的应用显式会话，Rejected 表示严格模式拒绝。该对象不是资源所有权或控制 token。

## 分派与语义边界

1. 所有样式会话先完成匹配、优先级/特异性/作用域级联和 Setter，再收集各属性的唯一胜出声明。
   资格检查针对**完整胜出组**，不按样式表或单条规则拆分卸载。
2. 已知、无自定义属性行为、可精确转换的有限两端点 Opacity 由 `DrawingAnimationOffloadPlan` 判断资格。
   平移、缩放等变换和单个 `Rotate3DTransform` 的翻转，在平台声明支持时由 `DrawingTransformSnapshotPlan` 判断，
   一组动画只能有一条变换声明。布局、颜色和其他属性、无限/复杂曲线、多关键帧、初始暂停、不匹配的
   delay/fill/alternate 等均使用逐规则的共享机制，保留暂停、终值和资源更新语义。
   目标样式级联若存在读取动画属性的选择器（如 `[Opacity=...]`），也必须保留共享模型更新；
   新加入这类声明会使已经启动的原生会话按进度回退，而不是冻结选择器的输入。
3. 候选在场景安全帧边界排队；先收敛布局，再做当前子树/宿主/后端/槽资格检查。普通绘制和 Tick
   期间产生的请求留到下一边界，不在绘制回调中捕获，不重入场景 Render。
   队列及活跃装饰会话各有 256 上限，超预算保留共享。
4. 目标子树必须满足完整接管的条件：最后可见稳定分支、固定完整输出界、
   非交互/非语义、无逐帧后代、正确裁剪/效果/两轴 DPI。隐藏创建先于上传，共享移除帧提交成功
   才可激活快照与原生时钟。等待不消耗动画计时。不满足树/能力/ready 条件则播放原始共享声明。
   捕获期间冷文本排版造成内容变更也会安全回退，不等排版收敛后自动重试。
5. 原生接管不写根模型 Opacity、不脱离原树、不改变 IsVisible。后代变更、样式/资源/布局/DPI/
   表面变更、捕获/提交/启动失败沿同一逻辑进度撤回到共享；完整清理和恢复重绘由框架负责。
   回退是单向的：无 ready/timer 轮询、无逐帧重试或自动重新提升。
6. 选择器撤销、胜出声明所属会话/规则改变、目标脱树/卸载/销毁及 renderer detach 释放所有权。
   原生或共享完成保留 fill 语义，不因无关类名刷新重启动画。真正完成后的底层样式值变化
   会重启一次；撤销规则显示当前底层值。

关闭 opt-in 会撤回原生并保留共享进度；重新开启不会提升或重启已经运行的共享动画。
在运行中的普通共享动画上首次开启也不会倒带。再次撤销并激活选择器，或换为新的胜出声明组，
才构成新的自动资格尝试。处于共享播放时，界面读到的是共享动画值；原生路径读到的仍是模型基值。

## 外部所有权

同目标的 `scene.Decorations.Start/StartSubtree` 显式应用会话优先。自动调度不调用具有替换语义的
公开 Start 去取消该会话，也不创建自己的共享贡献去压过它；只观察其结束，再沿共享路径恢复
普通样式播放。改变样式输入本身仍可能使显式固定像素失效，但它自己的同进度回退不会被抢占。
反过来，应用显式 Start 可替换自动会话，自动会话不会随后抢回原生槽。

Local/Binding/其他 Animation 贡献不被清理或覆盖。资格失败保留普通逐属性播放；opt-in 目标的
共享样式启动还检查外部动画贡献，不把应用自己的关键帧当作可取消的样式句柄。
原生层只有一个托管独占槽。不支持任意 Z 插入、跨控件原子呈现和真实原生相位读回；
并非所有平台都采用独立线程动画。

## 限制

位移或缩放在数学上可以精确表示，并不等于能够独立播放。不近似矩阵插值，也不卸载交互控件或布局。

## 示例

RenderSampleCore 的 Composition 页提供 CSS/XAML 自动播放、选择器撤销与诊断按钮。
