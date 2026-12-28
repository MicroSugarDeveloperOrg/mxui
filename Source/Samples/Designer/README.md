# Theme / Template Designer

- `DesignerSample.WinForms`：自绘设计界面，打开现有主题／配对模板／CSS，选择节点与布局属性，编辑状态颜色，撤销／重做，保存源文件。Application 中 `UseAntDesignDesigner()` 注册默认外观。
- `DesignerThemeSample.WinForms`：普通应用，没有设计器依赖，直接使用 MXAML／MXCSS 构建期生成的工厂。

## 使用

1. 将 `DesignerSample.WinForms` 设为启动项目，选择 Software、Native GPU、Skia software 或 Skia GPU。默认路径在仓库中指向消费示例的 `DesignerThemeSampleCore/Themes`；部署到仓库外时使用复制到输出目录的 Themes。
2. 点击“打开主题”，选择 `DrawingBorder #chrome`，将 Padding 从模板绑定改为 `36,14`，点击应用。也可以选 CornerRadius、BorderThickness、Width 等属性编辑。保留绑定时可输入 `{TemplateBinding Padding}`。
3. 选择 hover／pressed 等状态，编辑 background／button-foreground／border-brush 等颜色后应用。颜色支持命名色、#RRGGBB 和 #AARRGGBB。撤销／重做同时覆盖布局与 CSS。
4. 保存后，重新编译并启动 `DesignerThemeSample.WinForms`。它在构建期编译修改后的文件，不在运行时依赖设计器解析 XML，也不运行用户任意 C# 工厂。

布局示例选择器为 `DrawingButton.layout-designed`，基础示例为 `DrawingButton.designed`，两者独立加载。主题、模板与 CSS 路径可自行输入；内联模板将配对模板路径留空。还可以填写目标 CSS 选择器及资源字典中的主题键。会话 API 接受第三方 `ThemeDesignCatalog`。默认示例面向 DrawingButton.designed 配套主题；不声称能够完整可视化编辑所有复杂主题。

## 扩展和边界

控件 `Session`、选中节点、布局草稿、状态和颜色均为可绑定属性；编辑、撤销和重做通过 ICommand。可替换 `PART_Designer` Presenter 自定义整个外观。第三方通过显式 `ThemeDesignElementDescriptor`／`ThemeDesignTarget`／`ThemeDesignProperty` 添加静态类型、属性编解码及预览，不扫描程序集。

未知声明保留；预览不支持时给出错误并保留上次成功画面。模板布局不会被强制转换为 Canvas 坐标。保存前检测外部修改，失败不清除未保存状态。注册节点已支持工具箱和跨容器移动；当前没有任意工厂反编译和 IDE 设计视图。

本轮仅编译、模型／生命周期与导出消费定向测试，不做性能优化、实机和完整 AOT 验收。

## 导出消费定向检查

在仓库根目录依次执行（普通 Debug／JIT，不是 AOT）：

```powershell
dotnet test Source/Tests/Designer.Tests/Designer.Tests.csproj
dotnet test Source/Tests/Designer.Tests -c Release --filter FullyQualifiedName~ExportRoundTripTests
```

导出探针通过真实编辑会话修改布局、状态颜色和透明度；消费探针将保存结果交给真实编译器，再检查模板绑定、属性优先级及四种状态颜色。消费工程只引用 DrawControls；其 Fixtures 是已保存的源码，干净检出也可以正常编译，无需预先存在 Binary 产物。

## 拖动布局与 Grid 行列

1. 点击“打开布局示例”，或打开自己的受支持主题／模板，选择结构树中的节点；也可以在中央设计表面直接点击节点。
2. 拖动 Grid 子元素可看到目标单元格虚影；释放后写入 Row／Column，原跨度保留。Stack 子元素显示插入位置并调整顺序；装饰容器子元素拖动修改 Margin。选择框右下角手柄调整 Width／Height。
3. 右侧“Grid 行列编辑”选择 Rows／Columns 和轨道索引（从 0 开始），编辑 Auto、*、2*、120 等尺寸及 Min／Max（Max 为 0 表示不限制），或向前／向后插入、删除。单元格输入可修改行、列、行跨度与列跨度。
4. 每次拖动释放和每次行列操作只产生一个撤销记录；Esc、焦点离开取消虚影。节点重排后仍保持同一选中对象。绑定值受到保护，错误显示在状态区。
5. 保存后重编译普通消费示例；其中的 Grid 按钮与编辑器使用同一份 LayoutTheme／LayoutTemplate／LayoutStyles。无需在业务应用引用设计器。

第三方布局描述通过静态 `ThemeDesignLayoutAdapter` 接入。设计表面 `SelectedNodeId`、`GesturePreviewBounds`、`IsPointerDragging`、`LastError` 可绑定，选择刷可从主题替换。`SetPreview` 接收新建预览的所有权，替换或销毁时释放旧预览。

定向检查同时覆盖真实场景指针捕获、取消、尺寸拖动、Grid 增删与跨度维护、RTL 轨道几何、稳定 ID、第三方 Grid 委托，以及保存后的真实编译消费；未执行性能优化、实机或完整 AOT 验收。
## 绑定与资源

1. 打开“绑定／资源示例”，选择 `DrawingTextBlock #title`，将布局属性选为 `Text`。绑定区域显示 `Binding`、`ThemePreviewData`、`Title`；可选择模式再应用，也可清除属性，撤销恢复。
2. 选择 `DrawingBorder #card` 的 `Background`，切换 StaticResource／DynamicResource，在候选中选择 `CardBrush` 或主题级 `Accent`。前者为模板局部资源，后者在 `@theme`。源代码保存保留这种作用域差异。
3. 在资源列表选择条目，修改颜色或类型值并点击“新增／更新资源”。要增加局部覆盖，选择新的作用域，填写同名键和类型值后应用。未知／复杂资源只读，已引用资源不能直接删除。状态颜色引用按钮只接受主题、字典或已注册应用资源。
4. 保存后重编译普通消费示例；其中绑定按钮使用实际 `ThemePreviewData`，不依赖设计器或运行时源码解释。软件／GPU 启动方式保持原样。

第三方静态数据源注册示意（放在创建设计会话的应用代码中）：

```csharp
catalog.Register(new ThemeDesignDataSource(
    XName.Get("EditorModel", "using:MyApp"), () => new EditorModel(),
    new ThemeDesignBindingPath("Title", typeof(string),
        new DrawingBindingPathSegment(typeof(EditorModel),
            value => ((EditorModel)value).Title, "Title",
            (value, text) => ((EditorModel)value).Title = (string)text!))));
```

模型需提供正常属性通知；嵌套路径按顺序注册全部段。构建期编译器从应用中的实际类型生成读取／回写代码，设计目录只提供独立预览数据。`ThemeDesignResourceCodec` 可扩展纯托管值，`RegisterExternalResource` 可提供明确的设计期应用资源；二者不改变全局应用资源。注册类型键、合并／主题字典已在后续阶段接入；仍未适配的绑定／自定义 markup 保留并报告，不会静默改写。
本轮验证：58 项定向测试通过；导出后真实编译和普通应用消费探针通过，包含 TwoWay 回写、Static／DynamicResource 语义与 ARGB。两个 WinForms 示例编译零警告、零错误；实机、性能及完整 AOT 验收继续暂缓。

## 部件与状态契约

右侧“模板部件与状态契约”显示目标控件有效的必需／可选／条件部件、类型、条件和诊断。选择一条部件可定位节点；选中兼容的模板节点后，点击“将所选节点指定为此部件”写入 x:Name，可撤销／重做和保存。旧名已有本源文件组引用时拒绝直接改名。缺失部件没有节点，需先选择一个类型兼容的已有节点；本轮不自动生成业务 Presenter。

“检查全部条件分支”仅扩展静态诊断，不改变文档或预览模式。动态条件、未注册静态类型及复杂选择器会给出边界提示；真实预览继续校验完整模板。状态列表由 ThemeDesignTarget.States 提供，第三方可明确注册。布局、资源、部件命名共用原有历史与源码保存；普通消费应用无需引用设计器。

最新定向验证为 72 项全部通过；真实编译消费包含部件命名、模板绑定、资源和状态样式。两个 WinForms 示例编译零警告、零错误，实机、性能与完整 AOT 验收仍暂缓。

## ElementName／RelativeSource

1. 打开“绑定／资源示例”，选择 `DrawingTextBlock #named` 的 Text，检查器显示 Binding → ElementName → title。可改名称、路径及模式，再应用、撤销、重做并保存。
2. `#self` 的 FontSize 来自自身 MinHeight；`#owner` 的 Foreground 来自 TemplatedParent；`#ancestor` 的 FontSize 来自 Visual 树的 DrawingStack。Ancestor 可选类型、层级与树，保存使用明确 Tree 的标准嵌套 RelativeSource。
3. 名称候选只覆盖当前模板命名域。缺名、重名、类型不符、只读回写及可解析的直接属性循环会阻止新编辑；祖先可能来自模板外部，因此未找到仅提示挂载后解析。诊断可在“模板部件与状态契约”中定位。
4. 第三方的直接属性通过原静态元素／目标描述注册；嵌套路径额外使用 `RegisterSourcePath` 注册强类型段和可选 setter，不使用反射。普通消费应用仍只编译 MXAML／MXCSS，软件与 GPU 启动配置保持原样。

本阶段最新验证：99 项定向测试通过，导出后真实编译及普通消费探针通过；两个 WinForms 示例编译零警告、零错误。实机、性能及完整 AOT 验收继续暂缓。

## 转换器、回退值与空值替代

1. 打开“绑定／资源示例”，选择 `DrawingTextBlock #converted` 的 Text。检查器显示 `ThemeConverters.Upper`、FallbackValue“数据未连接”和 TargetNullValue“尚无内容”。可更换注册转换器、分别启用／清除选项，应用后撤销／重做和保存。
2. 选择 `#resourceConverted`，转换器来自 `{StaticResource LabelConverter}`，ConverterParameter 是字面前缀“资源转换器：”。下拉框列出当前作用域可用转换器；第三方需显式注册方法描述或 IValueConverter 资源的类型契约。
3. 选项可选择 Literal、Null、StaticResource、DynamicResource。未启用、空字符串和显式 Null 不同；Literal 填原始文字，由保存器负责引用与转义。类型不符、未知静态资源或不能回写的转换器阻止提交，并保留原源码和历史。
4. TemplateBinding 只支持转换器／参数；需要 FallbackValue／TargetNullValue 时选择 Binding → TemplatedParent。不会隐式改写现有绑定。
5. 保存后重编译普通消费示例。点击“切换绑定空值 / 文本”验证 null 替代及大写转换；资源转换器的显示随 Title 更新。消费应用没有设计器依赖，软件与 GPU 启动方式保留。

转换器预览使用静态工厂；实际消费使用源码中的 public Type.Method 或已配置编译器符号，反向方法按现有 MethodBack 约定。资源转换器字面参数是 string，其他类型参数使用资源。FallbackValue 只处理来源不可解析，TargetNullValue 处理转换后 null；任意业务异常不会被回退值吞掉。详见仓库设计文档中的静态契约与边界说明。

最新验证：124 项定向测试通过，保存→真实编译→普通消费检查通过；两个 WinForms 示例编译零警告、零错误。离屏检查保持 1320×900 正常尺寸；性能、实机及完整 AOT 验收继续暂缓。下一项建议为 StringFormat 可视化编辑与格式校验。

## StringFormat

1. 打开“绑定／资源示例”，选择 `DrawingTextBlock #formatted` 的 Text。StringFormat 已启用，输入框为 `金额：{0:N2}`；可改为 `金额：{0:F1}`、应用、撤销／重做并保存。
2. 直接填写单参数复合格式；文字花括号用 `{{`／`}}`。输入框无需额外引号或 `{}` 前缀。启用后留空表示空格式；取消启用表示不格式化。
3. 只允许 String／Object 目标及 OneWay／OneTime。索引 `{1}`、不完整括号、重复选项、不兼容数值格式和源回写模式会阻止提交，原源码与历史保留。TemplateBinding 使用格式时请显式选择 Binding → TemplatedParent。
4. 保存后重编译普通消费示例，点击“金额 + 0.25 / 验证格式通知”，确认格式随数值通知更新。预览与消费均使用原绑定引擎和 InvariantCulture；转换、回退及空值替代在最终格式化前执行，第三方主题及软件／GPU 模式不变。

最新验证：145 项设计器定向测试通过，真实保存／编译／消费检查通过，两个 WinForms 示例编译零警告、零错误。补充的 Core.ContractTests 套件因本机 SDK／MSBuild 引用兼容问题未完成编译，未计为通过；性能、实机与完整 AOT 验收继续暂缓。下一项建议为资源重命名与已知引用同步更新。

## 字典／结构示例

1. 点击顶部“字典／结构示例”。主题为内联模板，TemplatePath 留空；普通消费示例使用同一 DictionaryTheme 和 DictionaryPalette。
2. 左侧选择 layout 或 extra，在工具箱选 DrawingTextBlock，点击“作为子节点新增”，再编辑 Text。可以复制、删除，或选目标容器和插入索引后移动；-1 追加。拖到其他可接收容器也有目标虚影，释放提交，Esc 取消。
3. 右侧资源列表包含全部分支／已加载文件。选择 Caption，填写新键 Heading，再点击重命名。遇到共享主题键时保留“同步重命名主题分支”选项；局部同名遮蔽不随外层重命名。所有操作可撤销／重做。
4. 作用域下拉框可选主题、节点、合并／明暗分支和文件；新增合并字典或填写 dark 等名称新增分支。预览资源分支下拉框独立检查 light／dark。合并项索引从 0 开始，后合并的字典覆盖前者；取消合并保留文件。
5. 填写相对路径导入已有 MXAML，或先新建字典文件；再合并到所选作用域。移动资源前确保目标已加载并能维持原引用。含循环、重名捕获、类型不符或外部引用丢失的编辑会报错，不产生部分修改。
6. 选 DictionaryPalette 中的类型键渐变，点击“读取所选对象源码”，编辑 GradientStop／几何后应用。新增类型键使用 `{x:Type DrawingBorder}` 或已声明前缀；第三方类型需静态注册，复杂对象需源码 codec。未知源码不会被近似解释。
7. 点击“保存源文件”，会同时保存已修改的主题、模板、CSS 和字典，外部修改产生冲突时保留脏状态。重新编译普通消费示例，切换明暗验证运行时资源分支。普通应用不引用设计器，全部示例内容使用自绘控件。

最新验证：168 项设计器定向测试通过，覆盖正常 1320×900 自绘布局、结构拖动及历史；保存后真实编译与独立消费检查通过。性能优化、实机及完整 AOT 验收继续暂缓。第三方元素／资源使用显式描述与 codec，未知源码保留，不通过运行时反射猜测；软件与 GPU 启动方式不变。下一项建议为完整状态 Setter 与复杂选择器编辑。

DesignerSample.WinForms、DesignerThemeSample.WinForms 构建均为零警告、零错误；本轮未启动窗口进行实机验收。

## 状态／Canvas 与 IDE 设计器

点击“状态／Canvas 示例”打开 AdvancedTheme／AdvancedStyles：TextBox 模板中使用显式 Child／Children、嵌套 focused 规则和命名模板部件；CSS 使用多行选择器列表覆盖 Canvas 内的 Button／ToggleButton。

- 规则面板可新增／修改／删除主题或 CSS 规则，编辑通用 Setter、绑定及已注册对象源码。关系构建器支持后代、子代、模板、复合条件和选择器列表；也可直接编辑选择器文本。类型和来源不符的值显示错误且不产生部分历史。
- Canvas 上按 Ctrl／Cmd 多选同级元素，拖动整体移动；方向键微调，Shift 为 10 DIP。可设置吸附步长、Alt 临时取消吸附，或使用对齐／分布／等尺寸命令。位置对齐限 Canvas，不覆盖绑定或对立锚点。缩放只改变设计预览，不缩小 DrawingContentView。
- 状态、布局、结构与资源编辑共用撤销／重做和保存。保存后重编译 DesignerThemeSample.WinForms，普通消费应用使用原编译器和软件／GPU 配置，不引用设计器。
- 在 VS 中打开主题／模板／CSS，点击 **Open Theme Designer**；VS Code 使用 **Mxui: Open Visual Theme Designer**。本目录 `.mxui-language.json` 已配对五组示例。保存所有相关编辑缓冲区后打开；设计器在独立的全自绘窗口运行，原 IDE PNG 预览和 Hot Reload 保留。

默认目录支持 Button、ToggleButton、CheckBox、RadioButton、TextBox、Slider、ProgressBar、ContentControl 等目标。未知第三方控件／资源需显式静态适配；Template 本体使用结构编辑器，动画时间轴不在本轮范围。IDE 默认工具是 Windows 承载，其他平台可配置自己的静态目录宿主。

本轮最新定向结果：183 项设计器测试和 16 项相关 IDE 检查通过，保存后真实编译／独立消费通过；两个完整 WinForms 示例编译零警告、零错误，未启动实机验收。

## 动画／过渡时间轴

1. 点击顶部“动画／过渡时间轴”。选择中心轨道列表中的 Opacity、Background 或 CSS 文字透明度轨道；MXAML 状态规则仍使用右侧的规则编辑器。
2. 点击时间尺定位，拖动内部关键帧标记后释放提交，Esc 取消；右侧可编辑帧位置、值及段末缓动。新增关键帧先填写空位置和帧值，再点新增。端点必须保持 0／1，重复位置会报错且不改变源文件。
3. 编辑秒数时长／延迟、重复次数（0 为无限）、往返、方向／计次和填充，再应用时序。CSS 内联格式只支持原有 repeat／reverse／全局缓动；需要高级时序时使用 MXAML，不静默删减选项。
4. 播放／暂停／停止只控制设计预览；停止恢复基值，随后可重新播放。无限轨道预览一个周期。选中状态后，只预览该状态实际匹配的控件／模板部件；本地值或绑定受到保护。
5. 选择对应 MXAML 规则，编辑过渡列表与属性／时长／延迟／缓动。From／To 用于新动画端点或“预览 From → To”，不写入过渡定义；新建动画需选择已有 Style，ControlTheme 根本身只承载 Setter。共享 Transitions 资源通过资源对象编辑器修改，避免自动解除引用。
6. 所有源编辑可撤销／重做并保存。重编译普通消费示例，验证相同动画由现有场景时钟执行；业务应用不依赖设计器，软件／GPU 配置保留。IDE 已配对 MotionTheme 和 MotionStyles，安装新包后可直接打开。

命名 @keyframes／shorthand、自定义动画工厂及运动路径不在当前时间轴适配范围。第三方主题可替换 Presenter、时间尺画刷并静态注册属性／插值适配；完整源码与所有权规则见设计文档。实机、性能与完整 AOT 验收仍暂缓。

本阶段定向结果：197 项设计器测试、16 项 IDE 检查、导出后真实编译及普通消费检查通过。两个完整 WinForms 示例编译零警告、零错误；更新包为 VS 0.1.19、VS Code 0.1.5，完整设计器依赖检查通过，未执行安装或实机验收。

本轮动画扩展：打开“动画／过渡时间轴”示例，MXCSS 中的 `travel`／`breathe` 是可复用预设；traveller 部件同时播放路径与透明度。设计器提供同步轨道、资源重命名、关键帧多选与复制粘贴、Bezier 曲线控制柄、路径预览及状态进入／退出编辑。命名资源的关键帧修改影响所有引用，时序只作用于所选引用；删除命名轨道会删除对应引用组。主尺支持 Ctrl/Cmd 多选、Shift 框选、吸附、Alt 暂停吸附与 Esc 取消。

本轮验证：217 项设计器测试、16 项 IDE 联动检查，以及导出→编译→普通消费探针通过；两个完整 WinForms 示例编译零警告、零错误。下一项是 VS 0.1.20 插件实际安装和人工设计体验，尚未以打包代替安装验收。
