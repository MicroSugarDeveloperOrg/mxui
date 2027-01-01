# 开始使用 Mxui

用一套 C# 代码和标记写界面，在 Windows、Linux、macOS、iOS、Android、浏览器和鸿蒙上运行。这一页带你建一个应用并跑起来。

## 准备

- [.NET SDK](https://dotnet.microsoft.com/download) 10.0.4xx 或 11。
- 只装你要用的平台需要的东西：

| 平台 | 还要装什么 |
|---|---|
| WinForms、WinUI | 无，在 Windows 上编译 |
| Linux GTK 3、GTK 4 | 系统的 GTK 运行库 |
| Android | `dotnet workload install android`，JDK 和 Android SDK |
| iOS、macOS | 一台 Mac，Xcode，`dotnet workload install ios macos` |
| 浏览器 | `dotnet workload install wasm-tools` |
| 鸿蒙（预览） | DevEco Studio |

各平台的最低系统和验证情况见[支持的平台](supported-platforms.md)。

## 建一个应用

```powershell
dotnet new install MicroSugar.Mxui.Templates::1.0.0-rc.5
dotnet new mxui.single -n MyApp
cd MyApp
dotnet run
```

默认只包含当前电脑的平台：Windows 上是 WinForms，Mac 上是 macOS，其他是 GTK 3。要多个平台就重复写 `--platform`：

```powershell
dotnet new mxui.single -n MyApp --platform winforms --platform android --platform wasm
```

常用选项：

| 选项 | 作用 |
|---|---|
| `--platform` | `winforms`、`winui`、`gtk`、`gtk4`、`android`、`ios`、`macos`、`wasm`、`harmonyos`、`linuxdrm`；`all` 是除鸿蒙和 `linuxdrm` 以外的八个 |
| `--backend nativegpu` | 用平台自己的 GPU 接口绘制，默认是软件绘制 |
| `--markup csharp` | 用 C# 写布局，不用标记文件 |

想让每个平台各有一个工程，用 `dotnet new mxui.multi`。

## 工程里有什么

| 文件 | 作用 |
|---|---|
| `App.cs` | 应用的入口，在这里选主题、注册服务 |
| `MainWindow.cs` | 主窗口 |
| `Views/MainView.mxaml` | 界面 |
| `ViewModels/MainViewModel.cs` | 数据和命令 |
| `Platforms/<平台>` | 只属于这个平台的代码和清单文件，只有选中的平台会编译 |
| `Mxui.Platform.props` | 选了哪些平台、用什么方式绘制 |

## 改一下界面

`Views/MainView.mxaml` 里的界面绑定到 `MainViewModel`，写法接近 WPF 和 Avalonia：

```xml
<DrawingStack Spacing="16" Margin="24">
  <DrawingTextBlock Text="{Binding CountText}" />
  <DrawingButton Content="Increment" Command="{Binding IncrementCommand}" />
</DrawingStack>
```

标记在编译时检查，绑定写错会在编译时报错。

## 选平台和绘制方式

工程里包含多个平台时，用 `MxuiPlatform` 选要编译哪一个。下面的例子要求新建时带上 `--platform android --platform winui`：

```powershell
dotnet build -p:MxuiPlatform=Android
dotnet run -p:MxuiPlatform=WinUI -p:MxuiRenderMode=NativeGpu
```

选了工程里没有的平台，编译会报 `MXUISDK003`。怎样给已有的工程加平台，见工程里的 README。

在 Visual Studio 里，直接在平台下拉框里选。

## 接下来

- 从 WPF 迁移过来：WPF 迁移对照
- 样式和主题：样式语法、控件主题
- 窗口、文件对话框、剪贴板和拖放：窗口管理、文件对话框、数据传输
- 从预览版升级：[升级说明](migration-to-1.0.0-rc.1.md)
