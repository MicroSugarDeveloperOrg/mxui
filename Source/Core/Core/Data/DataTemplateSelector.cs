using System;
using System.Collections.Generic;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// 数据模板选择器：根据数据对象类型/内容在多个 DataTemplate 中选择一个。
/// 默认行为是按 runtime 类型匹配，找不到再回退到 DefaultTemplate。
/// 子类可重写 SelectTemplate 实现更复杂的选择策略。
/// </summary>
public class DataTemplateSelector
{
    private readonly List<(Type Type, DataTemplate Template)> _templates = new();
    public DataTemplate? DefaultTemplate { get; set; }

    public DataTemplateSelector Add(Type type, DataTemplate template)
    {
        _templates.Add((type, template));
        return this;
    }

    public DataTemplateSelector Add<T>(DataTemplate template)
        => Add(typeof(T), template);

    public virtual DataTemplate? SelectTemplate(object? item, IVirtualView? container = null)
    {
        if (item is null) return DefaultTemplate;
        var itemType = item.GetType();
        foreach (var (type, template) in _templates)
        {
            if (type.IsAssignableFrom(itemType))
                return template;
        }
        return DefaultTemplate;
    }
}