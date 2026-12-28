# Message 全局提示

`DrawingMessage` 是非模态的自绘反馈控件。默认 Ant Design 模板在场景顶部居中显示，支持 Information、Success、Warning、Error、Loading 五种状态，以及亮暗主题、加载指示和堆叠位移动画。

## 场景入口

在场景挂载后，从 UI 线程调用：

```csharp
var messages = DrawingMessages.For(button); // 或 scene.Messages
messages.Success("保存成功");
messages.Warning("请检查输入", TimeSpan.FromSeconds(5));

var loading = messages.Loading("正在处理…", TimeSpan.Zero, "save");
var completion = loading.Completion;
// 操作结束后，在 UI 线程更新相同 key。
messages.Success("处理完成", key: "save");
// completion 在更新后的提示关闭或销毁时完成。
```

“全局”指当前 DrawingScene 的覆盖层，不跨窗口或场景。入口没有静态宿主、后台计时器或独立原生窗口。未挂载的场景不能显示提示。

- 默认持续 3 秒；Duration 为零时持续显示。
- 鼠标悬停或焦点位于提示内容中时暂停计时，可用 PauseOnHover 关闭此策略。
- 相同 key 更新原控件的内容、状态和持续时间，保留模板及 Completion，并重新开始计时。
- `messages.MaxCount = 3` 限制数量，超出时关闭最早创建的提示；零表示不限制。
- `messages.Destroy("save")` 按 key 清除，`DestroyAll()` 清除当前场景的全部提示。
- `messages.Duration` 配置后续提示的默认时长；`messages.Top` 覆盖后续提示的顶部偏移。
- 服务创建的提示由服务持有；关闭时释放控件及订阅。场景销毁会清理所有提示并完成等待任务。

## 第三方模板

功能与布局位于 DrawControls，接口及 MessageKind 位于 Core。使用方可只引用 DrawControls 并提供自己的 DrawingControlTheme / DrawingControlTemplate，不需要引用 DrawControls.Styles。

```csharp
scene.Resources[typeof(DrawingMessage)] = new DrawingControlTheme(
    typeof(DrawingMessage),
    template: new DrawingControlTemplate(
        _ => new DrawingContentPresenter(),
        context => context.PresentContent((DrawingContentPresenter)context.Root)));
```

`DrawingMessageIndicator` 是可选的通用矢量部件，其尺寸、颜色和动画开关由模板指定。控件不会强制加载该部件。Top、StackSpacing、ViewportMargin 也是可设置的布局属性；需要不同布局时，可继承 DrawingMessage 并重写 PlaceInViewport。直接创建的 DrawingMessage 使用 Show(target) 挂载，所有权由调用方负责。

Ant Design 专用的颜色、尺寸、内容模板、阴影和进场/堆叠动效在 DrawControls.Styles 中。更换模板会撤销旧模板的订阅和动画，减少动态效果的偏好会停止加载动画。
