# 支持的平台

适用于 `1.0.0-rc.5`。这里写明每个平台的最低版本，以及我们实际验证过什么、没有验证过什么。

## 要求

编译需要 .NET SDK 10.0.4xx 或 11，应用以 .NET 10 为目标。

| 平台 | 最低系统 | 目标框架 | GPU 绘制 |
|---|---|---|---|
| WinForms | Windows 10 1607 | `net10.0-windows` | Direct2D |
| WinUI 3 | Windows 10 1809 | `net10.0-windows10.0.19041.0` | Win2D |
| Linux GTK 3 | GTK 3.22 | `net10.0` | OpenGL |
| Linux GTK 4 | GTK 4.12 | `net10.0` | OpenGL |
| macOS | 14.0 | `net10.0-macos` | Metal |
| iOS、iPadOS | 15.0 | `net10.0-ios` | Metal |
| Android | 7.0（API 24） | `net10.0-android` | OpenGL ES |
| 浏览器 | 支持 WebAssembly 异常处理和 SIMD | `net10.0-browser` | WebGL 2 |
| 鸿蒙（预览） | HarmonyOS 5.0（API 12） | `net10.0` | OpenGL ES |

所有平台都能用软件绘制，不需要 GPU。

**最低版本来自编译设置、系统要求或用到的系统接口，多数没有在那个版本上运行过。** 下表写明实际跑过的版本。

## 验证过什么

| 平台 | 实际验证 | 没有验证 |
|---|---|---|
| Windows | Windows 11，x64，真实窗口；一台 60 Hz 笔记本 | Windows 10、ARM64、x86、高刷新率屏幕、两块缩放不同的屏幕 |
| Linux X11 | Ubuntu 24.04 ARM64（NVIDIA），Ubuntu 26.04 x64（Intel） | AMD 显卡 |
| Linux Wayland | 嵌套会话，100% 和 200% 缩放 | 实体显示器上的完整交互、系统输入法 |
| macOS | Apple Silicon，真实窗口 | macOS 14.0、Intel Mac；实体键盘首次点入输入框后的第一个按键 |
| iOS、iPadOS | iOS 17.0、26.0 和 27.2 的模拟器 | 实体 iPhone、iPad；iOS 15、16 |
| Android | API 36 模拟器，包括折叠屏；API 24 模拟器能启动，滚动和输入正常 | 实体手机 |
| 浏览器 | Chromium 151 较完整；Firefox、Edge、Safari 部分功能 | 各浏览器的最低版本；Firefox 和 Safari 的全部绘制方式 |
| 鸿蒙 | 模拟器（API 13、26）；一台 Pura 70 的绘制和动画 | API 12；Mate XT、Pura X 等折叠屏实机 |

## 支持的含义

- 上面的平台都接受问题报告。“没有验证”的组合可能能用，出了问题我们会尽力处理，但不保证在下一个版本修好。
- 基座的公开接口从 `1.0.0` 起不做破坏兼容的改动。
- 鸿蒙的包和各个扩展包，接口在 `1.0.0` 之前仍可能变化。蓝牙的包还没有与真实设备连接过。

如果你在表中没有验证的环境里跑通了，欢迎开 issue 告诉我们。
