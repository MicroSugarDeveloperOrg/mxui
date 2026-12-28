# DrawingThinkingOrb 思考粒子

`DrawingThinkingOrb` 可用于加载、搜索、监听等等待状态。Gallery 的「ThinkingOrbs 思考粒子」页可以同时预览九种设计。

```xml
<DrawingThinkingOrb Design="Searching"
                    OrbSize="Small"
                    IsPlaying="{Binding IsSearching}"
                    AutomationName="正在搜索"/>
```

## 属性

| 属性 | 默认值 | 说明 |
| --- | --- | --- |
| `Design` | `Working` | 可选 `Working`、`Searching`、`Solving`、`Listening`、`Connecting`、`Weaving`、`Composing`、`Breathing` 和 `Shaping` |
| `OrbSize` | `Regular` | `Regular` 为 64 个逻辑单位，`Small` 为 20，两个预设各有自己的粒子密度和速度 |
| `Diameter` | null | 改变显示尺寸，并保留所选预设 |
| `IsPlaying` | true | `False` 时固定在当前姿态 |
| `AutomationName` | null | 无障碍名称 |

## 动画与颜色

应用禁用动画或系统启用「减少动态效果」时显示静态姿态。移出有效视口或卸载时停止帧更新，回到视口后恢复。粒子灰度随主题反转，以便在浅色和深色背景上阅读。

所有平台和绘制后端使用同一个控件，只依赖椭圆填充和线段绘制。粒子逐帧重绘，同屏放置很多个常规尺寸的粒子会增加每帧的绘制时间，尤其是 Android 软件绘制和浏览器 Canvas2D。

## 来源与许可

粒子几何和预设源自 [ThinkingOrbs](https://github.com/haplollc/ThinkingOrbs/tree/7b09b5f)，MIT 许可随 DrawControls 包分发，路径为 `licenses/ThinkingOrbs.LICENSE.txt`。
