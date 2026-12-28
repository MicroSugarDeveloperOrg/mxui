# 换肤与模板生命周期

本文说明怎样替换控件的 ControlTheme，以及模板挂上和拆下时控件代码可以做什么。ControlTheme 的基本概念见[自绘控件的 ControlTheme](drawing-controltheme-design.md)。

应用在 Application.Styles 中安装 AntDesignTheme。主题包的 Resources 为 DrawingButton、DrawingTextBox、DrawingTextBlock、DrawingContentControl 等控件提供以类型为键的 ControlTheme。每个控件的默认属性、状态规则与内联模板写在以控件命名的文件中，例如 `DrawingButton.mxaml`、`DrawingTextBox.mxaml`；明暗令牌在 `AntDesignResources.mxaml`。默认外观不使用全局 Style 强制覆盖所有控件。

## 换肤与优先级

- 显式 Theme 完全替换隐式主题，旧主题的属性、状态值和动画都会撤销。显式 null 禁用隐式主题，ClearValue(ThemeProperty) 恢复资源查找。
- BasedOn 保留基主题的默认值、状态规则和模板。新主题的直接 Setter 不会覆盖基主题中优先级更高的状态 Setter；要改变状态外观，需要写对应的状态规则。
- 普通 Style/CSS 与本地值可以覆盖主题值，不会因为换主题而丢失。DynamicResource 继续响应令牌与明暗变化。
- 只切换明暗令牌不会重建模板。换成使用不同模板的 ControlTheme 会替换视觉树，但控件自身的行为、TextBox 的文本和选区、借用的内容都会保留。
- `AntDesignAppearance.Create` 只是返回空样式的兼容工厂。应用应安装 AntDesignTheme 或 AntDesignStyles。

## 模板部件

DrawingTemplatedControl 有两个可重写的方法：

- `OnApplyTemplate(DrawingTemplateAppliedEventArgs)`：模板激活后运行。清空模板时不运行。
- `OnTemplateRemoving(...)`：旧实例销毁前运行，控件释放时也会运行。清空模板时的退订工作放在这里。

模板工厂构造失败时，不拆卸当前模板。拆卸方法抛出异常时，仍会清理旧树并尝试激活已提交的新树，然后向调用方报告异常。

事件参数包含该实例的 Root 和 NameScope：

- `NameScope.Find<T>` 查找可选部件，缺失或类型不符时返回 null。
- `Get<T>` 查找必需部件，缺失或类型不符时抛出异常。

部件作用域独立于页面，不跨模板实例共享。默认按钮和文本框的部件名为 PART_Chrome，内容模板为 PART_ContentPresenter；自定义模板不必使用这些名字。

在 OnApplyTemplate 内订阅部件事件后，可以调用 `RegisterTemplateCleanup(IDisposable)`，把退订工作交给当前模板实例。替换、清空模板或控件 Dispose 时，会按注册的相反顺序自动释放。**不要把借用的业务控件作为清理对象交给模板。**

`TemplateApplied` 事件的签名是 EventHandler。有模板时 EventArgs 为 DrawingTemplateAppliedEventArgs，清空时为 EventArgs.Empty。

## ControlTheme.Resources

主题可以带自己的 Resources 字典，其中的内容可以更新：

- 查找顺序：控件自身的 Resources（含合并字典）→ 主题资源 → 外层页面或应用资源。
- 派生主题的资源优先，BasedOn 的资源作为回退。
- 更新共享主题的资源会影响所有使用者，局部覆盖只影响对应控件。
- 模板节点可以用 DynamicResource 查找主题令牌。替换、清空主题或 Dispose 时撤销资源作用域和订阅。
- 主题资源中以类型为键的条目不会反过来重新选取宿主的隐式主题。

```xml
<ControlTheme x:Key="{x:Type DrawingButton}" TargetType="DrawingButton">
  <ControlTheme.Resources>
    <Brush x:Key="private.border">#235789</Brush>
  </ControlTheme.Resources>
  <Setter Property="BorderBrush" Value="{DynamicResource private.border}" />
</ControlTheme>
```

Brush 使用已登记的 drawing 命名空间。Resources 可以直接放条目，也可以包在 ResourceDictionary 中，支持 Brush、字体和标量类型以及 ThemeDictionary 变体。

独立主题工厂有无参的 Create，也有 Create(resources)，后者用来解析调用方字典中的 BasedOn 和共享模板。无参调用没有外层 StaticResource 上下文。引用在调用时必须已经存在，不支持前向引用。

## 在哪里可以声明

内联 ControlTheme/ControlTemplate 可以写在 Application、原生或自绘页面资源、内部 Scene、独立主题资产和主题私有资源中，这些位置都支持 ResourceInclude 与标准 ThemeDictionaries。包含规则与限制见 [ResourceInclude 与 ThemeDictionaries](drawing-resource-includes-and-theme-dictionaries.md)。

用法与 Avalonia 相似，但没有实现完整的 Avalonia 选择器和对象模型，不能假定 Avalonia 的 XAML 可以直接使用。

## 示例

- RenderSample 的 Button theme 按钮在继承、完全替换、BasedOn 三种方案之间切换；与画笔按钮设置的本地 Background 组合，可以观察本地值的优先级。
- RenderSampleScene 使用内联主题。
- RenderSampleDrawingUserControl 使用私有明暗画笔与内联模板。
- 混合 Window 内的编辑器 Scene 使用 BasedOn 与私有资源。
- 独立的 RenderSampleTextBoxTheme 使用 Resources 中的光标画笔。
