using System.Runtime.Versioning;

// Sample.GTK4 是 Linux 专用示例（GirCore + WebKitGTK 都需要 Linux 原生库）。
// 与 Mxui.GTK4.WebView 子桥的 AssemblyInfo.cs 同理：这是声明，不是抑制。
// 参考 Mxui.GTK4 主桥不触发 CA1416 是因为 GirCore.Gtk-4.0 的分析器认为 Gtk 在所有平台上可用；
// 而 WebKitGTK 6.0 的类型被标注为 Linux-only，引用它的子桥就把这条事实传了过来。
[assembly: SupportedOSPlatform("linux")]