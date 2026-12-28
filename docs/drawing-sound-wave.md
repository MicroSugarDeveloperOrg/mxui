# DrawingSoundWave 装饰声波

DrawingSoundWave 是独立的自绘控件，提供多层波峰／波谷、脉冲线和环形波动三种装饰动画。它没有真实音频输入，不采集声音、不申请权限，也不依赖 Capture 或 Media 播放器。

## 使用

引用 DrawControls 与 DrawControls.Styles，在 Application 中使用 UseAntDesignTheme，或者由第三方 UseDrawingStyles 提供 ControlTheme。控件本身不需要单独注册。

```xml
<DrawingSoundWave Mode="Layered" Height="180"
                  Foreground="#1677FF" AccentBrush="#00E5FF"
                  Amplitude="{Binding Amplitude}"
                  Speed="{Binding AnimationSpeed}"
                  IsPlaying="{Binding IsActive}" />
```

Mode 可选 Layered、Pulse、Ring，运行时可以切换。所有属性都可以普通绑定，不需要直接修改视觉对象。Gallery 左侧搜索“声波”，打开“声波动画”，可以查看三种形态、播放、发光、振幅、速度及明暗切换。

| 属性 | 默认值及范围 |
| --- | --- |
| Mode | Layered；Layered／Pulse／Ring |
| IsPlaying | true；false 停止并回到静态初始图形 |
| Amplitude | 0.7；有限值 0–1 |
| Speed | 1；有限值 0–4，1 对应约四秒循环，0 静态 |
| Detail | 96；24–192 个采样分段，环形外圈同时使用该点数 |
| LineCount | 10；1–24，只影响 Layered |
| LineWidth | 1.25 DIP；有限值 0–8，0 不画路径且不订阅动画 |
| HasGlow | true；多层低透明度描边模拟发光，不创建模糊离屏图层 |
| Foreground／AccentBrush | 默认来自 antd.primary／antd.primary-hover；默认视觉只使用纯色，第三方可替换整个模板 |

不合法的值会被忽略，属性保留原来的有效值。这些参数不是音量、实际频谱或测量结果。

## 模板与生命周期

控件本体只保存可绑定状态，Ant Design 主题的 AntDesignSoundWaveVisual 负责图形与动画。ControlTheme 可替换背景、边框、留白、圆角、颜色和整个 Template。默认主题不覆盖用户的本地颜色。

动画使用场景的帧时钟，不创建独立定时器。以下情况停止帧订阅：

- IsPlaying=false、Speed=0 或 LineWidth=0；
- 全局禁用动画，或系统启用减少动态效果；
- 控件隐藏或脱离场景。

卸载后可以重新挂载，更换模板或释放控件会结束订阅。应用不需要手动初始化或销毁。

## 平台与渲染

路径、椭圆和透明度使用公共的 IDrawingContext 绘制契约，软件、原生 GPU 和 Skia 等后端使用同一个控件，不切换渲染模式，也不读取 GPU 像素。不同后端的抗锯齿不保证逐像素相同。动画不是由原生合成器独立播放，每一帧仍由选定的后端绘制。
