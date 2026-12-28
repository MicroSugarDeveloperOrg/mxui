# 主题算法

主题算法从少量种子值（例如一个主色）计算出整套明暗配色。可以给 Ant Design 主题换主色，也可以编写自己的算法和主题。

## 更换 Ant Design 主色

```csharp
var theme = new AntDesignTheme(new AntDesignSeed(Color.FromHtml("#722ed1")));
application.Styles.Add(theme);
theme.Seed = theme.Seed.WithPrimary(Color.FromHtml("#fa8c16"));
theme.Overrides["antd.primary"] = Brushes.Red;
theme.Overrides.ThemeDictionaries.Add("dark", new DrawingResourceDictionary
{
    ["antd.primary-hover"] = Brushes.Gold
});
theme.Overrides.Remove("antd.primary"); // 恢复生成值
var swatches = AntDesignPalette.CreatePresetPalette(theme.Seed, "dark");
```

- 修改 `Seed` 会重新生成所有关联的颜色。`Seed` 是 BindableProperty，可以绑定；每次更换只发布一次。
- 修改 `Overrides` 中的某个资源只覆盖该资源，不重新推导整套颜色。
- 主色与背景 Seed 必须不透明。半透明颜色可以作为最终覆盖值，不能作为算法输入。
- Success／Warning／Error 使用独立的 Seed，不随主色改变。
- 可以通过构造参数提供自己的 `IThemeAlgorithm<AntDesignSeed>` 或 Pipeline。
- 自定义算法生成失败时，`Seed` 属性可能已经是新值，但 Snapshot 和资源仍是上一次成功的结果。调用方应处理异常。

加在应用 Styles 中的主题影响所有窗口和之后新建的页面。局部资源、局部主题和控件的本地属性值仍然优先。更换颜色不会替换控件模板，因此文本、焦点及选区保留。

主题只影响自绘控件，不把 Ant Design 画刷写入 Win32 / GTK 等原生控件。原生控件的明暗由平台同步。

`AntDesignStyles.CreateResources()` 和无 Seed 的色板工厂返回静态字典，不随 Seed 变化。动态 AntDesignTheme 使用计算结果，个别颜色与静态色板不同，例如默认主色的暗色 Active 为 #1554ad。

### 色板算法

`AntDesignThemeAlgorithm` 移植 [@ant-design/colors 8.0.1](https://github.com/ant-design/ant-design-colors/blob/master/src/generate.ts) 的十级色板，舍入方式与 JavaScript 的 Math.round 相同。许可见发布包中的 ThirdPartyNotices/AntDesignColors.txt。

Light 是五个浅色、主色和四个深色；Dark 按官方的索引和混合比例叠加到暗色背景。Dark 的 Hover／Active 使用与 Light 相反的色阶方向。`GeneratePalette` 返回不可变的十级 ColorPalette。

`AntDesignTokens` 和 Mapper 将颜色映射到 `antd.*` 语义资源。中性色保留本框架的文本透明度、禁用背景及边框约定。没有移植 Ant Design Web 的全部字体、间距和组件 Token。

## 编写自己的算法

Core 提供 `IThemeAlgorithm<TSeed>`、`ThemeAlgorithmContext`、`ThemeTokenKey<T>`、`ThemeTokenBuilder`、`ThemeTokenSnapshot` 与 `ThemeAlgorithmPipeline<TSeed>`。它们只处理托管数据，不引用 DrawControls、Skia、平台库或 GPU 对象。

- Token 名称使用自己的命名空间前缀；同名 Token 必须保持相同的值类型。
- 值和 Seed 必须不可变。Color、数字、字符串和不可变业务类型都可以使用。
- `Build` 会复制 Token 表，之后修改 Builder 不影响已有快照。
- 算法收到当前 Variant 和前一阶段的不可变 Input。Pipeline 按给定顺序逐阶段合并，后一阶段覆盖同名 Token。
- 算法不应修改控件、资源字典或全局状态，也不应保存平台资源。框架不会 Dispose 调用者提供的算法。

DrawControls 提供 `IThemeResourceMapper` 和 `DrawingThemeResourcePublisher<TSeed>`。Mapper 把 Token 转成资源名和值，例如把 Color 转为 SolidColorBrush。它必须返回该主题的完整资源集合，值必须不可变。

RenderSampleCore 中的 `StudioThemeAlgorithm` 和 `StudioResourceMapper` 是独立的例子：使用 HSL 和亮度对比度策略，只生成 `studio.*` 资源，不依赖 Ant Design。

## 发布与更新

- 创建发布器和调用 `Update` 必须在所属 UI 线程；算法本身可以在后台计算。`Update` 是同步调用，算法应保持轻量。
- 默认一次计算 Light 和 Dark 两套完整 Token，再整体替换。也可以提供其他 Variant 及 fallback；Variant 按 Key 判断相等，fallback 必须包含在生成集合中。
- 每次 Update 只有一次资源替换通知。收到通知时所有 Variant 已经安装，`Current` 和 `Seed` 是当前配置，Generation 已递增。
- 算法或 Mapper 失败时不发布，保留之前的资源、Current、Seed 和 Generation。
- 通知订阅者抛出异常时，资源已经生效，其他订阅者继续收到通知，异常传回调用方。
- 在通知中再次调用 Update，会延迟到当前通知结束；多个请求合并为最后一个。

## 覆盖顺序

同一资源作用域内，从低到高为：静态默认值 → 生成资源 → Overrides → Resources 本地项。

- `Overrides` 可以包含自己的 ThemeDictionaries，用于只覆盖某个 Variant。主色变化不会清空它们。
- `theme.Resources[key] = value` 也是用户覆盖。
- 读取生成的值请使用 `TryFindResource(key, variant, out value)`。Resources 的索引器只读取本地项。
- 也可以在 Pipeline 的最后一个算法中覆盖 Token。
- 元素和页面的近作用域资源、控件的本地属性值继续优先。

同一主题实例挂到多个根节点时会同步更新，不同主题实例互不影响。Attach 返回的租约在 Dispose 或根节点销毁时撤销资源。

## 示例

RenderSample 的“主题 / 主色算法与第三方扩展”页面提供蓝、紫、橙主色、明暗切换、红色覆盖、保留文本选区的输入框，以及独立的 Studio 预览。页面查找应用 Styles 中已有的 AntDesignTheme 并更新它，明暗切换写入应用的 RequestedThemeVariant，“跟随系统”恢复 Default。
