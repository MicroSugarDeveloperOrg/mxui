# Android 原生控件的主题同步

应用修改 `RequestedThemeVariant`，或系统切换明暗时，Android 上已有的和之后创建的原生控件会一起更新默认外观。应用不需要重建 Activity，也不需要自己转发主题通知。

## 行为

- 框架按应用读取 `ActualThemeVariant`，更新 Window、Button、TextBlock 和 TextBox 的默认背景、文字颜色、提示文字颜色和背景着色。默认值取自平台的 Material Light／Dark 主题，参见 [Android 主题说明](https://developer.android.com/develop/ui/views/theming/themes)。
- 应用显式设置的背景和前景优先。清除后恢复当前主题的最新默认值，不会回到旧主题的颜色。
- 主题切换不改变输入内容、选区、焦点和 InputType。
- 在 UI 线程上切换时直接更新；后台通知合并到 Dispatcher，过期的通知会被忽略。控件断开时自动取消订阅。
- 不重建 Activity，也不修改系统的 UiMode。

## 限制

这里只同步平台默认的明暗外观。第三方原生皮肤、任意 `NativeViewHost`、自定义宿主主题、ActionBar 和系统栏不在范围内。自绘控件使用自己的主题。

自己编写原生控件时注意：**不要把 `BackgroundTintList` 无条件设为 null。** View 没有 tint 不代表 Drawable 没有内置着色；显式写入 null 会去掉主题着色，按钮会露出白色底。[Material 按钮形状](https://raw.githubusercontent.com/aosp-mirror/platform_frameworks_base/master/core/res/res/drawable/btn_default_mtrl_shape.xml)使用 `colorButtonNormal` 着色，底层填充是白色。

## 系统主题监听

框架通过 `Application.RegisterComponentCallbacks` 监听系统配置（[Android 文档](https://developer.android.com/reference/android/app/Application#registerComponentCallbacks(android.content.ComponentCallbacks))），读取 Application 当前的 UiMode。应用不必在 MainActivity 中覆写 `OnConfigurationChanged`。`ConfigChanges.UiMode` 只决定 Activity 是否因配置变化重建，与主题监听无关。

## MxuiActivity

`MicroSugar.Mxui.Android.MxuiActivity` 是可选的 Activity 基类，继承 `Android.App.Activity`：

```csharp
public class MainActivity : MxuiActivity
{
    // 保留应用自己的 OnCreate 和 Activity 属性声明。
}
```

它自动完成这些工作：

- 转发窗口键盘事件、文件选择结果和通知权限结果。
- 在 OnCreate／OnResume 登记 AndroidContext。
- 销毁时关闭属于本 Activity 的主窗口并清理上下文。旧 Activity 销毁不会关闭新窗口。即使 OnStopping 抛出异常，仍会执行 OnStopped 和原生的 `base.OnDestroy`。

它不选择渲染后端，不构建应用，也不退出 Android 进程。Activity 重建后，由宿主的 OnCreate 重建界面；应用实例不保证自动保留。

### 扩展点

- `OnDestroying`：释放宿主自己的资源。它在 Mxui 关闭后、原生 Activity 销毁前执行。即使抛出异常，仍会清理上下文并调用原生基类。
- `OnUnhandledActivityResult`／`OnUnhandledRequestPermissionsResult`：处理业务自己的结果。此时框架路由和原生基类已经执行，不需要再次转发。也可以继续覆写原始回调，但必须调用 base。

### 使用其他 Activity 基类

已经使用 `AppCompatActivity` 等基类的应用可以自己转发：

- 键盘：在 `DispatchKeyEvent` 中返回 `AndroidKeyNotifications.OnDispatchKeyEvent(e) || base.DispatchKeyEvent(e)`。框架先处理，已处理的按键不再送到原生层；未处理或尚未登记窗口时保留 Android 的行为。
- 文件选择和通知权限：使用 `FileDialogActivityResults` 和 `AndroidTrayNotifications`。

系统主题监听不依赖 `MxuiActivity`。
