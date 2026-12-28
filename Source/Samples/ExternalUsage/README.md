# 外部应用回归

用 Python 3.10+ 和已安装的 .NET 10 运行时、.NET 10 或 11 SDK，在仓库根目录执行一次即可。把路径和版本换成待验的本地平铺 Feed 及其版本。

```sh
python3 Source/Samples/ExternalUsage/verify.py /path/to/feed 0.1.0-dev.1
```

Feed 应含 Mxui.Sdk、MicroSugar.Mxui.Drawing.Style.Compiler、Mxui.Core、Mxui.Render、Mxui.DrawControls、Mxui.DrawControls.Styles 和 Mxui.SkiaRender。SDK 版本不同时另传 --sdk。公共依赖可由 NuGet.org 还原。每次复制到新的临时目录，逐个核对还原包和 Feed 的 SHA-256。若已缓存同名不同内容的包，请使用新版本或隔离的 NUGET_PACKAGES。

GTK3 仅作 SDK 的可移植 net10.0 配置。禁用自动桥引用，不启动 GTK，不需要桌面。用 Skia CPU 会话和公开的排版接口检查动画回调、帧内重新测量、绘制、离屏快照及字体查询。首次离屏预量发生在绘制会话建立前，单独检查快照绘制及快照后的排版。选区像素检查输出系统字体匹配，回退字体的结果不能作为 Windows Consolas 的证明。

133 份输入包含兼容层用例和 132 个生成的场景。冷构建从还原和包比对完成后开始计时，保留操作系统和 NuGet 缓存。编译器峰值取批处理子进程的最大驻留集，Windows 用峰值工作集。若发布检查已有预算，可加 --max-seconds 和 --max-mib。未给预算时只记录数据。编译、文件数、峰值采集、行为断言或指定预算任一失败都会返回非零。
