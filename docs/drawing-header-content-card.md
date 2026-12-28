# HeaderContentControl 与 Ant Design Card 样式

`DrawingHeaderContentControl` 是带标题、附加区、封面和页脚的内容控件，接口为 `IDrawingHeaderContentControl`。默认主题把它显示为卡片，设计参考 [Ant Design Card](https://ant.design/components/card/)；没有单独的 Card 控件。

## 通用控件

继承 `DrawingContentControl`，具有它的 `Content`、`ContentTemplate`、`Padding`、内容对齐和资源/绑定机制。此外有四个独立区域：

| 数据 | 模板 | 默认模板部件 |
| --- | --- | --- |
| Header | HeaderTemplate | PART_HeaderPresenter |
| HeaderExtra | HeaderExtraTemplate | PART_HeaderExtraPresenter |
| Cover | CoverTemplate | PART_CoverPresenter |
| Footer | FooterTemplate | PART_FooterPresenter |
| Content（继承） | ContentTemplate（继承） | PART_ContentPresenter |

这些属性均可绑定，模板收到原始数据对象；模板根的 DataContext 保留原始模型。模板中的业务操作直接绑定 `ICommand`，并遵守 `CanExecute`。容器本身不截获内容按钮的输入，也不附加展开、选择或点击行为。

`HasHeader`、`HasHeaderExtra`、`HasHeaderArea`、`HasCover`、`HasFooter` 是派生只读可绑定状态。有模板而数据为 null 时仍视为存在，允许模板自行绘制空状态。标题与附加区均为空时默认主题隐藏整个标题栏。

```csharp
var group = new DrawingHeaderContentControl
{
    Header = "账户资料",
    HeaderExtra = viewModel,
    HeaderExtraTemplate = new DrawingDataTemplate(data =>
        new DrawingButton { Content = "编辑", Command = ((AccountViewModel)data!).Edit }),
    Content = viewModel,
    ContentTemplate = accountTemplate
};
```

会变化的业务属性通过 `TypedBinding` 接入模板，不反射读取模型属性。页脚可以放 `DrawingSpace`、`DrawingItemsControl` 等集合控件；Tabs、网格、头像和说明同样由其他控件组合，不在通用容器中重复定义数据集合与选择逻辑。

## Core、Presenter 与生命周期

Core 定义区域契约和模板作用域 context；DrawControls 实现借用对象的逻辑归属、通用投影与布局。`DrawingHeaderContentPresenter` 通过 `Attach` 接入指定区域，读取配套数据与模板，`Clear` 在撤销借用视觉对象的逻辑归属前释放其投影，`Synchronize` 刷新。租约随模板退休，旧 context 变为 inactive 并释放宿主引用。

控件只接受新的、未挂载的视觉对象，同一视觉对象不能同时放进两个区域。移除内容、替换模板及释放容器时分离借用对象，不 Dispose 调用方传入的视觉对象或 ViewModel；模板工厂生成的视觉树由框架释放。已被调用方 Dispose 的区域视觉对象会从对应属性中清除。

`DrawingHeaderContentLayout` 提供 Header、Cover、Content、Footer、Decoration 的可选通用插槽布局；它不读取任何 Ant Design 资源。标题栏内部可直接使用 `DrawingGrid` 等通用布局。第三方可只提供模板，使用 Core Presenter，也可以实现 `IDrawingHeaderContentPresenter` 自行呈现相应区域，无需引用 DrawControls.Styles。

为支持同一个宿主的多个独立区域，`DrawingContentPresenter` 提供受保护的 `PresentationContent`、`PresentationTemplate` 和刷新扩展点。默认路径读取 Owner/Content/ContentTemplate。

## Card 样式

默认 `UseAntDesignTheme()` 为通用控件提供 Card 外观。外观设置由 Styles 中的 `CardAssist` 附加属性提供，通用控件不依赖这些类型。

```csharp
CardAssist.SetSize(group, CardSize.Small);
CardAssist.SetVariant(group, CardVariant.Borderless);
CardAssist.SetIsHoverable(group, true);
// 也可对 CardAssist.IsLoadingProperty 使用 TypedBinding。
```

- Size：Medium/Small。正文 padding 为 24/12；标题栏最小高度 56/38；标题字号 16/14。默认圆角 8，正文 14。
- Variant：Outlined/Borderless；无边框保留标题分隔线和轻阴影。
- IsInner：内嵌容器标题背景与紧凑标题栏。
- IsHoverable：鼠标进入整张卡片时加强阴影，使用 200 ms 主题动效。
- IsLoading：正文区域显示加载骨架，保留原始内容与绑定；标题、封面和页脚照常显示。骨架不可命中，隐藏正文中的按钮不会接收指针输入。
- HeaderExtra 按逻辑末端排列，支持 RTL；默认普通文字标题采用省略号。复杂标题可以通过 HeaderTemplate 完全自定义。

Card 的 `AntDesignCardBorder` 在模板作用域内批量提交外观贡献，遵守属性优先级，应用本地 Padding、边框和部件值仍优先。更换模板、卸载和 Dispose 时清除贡献与输入观察；不向通用控件写入强制本地外观值。

阴影使用轻量矢量轮廓近似，避免引入平台专属模糊能力。加载骨架只使用场景共享帧时钟，没有私有定时器；阴影过渡与骨架均服从全局 `DrawingAnimationsEnabled`、场景策略和 reduced motion。关闭动效时骨架保持静态，有限过渡立即到达目标，释放帧工作。

## 示例

共享示例「容器 / HeaderContentControl 卡片」，源码 `RenderSampleHeaderContent.cs`。包含标准、Small、无边框、可悬浮、封面、页脚命令集合、加载、嵌套和自定义标题模板。标题、正文、加载和尺寸由普通 ViewModel 驱动，操作使用命令。
