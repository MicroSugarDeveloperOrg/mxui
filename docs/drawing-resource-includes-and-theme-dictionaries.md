# ResourceInclude 与 ThemeDictionaries

`ResourceInclude` 把另一个文件中的资源字典合并进来，`ThemeDictionaries` 为明暗等主题变体提供不同的资源值。它们可以用在 Application、原生页面、DrawingScene、DrawingUserControl、混合页面的内部 Scene 和 ControlTheme.Resources 中。

所有内容在构建期编译成静态字典、主题和模板工厂。运行时不解析 Source 路径或 XML，也不扫描程序集。

```xml
<d:DrawingUserControl.Resources>
  <ResourceDictionary>
    <ResourceDictionary.MergedDictionaries>
      <ResourceInclude Source="/Resources/Common.mxaml" />
    </ResourceDictionary.MergedDictionaries>
    <ResourceDictionary.ThemeDictionaries>
      <ResourceDictionary x:Key="Default">
        <d:Brush x:Key="accent">#1677ff</d:Brush>
      </ResourceDictionary>
      <ResourceDictionary x:Key="Dark">
        <d:Brush x:Key="accent">#1668dc</d:Brush>
      </ResourceDictionary>
    </ResourceDictionary.ThemeDictionaries>
  </ResourceDictionary>
</d:DrawingUserControl.Resources>
```

`d` 是已登记的 Drawing 命名空间，`x` 为标准 XAML 命名空间。结构节点可以使用所在页面的默认命名空间，或 drawing/resources 命名空间。

## 查找规则

- MergedDictionaries 可以放 ResourceInclude 或内联 ResourceDictionary，按声明顺序加入，后者优先。字典自身的条目优先于合并进来的条目。
- ThemeDictionaries 中的 ResourceDictionary 必须有 x:Key。Light、Dark、Default 编译为 light、dark、default，命名变体保留原键。
- 先查指定变体，缺失的键再查 Default，随后查本地及合并字典。
- 切换变体或更新资源时不重建控件和业务对象。
- 变体字典可以放 Brush、字体和标量、已登记的共享工厂、ControlTheme/ControlTemplate，以及自己的合并字典。旧的 `ThemeDictionary Variant` 语法仍可使用；同一作用域的变体键不能重复。
- 被包含字典中标量资源的类型信息会跟随字典，StaticResource 和 Binding 选项照常做类型检查。同一个键在不同包含或变体中的标量类型必须兼容。

## Source 路径

- 相对路径以包含它的文件为基准，`/` 路径以根资产目录为基准。
- 支持递归包含。循环、重复或无效的声明在构建期报错。
- 其他程序集的资源写成 `mxuires://Assembly/Path.mxaml`，见下文。
- 项目内的 `.mxaml` 自动参与增量构建。项目外的包含文件要登记为 `DrawingStyleIncludeInput`，否则修改后可能不会重新生成。

ResourceInclude 不是运行时的文件加载器。

## 使用其他程序集的资源

资源库在导入 `Mxui.Drawing.Style.targets` 前登记导出文件：

```xml
<ItemGroup>
  <MxuiResource Include="Resources/**/*.mxaml;Styles/**/*.mxcss" />
</ItemGroup>
```

构建时生成资产索引，默认为 `$(IntermediateOutputPath)$(AssemblyName).mxuiassets.json`，可用 MxuiResourceIndexOutput 覆盖。索引包含版本、程序集名和资源文本，使用方不需要库的源文件。资源路径相对于导出项目的目录。

使用方通过项目引用自动得到库的索引；独立的索引文件可以用 MxuiResourceIndex 显式登记：

```xml
<ItemGroup>
  <ProjectReference Include="../Library/Library.csproj" />
</ItemGroup>
```

然后在 ResourceInclude 或 StyleInclude 中引用，例如 `mxuires://Library/Resources/Common.mxaml`。StyleInclude 也接受 `.mxcss`。

- 程序集名和路径键区分大小写。
- 索引只沿参与此机制的项目引用收集，不扫描目录或程序集。
- 包的作者可以分发索引，并通过 buildTransitive 登记引用。
- 索引内文件的相对引用以包含文件为基准，`/` 以该程序集的资产根目录为基准。跨程序集的嵌套引用要求登记目标索引。
- 不能用相对路径越出程序集。URI 不接受查询、片段、转义路径或点段。
- 未导出的资源、缺失的索引、重复的程序集及包含循环都在构建期报错。
- `x:Include` 只用于本地片段，不支持跨程序集 URI。已导出资产引用的片段也要一起导出。
- 本项目导出的索引也自动用于自身的编译。

标准类型的符号由工具内置。自定义类型和工厂由库导出的元数据索引或应用的 symbols 提供；资产索引不包含类型元数据。

## 生命周期

生成的资源字典通过可撤销的租约挂到对象的 Resources 上，随所有者 Dispose 撤销。DrawingUserControl 初始化失败时也会撤销。不会删除应用自己添加的合并字典。ControlTheme 内的包含字典随主题一起挂上和撤销。

## 限制

共享资源文件只能放标量、画笔、主题、模板和已登记的共享工厂，不能把任意 DrawingElement 当作共享字典对象。需要同时使用自绘对象资源和共享字典时，把共享字典放在单独的文件中包含。

## 示例

RenderSampleDrawingUserControl 从 RenderSamplePageResources 包含基主题，并在私有主题资源中使用 Dark 字典。RenderSampleApp 从自身 Assets 引入演示色板，Window 的按钮使用动态资源 library.accent，切换明暗主题时更新。
