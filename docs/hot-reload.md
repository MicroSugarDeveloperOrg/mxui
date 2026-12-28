# Mxui 热更新

`Mxui.HotReload` 是可选的开发扩展。调试时修改 C#、`.mxaml` 或 `.mxcss`，应用不重启就换上新的界面，并尽量保留焦点、选区、滚动位置和 ViewModel。

它只用于 Debug。Release、NativeAOT 和 Wasm AOT 的构建不引用这个包，也不生成热更新代码。

## 能更新什么

| 内容 | 更新方式 |
| --- | --- |
| C# 方法、已注册的页面 | 调试器应用代码补丁，再由 UI 线程调用注册的工厂 |
| `.mxaml` 中的对象、模板、资源和样式 | 构建工具编译成普通 C#，再走同一条路径 |
| `.mxcss` 和 `PageCss` | 生成新的 `DrawingStyleSheet`，替换注册的位置 |
| 原生 WinUI 的 `App.xaml`、HTML 使用的浏览器 CSS | 由它们自己的工具链处理，不属于本扩展 |
| .NET 不支持在运行中修改的类型、闭包和结构 | 调试工具会提示或要求重启，本扩展不能绕过 |

没有注册的页面、原生 UI 和静态缓存不会自动重建。原生页面可以用 `RegisterUpdate` 自己实现替换和状态处理。

`.mxaml` 和 `.mxcss` 是 Mxui 自己的语法，不保证接受任意 WPF／Avalonia XAML 或浏览器 CSS。

扩展使用 .NET 的 `MetadataUpdateHandler` 回调。它不扫描程序集，不通过反射创建控件，也不在应用中解释标记。它与绘制方式无关：只在 UI 线程更换控件树、更新样式并触发布局和绘制，不创建或更换 GPU 设备，也不释放正在使用的绘制资源。

## 接入

`mxui.single` 和 `mxui.multi` 模板已经接好热更新，可以跳过这一节。

### 添加引用

使用 NuGet 时，在应用工程中按条件引用。包会自动导入所需的 targets：

```xml
<PackageReference Include="Mxui.HotReload" Version="..." PrivateAssets="all"
  Condition="'$(Configuration)' == 'Debug' and '$(PublishAot)' != 'true' and '$(RunAOTCompilation)' != 'true'" />
```

直接引用源码工程时，还要显式导入 targets：

```xml
<ProjectReference Include="path/to/Mxui.HotReload.csproj"
  Condition="'$(Configuration)' == 'Debug' and '$(PublishAot)' != 'true' and '$(RunAOTCompilation)' != 'true'" />
<Import Project="path/to/Build/Mxui.HotReload.targets" />
```

targets 在 Debug 且非 AOT 时把 `MxuiEnableHotReload` 设为 `true`，定义 `MXUI_HOT_RELOAD`，并生成程序集级的更新处理器。Release 和 AOT 构建始终关闭，即使手动设为 `true`。

**引用上的条件必须保留。** 只关闭开关不能把无条件引用的包从发布结果中去掉。

### 启用服务

```csharp
#if MXUI_HOT_RELOAD
builder.UseHotReload();
#endif
```

`UseHotReload` 可以传入 `HotReloadOptions`：

| 选项 | 默认值 | 作用 |
| --- | --- | --- |
| `Debounce` | 100 毫秒 | 合并连续的更新通知，最长 5 秒 |
| `MaximumTreeElements` | 20000 | 一次最多遍历的节点数 |
| `MaximumPreservedTextLength` | 65536 | 超过这个字符数的文本不保留编辑内容和选区 |

启动后用 `application.GetHotReload()` 取得服务；没有启用时它会抛出异常。`TryGetHotReload()` 在没有启用时返回 `null`。

### 用 HotReloadView 承载页面

这是最简单的方式。`HotReloadView` 接收一个页面工厂，自己完成登记和清理：

```csharp
#if MXUI_HOT_RELOAD
scene.Content = new HotReloadView(application.GetHotReload(), () => new MainView());
#else
scene.Content = new MainView();
#endif
```

- 场景已挂载并且有窗口时，它登记页面工厂和场景状态。卸载、移出或关闭窗口时自动注销，重新挂载后再登记。
- 工厂必须每次返回全新的、未挂载的页面树。工厂可以捕获已有的 ViewModel，也可以做自定义初始化。
- 宿主拥有这棵树：替换后释放旧树，宿主销毁时释放当前树。暂时卸载不会销毁当前内容。
- 工厂失败时保留原来的内容。
- 多个宿主可以共用一个场景，移除一个不会撤销其他登记。`TrackScene` 只能在场景还没有登记时调用，已经登记时抛出异常；需要自己调用时，在加入第一个 `HotReloadView` 之前调用。

### 自己注册

需要更细的控制时，在窗口创建后的 UI 线程中注册，并在窗口关闭时释放返回的租约：

```csharp
#if MXUI_HOT_RELOAD
var reload = application.GetHotReload();
// 有静态工厂缓存时，先注册其显式失效回调，再注册使用缓存的工厂。
// reload.RegisterUpdate("factory-cache", MyFactories.Clear);
var styles = reload.RegisterStyles("page-styles", application.Styles, PageStyles.Create);
var resources = reload.RegisterResources("page-resources", application.Resources, PageResources.Create);
var view = EditorPage.RegisterHotReload(reload, stableDecorator, viewModel, InitializeEditor);
var sceneLease = reload.TrackScene(scene);
#endif
```

**`RegisterStyles` 和 `RegisterResources`** 在注册时添加一个自己的位置，以后只替换这个位置，不清空应用资源，也不覆盖本地属性值。应用删掉这个位置后，更新不会把它加回来。工厂必须返回新对象，不要返回静态缓存的同一个实例。扩展不会释放资源中共享的图片、画笔或字体；工厂另外取得的资源由应用释放。

**`RegisterView`** 在宿主为空时创建初始内容，以后替换宿主的 `Child`。默认情况下，旧内容的整棵树都归注册方所有，替换后逐个释放。其中有借用的节点时，必须传入自定义的 `dispose` 来归还它们。不要把当前树或仍挂在别处的节点作为工厂结果返回。释放租约只停止更新，不删除正在显示的内容；最后一棵树由窗口释放。

**`TrackScene`** 负责更新前后的状态保存和恢复。

### 生成的页面注册方法

普通自绘 `.mxaml` 页面会生成 `RegisterHotReload`，不需要手写页面工厂：

```csharp
#if MXUI_HOT_RELOAD
var pageLease = EditorPage.RegisterHotReload(reload, host, model, InitializeEditor);
#else
host.Child = EditorPage.CreateWithContext(model, InitializeEditor);
#endif

static void InitializeEditor(DrawingScrollViewer page, EditorViewModel model)
{
    var button = DrawingTree.GetNameScope(page)!.Find<DrawingButton>("counter");
    // 在这里挂接业务事件或设置自定义模板；每次重建都会执行。
}
```

- `CreateWithContext<TViewModel>` 先设置 `DataContext`，再运行初始化回调，成功后返回新页面。初始创建和每次重建顺序相同，并使用同一个 ViewModel。
- 没有 ViewModel 时用 `CreateInitialized(Action<Root>)` 创建，注册时使用参数 `initialize:`。无参的 `Create()` 仍然可用。
- 初始化失败时，已创建的节点会被释放，界面保留上一个有效页面。初始化回调自己取得的资源由调用方清理。
- 默认的注册名是生成类型的完整名称。同一页面注册多次时用 `key:` 区分。
- 带 `x:Class` 的 `DrawingUserControl` 页面生成 `EditorPage.RegisterHotReload(reload, host, () => new EditorPage(model))`。每次重建都会执行构造函数和 `InitializeModule`，不要求无参构造函数。
- 带 `BorrowedObject` 参数的对象工厂需要显式创建，不会推断借用对象的生命周期。模板、资源字典和样式不生成页面注册方法。

`RegisterHotReload` 只在定义了 `MXUI_HOT_RELOAD` 时存在。普通创建方法不依赖热更新。

### 共享类库

`UseHotReload` 和更新处理器只放在应用入口工程中。

- 只导出页面和样式工厂的类库不需要引用 `Mxui.HotReload`，只需要标记编译的 targets，`netstandard` 类库也可以。由入口注册类库中生成的工厂，例如 `RegisterView("shared-page", host, () => SharedPageFactory.Create(model))` 和 `RegisterStyles("shared-styles", application.Styles, SharedStyles.Create)`。
- 类库自己调用 `RegisterHotReload` 等方法时，需要同样的 Debug 条件引用和 targets，并设置 `<MxuiGenerateHotReloadHandler>false</MxuiGenerateHotReloadHandler>`，避免重复生成更新处理器。
- 类库设置 `MxuiEnableHotReload=false` 时，不参与自动生成。

`Source/Samples/HotReload` 是完整示例：`HotReloadSample.Shared` 包含 App、窗口、页面和样式，`HotReloadSample.WinForms` 只负责平台入口。

## 开发时使用

C# 的修改由 IDE 或 `dotnet watch` 直接处理。标记文件要先生成 C#，所以多一个监听工具。**单独使用普通的 `dotnet watch` 不保证在标记文件变化后重新生成代码。**

Visual Studio 和 VS Code 的扩展在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库。扩展自带编译器，请让它与框架保持同步：旧扩展的编译器可能不认识新语法，也会用旧格式覆盖生成的文件。

### Visual Studio

1. 安装 Mxui 扩展并重新打开解决方案。
2. 共享 UI 工程要加载在解决方案中，并处于 Debug 配置。
3. 选择应用入口为启动项目，按 F5。
4. 保存 `.mxaml` 或 `.mxcss`。扩展生成 C#，再请求 VS 的“应用代码更改”。

不需要先打开标记文件，也不需要另外运行脚本。状态显示在“输出 → Mxui Hot Reload”。

扩展从启动项目出发，监听它直接或间接引用的、包含标记的工程。解决方案中的无关工程、普通 DLL 和 NuGet 引用不参与。启动工程要满足：Debug、`MxuiEnableHotReload=true`、已选定具体的目标框架、没有启用 AOT。

以下情况不会自动应用：

- 附加到进程的调试、没有加载的引用工程、没有选定目标框架的多目标工程。请手动应用。
- 断点暂停期间保存的修改。继续运行后手动应用。
- 生成的 C# 在编辑器中有未保存的修改。

扩展不保存你的文档，不重启应用，也不继续断点。停止调试或关闭解决方案后，监听随之结束。同一项目只保持一个活动的调试会话。改变引用关系、配置或目标框架后，重新按 F5。

### VS Code

安装 Mxui 扩展以及 Microsoft 的 C# 和 C# Dev Kit，然后用原有的 C# 启动配置按 F5。保存启动项目引用范围内的 `.mxaml` 或 `.mxcss` 后，扩展会生成 C# 并请求 C# Dev Kit 热更新。

### 命令行

监听工具 `Source/Tools/Mxui.HotReload.Watch` 在应用之外运行。它重新生成 C#，并用 `dotnet watch` 启动应用。第一个参数是标记所在的工程，`--run-project` 是要运行的应用：

```powershell
dotnet build Source/Tools/Mxui.HotReload.Watch/Mxui.HotReload.Watch.csproj -c Debug
dotnet Binary/ide/Mxui.HotReload.Watch/Debug/net10.0/mxui-hotreload.dll Source/Samples/HotReload/HotReloadSample.Shared/HotReloadSample.Shared.csproj --run-project Source/Samples/HotReload/HotReloadSample.WinForms/HotReloadSample.WinForms.csproj
# GPU 模式仍显式选择；工具不会切换绘图模式：
dotnet Binary/ide/Mxui.HotReload.Watch/Debug/net10.0/mxui-hotreload.dll Source/Samples/HotReload/HotReloadSample.Shared/HotReloadSample.Shared.csproj --run-project Source/Samples/HotReload/HotReloadSample.WinForms/HotReloadSample.WinForms.csproj -- --gpu2d
```

| 参数 | 作用 |
| --- | --- |
| `--run-project` | 要运行的应用工程，默认是第一个参数的工程 |
| `--generate-only` | 只生成 C#，不启动应用 |
| `--vs-auto-apply` | 与 `--generate-only` 一起使用，生成后请 VS 扩展应用更改 |
| `--configuration`、`--platform`、`--framework` | 选择配置、平台和目标框架，配置默认为 `Debug` |
| `--` | 后面的参数传给应用 |

Windows 上可以直接运行示例脚本：`Scripts/start-hotreload.cmd` 使用 `dotnet watch`，`Scripts/start-hotreload-vs.cmd` 只生成代码，由 VS 按 F5 运行并应用。

工具和调试器要使用同一个工程、目标框架和生成目录。同一工程只有一个工具写生成文件，其他监听器会复用它的结果。升级工具后，先停止旧的监听器。

没有扩展时，可以运行 `--generate-only`，再点击 VS 的“应用代码更改”。VS 设置中的“Apply on file save”不能保证自动应用外部生成的 C#。

### 浏览器（Wasm）

Wasm 使用 VS 的浏览器 .NET 调试代理。`Mxui.Sdk` 在 Debug 构建中打开所需的调试能力，调试传输工具只是开发时引用，不进入应用。启动时 Mxui 的启动器不会再打开第二个浏览器。

打开 `SingleProjectSample.slnx`，选择 `Wasm-Software`、`Wasm-NativeGpu`（WebGL2）或 `Wasm-SkiaGpu`（CanvasKit），按 F5。

SDK 只在 VS 的 Debug 构建中加入一个 JavaScript 初始化器，把 VS 的补丁转给 .NET SDK 的热更新代理。它沿用 `Blazor._internal` 这个名称，但不引入 Blazor，也不覆盖已有的接收器。初始化失败时，应用补丁会明确失败。

调试器连接不上、页面停在 `about:blank` 时：

- 先改用 Chrome。Edge 的初始进程可能退出并交给另一个进程，使调试器停止等待。
- 核对 VS 的 `DevToolsUrl`、浏览器进程的命令行、实际监听的端口和日志 `visualstudio-js-debugger.txt`。日志中的 503 表示连接请求失败或取消，不是应用服务器返回的状态。
- 只关闭这次调试留下的浏览器和服务器进程。

补丁更新时，浏览器日志也会出现 `Refreshing browser.`，它不表示页面重新加载。

### 判断更新是否生效

更新分三步：生成 C#、调试器应用补丁、应用重建界面。前两步完成不代表界面已经更新。

| 看到的信息 | 含义 |
| --- | --- |
| `regenerated markup/style factories` | C# 已生成 |
| `awaiting VS` | 等待你在 VS 中应用更改 |
| `command-requested` | 已请求 IDE 应用补丁，结果看 IDE 的 Hot Reload 输出 |
| `restart-required` | 有类型被删除，需要重新调试 |
| `Mxui Hot Reload: applied ... target(s), ... failure(s), ... ms` | 应用已处理补丁并更新界面 |

Debug 输出中的 `Mxui Hot Reload phases` 给出各阶段的耗时。性能诊断还提供 `HotReload.View.Create` 和 `HotReload.View.Retire` 两段。

`HotReloadService.IsRuntimeUpdateSupported` 表示当前运行时是否允许代码补丁。直接双击 Debug 程序不会带上 VS 或 `dotnet watch` 的更新代理。

## 标记文件与生成的代码

### 默认收集和命名

项目内的 `.mxaml` 和 `.mxcss` 自动参与编译。

| 项目 | 规则 |
| --- | --- |
| 命名空间 | `RootNamespace` 加相对目录 |
| MXAML 类名 | 文件名；有代码后置时使用根元素的 `x:Class` |
| CSS 类名 | 文件名加 `Styles` |
| 生成文件 | `$(IntermediateOutputPath)Mxui/<相对源路径>.g.cs`，保留源扩展名 |

需要改名时只写差异，显式设置优先：

```xml
<ItemGroup>
  <MxuiCss Update="Views/Pages/EditorPage.mxcss" ClassName="EditorStyles" />
</ItemGroup>
```

- `<MxuiXaml Remove="Includes/**/*.mxaml" />` 排除不需要独立工厂的文件。
- `EnableDefaultMxuiItems=false` 关闭默认收集。也可以继续显式 `Include`。
- 链接的文件按 `Link` 的虚拟目录命名。没有 `Link` 的项目外文件使用稳定的独立路径。
- 已声明为 `MxuiResource` 或 `PageCss` 的文件不再生成独立工厂。两种用途都需要时，显式 `Include`。
- `PageCss` 必须显式配置，同名 CSS 不会自动附加到页面。
- 使用源码并且工程在仓库外时，先导入 `Mxui.Drawing.Style.props`，再写项目条目，最后导入 targets。NuGet 自动处理这两个导入。

### 生成文件在 IDE 中的位置

默认显示为源文件的子节点：

```text
Views/Pages/
  EditorPage.mxaml
    EditorPage.mxaml.g.cs
  EditorPage.mxcss
    EditorPage.mxcss.g.cs
```

要集中到一个目录，在导入编译器 targets 之前或 `Directory.Build.props` 中设置：

```xml
<PropertyGroup>
  <MxuiGeneratedCodeLayout>Folder</MxuiGeneratedCodeLayout>
  <MxuiGeneratedCodeFolder>Generated/Mxui</MxuiGeneratedCodeFolder>
</PropertyGroup>
```

默认值是 `Nested`。集中目录内保留源目录结构。这个设置只改变显示位置，不移动文件，也不影响编译。

### 调试期间增删文件

默认收集的标记文件可以在调试期间新增、删除和重命名，包括新建的子目录和已监听的外部目录。工具只重新求值工程，不构建应用，也不改写正在运行的程序。修改项目文件中的条目也会触发刷新。显式 `Include` 指向的文件删除后，要同时移除这条声明。

- 新页面不会自动出现在界面上，仍要由应用调用或注册它的工厂。
- **已删除的类型不能从运行中的程序卸载。** 删除和重命名后会提示 `restart-required`，请停止并重新按 F5。
- 工具只删除自己生成且没有被改动过的旧文件。
- 新增项目引用、修改导入的 targets、切换目标框架或配置、添加新的外部目录后，要重新启动工具或调试。

### 增量生成

使用仓库编译器时，工具启动后保留一个编译会话，保存标记文件不再启动 MSBuild。自定义命令和打包的编译器仍然执行 `GenerateDrawingStyles` 目标。

- 内容没有变化的保存会被忽略。
- CSS 修改只重新生成它自己和引用它的 `PageCss` 页面。XAML、include 和符号文件的变化会检查整批文件。
- 只改写内容变化的 C# 文件。
- 标记有错误时，保留该文件上一次成功生成的代码，界面不变。改正并保存后继续更新。
- 编译器、Roslyn 和文件监听只在开发工具进程中，不进入应用。

## 更新如何执行

一次更新按下面的顺序在 UI 线程执行：

1. 保存状态。
2. 按注册顺序运行更新。
3. 重建受影响且还没有被替换的模板。
4. 恢复状态，重新布局和绘制。

通知会合并，所有界面操作依次执行。`ReloadAsync` 用于手动刷新，总是完整刷新。

**不要在绘制回调中重入刷新，也不要在 UI 线程同步等待刷新任务**，它可能正在等待输入法完成。

失败按目标记录在 `HotReloadResult.Failures`，`Reloaded` 事件给出每次的结果。工厂失败时保留上一个界面。多个目标之间不是一个整体事务，已经更新的目标不会退回。异常不会传给运行时的更新回调。

为了减少工作量，代码补丁触发的更新会跳过不受影响的部分：

- 生成的模板在 Debug 中记录自己依赖的程序集，只有这些程序集变化时才重建。手写模板可以用 `DrawingControlTemplate` 带 `codeOwner` 和 `codeDependencies` 的构造函数声明依赖；没有声明的模板每次都重建。
- 注册的样式表内容没有变化时，保留原来的样式对象。含有绑定、可执行的值工厂、模板、动画或第三方值的样式表总是替换。
- 通知没有给出具体类型时，执行完整刷新。

`ReapplyTemplate()` 可以重新应用控件的当前模板，不需要把 `Template` 设为 `null` 再设回来。

## 状态保留

恢复状态时要找到新旧控件的对应关系。优先使用 `HotReloadKey.Set` 设置的名称，其次是 `x:Name`／`StyleId`；没有名称的节点按树中的位置匹配。类型也必须相同。同一场景中名称和类型都重复的控件不恢复。改变类型、名称或未命名节点的位置后，状态可能丢失。

| 状态 | 行为 |
| --- | --- |
| 焦点 | 保留。不激活后台窗口，不自动滚动到控件。更新回调已经设置的新焦点优先，活动窗口中主动清空的焦点不恢复 |
| 文本选区 | 保留位置和方向，按新文本长度和字素边界校正。双向文本边界处的亲和性可能回到默认值 |
| 已编辑的文本 | 只保留没有绑定、并且相对初始值修改过的 `DrawingTextBox` 的文字、富文本格式和后续输入格式。没有编辑过的文本随源码更新 |
| 有绑定的文本 | 以新绑定的值为准 |
| 滚动位置 | 重新布局后恢复，并限制在新的范围内。用户在恢复前又滚动了，以用户操作为准。虚拟化列表只保留偏移量，不保证停在同一行 |
| ViewModel | 由工厂捕获的对象继续使用。扩展不复制字段、`DataContext` 或事件 |
| 密码 | 不保存 |

正在用输入法组词时，更新会等待组词结束，再保存最新状态，不会强制提交。

替换控件后，它的撤销历史、动画进度、指针捕获和没有完成的异步任务不会迁移。ViewModel 持有的任务由应用自己取消或继续。

## 限制

- 已有实例的构造函数和 `InitializeModule` 不会因为代码补丁重新执行。带代码后置的页面要通过工厂创建新页面。
- 各平台能否应用代码补丁，取决于平台的运行时和调试工具。Android、iOS、macOS、GTK 和 WinUI 需要相应的工具链。Wasm 需要浏览器调试代理，不能用普通控制台的 `dotnet watch run` 代替。
- Release、NativeAOT 和 Wasm AOT 不支持热更新。

## 参与开发

| 工程 | 内容 |
| --- | --- |
| `Source/Tests/HotReload.Tests` | 替换、失败处理和状态恢复 |
| `Source/Tests/HotReload.Watch.Tests` | 增量生成、文件增删和 IDE 通知 |
| `Source/Tests/HotReload.Watch.IntegrationTests` | 运行 `Verify.ps1`，用真实的 `dotnet watch` 检查 C#、标记和模板更新 |
| `Source/Tools/Mxui.Sdk/Test-WasmHotReload.mjs` | 用 `node` 运行，检查 Wasm 补丁转发 |

监听工具与 IDE 通过项目目录下的 `.vs/mxui-hotreload/<项目名>` 交换通知。扩展会检查会话、序号、时间、文件归属和内容哈希，过期或重复的通知不执行。

## 参考

- [MetadataUpdateHandler](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.metadata.metadataupdatehandlerattribute?view=net-10.0)
- [dotnet watch](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-watch)
- [C# 支持的代码修改](https://learn.microsoft.com/en-us/visualstudio/debugger/supported-code-changes-csharp)
