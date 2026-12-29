# Mxui Wasm 示例图标

`favicon.svg`、`favicon-16.svg` 是 Mxui 自己的品牌图，用于浏览器标签。两个示例的 Web App Manifest 使用同一套品牌图的 `mxui-app-icon-1024.svg` 生成的 192 × 192 和 512 × 512 PNG。设计资源沿用随附的 MIT 许可。

```sh
rsvg-convert --width 192 --height 192 --output mxui-app-192.png mxui-app-icon-1024.svg
rsvg-convert --width 512 --height 512 --output mxui-app-512.png mxui-app-icon-1024.svg
```

Sample.Wasm 和 SingleProject Gallery 均从 [SampleCore 的共享托盘 PNG](../../Sample/SampleCore/Assets/mxui-tray.png) 发布 `assets/mxui-tray.png`。Wasm 应用级托盘通过浏览器通知使用该图标。
