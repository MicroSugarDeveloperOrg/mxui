# 自绘控件模板

模板为自绘控件生成视觉树。Core 定义 `IDrawingTemplate` / `IDrawingTemplatedControl`，DrawControls 提供 `DrawingControlTemplate` 与 `DrawingTemplatedControl`。本文说明用 C# 编写模板的规则；XAML 模板遵循同样的生命周期。

## 创建模板

`DrawingControlTemplate` 由委托工厂构造，兼容 AOT。工厂每次必须返回全新、未挂载的根节点。这棵树由控件独占，替换模板或释放控件时，根及其生成的子节点会从内到外依次 Dispose。**不要把外部借用的内容元素直接放进工厂返回的树。**

`DrawingTemplatedControl.Template` 是可绑定属性，可以由本地值或样式设置。有效值改变时调用 `ApplyTemplate`；对已应用的同一模板重复调用没有效果。新根构造成功后才移除旧根，工厂失败时保留旧视觉树。成功替换后触发 `TemplateApplied`。

模板根只进入视觉集合，不获得控件的 LogicalParent，而是通过 TemplatedParent 继承上下文、资源和样式。

## 初始化委托

`DrawingControlTemplate` 可以带一个初始化委托，它接收本次生成树专属的 `DrawingTemplateContext`：

- `Set` 以 Template 优先级设置一个常量值。
- `Bind` 以相同优先级把模板控件的有效属性值单向同步到生成节点。
- `RegisterName` 注册部件名称。
- `PresentContent` 呈现控件的内容。

`Set` 和 `Bind` 只接受本次生成的视觉树内的节点，在替换模板或释放控件时撤销。本地值优先于 Template，StyleTrigger 也高于 Template。

初始化委托运行时，模板所有者、私有名称作用域和 TemplatedParent 已经建立，但生成树还没有加入控件的视觉 Children。因此此时 Root.VisualParent 为空，模板所有者的属性绑定、继承和资源已经可用；依赖视觉祖先的绑定在挂接后重新解析。初始化失败时撤销已建立的绑定和节点，保留旧模板。

初始化委托只属于 `DrawingControlTemplate`。自定义的 `IDrawingTemplate` 只负责生成根节点。

## 部件名称

每次应用模板都会在生成的根节点上安装独立的 `DrawingNameScope`，与外层同名元素互不影响。`TemplateNameScope` 可以查询当前实例。替换模板时名称注册和作用域一起撤销。

C# 工厂中的 `Name` 只声明名称。要让模板部件能被查到，请在初始化委托中显式调用 `context.RegisterName(part.Name, part)`。Debug 构建在初始化结束后通过 `System.Diagnostics.Trace` 提示未注册的名称及模板宿主。检查会查看嵌套模板控件自身的名称，到此为止，其内部部件由自己的模板检查。诊断不会注册或改名，Release 不执行这项检查。

## 呈现内容

`DrawingContentControl` 的 `Content` 是逻辑子节点，`DrawingContentPresenter` 只借用它来显示。初始化委托可以调用 `context.PresentContent(presenter)`；内容在旧模板卸载之后才交给新的 Presenter。

- 替换或清空模板只销毁生成的节点，借用的内容从旧 Presenter 摘下。
- 控件 Dispose 时只解除与内容的逻辑关系，不 Dispose 内容。
- 内容自己 Dispose 时，控件清空 `Content`。
- 一个模板实例只支持一个内容 Presenter。

列表控件的容器生成见[列表控件](drawing-items-control.md)。
