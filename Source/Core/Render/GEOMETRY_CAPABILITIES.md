# Geometry 能力矩阵与后续边界

2026-10-07 补充：已在这些基础 API 上新增不可变 DrawingGeometry/Points/DashArray 与六类 DrawingShape 控件，
覆盖静态 XAML/CSS、共享资源、拉伸和 Scene 精确命中。
下面的后端矩阵保留原核对日期与验收范围，不因新增共享控件而自动标记全平台实机通过。

核对日期：2026-09-20。本文区分纯托管几何契约、后端绘制能力、自动化证据和真实平台显示验收。

## 纯托管能力

| 能力 | 当前状态 | 主要边界 | 自动化证据 |
| --- | --- | --- | --- |
| 路径构建、展平与简化 | 完成 | 二次曲线精确转为 CubicTo；圆弧按最多四段 CubicTo 近似；矩形、椭圆和圆角矩形助手追加闭合 figure；`Flatten` 与 `Simplify` 保留结构 | builder、曲线等价、正负/旋转/整圆弧、圆角缩放、展平预算和异常测试 |
| 精确边界 | 完成 | 包含三次曲线内部极值；不包含描边扩张 | 空、退化、多子路径和曲线极值测试 |
| 填充命中 | 完成 | NonZero/EvenOdd；开放子路径按填充语义闭合 | 边界、孔洞、曲线、自交和退化路径测试 |
| 描边命中 | 完成 | Flat/Round/Square 实线与虚线端点；Round/Bevel/Miter 连接及 MiterLimit | 端点、连接、虚线相位、闭合接缝和曲线测试 |
| 测量和采样 | 完成 | `MoveTo` 跳跃和零长度段不计长度；精确边界采用进入段切线 | 多子路径、闭合边、曲线、4097 段路径及越界测试 |
| 持久化变换 | 完成 | 变换几何，不嵌入描边宽度；拒绝奇异和非有限结果 | 命令、Bounds、原路径独立性和异常测试 |
| 面积布尔运算 | 完成 | Union/Intersect/Difference/Xor；输出确定性线轮廓；不处理描边面积 | 共边、孔洞、相切、T 形、自交、曲线和预算测试 |
| 展平查询快照 | 完成 | 固定容差和段数预算；不替代原生渲染路径缓存 | 并发读取、零分配查询、大路径和预算测试 |
| 描边轮廓化 | 完成 | `StrokeToPath` 输出实线/虚线的规范闭合轮廓；三类复杂度预算 | 端点、连接、相位重置、闭合接缝、折返重叠、自交、确定性和公开入口测试 |

`DrawingPathTests` 当前实际执行 79/79 通过。路径、快照、布尔及描边轮廓结果只拥有托管数据，不实现 `IDisposable`，
可跨线程读取；`DrawingPathBuilder` 仅用于构建，不支持并发修改。

## 公开便利 API 契约

| API | 参数与失败规则 | 输出与所有权 |
| --- | --- | --- |
| `QuadraticTo(controlX, controlY, x, y)` | 必须已有开放 figure；所有坐标和转换后的控制点必须有限；失败不追加命令 | 精确转换为一个 `CubicTo`，返回同一 builder |
| `ArcTo(centerX, centerY, radius, startAngle, sweepAngle)` | 半径有限且大于零；角度有限；sweep 限于 [-2π, 2π]；零 sweep 无操作 | 最多四个 `CubicTo`，必要时先连接弧起点 |
| `EllipticalArcTo(centerX, centerY, radiusX, radiusY, rotation, startAngle, sweepAngle)` | 两个半径有限且大于零；旋转和角度有限；失败前不修改 builder | 旋转中心参数椭圆弧，使用现有路径命令 |
| `AddRectangle(bounds)` / `AddEllipse(bounds)` | bounds 必须有限且宽高大于零 | 结束先前开放 figure 并追加新的闭合 figure |
| `AddRoundedRectangle(bounds, radius/cornerRadius)` | bounds 同上；半径必须有限；负半径归零；超大半径按同一比例缩小 | 追加新的闭合 figure，不创建平台资源 |
| `StrokeToPath(style, flatteningTolerance, topologyTolerance, maximumCenterlineSegments, maximumPrimitiveSegments, maximumIntersections)` | style 非空；容差有限且大于零；预算大于零；超预算抛出 `InvalidOperationException` 并在消息中指出预算名 | 返回新的规范闭合轮廓，只拥有托管命令 |

以上公开参数名由反射合同测试锁定。逐角圆角中的非有限值报告 `cornerRadius`；统一半径报告
`radius`；非法 shape 边界报告 `bounds`。builder 的复合便利方法在完整验证和生成成功后才追加命令，
因此参数或数值失败不会留下部分路径。

## 后端路径能力

| 后端 | 填充/基础描边 | 样式与虚线 | 路径裁剪 | 当前证据 |
| --- | --- | --- | --- | --- |
| WinForms | 支持 | 支持 | 支持 | 完整离屏测试 42/42；`StrokeToPath` 与路径便利命令普通填充像素已覆盖；真实窗口已覆盖重绘、隐藏恢复和缩放 |
| GTK3 | 支持 | 支持 | 支持 | 桥与测试源码编译；Linux Cairo 像素执行待环境 |
| GTK4 | 支持 | 支持 | 支持 | 桥与测试源码编译；Linux Cairo 像素执行待环境 |
| Wasm | 支持 | 支持 | 支持 | Node 互操作与既有浏览器图形场景 |
| WinUI XAML | 支持 | 支持 | 支持（Composition 几何裁剪） | 2026-10-10 桥编译通过；原生窗口待验收 |
| Android | 支持 | 支持 | 支持 | 引用程序集编译；设备/模拟器待验收 |
| iOS | 支持 | 支持 | 支持 | 引用程序集编译；设备待验收 |
| macOS | 支持 | 支持 | 支持 | 引用程序集编译；原生窗口待验收 |

WinUI XAML 已声明 `IPathClipDrawingContext`，通过 CompositionPath 几何裁剪实现 NonZero/EvenOdd。
裁剪对象随发布的 Canvas 帧保留，移除旧帧时解绑并释放；不能把编译结果视为真实窗口验收。

2026-10-10 扩展：虚线支持 Flat/Round/Square 端点，连接支持 Round/Bevel/Miter。
新样式统一通过共享描边轮廓做一次 NonZero 填充，绘制与命中使用同一几何，避免半透明重叠加深。
`MiterLimit` 为斜接顶点到中心的距离与半线宽之比，超限回退 Bevel；新样式仍受轮廓预算约束。

## 异常与资源所有权

- 非有限坐标、距离、容差和非法枚举会被拒绝；线宽、虚线数组和复杂度预算由对应入口验证。
- 展平快照默认限制 65536 段；布尔运算默认限制 2048 个输入段和 100000 个交点切分事件。
- 路径、几何快照和布尔结果不持有平台对象，由普通托管引用控制生命周期。
- 当前绘制后端在会话中把路径命令回放到原生对象；原生对象由会话或平台绘制调用拥有，不进入 Core 路径。
- 尚未建立跨帧原生路径缓存。只有性能测量证明回放成为瓶颈后，才应按宿主和资源 generation 设计缓存。

## 剩余工作与顺序

1. **描边轮廓化**：公开 API、共享后端场景、默认预算和性能基线已完成；GTK3/GTK4 的共享像素场景仍需
   Linux 执行，其他平台继续归入真实运行验收。
2. **命令便利能力**：二次曲线、圆弧、矩形、椭圆和圆角矩形 helper、共享后端场景、XML 文档、
   参数名、异常一致性和能力矩阵均已完成，该阶段已收尾。
3. **WinUI 路径裁剪**：属于后端能力缺口，应独立设计和真实窗口验收，不能通过 Core 几何 API 推断完成。
4. **真实平台验收**：GTK3/GTK4 需 Linux；WinUI、Android、iOS、macOS 需对应窗口或设备。编译通过不等于
   填充规则、闭合接缝、DPI、裁剪叠加和资源释放已经显示验证。

基础 Geometry 与描边轮廓 Core 阶段可以视为完成；以上项目属于性能基线、命令便利能力和平台收尾。
