namespace MicroSugar.Mxui.Data;

/// <summary>
/// BindableObject 现已内置 GetValue/SetValue/ClearValue/ResetValue/ReadLocalValue/GetValueSource
/// 实例方法，不再需要扩展方法。此文件保留为占位，原全局静态字典存储已移除（内存泄漏修复）。
/// </summary>
public static class BindableObjectExtensions
{
    // —— 附加属性便捷入口 ——
    //
    // BindableProperty.CreateAttached 已经存在，存储也直接走实例的 _properties 字典，
    // 所以附加属性的读写本质上就是 SetValue/GetValue。这里包一层强类型便捷入口，
    // 匹配 MAUI 风格 `Grid.SetRow(btn, 2)` / `Grid.GetRow(btn)` 的调用形态。
    //
    // 普通属性必须属于目标的注册所有者（或 AddOwner）类型族。
    // 附加属性仍遵守 CreateAttached<TOwner, TValue> 的 TOwner 目标类型约束。

    /// <summary>将附加属性的值写入指定对象（通常用于子视图上挂 Grid.Row 之类的标签）。</summary>
    public static void SetValue<TProperty>(
        this BindableObject target,
        BindableProperty property,
        TProperty value)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        target.SetValue(property, value);
    }

    /// <summary>读取附加属性值，未设置时返回默认值。</summary>
    public static TProperty GetValue<TProperty>(
        this BindableObject target,
        BindableProperty property)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));

        var value = target.GetValue(property);
        return value is TProperty t ? t : default!;
    }

    /// <summary>尝试读取附加属性本地值，未显式设过则返回 false。</summary>
    public static bool TryGetValue<TProperty>(
        this BindableObject target,
        BindableProperty property,
        out TProperty value)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));

        var raw = target.ReadLocalValue(property);
        if (raw is TProperty t) { value = t; return true; }
        value = default!;
        return false;
    }
}
