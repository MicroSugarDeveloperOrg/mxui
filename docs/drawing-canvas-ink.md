# DrawingCanvas 与 DrawingInkCanvas

`DrawingCanvas` 按坐标定位子元素，位于基础 `Mxui.DrawControls`。`DrawingInkCanvas` 采集和编辑笔迹，位于可选的 `Mxui.DrawControls.Ink`，Ant Design 外观位于 `Mxui.DrawControls.Ink.Styles`；这两个包在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库。不使用笔迹的应用不需要引用它们。

## Canvas 布局

`DrawingCanvas : DrawingPanel` 使用 Left／Top／Right／Bottom 附加属性。NaN 表示未设置，允许有限负值，拒绝无穷。Left 优先于 Right，Top 优先于 Bottom；未设置的轴从零定位。左右是物理方向，不随 RTL 再次镜像，子元素自身的文本方向不受影响。位置包含子元素 Margin，沿用视觉树、ZIndex、命中、变换和 ClipToBounds。

子元素按无限约束测量；Canvas 自身基础 DesiredSize 为零，不根据子元素坐标扩大最小窗口尺寸。需要滚动范围时显式给出容器尺寸。位置改变使父级重新排列；移除／释放容器遵守 DrawingPanel 的借用语义，不替业务释放外部拥有的子控件。

## 笔迹数据与编辑

业务拥有不可变 `InkDocument` 快照，文档提供版本和稳定笔迹 ID。`InkStroke` 防御性复制输入点，保存捕获时的颜色、宽度和压力配置。`InkPoint` 保存原位置、可选压力／倾角／旋转／时间；未提供的数据保持 null，不伪造压力。显示时不平滑或重采样原始数据。

`DrawingInkCanvas` 提供 Ink、EraseStroke、ErasePoint、Select 模式。鼠标、触摸和笔共用编辑逻辑，一次接受一个指针；捕获后允许在控件外结束。只读允许选择，禁止文档编辑。选择支持点击、Shift 切换、矩形及套索；`SelectionShape` 选择形状，`SelectionRule` 选择相交或完整包含。先用包围盒筛选，再按实际绘制轮廓判断，曲线平坦化误差为 0.1 DIP。Ctrl／Cmd+A、Z、Y／Shift+Z、Delete、方向键及 Shift+方向键提供对应操作。

原始采样进入私有预览，抬起时一次发布文档。`EditCommitting` 可取消；业务在事件中换文档时以最新快照为准，不用旧编辑覆盖。`DocumentChanged` 在属性写入完成后发布，允许订阅者继续替换文档。失焦、取消、禁用、隐藏、离树、模板／文档变化会取消未提交会话。点数上限默认每笔 100000，超限取消该笔并发出 `InputLimitReached`，非法样本取消并发出 `InvalidInputRejected`。

历史默认保留 32 个快照，`HistoryLimit=0` 关闭撤销，外部替换文档清除旧历史。控件的局部橡皮以连续移动的扫掠胶囊裁切实际变宽轮廓，保留洞、两侧笔画、稳定 ID 及原压力／倾角／时间采样。`InkDocument.EraseOutline` 提供同样的不可变模型操作；`Erase` 按中心线分段，已有编辑轮廓时使用轮廓裁切，避免丢失切口。

`SelectedStrokeIds` 支持双向绑定；撤销、重做、删除和全选均提供 ICommand。选区提供八个缩放手柄和旋转手柄，Shift 约束等比／15°。拖动期间只改变预览矩阵，抬起时一次提交文档和历史；`TransformSelection`／`ScaleSelection`／`RotateSelection` 可由业务调用。只读、失焦、取消、外部文档或选择替换会取消未提交变换。第三方 Presenter 可通过可选 `IDrawingInkSelectionPresenter` 接入手柄命中，不改变 `IDrawingInkPresenter`。

## 模板、主题与后端

功能控件依赖类型化 `PART_InkPresenter : IDrawingInkPresenter`，通过有生命周期的借用上下文提供文档、预览和选区。默认 Presenter 负责几何、光标和外观缓存，换模板或部件释放时撤销订阅、属性贡献和缓存。第三方可替换 Presenter，或覆写绘制方法；用户本地属性优先。Ant Design 默认笔色、背景和选区引用语义资源，切换主题只影响后续笔迹，已提交颜色保持原样。

托管可变宽几何以 64 点分块，固定文档重复绘制复用几何，预览只重建尾块；半透明笔迹统一应用透明度，避免分块接缝叠色。基础类型和模板可用于 AOT；软件和 GPU 分别提交、管理各自原生资源，不共享原生上下文。

## 保存、剪贴板与导出

`InkDocumentCodec` 把文档保存为有界 XML。未编辑的文档写 v1；含裁切／仿射轮廓的文档写 v2，复制、粘贴和导出保留该轮廓。
笔迹支持多格式剪贴板、同场景复制拖放、系统跨窗口复制拖出及独立预览，见[统一数据传输](data-transfer.md)和[系统拖出](system-drag-source.md)。

`DrawingInkImageExport.Capture` 接受不可变文档、显式 `IDrawingSnapshotFeature`、尺寸／DPI 选项及可选原点、背景。独立创建导出场景，只导出已提交笔迹；不借用屏幕上的模板、预览或 GPU 表面，不把 GPU 内容读回 CPU。返回 DrawingImage，可调用 EncodePng。

## 限制

- 不支持手写识别、协同白板与平台原生 Ink 格式。
- 笔迹不直接承载注释子元素；需要时在外层组合 DrawingCanvas。

## 示例

RenderSample 的「图形 / Canvas 画布」页面展示定位；mxui-extensions 的 ExtensionsSample「墨迹」页面展示绘制、压力波形、两种橡皮、选择移动、撤销重做、只读和图片导出。
