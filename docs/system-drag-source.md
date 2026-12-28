# 系统拖出与拖拽预览

用户可以把选中的文字、节点或笔迹从 Mxui 窗口拖到另一个窗口或其他应用。拖出总是**复制**，不会删除源内容。

节点和笔迹控件在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 中。数据格式见[剪贴板和拖放的多格式数据](data-transfer.md)。

## 启用

平台入口的 `Use…` 已包含拖放，也可以单独调用 `UseDragDrop`。然后在场景上设置修饰键：

```csharp
var scene = new DrawingScene {
    SelectionDragModifiers = MicroSugar.Mxui.Input.ModifierKeys.Alt
};
// DrawingContentView 承载时自动绑定当前应用的平台拖出服务。
bool available = app.DragDrop.CanStartSystemDrag();

// 如业务只需原有同场景拖放：
scene.SystemDragEnabled = false;
```

`SelectionDragModifiers` 默认是 `null`，不占用选择、移动节点、连线和书写的手势。启用后：

- 桌面：先选择内容，再按住修饰键拖动。
- Android、iOS：长按已有的选区拖出。选区在按下时记录，不会因为按下而丢失。

目标必须接受对应的格式。例如把节点拖到普通文本框，只会得到包里的文字。

`SystemDragFinished` 在拖动结束时触发，`IsSystemDragging` 表示系统拖动正在进行。

**系统报告“复制成功”，只表示目标接受了操作**，不保证对方已经处理完数据。

## 哪些内容可以拖出

| 来源 | 内容 |
| --- | --- |
| 富文本、可选择的 `DrawingTextBlock` | 纯文本、HTML、RTF 和框架富文本 |
| 节点 | 选中的节点和它们之间的连线 |
| 笔迹 | 样式和全部采样点 |
| 文件 | 由 `SystemDragFilesFactory` 显式附加，见[文件和 URI 导入](file-uri-import.md#发布和拖出文件) |

密码框禁止拖出，只读文字可以拖出，禁用或已移除的控件不能开始拖动。控件可以实现 `IDrawingDataExportPolicy` 决定是否允许。已经交给系统的数据不能收回。

放到 Mxui 的控件上时，遵守目标的容量和规则，节点和笔迹重新生成 ID，一次撤销即可还原。

## 预览

```csharp
scene.DragPreviewFactory = (source, data) => new DrawingDragPreview {
    Content = "复制所选内容", Width = 180, Height = 40
};
scene.SystemDragPreviewFactory = (source, data) => new SystemDragPreview(
    "复制所选内容", foreground: Colors.White, background: Colors.Blue);
```

- 场景内拖动时显示 `DrawingDragPreview`，最大 320×80 DIP。可以替换它的 ControlTheme、Template 或 ContentTemplate，也可以用 `DragPreviewFactory` 提供。工厂每次都要返回一个新的、未挂载的控件。预览不接收点击和焦点，拖动结束后自动释放。
- 拖到其他窗口时，系统图标只使用模板中的文字和纯色的前景、背景、边框，**不是模板的完整截图**。需要图片或复杂的预览时，用 `SystemDragPreviewFactory` 提供，图片为 RGBA，最大 1024×1024 像素。

框架不会为预览截取画面或回读 GPU 内容。

## 平台差异

| 平台 | 系统拖放 | 说明 |
| --- | --- | --- |
| WinForms | `Control.DoDragDrop` | 预览按源窗口的 DPI 创建 |
| WinUI | `StartDragAsync` | |
| GTK3、GTK4 | GTK 的拖放源 | 目标只接收注册过的格式 |
| Android | `StartDragAndDrop`，API 24 及以上 | 数据最多 512 KiB；不需要在 Activity 中转发 |
| iOS | `UIDragInteraction` | 跨应用手势由系统决定；目标只接收注册过的格式 |
| macOS | `BeginDraggingSession` | 目标只接收注册过的格式 |
| Wasm | HTML5 拖放 | 见下文 |

浏览器的拖放只传字符串。纯文本、HTML 和 RTF 可以与其他应用互通；二进制内容放在 `application/vnd.mxui.transfer+json` 里，**只有 Mxui 的浏览器窗口能识别**。移动浏览器能否跨窗口拖动取决于浏览器和系统。

数据包最多 32 种格式、16 MiB，文件另有自己的上限。源控件释放时会取消拖动；iOS 和 macOS 上已经由系统接管的拖动会继续到结束。

不支持移动（对方确认后删除源内容），也不支持一次拖出多个互相独立的项目。

## 给平台桥的开发者

- `ISystemDragSourceProvider` 是可选能力，返回一个绑定租约。只支持拖入的 `IDragDropProvider` 不用实现它。绑定、解绑和原生回调都在 UI 线程上。
- `ISystemDragSource` 按场景的 DIP 坐标准备 `SystemDragRequest`，并接收开始和完成的通知。修饰键为 `null` 专用于原生长按。
- `SystemDragRequest` 包含唯一 ID、数据包、预览和可选的文件租约，只提供复制。
- `SystemDragSourceSession` 管理一个等待中或进行中的请求。开始失败或取消时清理，完成最多通知一次，异常不会越过原生回调。
- `DrawingContentViewHandler` 在绑定输入之前装配拖出源，断开时先释放拖出源，再释放输入和绘制宿主。

## 参考

- [WinForms 拖动图像](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.control.dodragdrop?view=windowsdesktop-10.0)
- [GTK3 拖动图标](https://docs.gtk.org/gtk3/func.drag_set_icon_widget.html)、[GTK4 拖放](https://docs.gtk.org/gtk4/drag-and-drop.html)
- [AppKit 拖动会话](https://developer.apple.com/documentation/appkit/nsview/begindraggingsession(with:event:source:))
