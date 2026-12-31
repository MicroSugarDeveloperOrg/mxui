# 字体资产与候选回退

应用可以带上自己的字体文件，也可以按顺序声明多个候选字族。原生控件和自绘控件使用同一份注册表 `IMxuiApplication.Fonts`。

Core 的 Typography 提供 `FontAsset`、`FontRegistry` 和 `FontFamilyResolver`，不依赖 GDI、Pango、CoreText、Android 或 Skia。平台句柄只存在于各平台桥或可选的 Skia 扩展。

## 注册字体

```csharp
ApplicationBuilder.UseMxuiApp<App>()
    .UseFonts(fonts =>
    {
        // 必须是有权随应用使用/分发的字体；名称是字体内部的 family name。
        fonts.Register(FontAsset.FromFile("app-body", "Example Sans", "Assets/ExampleSans.ttf"));
        fonts.Register(FontAsset.FromFile("app-body", "Example Sans", "Assets/ExampleSans-Bold.ttf", FontWeight.Bold));
        fonts.DefaultFamily = FontFamily.Embedded("app-body")
            .WithFallback(new(FontFamilySourceKind.Installed, "Segoe UI"));
    })
    // ...平台生命周期、handler、dispatcher 等现有配置...
    .Build();
```

也可以在 App 构造函数中向 `Fonts` 注册。

- `FontAsset.FromFile` 读取文件。
- `FontAsset.FromStream` 读取程序集内嵌资源等流。它复制内容，不关闭调用方的流。
- `FontAsset.FromSource` 只登记元数据和长度，第一次使用时才打开一次源。并发初始化由框架处理。延迟读取不等于没有成本：每个字重首次使用时仍要读取和解析。
- `OpenRead` 返回只读流。公开的 `byte[]` 构造函数和 `GetBytes` 都会复制内容。

支持 SFNT TrueType/OpenType。不支持 TTC、WOFF、网络下载和可变字体轴。注册时只检查格式签名和大小，字体是否完整有效由后端检查。调用方必须给出正确的内部字族名、字重和斜体信息。

每个资产最多 32 MiB。整个应用最多 128 MiB、128 个字体文件（face）。重复的变体，或同一个 key 下出现不同的内部字族名，都会报错。

`Build` 会封存注册表。运行时可以切换到已经登记的 `FontFamily`，不能覆盖资产，也不能下载或热替换字体。

### 字重匹配

同一个 key 下可以注册多个 Weight/Style，匹配时与注册顺序无关：

1. 先匹配所请求的正体或斜体；缺少时尝试正体，再尝试其余样式。
2. 同一样式内按 CSS 字重顺序查找。400～500 先向上到 500，再向下，最后查 500 以上；小于 400 先向下再向上；大于 500 先向上再向下。

### 字族别名

有些字体在不同系统接口中的字族名不同。`FontAsset` 有一个接受 `familyAliases` 的构造重载，用来声明字体文件原有的 preferred、legacy 或本地化字族名。`FamilyNames` 最多 16 项，是只读副本；`MatchesFamilyName` 用这些名字核对后端实际得到的字体。别名不会改写字体，也不会向系统注册。

例如阿里巴巴普惠体在 Skia 中是 `Alibaba PuHuiTi 3.0`，在 GDI 中是 `Alibaba PuHuiTi 3.0 55 Regular`，中文显示名又不同。GDI 核对显示名和英文内部名，Skia 核对实际 Typeface，Win2D 使用字体集合中实际匹配的名称。这样不会静默换成别的字体。

GDI+ 返回的字族名最多 31 个字符。来源已经确定为单个私有字体资产时，框架接受更长名字的这种截断形式；较短的前缀和不匹配的名字仍然拒绝，已安装字体的匹配不使用此规则。参见 [.NET FontFamily.GetName 实现](https://github.com/dotnet/winforms/blob/main/src/System.Drawing.Common/src/System/Drawing/FontFamily.cs)。

### 霞鹜文楷扩展

可选扩展 `Mxui.Fonts.LxgwWenKai` 用 `UseLxgwWenKaiFonts()` 接入霞鹜文楷 Lite 的三个静态字重（300、400、500），许可是 SIL OFL 1.1，可以随应用分发。传 `setAsDefault: false` 时只登记，不改变应用的默认字体。

### 普惠体扩展

可选扩展 `Mxui.Fonts.AlibabaPuHuiTi` 用 `UseAlibabaPuHuiTiFonts()` 接入官方原始字体，包含九个静态字重，并按需加载。它不属于 Ant Design 的默认系统字体栈，不影响没有引用它的应用。九个文件共约 64 MB，都嵌在同一个托管程序集里，所以浏览器启动时仍要下载整个程序集。

## 应用默认字体

`FontRegistry.DefaultFamily` 默认是 `FontFamily.System`，在启动时配置，并随 `Build` 封存。

- 没有指定字族的 `FontDescriptor` 和自绘文字默认请求 `FontFamily.Application`，也就是应用默认字体。因此原生的 TextBlock、TextBox、Button 和自绘文字可以共用一项配置。
- 局部指定的字族优先。
- 显式使用 `FontFamily.System` 可以退出应用默认字体，改用平台默认字族。
- 没有配置默认字体时，原生控件保持平台主题的字体和字号。配置后，默认描述符按 14 逻辑像素使用所选字体。这里只选择字族，不改变显式指定的字号、字重或斜体。

```csharp
// 显式退出应用默认字体；另一控件仍可使用 new FontDescriptor()。
button.TextStyle = FontDescriptor.ForFamily(FontFamily.System);
```

应用默认值不能引用 `FontFamily.Application`，否则会递归。`Application.WithFallback(...)` 先尝试应用候选，再尝试局部候选，最后交给系统回退。每项声明最多 32 个候选，应用与局部声明展开后最多 64 个。

`FontFamily.FromAssets` 创建的字族带有自己的资产作用域。把它设为应用默认字体，或者再追加局部回退，都会保留这个作用域，并继续按原规则尝试应用注册表中的后续候选。

## 在 MXAML 和 CSS 中声明

```xml
<DrawingScene xmlns="urn:mxui:drawing"
              FontFamily="embedded(&quot;app-body&quot;), Example Sans, Segoe UI, system">
  <DrawingTextBlock Text="Hello 中文 café Ω" />
  <DrawingTextBox Text="Input and selection use the resolved font" />
</DrawingScene>
```

```css
DrawingTextBox {
  font-family: embedded("app-body"), "Example Sans", "Segoe UI", system;
}
```

- XAML 允许不带引号的字族名，CSS 的字族名使用双引号。
- `embedded` 的参数是双引号中的资产 key。
- `application` 只能是第一项，`system` 只能是最后一项。例如 `font-family: application, "Arial", system;` 先用应用默认字体，再追加局部候选。带双引号的 `"application"` 表示已安装的字族名。
- 一项声明最多 32 个候选，包含 application 和 system 关键字。

字体资源、Setter、对象属性和 CSS 的 font-family 变量都在构建期编译成静态调用，运行时不解析声明文本。

`FontFamily` 的相等比较包含 Application/System 身份和完整的候选顺序；`FontDescriptor` 的相等比较和哈希包含完整 Family、字号、字重与样式。旧的 `FontDescriptor.FontFamily` 字符串只是兼容视图，后端不用它解析字体。

自绘文字的字体属性按属性继承，局部改变字号或字重不会丢掉祖先的字族。原生控件通过自己的 `TextStyle` 使用字体，不接入自绘样式系统。

## 平台差异

| 后端 | 应用资产 | 候选及缺字策略 |
| --- | --- | --- |
| WinForms 原生 / GDI+ 自绘 | 私有 GDI+ 集合与进程私有 GDI 内存注册，共用字体工厂 | 按顺序选择可用主字族；缺字由 Windows 文字服务处理，不保证使用声明列表中的每个缺字候选 |
| Skia 扩展 | 从资产流创建并验证 Typeface；按应用注册表隔离缓存 | 主字族先检查是否真的存在；逐文本元素尝试声明候选，然后使用系统缺字回退；测量、光标和绘制共用同一份 HarfBuzz 字形 |
| GTK3/GTK4 | 确认 Pango font map 为 Fontconfig 后，做进程级 AppFont 注册并刷新 map | Pango 使用完整有序的字族列表；不是 Fontconfig 或缺少可选原生库时跳过资产，继续使用安装字族和系统字体 |
| Wasm 原生 / Canvas2D | 同步解析二进制 FontFace，使用私有别名 | DOM 与 Canvas 共享转义后的完整 CSS 字族列表；不在尚未加载的 URL 字体上测量 |
| WinUI 原生 | 显式指定应用打包字体 URI | 按顺序选主字族；只有内存字节、没有 `PackagedUri` 的资产会被跳过 |
| Win2D 自绘（WinForms GPU / WinUI Render） | 资产字节写入私有临时文件，用 CanvasFontSet 验证实际字族，再使用 file URI | 不要求 `PackagedUri`；无效文件或字族跳到后续候选；缺字使用 Windows 服务 |
| Android | 私有临时文件和 `Typeface.CreateFromFile` | 安装字族从系统字体配置读取，按顺序选主字族；缺字使用 Android 原生回退 |
| iOS/macOS | 私有临时文件和 CoreText URL 注册（Process scope） | 根据有效字族或字体名选择主字体并应用 traits；缺字使用 CoreText 原生回退 |

候选列表首先保证“选到可用的主字族”。并不是每个原生后端都支持自定义的逐字符回退。没有实际的 CJK 字体资产和后端支持时，不能保证各平台字形相同。即使字体相同，塑形、行高、hinting 与光栅化也可能不同。Skia CPU 使用 HarfBuzz 塑形和 Unicode 17 双向算法，测量、绘制和编辑使用同一结果；详见 [TextLayout 契约](../Source/Core/Render/TEXT_LAYOUT.md)。

### WinUI 原生控件

注册时还要指定 `packagedUri: "ms-appx:///Assets/ExampleSans.ttf"`，并在平台工程中把同一个字体文件作为 Content 打包。内部字族名要与文件一致。URI 不能含查询、fragment 或外部 package authority。框架不会把内存中的资产写入应用安装目录。

Win2D 自绘直接从注册的资产加载，不依赖安装目录。

### 浏览器

二进制字体加载完成之前不参与同步测量。异步字体就绪后，框架不会自动触发重新布局。

## 资源和生命周期

- 私有字体不会安装到系统字体目录。需要文件的后端创建以 GUID 命名的私有临时文件。文件随资产存活，托管释放时回收，并在正常退出进程时再次清理；强制终止进程时不保证清理。
- 字体由各后端按资产缓存，原生字体句柄不需要应用释放。Skia 的候选缓存按应用注册表隔离，最多保留 128 个候选集合；被淘汰的字体在仍被布局使用时继续有效。
- 创建布局的一方负责 Dispose 布局。切换应用后，不要在新宿主中复用旧布局。
- Fontconfig 和 CoreText 是进程级注册。不支持卸载单个资产、隔离同名字族、多套应用同时运行，也不支持运行时注册或卸载。
- 配置和文字服务调用遵循现有的 UI 线程规则。

## 示例

RenderSample 的字体区域让 DrawingTextBlock、DrawingTextBox 和原生 TextBlock 使用同一候选声明，按钮可以切换应用候选、系统字体和粗体。

要加载自己的授权字体，在启动前设置：

- `MXUI_SAMPLE_FONT`：字体文件路径。
- `MXUI_SAMPLE_FONT_FAMILY`：字体的内部字族名。
- `MXUI_SAMPLE_FONT_URI`：WinUI 原生控件使用的打包 URI，可选。

该字体也会成为示例的应用默认字体。没有设置时使用已安装的候选和系统回退。浏览器和移动端没有环境变量入口，可以在共享 App 的启动配置中调用 `FromStream`。
