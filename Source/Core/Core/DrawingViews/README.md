# 自绘契约归属

Core 的 `DrawingViews` 定义自绘视图契约，`Styling` 定义可选样式契约，`Rendering` 定义自绘元素需要的基础绘制协议。
现有 `Views` 目录保持不变；其中的 IView 仍是共享接口，并非 Native 专属。

为减少源代码迁移，命名空间保留 `MicroSugar.Mxui.DrawControls` 和 `MicroSugar.Mxui.Rendering`。程序集归属改为 Core；已有二进制消费者需重新编译。

- DrawControls 保留 DrawingElement、DrawingControl、DrawingButton、DrawingPanel、DrawingScene、DrawingTree、DrawingElementCollection 等实现。
- IDrawingContainer.Children 使用 IDrawingElementCollection；默认实现可继续公开具体集合，并显式实现接口属性。
- IDrawingRoot 标记不能嵌入其他容器的绘制根。默认集合拒绝所有该接口实现，而不只判断 DrawingScene。
- IDrawingScene 是控件侧可见的场景根契约（FocusedElement、FocusVisible、GetCapturedElement），只声明控件与焦点辅助实际消费的状态；DrawingScene 是其默认实现，控件不依赖具体类型。
- 自绘树明确区分三种关系：VisualParent 用于布局、绘制、裁剪和命中；LogicalParent 用于属性继承、资源与样式；TemplatedParent 指向生成模板视觉节点的控件。普通 Children 默认同时建立视觉和逻辑关系，模板内部节点可使用仅视觉关系。
- Core 的父关系契约不要求特定存储方式。选择默认 DrawingElementCollection 的实现须分别通过 DrawingTree.GetVisualParent、GetLogicalParent 和 GetTemplatedParent 查询链接；Parent/GetParent 仅作为 VisualParent 的过渡兼容别名。
- IDrawingElement 提供父关系变更事件和 AncestryChanged；默认容器通过 LogicalChildren 暴露逻辑子节点，为后续样式选择器、资源查找和模板系统保留稳定边界。
- IStyleable 只由自绘控件选择实现，IView 和 Native 控件接口不继承它。
- IDrawingContext 的基础路径操作改为接受 IDrawingPath。DrawingPath 及其构建器、几何算法留在 Render；各后端适配外部路径时验证并生成快照，现有 DrawingPath 不重复复制。
- 高级绘制能力接口、表面生命周期、资源管理仍留在 Render，本次不将整个渲染模块下沉。

Core 不引用 Controls、DrawControls、Render 或平台桥接工程。第三方仅定义基础自绘契约实现时不必引用 DrawControls；使用默认控件树或高级渲染功能时再引用相应实现工程。
