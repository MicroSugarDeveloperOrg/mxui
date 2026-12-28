# Windows 控件视觉基线

弹层与动画部件断言由 `verify-visual-baselines.ps1 -Tier Layout` 和 `-Tier Motion` 运行。正式比较仍用 `-Tier Legacy`，可加 `-CaptureComparison` 把实测 PNG、几何、差图和原阈值结果写入任务目录。

最近复验：2026-10-27，合并提交 `1bc0832e`。57 项基线测试覆盖全部 392 对图像／几何数据，另有 41 项局部绘制检查通过；784 个参考文件哈希保持不变。

这些是经审查的 Mxui 渲染器输出，不是 AntDesign 浏览器截图。共享界面位于 `Source/Samples/Shared/DesignVerification`；没有业务端手动初始化、优化或生命周期调用。

- 根目录保留原有基本控件矩阵，共 16 对 PNG / JSON。
- `components`：GDI / Skia × Light / Dark × 100 / 125 / 150 / 200% DPI × LTR / RTL；每组 8 种控件/弹层/动态覆盖状态，共 256 对。
- `motion`：两后端、明暗及 LTR / RTL，125% DPI；真实控件与 Drawer / Modal 进出的关键帧，共 120 对。
- 固定包内 AlibabaPuHuiTi、1100×1400 DIP 视口、动画采样时刻；无需安装字体。
- 包含普通、禁用、加载按钮/开关、输入、Radio、展开面板、圆角、阴影、显式裁剪及局部主题。
- 每个后端独立比较；不缩放参考图或实际图。颜色各通道容差 2，允许最多 8 个不同物理像素；几何容差 0.05 DIP。比较器另验证单像素移位及 12 像素边框缺口能够失败。
- 检测到差异时，MSTest 输出 actual / expected PNG 和几何 JSON；图像尺寸一致时另附像素 diff，纯几何差异也保留附件。文字墨迹相对输入框的中心误差另有 2.5 DIP 检查。

扩展矩阵覆盖选项文字、标签、固定日期、边缘提示翻转、Modal/Drawer、主题局部覆盖和真实动画中间态。日期固定在 2024 年 6 月，避免“今天”的圆圈随日期变化落入所显示月份。动画采用精确帧增量，不依赖 Thread.Sleep 或壁钟等待。

使用仓库根目录 `Scripts/verify-visual-baselines.ps1`，默认先编译。已有构建时可加 `-NoBuild`。只验证时不会写基线，缺失即失败，即使继承了 UPDATE 环境变量也不会自动录制。

```powershell
./Scripts/verify-visual-baselines.ps1 # 默认 All，基本控件 + 扩展组件 + 动画
./Scripts/verify-visual-baselines.ps1 -NoBuild -Suite Components
./Scripts/verify-visual-baselines.ps1 -NoBuild -Suite Motion
./Scripts/verify-visual-baselines.ps1 -NoBuild -Suite Basic
```

构建需要独立样式编译器时，通过 `-CompilerCommand 'dotnet <compiler.dll>'` 传入。`Basic` 包含 16 幅基本基线及比较器敏感度检查；`Components` 为 32 组、256 幅；`Motion` 为 8 组、120 幅。测试按组统计，图片数量与测试数量不同。

只有确定外观变更符合预期后才运行 `-Update`，逐幅检查 PNG、JSON 和 Git diff，再以全新测试进程运行无 Update 的验证。通过 `MXUI_VISUAL_BASELINES` 可指定其他基线目录；正式仓库基线仍需纳入版本控制。

基线对本机 Windows、包内字体及当前渲染器版本建立。后端/操作系统升级导致文本抗锯齿差异时，应检查差异后显式更新；不能直接扩大容差隐藏偏移或圆角断裂。此组检查不衡量桌面交互时延，不替代原有动画、命中、生命周期及正常 Gallery 性能测试。

