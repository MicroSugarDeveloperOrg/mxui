using System;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// 数据模板：把一个数据对象转换为 UI 元素（IVirtualView）的工厂。
/// 通常用于 ItemsControl 之类的容器，按数据类型选择展示样式。
/// </summary>
public class DataTemplate
{
    public Type? DataType { get; }
    public Func<object, IVirtualView>? Build { get; }

    public DataTemplate(Type? dataType, Func<object, IVirtualView> build)
    {
        DataType = dataType;
        Build = build ?? throw new ArgumentNullException(nameof(build));
    }

    public virtual IVirtualView? Create(object? item)
    {
        if (item is null) return null;
        if (DataType is not null && !DataType.IsAssignableFrom(item.GetType()))
            return null;
        return Build?.Invoke(item);
    }
}

public sealed class DataTemplate<T> : DataTemplate
{
    public DataTemplate(Func<T, IVirtualView> build)
        : base(typeof(T), obj => build((T)obj))
    {
    }
}