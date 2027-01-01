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

## 在扩展包中自带 HarmonyOS ArkTS（`Mxui.Sdk` 1.0.0-rc.5 及以上）

当 HarmonyOS 平台扩展（例如蓝牙、传感器等）需要随 NuGet 包附带 ArkTS 宿主代码时，通过 `Mxui.Sdk` 提供的两类 MSBuild 项声明文件与所需权限，宿主在构建时自动隔离拷贝并生成 `MxuiServiceRegistry.ets`，应用无需手动复制 `.ets` 文件或修改共享宿主。

### MSBuild 项与字段

1. **`MxuiHarmonyOSArkTS`**（声明随包发布的 `.ets` 文件）：
   - `Include`：`.ets` 文件路径。
   - `PackageId`（必填）：包名，用于生成隔离目录 `<hap>/entry/src/main/ets/mxui/extensions/<package_slug>/` 与确定性排序。
   - `LogicalName`（可选）：目标相对 `.ets` 路径（不能含 `..` 或保留宿主文件名），默认取文件名。
   - `ServiceFactory`（可选）：导出的工厂函数名，返回实现 `MxuiServiceExtension` 接口的对象。
   - `ServiceKindPrefixes`（声明 `ServiceFactory` 时必填，否则报 `MXUISDK017`）：以 `;` 或 `,` 分隔的命令前缀列表（例如 `ble.`），构建期会与其他扩展及宿主内置命令做双向 `StartsWith` 冲突检测。
2. **`MxuiHarmonyOSRequiredPermission`**（声明运行时所需鸿蒙权限，只读检查）：
   - `Include`：权限名称（例如 `ohos.permission.ACCESS_BLUETOOTH`）。
   - `PackageId`（可选）：触发告警时显示的包名。
   - 构建期仅只读检查应用 `module.json5`，缺失时发 `MXUISDK018` 警告，**绝不自动改写**应用 `module.json5`。

### 服务扩展处理约定

工厂返回的对象实现 `MxuiServiceExtension.handle(kind, requestId, payload, context)`。**遇到不属于自己的命令前缀必须返回 `-1`**，以便宿主继续分派给后续已注册的扩展；接受命令时返回 `0`，完成后用 `resolveAsyncResult` 把结果交回 C#：

```ts
import { common } from '@kit.AbilityKit';
import mxuiHost from 'libmxui_sample_host.so';
import { MxuiServiceExtension } from '../../MxuiServiceExtension';

class MyExtensionService implements MxuiServiceExtension {
  handle(kind: string, requestId: number, payload: string, context: common.UIAbilityContext): number {
    if (!kind.startsWith('myext.')) return -1;
    mxuiHost.resolveAsyncResult(requestId, 0, payload);
    return 0;
  }
}

export function createMyExtensionService(): MxuiServiceExtension {
  return new MyExtensionService();
}
```

### NuGet `buildTransitive` 示例

将 `.ets` 文件打包至包根目录的 `arkts/`，并提供 `buildTransitive/<PackageId>.targets`：

```xml
<Project>
  <ItemGroup Condition="'$(MxuiPlatform)' == 'HarmonyOS'">
    <MxuiHarmonyOSArkTS Include="$(MSBuildThisFileDirectory)../arkts/MyHelper.ets"
                        PackageId="Vendor.HarmonyOS.MyExt"
                        LogicalName="MyHelper.ets" />
    <MxuiHarmonyOSArkTS Include="$(MSBuildThisFileDirectory)../arkts/MyServiceHandler.ets"
                        PackageId="Vendor.HarmonyOS.MyExt"
                        LogicalName="MyServiceHandler.ets"
                        ServiceFactory="createMyExtensionService"
                        ServiceKindPrefixes="myext." />
    <MxuiHarmonyOSRequiredPermission Include="ohos.permission.ACCESS_BLUETOOTH"
                                     PackageId="Vendor.HarmonyOS.MyExt" />
  </ItemGroup>
</Project>
```

### 版本要求与源码引用边界

- **最低 SDK 版本**：需要 **`Mxui.Sdk` `1.0.0-rc.5` 或更高版本**。若应用仍使用更早版本的 `Mxui.Sdk`，这些 MSBuild 项会被静默忽略而不会报错，但扩展的 ArkTS 不会进入 HAP，运行期对应能力不会响应。
- **源码 `ProjectReference` 限制**：通过 `GetMxuiHarmonyOSArkTS` / `GetMxuiHarmonyOSRequiredPermissions` 目标的源码引用模式**仅支持应用工程直接引用的项目**；多级传递依赖请通过 NuGet 包（`buildTransitive`）消费。
