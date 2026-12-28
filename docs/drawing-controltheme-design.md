# 自绘控件的 ControlTheme

ControlTheme 为某一类自绘控件提供默认属性、状态样式和模板。`DrawingControlTheme` 是不可变的默认值集合，与原生控件无关。它由 `TargetType`、可选 `DrawingStyleSheet`、可选 `IDrawingTemplate` 和可选 `BasedOn` 组成。普通 `Style` 可以单独附着，ControlTheme 不取代它。

## 选择与生命周期

控件按 `StyleKey`（默认实际类型）从自身、逻辑祖先、模板父级的资源字典中查找隐式主题。资源键是 `Type`，值必须是兼容的 `DrawingControlTheme`。不自动沿类型基类回退；共享默认值请显式使用 `BasedOn`。资源更新、主题字典切换、重挂载和卸载都会重算或撤销贡献。`Theme` 属性是显式主题；本地 `Theme = null` 明确屏蔽隐式查找，`ClearValue(ThemeProperty)` 则恢复查找。

派生控件可显式复用基类的默认主题：

```csharp
public class CustomButton : DrawingButton
{
    public override Type StyleKey => typeof(DrawingButton);
}
```

此键控制样式／隐式主题选择，不改变实际 CLR 类型或新增属性的编译期识别。需要独立外观时，保留自己的 StyleKey，注册对应类型键的 DrawingControlTheme，并通过 BasedOn 共享基础默认值和模板。MXCSS 工厂生成后还需由应用或控件注册；Application 可使用 `UseDrawingStyles(options => options.Register("app.local", _ => MainViewStyles.Create()))`，也可以使用 `Styles.Add`。

`ThemeVariant` 是 `DrawingElement` 的可继承字符串属性，按逻辑祖先优先、模板父级回退。它选择 `DrawingResourceDictionary.ThemeDictionaries` 的对应变体；缺项时回退普通资源。动态资源和 Style 的 `resource(key)` / 变量读取也使用该变体。控件迁移到另一父级时重新订阅新的资源作用域。

主题 Setter 使用 `Theme` 优先级，主题中的状态 Setter 使用 `ThemeTrigger`。属性贡献顺序（高到低）为 Animation、Local、StyleTrigger、Template、Style、ThemeTrigger、Theme、Localization（框架的本地化默认文字）、Default；Binding 走自身绑定值槽，实际来源仍由绑定契约管理。普通 Style 和本地值可以覆盖主题；撤销后原主题值复现。主题模板作为 `TemplateProperty` 的 Theme 贡献，因此普通 Style 或本地模板可覆盖它。`BasedOn` 先展开，派生主题后追加，派生同级 Setter 胜出；派生主题的模板替换基础模板。主题不允许设置 `Theme`、`ThemeVariant` 或 `Template`（模板须走专属参数），以避免自触发循环。

## 静态 XAML 工厂

构建时 `.mxaml` 使用 `urn:mxui:drawing-theme` 根：

```xml
<ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingContentControl"
              BasedOnFactory="global::App.BaseTheme.Create"
              TemplateFactory="global::App.ContentTemplate.Create">
  <Setter Property="width" Value="24" />
  <Style Selector=".compact"><Setter Property="width" Value="18" /></Style>
</ControlTheme>
```

`TargetType` 必须在 `types` 符号表中；Setter 与选择器沿用 Style XAML 的显式符号、受控 CSS 值和构建期校验。根 Setter 对目标无条件生效；`Style` 可使用现有类型、ID、Class、状态和关系选择器。`TemplateFactory` / `BasedOnFactory` 必须写完全限定的静态方法名；生成的 C# 直接调用，方法存在性、返回类型、目标类型由 C# 编译及运行时构造器校验。工厂只创建主题对象，不解析运行时 XML，也不做程序集扫描。把 `GeneratedTheme.Create()` 返回值放在资源字典的 `typeof(TargetControl)` 键下即可隐式应用。

对象树 XAML 也可通过显式 `resourceFactories` 符号与 `<FactoryResource x:Key="{x:Type TargetControl}" ... />` 安装主题。

限制：一个主题工厂没有独立的资源声明；其 Style Setter 可读取目标资源作用域。主题模板通过独立的生成模板工厂引用。`BasedOn` 引用是静态工厂而非运行时资源键；需要按变体改变整个主题时，在对应 `ThemeDictionaries` 放不同主题。构建器不推断继承层级或反射查找任意类型。

**注意：** 模板内若再次创建与宿主相同类型的控件，该子控件也会匹配相同的隐式主题。模板作者要避免这种递归嵌套。

## 默认主题

`DrawingButton`、`DrawingTextBox` 与 `DrawingContentControl` 继承 `DrawingTemplatedControl`，没有模板时不绘制。可选的 `DrawControls.Styles` 为三者提供由 XAML 生成的类型键隐式主题、Presenter 模板和 Ant Design 风格样式；输入与语义仍由宿主控件负责。内容控件的 `DrawingContentPresenter` 保留内容的逻辑归属，并按控件的 `Padding` 和边框厚度测量、排列视觉内容。模板通过 `TemplateBinding` 将宿主属性传给视觉根，默认主题与内联模板合并为控件名资源字典，文件位于 `Source/Core/DrawControls.Styles/Drawing*.mxaml`。`RenderSampleButtonTemplate.mxaml` 和 `RenderSampleTextBoxTemplate.mxaml` 演示页面自定义模板。混合 Native 页面内的 `DrawingScene` 也能通过显式登记的 `resourceFactories` 安装主题，不会把 Drawing 样式施加给 Native 控件。
