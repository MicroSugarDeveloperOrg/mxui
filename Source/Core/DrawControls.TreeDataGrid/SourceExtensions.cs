using System.Collections.Generic;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Fluent source construction with static typed bindings. No expressions are compiled at runtime.</summary>
public static class DrawingTreeDataGridSourceExtensions
{
    public static DrawingFlatTreeDataGridSource<TModel> WithColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, DrawingTreeDataGridColumn column)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));
        source.Columns.Add(column ?? throw new ArgumentNullException(nameof(column)));
        return source;
    }

    public static DrawingFlatTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingFlatTreeDataGridSource<TModel> source, DrawingTreeDataGridBinding<TModel, TValue> binding, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null) => WithTextColumn(source, null, binding, configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridBinding<TModel, TValue> binding, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null)
    {
        var options = new DrawingTreeDataGridTextColumnCreateOptions();
        configure?.Invoke(options);
        var column = new DrawingTreeDataGridTextColumn
        {
            Header = header,
            Binding = options.Binding ?? binding
        };
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingFlatTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingFlatTreeDataGridSource<TModel> source, Func<TModel, TValue> read, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null) => WithTextColumn(source, null, new DrawingTreeDataGridBinding<TModel, TValue>(read), configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, Func<TModel, TValue> read, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null) => WithTextColumn(source, header, new DrawingTreeDataGridBinding<TModel, TValue>(read), configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, DrawingTreeDataGridBinding<TModel, bool> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithCheckBoxColumn(source, null, binding, configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridBinding<TModel, bool> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null)
    {
        var options = new DrawingTreeDataGridCheckBoxColumnCreateOptions();
        configure?.Invoke(options);
        var column = new DrawingTreeDataGridCheckBoxColumn
        {
            Header = header,
            Binding = options.Binding ?? binding
        };
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingFlatTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, Func<TModel, bool> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithCheckBoxColumn(source, null, new DrawingTreeDataGridBinding<TModel, bool>(read), configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, Func<TModel, bool> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithCheckBoxColumn(source, header, new DrawingTreeDataGridBinding<TModel, bool>(read), configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, DrawingTreeDataGridBinding<TModel, bool?> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithThreeStateCheckBoxColumn(source, null, binding, configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridBinding<TModel, bool?> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null)
    {
        var options = new DrawingTreeDataGridCheckBoxColumnCreateOptions();
        configure?.Invoke(options);
        var column = new DrawingTreeDataGridCheckBoxColumn
        {
            Header = header,
            Binding = options.Binding ?? binding,
            IsThreeState = true
        };
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingFlatTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, Func<TModel, bool?> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithThreeStateCheckBoxColumn(source, null, new DrawingTreeDataGridBinding<TModel, bool?>(read), configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, Func<TModel, bool?> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithThreeStateCheckBoxColumn(source, header, new DrawingTreeDataGridBinding<TModel, bool?>(read), configure);
    public static DrawingFlatTreeDataGridSource<TModel> WithTemplateColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, IDrawingDataTemplate cellTemplate, IDrawingDataTemplate? editingTemplate = null, Action<DrawingTreeDataGridTemplateColumnCreateOptions>? configure = null)
    {
        var column = new DrawingTreeDataGridTemplateColumn
        {
            Header = header,
            CellTemplate = cellTemplate ?? throw new ArgumentNullException(nameof(cellTemplate)),
            CellEditingTemplate = editingTemplate
        };
        var options = new DrawingTreeDataGridTemplateColumnCreateOptions();
        configure?.Invoke(options);
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingFlatTreeDataGridSource<TModel> WithTemplateColumnFromResourceKeys<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, object? header, object cellTemplateResourceKey, object? cellEditingTemplateResourceKey = null, Action<DrawingTreeDataGridTemplateColumnCreateOptions>? configure = null)
    {
        var column = new DrawingTreeDataGridTemplateColumn(cellTemplateResourceKey, cellEditingTemplateResourceKey)
        {
            Header = header
        };
        var options = new DrawingTreeDataGridTemplateColumnCreateOptions();
        configure?.Invoke(options);
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingFlatTreeDataGridSource<TModel> WithRowHeaderColumn<TModel>(this DrawingFlatTreeDataGridSource<TModel> source, object? header = null, GridLength? width = null) => source.WithColumn(new DrawingTreeDataGridRowHeaderColumn { Header = header, Width = width ?? new GridLength(50) });
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, DrawingTreeDataGridColumn column)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));
        source.Columns.Add(column ?? throw new ArgumentNullException(nameof(column)));
        return source;
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, DrawingTreeDataGridBinding<TModel, TValue> binding, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null) => WithTextColumn(source, null, binding, configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridBinding<TModel, TValue> binding, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null)
    {
        var options = new DrawingTreeDataGridTextColumnCreateOptions();
        configure?.Invoke(options);
        var column = new DrawingTreeDataGridTextColumn
        {
            Header = header,
            Binding = options.Binding ?? binding
        };
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, Func<TModel, TValue> read, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null) => WithTextColumn(source, null, new DrawingTreeDataGridBinding<TModel, TValue>(read), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, Func<TModel, TValue> read, Action<DrawingTreeDataGridTextColumnCreateOptions>? configure = null) => WithTextColumn(source, header, new DrawingTreeDataGridBinding<TModel, TValue>(read), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, DrawingTreeDataGridBinding<TModel, bool> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithCheckBoxColumn(source, null, binding, configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridBinding<TModel, bool> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null)
    {
        var options = new DrawingTreeDataGridCheckBoxColumnCreateOptions();
        configure?.Invoke(options);
        var column = new DrawingTreeDataGridCheckBoxColumn
        {
            Header = header,
            Binding = options.Binding ?? binding
        };
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, Func<TModel, bool> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithCheckBoxColumn(source, null, new DrawingTreeDataGridBinding<TModel, bool>(read), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, Func<TModel, bool> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithCheckBoxColumn(source, header, new DrawingTreeDataGridBinding<TModel, bool>(read), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, DrawingTreeDataGridBinding<TModel, bool?> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithThreeStateCheckBoxColumn(source, null, binding, configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridBinding<TModel, bool?> binding, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null)
    {
        var options = new DrawingTreeDataGridCheckBoxColumnCreateOptions();
        configure?.Invoke(options);
        var column = new DrawingTreeDataGridCheckBoxColumn
        {
            Header = header,
            Binding = options.Binding ?? binding,
            IsThreeState = true
        };
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, Func<TModel, bool?> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithThreeStateCheckBoxColumn(source, null, new DrawingTreeDataGridBinding<TModel, bool?>(read), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithThreeStateCheckBoxColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, Func<TModel, bool?> read, Action<DrawingTreeDataGridCheckBoxColumnCreateOptions>? configure = null) => WithThreeStateCheckBoxColumn(source, header, new DrawingTreeDataGridBinding<TModel, bool?>(read), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithTemplateColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, IDrawingDataTemplate cellTemplate, IDrawingDataTemplate? editingTemplate = null, Action<DrawingTreeDataGridTemplateColumnCreateOptions>? configure = null)
    {
        var column = new DrawingTreeDataGridTemplateColumn
        {
            Header = header,
            CellTemplate = cellTemplate ?? throw new ArgumentNullException(nameof(cellTemplate)),
            CellEditingTemplate = editingTemplate
        };
        var options = new DrawingTreeDataGridTemplateColumnCreateOptions();
        configure?.Invoke(options);
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithTemplateColumnFromResourceKeys<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, object cellTemplateResourceKey, object? cellEditingTemplateResourceKey = null, Action<DrawingTreeDataGridTemplateColumnCreateOptions>? configure = null)
    {
        var column = new DrawingTreeDataGridTemplateColumn(cellTemplateResourceKey, cellEditingTemplateResourceKey)
        {
            Header = header
        };
        var options = new DrawingTreeDataGridTemplateColumnCreateOptions();
        configure?.Invoke(options);
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithRowHeaderColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header = null, GridLength? width = null) => source.WithColumn(new DrawingTreeDataGridRowHeaderColumn { Header = header, Width = width ?? new GridLength(50) });
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithHierarchicalExpanderColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridColumn inner, DrawingTreeDataGridBinding childrenBinding, DrawingTreeDataGridBinding? hasChildrenBinding = null, DrawingTreeDataGridBinding? isExpandedBinding = null, Action<DrawingTreeDataGridHierarchicalExpanderColumnCreateOptions<TModel>>? configure = null)
    {
        var column = new DrawingTreeDataGridHierarchicalExpanderColumn
        {
            Header = header,
            Inner = inner,
            ChildrenBinding = childrenBinding,
            HasChildrenBinding = hasChildrenBinding,
            IsExpandedBinding = isExpandedBinding
        };
        var options = new DrawingTreeDataGridHierarchicalExpanderColumnCreateOptions<TModel>();
        configure?.Invoke(options);
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithHierarchicalExpanderTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridBinding<TModel, TValue> binding, DrawingTreeDataGridBinding childrenBinding, DrawingTreeDataGridBinding? hasChildrenBinding = null, DrawingTreeDataGridBinding? isExpandedBinding = null, Action<DrawingTreeDataGridHierarchicalExpanderTextColumnCreateOptions<TModel>>? configure = null)
    {
        var options = new DrawingTreeDataGridHierarchicalExpanderTextColumnCreateOptions<TModel>();
        configure?.Invoke(options);
        var inner = new DrawingTreeDataGridTextColumn
        {
            Binding = options.Binding ?? binding
        };
        options.Apply(inner);
        var column = new DrawingTreeDataGridHierarchicalExpanderColumn
        {
            Header = header,
            Inner = inner,
            ChildrenBinding = childrenBinding,
            HasChildrenBinding = hasChildrenBinding,
            IsExpandedBinding = isExpandedBinding
        };
        options.Apply(column);
        return source.WithColumn(column);
    }

    public static DrawingHierarchicalTreeDataGridSource<TModel> WithHierarchicalExpanderTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, DrawingTreeDataGridBinding<TModel, TValue> binding, DrawingTreeDataGridBinding childrenBinding, DrawingTreeDataGridBinding? hasChildrenBinding = null, DrawingTreeDataGridBinding? isExpandedBinding = null, Action<DrawingTreeDataGridHierarchicalExpanderTextColumnCreateOptions<TModel>>? configure = null) => WithHierarchicalExpanderTextColumn(source, null, binding, childrenBinding, hasChildrenBinding, isExpandedBinding, configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithHierarchicalExpanderColumn<TModel>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, DrawingTreeDataGridColumn inner, Func<TModel, IEnumerable<TModel>> children, Func<TModel, bool>? hasChildren = null, Func<TModel, bool>? isExpanded = null, Action<DrawingTreeDataGridHierarchicalExpanderColumnCreateOptions<TModel>>? configure = null) => source.WithHierarchicalExpanderColumn(header, inner, new DrawingTreeDataGridBinding<TModel, IEnumerable<TModel>>(children), hasChildren is null ? null : new DrawingTreeDataGridBinding<TModel, bool>(hasChildren), isExpanded is null ? null : new DrawingTreeDataGridBinding<TModel, bool>(isExpanded), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithHierarchicalExpanderTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, object? header, Func<TModel, TValue> read, Func<TModel, IEnumerable<TModel>> children, Func<TModel, bool>? hasChildren = null, Func<TModel, bool>? isExpanded = null, Action<DrawingTreeDataGridHierarchicalExpanderTextColumnCreateOptions<TModel>>? configure = null) => source.WithHierarchicalExpanderTextColumn(header, new DrawingTreeDataGridBinding<TModel, TValue>(read), new DrawingTreeDataGridBinding<TModel, IEnumerable<TModel>>(children), hasChildren is null ? null : new DrawingTreeDataGridBinding<TModel, bool>(hasChildren), isExpanded is null ? null : new DrawingTreeDataGridBinding<TModel, bool>(isExpanded), configure);
    public static DrawingHierarchicalTreeDataGridSource<TModel> WithHierarchicalExpanderTextColumn<TModel, TValue>(this DrawingHierarchicalTreeDataGridSource<TModel> source, Func<TModel, TValue> read, Func<TModel, IEnumerable<TModel>> children, Func<TModel, bool>? hasChildren = null, Func<TModel, bool>? isExpanded = null, Action<DrawingTreeDataGridHierarchicalExpanderTextColumnCreateOptions<TModel>>? configure = null) => source.WithHierarchicalExpanderTextColumn(null, read, children, hasChildren, isExpanded, configure);
}
