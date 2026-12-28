# 3D 故障恢复

GPU 设备丢失或驱动重置后，框架会安全退休旧资源、重建设备，并保留场景和相机。本文说明恢复的过程、可以调用的入口、哪些情况不会自动恢复，以及资源所有权的规则。

## 恢复过程

`Render3DRecovery` 在图形所有者线程维护状态：`Ready → Retiring → Recreating → Ready`，另有 `Failed` 和 `Disposed`。

原生 Vulkan result、GL／EGL context lost、DXGI device removed/reset 等按类型和错误码判断。框架不匹配异常消息，也不把参数错误、能力不兼容或普通业务异常当作设备丢失。

- **自动重试**：可恢复错误默认最多自动尝试三次，安全退休后等待 250 ms 再重建。短暂成功一帧不重置次数，持续成功提交 30 秒后才清除累计次数。
- **退休等待**：默认 30 秒。超时或清理失败时保留错误并停止自动重建。超时不等于 GPU 已完成，仍可能被其他设备读取的 allocation 不会释放。
- **设备代次**：每次恢复使用新的设备代次，保留相机、内容及最新视口尺寸。过期的 worker、旧帧和旧回调不能发布到新资源。关闭会取消恢复唤醒。
- **模式不变**：恢复保持原先选择的前台／后台、同设备／跨设备、指定适配器及多队列模式。重新探测不会换适配器，不会自动回退到软件绘制，也不读取 CPU 像素。

## 手动重试

调用 `RetryRendering`／`RequestRecovery`。只有实际退休任务成功后，手动重试才能重置次数。重新挂载、修改尺寸、重置控件和再次点击重试都不能绕过这个屏障。

- 超时后原任务最终成功的，可以手动恢复。
- 清理失败或无法确认 GPU 是否还在读取的，需要先解决底层所有权，不能强制复用。

`RenderSurfaceController` 在恢复代次改变后重新提交，拒绝重试时保留 `LastError`。`DrawingViewport3D` 保留恢复 session 与场景，普通重绘不会反复新建。

## 适用范围

Vulkan 相关的宿主和 `DrawingViewport3D` 在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的包里。

| 范围 | 恢复方式 |
|---|---|
| 原生 Vulkan 视口 | WinForms、WinUI、GTK3／GTK4、Android ANativeWindow、Apple CAMetalLayer 使用统一的退休、恢复及新代次通知 |
| 纹理合成 | `VulkanCompositionSession` 处理原生 GL、Skia GL／GLES／ANGLE、D3D11／Win2D、Android AHardwareBuffer，以及原生／Skia Metal 的目标退休任务 |
| 跨设备 | 保留 WGL、D3D12、Linux dma-buf、Metal、AHardwareBuffer、Vulkan device group 的显式选择；安全退休后重新探测实际导入能力 |

Vulkan 生产者拥有自己的设备，失败后可在安全退休后重建。GL／EGL、Win2D Canvas 或 Metal 等**借用的 2D 消费设备**失效时，3D 不代替其所有者重建设备：错误交给 2D 宿主，由宿主恢复消费上下文并重新挂载。软件绘制及其资源缓存不参与此流程。

## 线程要求

后台 session 的构造函数必须传入把回调**投递到图形所有者线程**的 dispatcher。同步 session 捕获当前的 `SynchronizationContext`；没有它时，恢复状态在下一次 Render 或显式重试时推进，不会自动唤醒 UI。

## 同步与所有权

worker 初始化失败、生产者丢失、未消费帧取消及正常 detach 都纳入退休任务。先解除 GL／EGL imports、D3D 共享资源、Metal 提交回调及 AHardwareBuffer 的所有权，再销毁生产者。

- Vulkan device-idle 不能替代另一个设备的消费完成证明。
- Metal command buffer 失败时不能假定完成信号已经发出。无法证明安全读取退休时，框架隔离原生资源，并将退休任务标为失败。
- 外部 Vulkan fence 的退休等待有明确期限，失败后不再接一个无界的 device-idle。
- Vulkan 丢失设备自身资源的清理规则与跨设备读取安全是两个条件，参见 [Vulkan 的 device loss 规则](https://docs.vulkan.org/spec/latest/chapters/devsandqueues.html#devsandqueues-lost-device)。生产者设备丢失不能证明消费端已经释放。

## 限制

- 后台重建不在 UI 线程等待旧 worker 结束。同步原生 API、窗口物理销毁及驱动内部调用仍可能等待，托管层不能中断挂死的驱动。
- 不支持 YUV 和 disjoint 格式。
