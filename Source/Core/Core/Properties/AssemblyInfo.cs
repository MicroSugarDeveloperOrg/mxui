using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Mxui.Headless")]
[assembly: InternalsVisibleTo("Mxui.Controls")]
[assembly: InternalsVisibleTo("Mxui.DrawControls")]
[assembly: InternalsVisibleTo("Mxui.Render")]
[assembly: InternalsVisibleTo("Mxui.Imaging")]
[assembly: InternalsVisibleTo("Mxui.Render.Direct2D")]
[assembly: InternalsVisibleTo("Mxui.Render.Win2D")]
[assembly: InternalsVisibleTo("Mxui.WinUI.Render")]
[assembly: InternalsVisibleTo("Mxui.GTK.Render")]
[assembly: InternalsVisibleTo("Mxui.GTK4.Render")]
[assembly: InternalsVisibleTo("Mxui.Android.Render")]
[assembly: InternalsVisibleTo("Mxui.HarmonyOS")]
[assembly: InternalsVisibleTo("Mxui.HarmonyOS.Render")]
[assembly: InternalsVisibleTo("Mxui.WinForms.Render")]
[assembly: InternalsVisibleTo("Mxui.GTK4")]
[assembly: InternalsVisibleTo("Mxui.Android")]
[assembly: InternalsVisibleTo("Mxui.GTK")]
[assembly: InternalsVisibleTo("Mxui.WinForms")]
[assembly: InternalsVisibleTo("Mxui.WinUI")]
[assembly: InternalsVisibleTo("Mxui.macOS")]
[assembly: InternalsVisibleTo("Mxui.macOS.Render")]
[assembly: InternalsVisibleTo("Mxui.iOS.Render")]

// 测试程序集需要直接写 MxuiApplication.SharedApplication 来装配一个最小应用上下文
//（MxObject 的构造函数强制要求能解析出 Handler，而真实 Handler 全在平台桥接里，
//  Core 层测试拿不到）。见 Source/Tests/Core.ContractTests/TestAppContext.cs。
[assembly: InternalsVisibleTo("Core.ContractTests")]
[assembly: InternalsVisibleTo("WinForms.Render.Tests")]

[assembly: InternalsVisibleTo("Mxui.DrawControls.TreeDataGrid")]

[assembly: InternalsVisibleTo("Mxui.iOS")]
[assembly: InternalsVisibleTo("Mxui.Wasm")]
