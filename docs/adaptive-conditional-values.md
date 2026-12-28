# 条件选择

同一套控件可以按平台、设备形态、交互偏好和可用宽度选择不同的属性值、资源或模板。不需要为移动端和桌面端分别创建控件。

## 选择维度

| 维度 | 类型／值 | 含义 |
|---|---|---|
| 平台 | `AdaptivePlatform`：Windows、Linux、MacOS、Android、IOS、Browser、HarmonyOS | 当前应用使用的平台。GTK／GTK4 根据运行 OS 确定，Browser 不冒充桌面 OS。 |
| 设备形态 | `AdaptiveIdiom`：Phone、Tablet、Desktop、TV | 观察到的或由应用指定的呈现形态。窄窗口不自动等同手机。 |
| 交互偏好 | `AdaptiveInteraction`：Pointer、Touch | 当前呈现策略的偏好，不限制实际可接收的输入类型。 |
| 容器宽度 | `Adaptive.ViewportWidth`：可空 double | 绘图宿主实际分配到的逻辑宽度，也允许显式局部覆盖；与 DPI、屏幕像素、控件自身 DesiredSize 无关。 |

前三种枚举都有 `Unknown`。没有观察到的事实保持 Unknown，表达式使用 `Default`；不提供 `Unknown=` 分支。`Host` 另外记录 WinForms、WinUI、GTK、GTK4、Wasm 等 UI 桥名称，不参与 OS 判断。

## 在 MXAML 中使用

```xml
<DrawingStack xmlns="urn:mxui:drawing"
              xmlns:ui="using:MicroSugar.Mxui"
              ui:Adaptive.ViewportWidth="640"
              Spacing="{OnWidth Breakpoint=600, Default=8, Below=4, AtOrAbove=12}">
  <DrawingBorder Padding="{OnIdiom Default=8, Phone='12,16', Tablet=20}">
    <DrawingTextBlock
        Text="{OnPlatform Default='默认', Android='Android', IOS='iOS', Browser='浏览器'}"
        FontSize="{OnInteraction Default=14, Touch=18}" />
  </DrawingBorder>
</DrawingStack>
```

- 每个表达式必须有 `Default`。键名区分大小写。重复键、拼写错误和无效目标值在构建时报告。
- `OnWidth` 的 Breakpoint 必须是有限正数；Below 为 `<`，AtOrAbove 为 `>=`。宽度未知时使用 Default，已知的零宽度可以命中 Below。
- 条件支持普通自绘属性、模板属性、Style／ControlTheme Setter，以及混合 MXAML 中注册了 BindableProperty 的原生属性。目标类型从编译元数据推导，第三方控件已注册的属性同样可用。纯 CLR 属性不支持实时条件，会明确报错。
- VS 和 VS Code 的语言服务提供表达式、分支键和目标类型值的补全。

资源引用在选择之后才求值：

```xml
<Setter Property="Template"
        Value="{OnIdiom Default={StaticResource desktopTemplate}, Phone={StaticResource phoneTemplate}}" />
```

自绘控件支持 StaticResource／DynamicResource、字符串键和 `x:Type` 键，使用现有的资源作用域与主题。原生控件和混合页面中的资源表达式需要可选的 `Mxui.Markups`，静态查找支持目标、祖先和应用；原生动态资源还要求宿主提供 `IResourceObservable`，缺少时显式报错。

条件分支不接受 Binding 或嵌套条件。需要同时判断多个维度时，使用下面的 C# 写法。

## 在 C# 中组合条件

```csharp
Adaptive.SetIdiom(container, AdaptiveIdiom.Tablet);
Adaptive.SetViewportWidth(container, 640); // 可选的局部覆盖；普通DrawingContentView无需手动提供
container.ClearValue(Adaptive.IdiomProperty);

var padding = new AdaptiveValue<Thickness>(() => new Thickness(8),
    new AdaptiveCase<Thickness>(
        new AdaptiveCondition(idiom: AdaptiveIdiom.Tablet,
                              interaction: AdaptiveInteraction.Touch,
                              minWidth: 600),
        () => new Thickness(16)));
BindableValueSubscription.ApplyLocal(border, DrawingBorder.PaddingProperty, padding);
```

单个 `AdaptiveCondition` 内的条件要同时满足，多个 Case 按声明顺序选择第一个匹配项；宽度范围是 `[minWidth,maxWidth)`。这个声明可以通过 `BindableValueSubscription.ApplyLocal`、模板工厂或 Style Setter 应用，不另设绑定优先级。

同一分支内，无关的环境变化不会重复创建值；切出再切回会重新求值。切换、释放或替换声明时自动解除旧订阅。返回的资源是借用值，不会自动 Dispose。工厂失败时不保留旧分支的值，后续通知会重试。

## 环境从哪里来

平台入口的 `UseWinForms`／`UseWinUI`／GTK／GTK4／Android／iOS／macOS／Wasm／鸿蒙注册会设置平台和 Host，并提供默认的环境来源。

| 平台入口 | 默认设备形态／交互来源 | 说明 |
|---|---|---|
| WinForms、WinUI、GTK3、GTK4、macOS | 桌面宿主设为 `Desktop`；交互偏好保持 Unknown | 不根据触摸能力或鼠标的存在猜测用户偏好；GTK 的 OS 由运行平台决定。 |
| Android | Configuration 的 TV 类型、SmallestScreenWidthDp 区分 TV／Tablet／Phone | 旋转或配置变化时重新观察。未取到可靠配置时保持 Unknown。 |
| iOS | UIKit 的设备 idiom | 初始化时观察，在应用恢复或窗口激活时刷新；不把 compact size class 或小窗口当作手机，不推断交互偏好。 |
| 鸿蒙 | 系统的设备类型，折叠屏完全展开时算 Tablet | 二合一设备算 Desktop。 |
| Web/Wasm | `matchMedia('(pointer: fine/coarse)')` 的主输入偏好 | 监听偏好变化并在退出时解绑；不从 UA、`maxTouchPoints` 或窄窗口推断 Phone／Tablet。 |

### 由应用指定

```csharp
protected override void OnConfigureApplication(ApplicationBuilder builder)
{
    builder.UseAdaptivePresentation(options =>
    {
        options.Idiom = AdaptiveIdiom.Tablet;
        options.Interaction = AdaptiveInteraction.Touch;
    });
}
```

`UseAdaptivePresentation` 也可以放在平台入口；入口的显式配置优先于 Application 的默认配置。配置在 Build 时冻结，每个应用独立持有环境，配置变化不会改写应用的显式覆盖，也不改变宿主的真实能力。读取当前环境：

```csharp
var environment = AdaptiveEnvironment.ForApplication(application);
var snapshot = environment.Current;
```

需要实时变化时，由 `options.SourceFactory` 提供 `IAdaptiveEnvironment`。框架自带手动来源 `AdaptiveEnvironment`，在创建它的 UI 线程上调用 `Update(snapshot)` 发布完整快照；相同值不重复通知。自己实现的来源也必须在 UI 线程发布 Changed，并由提供者负责释放。需要原生资源的来源使用 `IApplicationInitializationProvider` 在应用初始化时获取，不能在配置阶段创建。

`DrawingScene(application)` 使用指定应用的环境，不受另一个 SharedApplication 影响。目标没有局部环境或场景作用域时使用 SharedApplication；没有应用时得到只读的 Unknown。

## 宽度和局部覆盖

`DrawingContentView` 把外部分配到的逻辑宽度自动发布给它的内容，应用不需要转发窗口大小。所有平台以及软件、原生 GPU、Skia、DOM 等绘制模式的行为相同。

- 首次分配之前宽度未知；实际分配为零则是已知的零。
- 宽度不来自内容自身的 Width 或 DesiredSize，不会形成测量循环。
- 布局过程中又改变宽度时，只处理最新的请求；连续 32 次仍不稳定会报告诊断。
- 卸载时撤回宽度；同一原生表面重新挂载时恢复最近一次实际分配。
- 内容不是 `BindableObject` 时不提供此能力。

`Adaptive.Environment`、`Platform`、`Idiom`、`Interaction`、`ViewportWidth` 是可继承的附加属性，可以在局部布局上设置，也可以使用对应的 Get／Set 方法。局部非空值覆盖来源；局部 null 阻断该属性的继承并使用应用回退（宽度则为未知）；`ClearValue` 才恢复祖先的值。

## 与软键盘的关系

条件选择不负责软键盘的显示、隐藏、焦点或原生能力。自动显示软键盘由 `UseDrawingSoftKeyboard` 的 AutoShow（默认 false）控制，失焦时隐藏由 `DrawingSoftKeyboard.AutoHideOnFocusLost`（默认 true）控制。

自动显示依据的是硬件键盘是否存在，以及 WindowEnvironment 报告的系统面板状态，不使用 AdaptiveIdiom 或 OnWidth 猜测。只有硬件键盘为 Absent 且系统面板明确隐藏时才自动显示；Unknown 或 null 时不自动显示。它不会为纯原生窗口自动创建绘图宿主。用法见[软键盘](drawing-soft-keyboard.md)。

## 限制

- 没有观察到的事实使用 Default，框架不虚构屏幕、设备或系统输入面板能力。
- 没有对应的 CSS 媒体查询语法。
- 生成的是强类型代码，不使用运行期反射，也不依赖 Hot Reload。
