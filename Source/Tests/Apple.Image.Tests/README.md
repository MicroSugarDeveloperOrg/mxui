# Apple 原生图片像素回归

在 macOS 安装匹配 Xcode 的 .NET Apple workload 后，从仓库根运行：

```sh
node Scripts/verify-apple-image-pixels.mjs
```

脚本按本机架构构建原生宿主，运行与 macOS.Render.Tests 共用的像素测试。覆盖直接图片与 ImageBrush 的上下方向、裁剪、2× 缩放及居中镜像平铺，也检查位图复用后的透明像素和已提交帧。日志和结构化结果写入 `TestResults/apple-image-pixels`，已接入 macOS CI 作业。

这是离屏原生像素断言，不代替正常 Gallery、性能或读屏验收。通用 dotnet vstest 宿主不初始化 Apple runtime，不能用它运行 Quartz 断言；须使用这里的原生可执行宿主。iOS.NativeInput.Tests 复用相同测试。

可通过 `MXUI_APPLE_IMAGE_RESULTS` 改结果目录；本机 SDK 特殊配置通过 `MXUI_APPLE_IMAGE_BUILD_PROPERTIES` 的 JSON 数组传入 `-p:` 参数，CI 默认不覆盖版本。
