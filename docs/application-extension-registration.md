# 在 Application 和平台入口中注册功能

应用功能通过 `ApplicationBuilder` 的 `Use…` 扩展注册。平台级能力在平台入口注册；与平台无关的自绘扩展、主题和应用服务，默认在共享 App 内注册。两处使用同一套扩展方法。

```csharp
protected override void OnConfigureApplication(ApplicationBuilder builder)
{
    base.OnConfigureApplication(builder);
    builder.UseAntDesignTheme()
        .UseDocking().UseAntDesignDocking()
        .UseNodeEditor().UseAntDesignNodeEditor()
        .UsePropertyEditing().UseAntDesignPropertyEditing()
        .UsePersistence().UseCommands();
}
```

## 分工

| 位置 | 注册的内容 |
| --- | --- |
| 共享 App 的 `OnConfigureApplication` | 主题、自绘扩展、应用服务 |
| 平台入口 | `UseWinForms`、`UseGTK`、`UseGTK4`、`UseAndroid` 等平台组合，原生控件映射、生命周期、Dispatcher、Render/GPU/Skia/Vulkan、系统打印与存储后端 |

共享 App 不引用平台桥。Docking 使用已有的窗口服务协调浮动窗口，不自行登记某个平台的原生 Window handler。

## 执行顺序

`Build` 为应用创建新的配置，先执行 App 的 `OnConfigureApplication`，再执行入口的 `UseExtension` 回调，最后由 `Compile` 冻结。因此入口可以替换应用的默认选项。

重复 `Build` 不共享配置实例、主题或运行服务。配置阶段不创建页面、原生窗口或 GPU 设备。

## 主题

`DrawControls.Styles` 提供 `UseAntDesignTheme(seed, algorithm)`。`app.GetAntDesignTheme()` 取得该应用实际使用的主题，修改它的 Seed 会更新整个应用的明暗配色。

第三方主题用命名样式注册：

```csharp
builder.UseDrawingStyles(options => options.Register("vendor.theme", app => new VendorTheme()));
```

- 工厂应返回应用独立的可变主题对象。
- 同一名称重复注册时，最后的工厂生效，样式只添加一次。
- 基础主题与扩展主题保持声明顺序。Docking、NodeEditor、PropertyEditing、Pivot 的主题 `Use` 入口也使用命名样式，因此入口新增的第三方主题在应用默认主题之后生效。
- 也可以直接写 `Styles.Add(new AntDesignTheme())`，但这样添加的主题不能按名称查询。
- 使用单个控件不需要 `Use`。
