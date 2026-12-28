# macOS 普通窗口回收回归

探针通过 AppKit 显示并关闭独立的普通窗口，然后在保持应用运行的情况下检查窗口、原生包装、绘图视图、场景及文字元素的弱引用。通过时退出状态为零。

```sh
dotnet build Source/Tests/macOS.WindowLifecycle.Tests -c Release -r osx-arm64
Binary/test/macOS.WindowLifecycle.Tests/Release/net10.0-macos/osx-arm64/macOS.WindowLifecycle.Tests.app/Contents/MacOS/macOS.WindowLifecycle.Tests
```

## 模态窗口

在已登录的图形桌面运行同一 Release 可执行文件。传入 `--dialogs` 验证两层等待、应用级和归属范围、菜单、输入、焦点与关闭顺序。测试会激活自己的窗口，最后隐藏自身检查前台应用未发生变化。传入 `--dialogs --quit` 单独验证等待中退出，须看到 `PASS Cmd+Q` 且进程正常退出。两次均使用应用内的 AppKit 事件，不移动鼠标。
