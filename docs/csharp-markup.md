# C# Markup

C# Markup 是可选的 `Mxui.CSharpMarkup` 包。静态工厂直接返回现有 Drawing 控件；属性、布局、主题、绑定、模板与生命周期沿用框架机制。普通页面不需要编写 `new`，也不需要初始化、批次或释放代码。MXAML、MXCSS 和 C# 页面可以在同一个应用组合。

## 工厂与布局

```csharp
using MicroSugar.Mxui.CSharpMarkup;
using static MicroSugar.Mxui.CSharpMarkup.UI;

var page = VStack(
    Text("用户设置").FontSize(20),
    Input().Width(240),
    HStack(Button("保存"), Button("取消")).Spacing(8)
).Spacing(12);
```

`VStack`／`HStack` 是 `DrawingStack`；`Text` 是 `DrawingTextBlock`；`Input` 是 `DrawingTextBox`。其余公开、非泛型、非抽象且具有公开无参构造函数的内建 Drawing 类型由编译器生成去除 `Drawing` 前缀的工厂。布局助手包括 `Grid(children).Rows(...).Columns(...)`、`Cell(row,column,rowSpan,columnSpan)`、`Border(child)`、`Scroll(content)` 和 `Children(IEnumerable<IDrawingElement>)`。使用普通 C# 条件、循环、局部函数即可组合界面。每次模板执行都应返回新的未挂载子树；已有父级、重复节点及环形引用不能重复加入。

Fluent 方法直接赋值公开 CLR 属性。DrawingElement 基础属性保留派生类型；专有属性返回其声明控件类型。需要在任意继承链上保持自己的具体类型时，使用 `Configure(static control => ...)` 或强类型 `Set(property,value)`。不包装视觉对象，也不在运行时扫描属性。

## MVVM 与主题

```csharp
Input().Bind(DrawingTextBox.TextProperty,
    TypedBinding.Create(vm, static x => x.Name, nameof(vm.Name),
        static (x, value) => x.Name = value));
Button("保存").Command(vm.SaveCommand).Classes("primary");
Text().DynamicResource(DrawingElement.FontSizeProperty, "heading.size");
```

绑定读取和写回由编译器检查，复用 `TypedBinding` 的通知、校验和生命周期；命令使用现有 `ICommand/CanExecute`。已有数据上下文、ElementName、RelativeSource、MultiBinding 等 `BindingBase` 可经 `Bind(property,binding)` 接入。不要在运行期编译表达式或反射业务模型。

`Classes`、生成的 `Theme/Template` Setter、`Resource`、`DynamicResource` 和 `Configure` 可使用任何第三方资源／样式。`Template<TItem>(item => ...)` 创建强类型数据模板；`ControlTemplate(owner => ...)` 创建普通控件模板。资源绑定语义与 MXAML 一致：一次本地赋值不会解除绑定，替换绑定时显式 `ClearBinding`。静态资源可在声明作用域就绪后调用现有 `SetStaticResource`。

## 第三方控件

包内含 Roslyn 4.8 兼容的编译期生成器，不在应用中分发 Roslyn 运行库。控件库声明：

```csharp
[assembly: GenerateMarkup(typeof(MyProgress),
    Namespace = "MyLibrary.Markup", ClassName = "MyUI")]
// 使用：using static MyLibrary.Markup.MyUI;
// MyProgress().Value(0.5).Width(240)
```

默认生成类为 `CustomUI`，避免遮蔽框架 `UI`。可以指定 `FactoryName`。生成器默认同时生成该第三方控件的继承 Setter；`IncludeInherited=false` 可只生成声明属性。`GenerateMarkupAssembly(typeof(Anchor))` 可对一个程序集中的 Drawing 类型批量生成。静态、只读、索引、init-only、过时或无法公开访问的属性不生成；其声明仍由普通 C# 使用。无公开无参构造函数的类型不生成无参工厂，可通过普通静态业务工厂及 `Configure/Bind` 使用。无效名称／目标与工厂重名产生 `MXUIM001` 编译诊断。

源码引用时给控件库显式添加生成器 `ProjectReference`，设置 `OutputItemType="Analyzer" ReferenceOutputAssembly="false"`；NuGet 引用会自动加载包内 analyzer。生成代码为直接 `new ConcreteControl` 和 `control.Property=value`，不依赖 `Activator`、反射扫描、动态 IL 或渲染后端。

## 模板与热更新

```sh
dotnet new mxui.single -n MyApp --markup csharp
dotnet new mxui.app -n MyApp --platform winforms --markup csharp
```

两种项目形式保留既有平台／后端选择；仅布局作者语言改变。Debug 下使用 `HotReloadView` 替换页面，并恢复 ViewModel、焦点、选区和滚动位置；也可以直接使用 `HotReloadView.Create(application.GetHotReload(), BuildPage)`。C# 方法体更新由 IDE／dotnet watch 的 CLR Hot Reload 提交，MXAML/MXCSS 由 Mxui 的热更新工具处理，见 [热更新](hot-reload.md)。CLR 不支持的结构编辑要按 IDE 提示重新启动。Release 和 AOT 不引入 HotReload 服务。

## 平台

C# Markup 只依赖 netstandard2.0 的 DrawControls，适用于 WinForms、WinUI、GTK3、GTK4、Android、macOS、iOS 和 Wasm；软件／Native GPU／Skia／DOM 的选择仍由平台入口完成。它不增加平台映射或全局注册，因而不需要专门的 `Use` 注册。

[mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库的扩展示例中，“C# 布局”是用 C# Markup 编写的完整自绘 MVVM 页面。

修改 C# Markup 后，运行 `dotnet test Source/Tests/CSharpMarkup.Tests/CSharpMarkup.Tests.csproj`。它检查双向绑定、第三方控件的继承属性、资源更新、布局、无效子树和工厂分配。
