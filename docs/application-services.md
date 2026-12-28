# 图片加载、操作历史与国际化

这三项是可选的应用服务，用 `Use…` 显式注册。它们的模型、请求、快照与历史都不持有原生 GPU 对象。

| 服务 | 注册 | 用途 |
| --- | --- | --- |
| 图片加载 | `UseImageLoading` | 异步加载、缓存和播放动画图片 |
| 操作历史 | `UseOperationHistory` | 按文档撤销、重做和保存点 |
| 国际化 | `UseLocalization` | 文案目录、运行时切换语言和格式化 |

`Mxui.Imaging` 随框架提供；操作历史、国际化和 `DrawingAsyncImage` 控件在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库。

## 图片加载

```csharp
builder.UseImageLoading(options =>
{
    options.Options.MaximumCacheBytes = 128 * 1024 * 1024;
    options.Options.Assets = new EmbeddedImageAssetReader(
        typeof(App).Assembly, "MyApp.Resources.");
});
```

`ImageLoading.For(app)` 获取应用独立管线。文件、字节、调用者借用流、HTTP(S)、显式资产读取器均可接入。
没有设置 `Assets` 时，读取随应用打包的资产，与原生 Image 控件相同。资源嵌在程序集里时用 `EmbeddedImageAssetReader`，其他来源用 `DelegateImageAssetReader`。
`ImageRequest` 包含缩放上限、是否动画、身份分区、版本、HTTP 请求头和 UseCache；值全部冻结，身份及请求头参与缓存隔离。凭证不写日志。
文件变化后更新 Revision 或禁用缓存，避免把路径相同误认为内容永远不变。

管线提供：不在 UI 线程读源／解码、Reading/Decoding/Completed 进度、异步加载、可配置超时、受限并发、在途去重、每订阅者取消、最后订阅者取消底层加载、临时 HTTP 错误重试、内存 LRU、TTL、清空时阻止旧请求重新填入缓存、编码字节／源像素／帧数／解码字节预算。
HTTP no-store、no-cache、Vary:* 禁止 decoded 缓存；max-age／Age 缩短缓存期限。可选 IEncodedImageCache / FileEncodedImageCache 提供编码数据持久化、ETag / Last-Modified 条件请求及 304 复用；默认不写磁盘。磁盘缓存使用不可变版本记录和原子重命名发布，不调用 File.Replace 修改 ACL；限制体积及文件数、保留失败前的记录，只清理自身命名的文件。浏览器可提供 IndexedDB 等实现，不暗中调用文件系统。缓存失败可通过 EncodedCacheFailed 诊断；不妨碍正常下载。HttpClient 可以借用，管线不释放借用实例。
从 ImageSource.Stream 读取不关闭、不缓存、不去重；请勿并发复用同一条有游标的流。

`DrawingScene(app)` 自动继承注册的加载器；场景和普通 DrawingImageView 仍可显式覆盖。异步专用加载器自动选择非阻塞路径，普通 DrawingImageView 显示第一帧。
动画使用 `DrawingAsyncImage`，设置 Request，支持加载／错误状态、替代文本、占位／错误图片、Retry、Play/Pause/Stop。
它使用场景帧时钟，无独立定时器，隐藏暂停，卸载取消加载和帧订阅；版本检查拒绝旧请求覆盖新图片。第三方主题可通过公开属性配置外观，不绑定特定主题。

`IImageSequenceDecoder` / `IAsyncImageSequenceDecoder` 是可替换解码接口。没有设置时使用系统或浏览器的解码器，系统不认识的格式会按名称报告。GIF 和动画 WebP 由框架合成，各平台的画面相同。
需要每个平台用同一个解码器，或要在浏览器里同步解码时，引用 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的 `Mxui.Imaging.SimdCodecs`，调用 `UseSimdCodecsImaging()`。
动画间隔最小 20ms，PlayCount=0 无限，非零是完整播放次数；所有帧同一画布。
TIFF 只解码首帧，不把多页文档伪装为动画。APNG、AVIF 和 HEIF 动画需要注册第三方解码器。
解码后按 EXIF 方向摆正；像素格式为 straight RGBA32 / sRGB，不提供完整 ICC 色彩管理。WebP 合成在 sRGB 字节域进行。
预算限制受信任编解码器所保留的输入和输出，不是操作系统级内存沙箱；第三方 codec 仍需遵守取消和预算契约。

GPU 缓存仍按后端／设备代际分离；应用缓存只存不可变托管像素，软件／GPU 切换不共享纹理句柄。普通原生 Image 控件使用各平台自己的加载器；D-Bus 托盘的编码图标通过显式注册的 codec 解码，其他原生消费者可独立接入相同来源服务。

### 图片模块与 codec

| 模块 | 依赖与职责 |
|---|---|
| Render | DrawingImage／codec 契约／PNG 编码／通用 DecoderImageSourceLoader，系统解码器的接入 |
| Mxui.Imaging | 来源／调度／缓存／动画序列，引用 Render，不引用 DrawControls |
| Mxui.Imaging.SimdCodecs（mxui-extensions） | 各平台结果一致的静态／动画解码、JPEG 编码、Use 注册 |
| Mxui.DrawingImaging（mxui-extensions） | DrawingAsyncImage，与具体 decoder 及渲染模式无关 |

`UseSimdCodecsImaging()` 同时注册应用 codec 和图片管线。选择其他 codec 时，使用 `UseImageCodec(c => { c.Decoder = ...; c.Encoder = ...; })` 和 `UseImageLoading(c => c.Options.Decoder = ...)`；未选择渲染模式、不自动引入 Skia/GPU。

- `DrawingImage.Decode` 使用应用已注册的 decoder，没有注册时使用系统的；无应用时使用带 IDrawingImageDecoder 的重载，或直接调用明确的 codec。没有进程级全局可变 decoder。
- 宿主可能没有可用的 codec，或数据可能损坏时，用 `DrawingImageCodecs.TryGetDecoder`、`TryGetEncoder` 和 `DrawingImage.TryDecode`，返回 false 而不抛异常；参数错误仍会抛出。自定义 decoder 用 `ArgumentException`、`InvalidDataException` 或 `NotSupportedException` 表示不能解码。
- PNG Encode/Save 不需要注册或引用任何 codec；JPEG 使用应用已注册的 encoder，或 Encode/Save 的显式 encoder 参数。
- 地图 HTTP 瓦片支持显式 decoder 注入，缺失时在发起请求前报告；RasterPrintPdfExporter 支持显式 encoder 注入，缺失时在写 PDF 前报告。
- D-Bus StatusNotifier 的像素图标通过已注册 codec 获取 RGBA，再转换为协议 ARGB；图标失败时仍可使用 IconName 机制。

## 操作历史

```csharp
builder.UseOperationHistory();
var appHistory = app.GetOperationHistory();
appHistory.Activate("document-1");
var history = appHistory.Active!;
history.Execute(new SnapshotOperation<MyState>("修改属性", before, after, Restore));
using (var transaction = history.BeginTransaction("组合修改"))
{
    // 多次 Execute
    transaction.Commit(); // 不 Commit 则 Dispose 回滚，允许嵌套。
}
history.MarkSaved();
```

SnapshotOperation 的 coalesceKey 可在 500ms 内合并同一目标、同一 setter、前后连续的快照；EndCoalescing、Undo/Redo、事务边界和保存点会中断合并。合并仍计入保守的保留成本。Changed 回调看到真实 CanUndo/CanRedo，但不能重入改动历史。

每文档独立撤销／重做栈、条目与成本上限、保存点／Dirty、描述及通知。新分支清空重做；失败不消耗 Undo/Redo 项。
事务正向／逆向中途失败会补偿已完成的步骤；补偿也失败时 `IsFaulted` 变为 true，业务先恢复模型一致性，再显式 Reset。
IUndoableOperation 的 Execute/Undo 各自必须失败原子，外部网络、数据库和任意副作用不能由 UI 历史自动回滚。
所有历史变更在所属 UI 线程同步执行，拒绝重入。后台工作在完成后通过 Dispatcher 提交一次原子快照，不把尚未结束的异步工作压入栈。
SnapshotHistoryTracker 用静态读／写与显式事件订阅接已有模型；业务自行选择本地或应用历史，不自动重复记录已有文本／节点历史。关闭文档前先撤销适配订阅，再关闭对应历史作用域。
文本编辑 Ctrl+Z 保留优先；ApplicationHistory.Undo/Redo(editorHandled) 提供显式路由，无全局键盘劫持。
历史快照由 GC 管理，不在历史项中捕获控件、原生视图或 GPU 资源；长期业务对象的额外保留成本由 RetainedBytes 上报。

## 国际化

文案目录支持 JSON 和 .resx。

### 接入

共享应用引用 `Mxui.Localization`；使用 XAML 时再引用 `Mxui.Localization.Markups`，子树方向绑定可选引用 `Mxui.Localization.Drawing`。无需让平台桥依赖这些可选库。扩展仓库 WorkbenchSampleCore 中的 App.cs、Views/ServicesPage.cs 和 Views/LocalizedCaption.mxaml 是实际编译的接入示例。

业务资源在共享 Application 的 `OnConfigureApplication` 中注册一次，所有平台入口只组装自己的平台能力。这个钩子在 Application 构造完成后、服务创建和启动前运行；构造函数和钩子中不读取尚未初始化的语言服务，也不创建页面。继承自业务 App 时先调用 `base.OnConfigureApplication(builder)`。

```csharp
// 写在应用的 App : MxuiApplication 内。
protected override void OnConfigureApplication(ApplicationBuilder builder)
{
    base.OnConfigureApplication(builder);
    builder.UseLocalization(options =>
    {
        options.DefaultCulture = CultureInfo.GetCultureInfo("en");
        options.InitialCulture = null; // 跟随系统；也可设为用户保存的语言。
        options.Catalogs.Add(new("myapp", options.DefaultCulture,
            new JsonCatalogProvider(async (culture, token) =>
            {
                using var stream = typeof(App).Assembly.GetManifestResourceStream(
                    "MyApp.Resources." + culture.Name + ".json");
                if (stream is null) return null;
                token.ThrowIfCancellationRequested();
                using var reader = new StreamReader(stream);
                return await reader.ReadToEndAsync().ConfigureAwait(false);
            })));
    });
}
```

例如 Resources/en.json（zh-CN.json 中的 culture 也必须是 zh-CN），项目通过 `<EmbeddedResource Include="Resources/*.json" />` 嵌入资源；显式资源名需匹配项目 RootNamespace／LogicalName，不根据文件路径猜测：

```json
{"catalog":"myapp","culture":"en","messages":{"Save":"Save","Greeting":"Hello, {name}"}}
```

已有 `.resx` 可直接替换上面的 provider，无需转成 JSON。默认 Messages.resx 对应 invariant culture；为它设置单独的默认文化，保留 Messages.zh-CN.resx 的卫星程序集。ResourceManager 由应用显式提供，不扫描程序集：

```csharp
options.Catalogs.Add(new("myapp", CultureInfo.InvariantCulture,
    new ResxCatalogProvider("myapp", new ResourceManager(
        "MyApp.Resources.Messages", typeof(App).Assembly))));
```

同一个 catalog ID 只注册一次；JSON 和 .resx 可以使用不同 ID 同时接入。业务目录使用自己的 ID（如 myapp），框架内建文案仍使用 mxui.controls，不会互相覆盖。

平台入口可以覆盖共享 App 的选项：

```csharp
var app = ApplicationBuilder.UseMxuiApp<App>()
    .UseWinForms()
    // 可选：覆盖共享 App 中某个选项，无需再次添加同一个 catalog。
    .UseLocalization(options => options.InitialCulture = CultureInfo.GetCultureInfo("zh-CN"))
    .Build();
await app.RunAsync();
```

`UseExtension` 收集配置回调，在每次 Build 内按“Application 钩子 → 外部入口 Use 回调的调用顺序”执行，最后 Compile 并冻结。外部入口覆盖具体选项，不丢弃 Application 已注册的目录；列表追加保持追加语义，重复 ID 会明确报错。回调只配置选项，异步加载、监听和原生工作放在启动初始化中。重复 Build 使用全新配置，不积累上个应用的资源或服务。钩子收到这次 Build 的独立 builder，不能递归调用 Build；普通平台服务用各自的 Use 方式组装。

页面从它所属的应用取得服务，在 OnCreating／页面构造阶段已可读取初始化快照。一次性消息使用 Get，长期显示的控件使用绑定：

```csharp
var language = app.GetLocalization();
var message = language.Get(new LocalizationKey("myapp", "Greeting"),
    new Dictionary<string, object?> { ["name"] = "Alice" });

var save = new DrawingButton(); // 不要同时用 Local Content 写死文字。
var binding = new LocalizationBinding(language, save,
    DrawingButton.ContentProperty, new LocalizationKey("myapp", "Save"));
// 原生 Button 同样可绑定其 Button.ContentProperty。
// binding 由页面／模板持有并在卸载时释放；目标 Dispose 时也自动解除订阅。

await language.SetCultureAsync(CultureInfo.GetCultureInfo("zh-CN"));
await language.SetCultureAsync(null); // 恢复跟随系统。
```

Get 只返回当前字符串，不会自动改写之前赋给控件的值；LocalizationBinding 会随语言快照更新，并保留优先级更高的本地值。带参数的绑定传入参数读取函数，参数本身改变时调用 binding.Refresh()。框架不翻译用户输入、数据库内容或任意已赋值字符串，也不替业务保存语言偏好。

编译的 XAML 可使用同一个目录：

```xml
<DrawingUserControl xmlns="http://www.microsugar.com/mxui"
                    xmlns:loc="using:MicroSugar.Mxui.Localization.Markups">
  <DrawingButton Content="{loc:Loc myapp:Save}" />
</DrawingUserControl>
```

Markup 由编译管线注册并管理订阅，支持 AOT，无运行时类型扫描；显式传 Service 可接窗口自己的 LocalizationScope。CSS 管外观，文案使用资源键／绑定。无需在软件与 GPU 页面分别配置资源。

### 模块与规则

- Mxui.Localization：带 catalog ID 的类型键、JSON／显式 C# 目录、ResourceManager 字符串目录适配、逐键回退、覆盖、完整不可变快照、最后请求生效、取消与失败保留原快照。
- UI Culture 与 FormattingCulture 分离，不修改进程 CurrentCulture；使用实际命中文案的语言决定复数。
- LocalizationBinding 对 BindableProperty 贡献可撤销值；可用于原生或自绘属性，默认 Style 优先级，不覆盖用户 Local 值。目标释放时自动撤销订阅；也可用视图／模板的 Dispose 提前撤销 lease。
- LocalizationScope：显式窗口／子树语言覆盖，清除后继续跟随父快照，不重建窗口。Snapshot.IsRightToLeft 是方向建议；可选 Mxui.Localization.Drawing 的 LocalizationDirectionBinding 为子树贡献方向且保留 Local 值，不强制镜像任意自绘坐标。
- Mxui.Localization.Markups：`{loc:Loc catalog:key}`，通过编译 Markup 扩展和 IBindableValueSource 订阅；可显式提供 Service/Arguments。嵌套属性、CLR 普通字符串参数不伪装为动态绑定。
- Mxui.Localization.Compiler：显式构建期工具，输入 JSON/.resx，生成 LocalizationKey 强类型字段，重复键／C# 名称冲突／语言间键与参数差异报 MXUILOC001。不使用运行期反射扫描或动态编译。

### 消息格式

消息支持 named argument、number（integer/currency/percent）、date/time（short/long）、select、plural、selectordinal、offset、精确数字分支、嵌套、#、ICU apostrophe quoting。
不是完整的 ICU MessageFormat 2，不支持 number/date skeleton。IPluralRuleProvider 和 ILocalizedMessageFormatter 可以替换。
默认 cardinal：zh/ja/ko/th/vi/id、en/de/es/it/fr、ru/uk/pl、cs/sk、ar；ordinal：en/fr，zh/ja/ko/de/ru/ar 为 other。其他语言使用 plural 时明确抛不支持，避免按英语静默猜测。没有 plural 的普通参数消息不受此限制。

FollowSystem 优先读取平台 Use 注册的系统语言源。平台通知更新整份资源快照，应用显式选择语言后不再被系统事件覆盖；SetCultureAsync(null) 恢复跟随。自定义借用的 ISystemLanguageSource 仍可通过配置覆盖平台源。
平台语言的来源和内建控件的默认文案见下面的“系统语言与控件默认文案”。不提供翻译工作流工具和整套 CLDR 数据表。
避免给输入框 Text 绑定翻译而覆盖用户草稿；标签、提示、菜单、无障碍名可绑定，业务数据不翻译。

## 系统语言与控件默认文案

平台原生入口 `UseWinForms/UseWinUI/UseGTK/UseGTK4/UseAndroid/UseIOS/UseMacOS/UseWasm/UseHarmonyOS` 注册 Core 的 `IPlatformSystemLanguageSource`，无需在 MainActivity、AppDelegate 或用户 Window 中复制通知转发。单独组装平台能力时可使用 `UseSystemLanguage<Provider>()`。监听在平台准备后启动，退出时按初始化顺序逆序释放；构造／Build 不创建原生监听器。

`ISystemLanguageSource` 定义在 Core 中，平台桥不依赖国际化实现库。`SystemLanguages.For(app)` 提供应用独立的只读来源；通知去重、POSIX／BCP47 名称标准化、并发刷新版本检查均不更改进程／线程文化或输入法语言。

| 宿主 | 原生来源与实时通知 |
|---|---|
| Windows WinForms／WinUI，以及 Windows 上的 GTK3／GTK4 | GetUserPreferredUILanguages，独立隐藏 HWND 接收 WM_SETTINGCHANGE；不读键盘布局作为 UI 语言 |
| Android | Application ComponentCallbacks 的 locale 配置与 Activity 恢复通知；使用新 Configuration 的语言，避免读取尚未更新的 Activity 资源 |
| iOS／macOS | NSLocale.PreferredLanguages、CurrentLocaleDidChangeNotification 和应用恢复通知；GTK on macOS 用 CoreFoundation 对应 API，无 Apple .NET 绑定依赖 |
| 浏览器 | navigator.languages／language，languagechange、pageshow 与恢复可见通知；每应用独立订阅句柄，失败回滚与释放后回调保护 |
| HarmonyOS | 宿主提供的系统配置，系统配置变化时通知 |
| Linux GTK3／GTK4 | AccountsService 用户 Language、localed Locale 的 GDBus 属性／服务恢复通知；KDE plasma-localerc 和用户／系统 locale.conf 文件变化 |

Android 的 Activity 重建策略由 manifest 决定，运行期库不能改写。框架提供 `MxuiActivity.DefaultConfigurationChanges`（含 UiMode、Locale、LayoutDirection 和尺寸／方向／密度标志）。第三方 Activity 也可在 `[Activity(ConfigurationChanges = MxuiActivity.DefaultConfigurationChanges)]` 中使用；不需要继承 MxuiActivity 或转发语言回调。若宿主主动选择系统重建策略，框架会在新实例初始化时读取新语言，但不能阻止操作系统销毁旧 Activity。

Linux 没有跨桌面统一的实时语言事件。优先用户设置，KDE 读取其 Translations/LANGUAGE；不把 LC_TIME、区域格式或输入法设置当作 UI 语言。D-Bus 建连和首次查询在后台进行，服务缺失时保留文件／会话环境来源；不轮询、不执行外部命令、不调用 setlocale。后台初始查询在资源初始化期间返回时会再次核对来源，避免漏掉第一次通知。系统或浏览器本身要求重新登录／重新启动才应用的语言设置，只能在其公开 API 返回新语言后生效，框架不修改系统设置。

跟随系统并覆盖个别控件文案：

```csharp
builder.UseWinForms().UseLocalization(options =>
{
    options.InitialCulture = null; // 默认跟随系统；显式 culture 保持应用选择。
    options.Overrides[new("mxui.controls", "Common.Ok")] = "继续";
});
await app.GetLocalization().SetCultureAsync(null); // 恢复跟随
```

系统事件不能覆盖正在加载中的显式语言请求；失败／取消的显式请求保留原快照和原跟随意图。UI Culture 和 FormattingCulture 仍独立。不会重建窗口／控件、清空文本编辑器或切换渲染模式。

`mxui.controls` 是稳定的默认文案 catalog，提供 en／zh，其他语言逐键回退英文。覆盖包括消息框按钮、复制／剪切／粘贴／全选、分页及无障碍名称、日历和时间部件、颜色选择器、菜单／工具栏／页签关闭、列筛选条件与错误提示、属性多值提示和数据透视汇总。业务字段标签、列标题、用户通知内容和诊断异常不自动翻译。内建编辑器的校验提示在验证时取当前资源，不对模型中已有的错误字符串做文本替换。系统原生模态对话框能否在打开期间重命名按钮仍受平台 API 限制；其默认文案在下一次打开时读取当前资源，不替换系统对话框实现。第三方可提供同 ID catalog（缺键继续使用默认资源），或通过 Overrides 覆盖单键。

`BindableValuePriority.Localization = 25` / `ValueSource.Localization` 表示可撤销的框架默认文案贡献，优先级低于所有 Theme、Style、Template 和 Local 值。模板可使用：

```xml
<d:DrawingButton d:DrawingControlText.ContentKey="Common.Ok"
                 d:DrawingControlText.AutomationNameKey="Common.Ok" />
<d:DrawingTextBlock d:DrawingControlText.TextKey="Time.Components" />
```

可对文本框使用 `DrawingControlText.PlaceholderKey`。模板卸载／键清除时撤销贡献，控件移树时切换来源，释放后解除订阅。设置字面 Content／Text、主题 Setter 或绑定仍然优先；不用特定皮肤也可接同一文案服务。

局部语言作用域可通过借用 `IControlTextSource` 继承到子树：

```csharp
using var scope = app.GetLocalization().CreateScope();
using var textSource = new LocalizedControlTextSource(scope);
DrawingControlText.SetSource(panel, textSource);
await scope.SetCultureAsync(CultureInfo.GetCultureInfo("zh-CN"));
// 视图销毁时按上面 lease 的生命周期释放；清除 SourceProperty 后恢复应用来源。
```

日期／时间／数字控件的默认 CultureName 使用 FormattingCulture，显式 CultureName 优先。语言变化时保留未提交草稿及 IME；数字／日期草稿使用输入时的原文化提交，成功后按新文化显示。普通文本 Text 与选区不绑定翻译，不记录到应用操作历史。列筛选切换标签时保留条件索引和输入内容，不通过隐藏正在输入的字段刷新标签。

框架不过滤 `.resx` 卫星程序集。应用要限制发布的语言时，显式设置 SatelliteResourceLanguages。

## 示例

扩展仓库的 WorkbenchSample 有“图片 / 历史 / 国际化”标签，包含内置动画图片、暂停／重试、分组历史和保存点、中英文动态切换。它用 UseWorkbenchServices 包装三项 Use，
强类型 AppText 由中英文 JSON 与 .resx 在构建时共同校验生成，并包含 {loc:Loc ...} XAML 和 ResourceManager 文案预览。

## 参考

- 图片与文案：[WebP RIFF 动画容器规范](https://developers.google.com/speed/webp/docs/riff_container)、[ICU 消息格式](https://unicode-org.github.io/icu/userguide/format_parse/messages/)、[CLDR 复数规则](https://www.unicode.org/reports/tr35/tr35-numbers.html#Language_Plural_Rules)。
- 系统语言：[Windows 设置通知](https://learn.microsoft.com/en-us/windows/win32/winmsg/wm-settingchange)、[Windows 首选界面语言](https://learn.microsoft.com/en-us/windows/win32/api/winnls/nf-winnls-getuserpreferreduilanguages)、[Apple locale 通知](https://developer.apple.com/documentation/foundation/nslocale/currentlocaledidchangenotification)、[浏览器 languagechange](https://developer.mozilla.org/en-US/docs/Web/API/Window/languagechange_event)、[AccountsService 接口](https://cgit.freedesktop.org/accountsservice/tree/data/org.freedesktop.Accounts.User.xml)。
