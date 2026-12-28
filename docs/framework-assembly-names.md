# 框架程序集与包名

框架程序集使用 `Mxui.` 前缀，避免与应用或第三方库的 `Core.dll`、`Controls.dll` 等通用名字冲突。CLR 加载使用程序集身份，C# 命名空间不能解决同名程序集的问题；只重命名输出文件也不能改变身份。

| 工程／目录 | 程序集与默认 NuGet 包 ID |
| --- | --- |
| Core | Mxui.Core |
| Controls | Mxui.Controls |
| Render | Mxui.Render |
| DrawControls | Mxui.DrawControls |
| DrawControls.Styles | Mxui.DrawControls.Styles |
| DrawControls.Diagnostics | Mxui.DrawControls.Diagnostics |
| DrawControls.Diagnostics.Styles | Mxui.DrawControls.Diagnostics.Styles |
| SkiaRender／SkiaRender.Gpu | Mxui.SkiaRender／Mxui.SkiaRender.Gpu |
| Render3D／Render3D.Models | Mxui.Render3D／Mxui.Render3D.Models |

SkiaRender、Render3D.Models 和 DrawControls.Diagnostics 系列在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库，命名规则相同。

`Source/Core/Directory.Build.props` 为框架层集中设置默认 `AssemblyName` 和 `PackageId`。已有 `Mxui.*` 名称不重复加前缀；明确设置的名称优先。平台桥的工程名本身就是 `Mxui.*`。目录、工程名、公共类型和命名空间不加前缀；Sample／Test 的程序集不受此默认规则影响。

## 从没有前缀的旧版本迁移

程序集身份变更后，需要重新编译引用它的应用和扩展；旧二进制引用不能通过改文件名自动迁移。使用 ProjectReference 的工程保持引用路径，重新还原和编译即可。使用 NuGet 或手动 Reference／HintPath 的应用应同步改为上述包 ID／DLL 名，重新生成发布目录，避免残留旧版本 DLL。

程序集限定的类型名、反射字符串、友元 `InternalsVisibleTo`、配置和资源 URI 也使用新程序集名。例如：

```xml
<PackageReference Include="Mxui.DrawControls.Diagnostics" Version="1.0.0" />
<PackageReference Include="Mxui.DrawControls.Diagnostics.Styles" Version="1.0.0" />
```

```text
mxuires://Mxui.DrawControls.Styles/Assets/SharedPalette.mxaml
```

资源／编译器索引的文件名仍由工程名生成，例如 `DrawControls.Styles.mxuiassets.json`；其中记录的程序集身份采用新名称。不要把工程路径或命名空间也改成新的程序集名。

普通应用无需引用开发工具包。工具与默认工具主题均为独立可选依赖，主体库不反向引用它们；安装方法见 [工具包说明](https://github.com/MicroSugarDeveloperOrg/mxui-extensions/blob/main/Source/Core/DrawControls.Diagnostics/README.md)。

前缀只避免程序集重名，不能自动解决第三方依赖之间的版本冲突。
