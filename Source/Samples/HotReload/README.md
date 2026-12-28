# Hot Reload 示例

本示例演示跨项目的 C# 页面、mxaml、mxcss 和 ControlTemplate 更新。`HotReloadSample.Shared` 是平台无关的独立类库，包含 App、Window、Views/Pages 下的页面／样式／模板／工厂，以及 ViewModels。`HotReloadSample.WinForms` 只保留 Program、平台 Use 注册与软件／GPU 启动配置；后续平台入口可以引用同一个共享 App 和 Window。

默认软件模式；启动配置 GPU 2D 或参数 --gpu2d 显式启用 GPU。Debug 引用 Mxui.HotReload；Release／AOT 条件移除引用、handler 和热更新代码，不改变所选渲染后端。

MXAML／MXCSS 由默认规则自动收集，无需逐文件声明输出、命名空间和类名。普通工厂使用 `RootNamespace + 相对目录` 与文件名；CSS 工厂默认增加 `Styles` 后缀，生成文件放在中间目录的 `Mxui` 下并保留源目录。示例仅保留 `<MxuiCss Update="Views/Pages/EditorPage.mxcss" ClassName="EditorStyles" />` 来延续既有 C# 调用。监听器会在调试期间自动纳管标记文件增删及新子目录；删除／重命名生成类型会提示重新 F5，已有 CLR 对象不会被卸载。新增页面仍需应用调用或注册工厂。

使用方法、VS F5 的 --generate-only 模式、状态保留边界以及平台工具链限制见 [开发文档](../../../docs/hot-reload.md)。在仓库根目录启动：

~~~powershell
dotnet build Source/Tools/Mxui.HotReload.Watch/Mxui.HotReload.Watch.csproj -c Debug
dotnet Binary/ide/Mxui.HotReload.Watch/Debug/net10.0/mxui-hotreload.dll Source/Samples/HotReload/HotReloadSample.Shared/HotReloadSample.Shared.csproj --run-project Source/Samples/HotReload/HotReloadSample.WinForms/HotReloadSample.WinForms.csproj
~~~

选中或编辑输入框、滚动到底部，修改 EditorPage.mxaml、EditorPage.mxcss、BadgeTemplate.mxaml 或 Window.cs 中的初始化方法，检查界面、选区和滚动状态。ViewModel 点击计数应延续。断点、调试器附加和保存自动应用的设置仍由 VS／dotnet watch 管理。

## VS 直接 F5

安装 Mxui 的 Visual Studio 扩展，重开解决方案，将 **HotReloadSample.WinForms** 设为启动项目，选 Debug 和原有 Software／GPU 2D 配置后按 F5。编辑 **HotReloadSample.Shared/Views/Pages/EditorPage.mxaml** 或 **EditorPage.mxcss**，保存即可触发共享库代码生成及当前调试会话的「应用代码更改」，不需要额外脚本。文件在 F5 后打开也支持；状态查看“输出 → Mxui Hot Reload”。停止调试时监听自动退出，Release／AOT 不启动自动生成。新增项目首次加载、修改引用关系后需重新 F5。

## 生成的页面注册

生成器提供以下入口，沿用同一个 ViewModel 和每次执行的自定义初始化：

~~~csharp
#if MXUI_HOT_RELOAD
var pageLease = EditorPage.RegisterHotReload(reload, host, model, InitializeEditor);
#else
host.Child = EditorPage.CreateWithContext(model, InitializeEditor);
#endif
~~~

`InitializeEditor(DrawingScrollViewer page, EditorViewModel model)` 在 Window 中处理业务事件与模板初始化，通过生成的 NameScope 查找命名元素，无需遍历整棵树。它在 DataContext 设置后、发布新页面前执行；每次返回新控件树，复用原 ViewModel。普通 `Create()` 保持原签名；无 ViewModel 时可用 `CreateInitialized(page => ...)` 或 `RegisterHotReload(reload, host, initialize: ...)`。

返回的注册租约随窗口关闭释放。默认 key 为生成类型完整名称；同一页面注册多次时用 `key:` 指定不同名称。焦点、选区和滚动位置仍由 `TrackScene` 与现有状态恢复流程维护，不在页面中另做快照。注册 API 只在 MXUI_HOT_RELOAD 编译分支出现；普通创建入口不引用 HotReload 或编译器，Release／AOT 不增加依赖。

App 和 Window 也由共享库编译。Window 在 Debug 中使用 HotReload 注册，因此共享库同样有条件引用 `Mxui.HotReload` 并启用编译符号；普通只导出页面工厂的类库无需此引用。`UseHotReload` 和生成元数据 handler 的 targets 仍只在平台入口，避免重复生成处理器。共享库不引用 WinForms 或其他平台桥。修改 App／Window 的已有构造函数不会自动重建应用或窗口；页面、样式及模板通过 Window 注册的工厂更新。

## Windows 双击启动

仓库 `Scripts` 目录提供两个入口，均按脚本自身位置解析相对路径，移动仓库或从其他工作目录启动不需要改路径：

- [start-hotreload.cmd](../../../Scripts/start-hotreload.cmd)：自动构建监听工具，再以 `dotnet watch` 启动 Debug 软件模式示例；保存 `.mxaml/.mxcss` 后重新生成代码并交给运行时热更新。此方式无需另按 F5。
- [start-hotreload-vs.cmd](../../../Scripts/start-hotreload-vs.cmd)：在 VS 之外运行监听。停止已有调试，双击脚本，等 `Mxui: watching ...` 后按 F5。扩展会复用已启动的监听器，避免重复生成；扩展在生成完成后请求 VS 的「应用代码更改」。

使用期间保持脚本窗口打开，同一工程只运行一个监听器。需要 GPU 模式时，在命令行运行 `Scripts\start-hotreload.cmd -- --gpu2d`；VS 模式则选择原有的 GPU 2D 启动配置。脚本依赖已安装的 .NET 10 SDK，退出或构建失败时保留控制台信息便于排查。

注意：VS 监听模式的 `regenerated` 仅代表 C# 已生成，扩展可处理脚本发出的完成通知；`command-requested` 仅代表已请求 VS 命令，补丁结果仍看 VS 输出。未安装扩展或非直接启动项目时手动应用；不使用 VS 时第一个脚本自动更新。更新工具后先停止旧监听器，再重新启动脚本。

## 启动构建约束

`DrawingScrollViewer` 的 XAML 默认内容槽是 `Content`，不能把页面正文直接加入其底层 `Children`。编译器依据控件的 `ContentProperty` 声明，将隐式子元素以及显式 `DrawingScrollViewer.Content` 都生成静态 CLR setter 调用；模板中的命名子节点与绑定仍保留。不修改单内容校验来容纳错误的控件树。

Debug 热更新分支由 `RegisterStyles`／`RegisterView` 完成第一次样式和页面创建；普通分支才手动添加样式与设置 `host.Child`，两条路径互斥。避免首帧建立两棵页面、留下重复样式或覆盖热更新服务记录的初始状态。

生成 C# 默认折叠在对应 XAML／CSS 下；集中目录模式可设 MxuiGeneratedCodeLayout=Folder，详见开发文档。

脚本保留相同的跨项目组织：监听 Shared 的标记文件，通过 `--run-project` 构建和运行 WinForms。GPU 参数仍在 `--` 之后传入。详见开发文档“共享类库”。
