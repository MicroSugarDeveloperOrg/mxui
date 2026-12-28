# 自绘模板部件契约

有些控件的行为依赖模板中的特定部件，例如 ListBox 需要一个列表呈现器。部件契约声明这些部件的名称、类型和是否必需。自定义模板缺少必需部件或类型不符时，构建期或应用模板时会报错，而不是在使用中失灵。

不是所有 `PART_*` 名称都是功能契约。颜色、边框、指示器、装饰布局等纯主题名称不是必需的功能部件。

## 公开类型

- `DrawingTemplatePartRequirement`：Optional、Required、Conditional。
- `DrawingTemplatePartAttribute`：构建期名称、类型、需求和 `RequiredWhen` 声明。
- `DrawingTemplateContractAttribute`：声明继承边界，包括显式空契约。
- `DrawingTemplatePart.Create<T>`：运行期静态描述。类型检查直接使用 `element is T`，
  条件是显式类型化委托；接口、派生类型和第三方部件均可使用。
- `IDrawingTemplatedControl.TemplateParts`：有效契约。第三方实现需提供该属性；
  继承 DrawingTemplatedControl 的控件可重写它。
- `DrawingTemplatePartException`：包含部件名称、期望类型和条件的错误。

## 在自定义控件中声明

特性只供构建工具读取，运行期不读取它。自定义控件要同时声明特性与静态描述：

```csharp
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Action", typeof(DrawingButton), DrawingTemplatePartRequirement.Required)]
public class CustomControl : DrawingTemplatedControl
{
    private static readonly IReadOnlyList<DrawingTemplatePart> Parts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingButton>("PART_Action", DrawingTemplatePartRequirement.Required)
    });
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;
}
```

运行期不核对两处声明是否一致，自定义控件应为此编写测试。

- 派生控件有新声明时，替换基类的整组声明，不会合并。
- 没有新声明时，继承最近的契约。
- 派生控件完全改用另一种模板时，使用显式空声明并返回空的静态描述。

## 应用模板时的检查

候选树创建、NameScope 建立和静态初始化完成后，先验证，再加入视觉树，然后才撤销旧模板。以下情况会拒绝候选模板：

- 缺少必需部件；
- 部件类型错误，包括可选部件；
- 名称属于其他模板实例。

拒绝时清理候选树，保留旧模板的根、名称作用域、订阅和输入状态，不调用旧模板的撤销方法。

此时 `Template` 属性仍是调用方请求的候选，TemplateRoot 与 TemplateNameScope 表示实际仍在使用的旧实例。普通布局不会反复应用已拒绝的候选；可以显式调用 ApplyTemplate 重试，也可以赋新的 Template。

### 随模式变化的部件

Conditional 部件只在某个模式下必需。条件在应用模板时读取。已有模板时切换模式，控件通过属性的 `propertyChanging` 调用 `ValidateTemplateMode`，验证失败则不切换。还没有模板时可以先设置模式，模板出现时再验证。

ComboBox 的 IsEditable、TimePicker 的 UseSeconds 已使用这个机制。自定义控件的模式需要自己接入。

## 各控件的部件

| 控件 | 必需或条件必需 | 可选行为部件 |
| --- | --- | --- |
| ComboBox / AutoCompleteBox | IsEditable 时 PART_EditableTextBox：DrawingTextBox | PART_SelectionBox：IDrawingElement |
| ListBox | PART_ItemsPresenter：DrawingListBoxPresenter | — |
| TabControl | PART_TabStrip：DrawingTabStripPresenter | 选中内容可由模板绑定呈现，不继承 ListBox 的列表部件 |
| TreeView | PART_ItemsPresenter：DrawingListBox | — |
| TreeSelect / Cascader | — | PART_DropDownButton：DrawingButton；键盘仍可打开 |
| Menu / ContextMenu | PART_ItemsPresenter：DrawingMenuPresenter | — |
| ToolBar | PART_ItemsPresenter：DrawingToolBarPresenter | OverflowButton、OverflowPopup、OverflowPresenter；自定义主题可省略溢出外观 |
| Calendar | PART_Days：DrawingCalendarPresenter | PreviousButton、NextButton、HeaderButton |
| NumericUpDown | PART_TextBox：DrawingTextBox | IncreaseButton、DecreaseButton（允许 RepeatButton 子类） |
| PickerBase / DatePicker / TimePicker | PART_TextBox：DrawingTextBox | DropDownButton；键盘打开作为回退 |
| TimePickerPresenter | Hour、Minute：DrawingNumericUpDown；Owner.UseSeconds 时 Second | AcceptButton、Period；Enter 可提交，省略 Period 保持当前上下午 |
| SplitButton | PART_SecondaryButton：DrawingButton | PART_ContentPresenter |
| DataGrid | PART_DataGridPresenter：DrawingDataGridPresenter | HorizontalScrollBar、VerticalScrollBar |
| Pagination | PART_Pages：DrawingStack | Previous、Next、Go、Summary、PageSize、Jump |
| InspectionPanel（在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions)） | Nodes、Details：DrawingListBox | Events、Refresh、Visual、Logical、Lookup、ResourceKey、Trace |
| ContentControl / Button 及内容控件 | — | PART_ContentPresenter：DrawingContentPresenter；也可以使用显式 PresentContent 或 Button presenter 回退 |
| Expander | — | Header、ContentPresenter；模板可自行绑定标题及显隐 |
| Slider / ScrollBar | — | Track：DrawingRangePresenter；没有时使用布局尺寸和键盘回退 |
| DataGridColumnHeader | — | ResizeThumb、ContentPresenter；可禁用调整宽度 |

表中写的是常用的类型。部件的完整名单和准确类型（有些是接口）以控件上的 `DrawingTemplatePart` 声明为准。TextBox 自行绘制编辑文字；ImageView、Shape、布局面板等自带行为或布局的对象没有因为主题中的名称而增加模板依赖。ComboBox、TabControl 不使用基类 ListBox 的部件。

### 颜色编辑器

- DrawingColorPicker：可选 PART_TextBox（IDrawingTextEditorPart）与 PART_DropDownButton（DrawingButton）。
  完整的编辑界面由独立的 DrawingColorView 承载；需要把界面嵌在页面中时使用 DrawingColorView。
- DrawingColorView：可选 PART_Spectrum（DrawingColorSpectrum）、PART_Red / Green / Blue（DrawingNumericUpDown）、
  PART_Hue / Saturation / Value / Alpha（DrawingSlider）、PART_TextBox（IDrawingTextEditorPart）、PART_Palette（DrawingListBox）。
- DrawingColorSpectrum：可选 PART_Spectrum（DrawingColorSpectrumPresenter）。
- DrawingColorSlider：继承 DrawingSlider 的轨道契约；DrawingColorPreviewer 无必需部件。

以上控件都可以替换整个 ControlTheme / Template，不要求保留默认视觉树。需要对应的默认交互时接入可选部件；使用不同结构时，通过公开属性和选色 API 接入行为。部件订阅随模板移除，卸下的旧编辑器不能再向控件提交颜色。

## 构建期检查

构建工具用 Roslyn 从源码和引用程序集读取声明与完整的基类、接口信息，不执行控件初始化器。

- XAML 模板检查实际登记到当前模板作用域的名称、缺少的必需部件和类型是否兼容。资源中的私有名称不能冒充当前部件。
- Conditional 条件未知时延迟到运行期检查，已知模式可以提前检查。ControlTheme 中同组的常量 Boolean Setter 会传给检查器；直接调用编译 API 时可以提供 knownModes。
- 代码模板在应用时验证。
- 缺少继承元数据的手写符号表不判断类型兼容性，由运行期检查。

构建期检查不能保证自定义行为正确。

## 校验错误的归属

- Grid 行列定义借用 Grid 的 DataContext 和资源，校验错误写在 RowDefinition / ColumnDefinition 上，不写在 Grid 上。
- 非视觉的 InputBinding 借用控件的上下文，命令属性的校验错误写在声明对象上。
