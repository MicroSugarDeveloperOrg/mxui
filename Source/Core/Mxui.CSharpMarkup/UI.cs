using System;
using System.Collections.Generic;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.CSharpMarkup;

/// <summary>Factories return ordinary drawing controls, with their normal lifecycle and themes.</summary>
public static partial class UI
{
    public static DrawingStack VStack(params IDrawingElement[] children) => new DrawingStack { Orientation = global::MicroSugar.Mxui.Orientation.Vertical }.Children(children);
    public static DrawingStack HStack(params IDrawingElement[] children) => new DrawingStack { Orientation = global::MicroSugar.Mxui.Orientation.Horizontal }.Children(children);
    public static DrawingTextBlock Text(string text = "") => new() { Text = text };
    public static DrawingTextBox Input(string text = "") => new() { Text = text };
    public static DrawingButton Button(object? content) => new() { Content = content };
    public static DrawingBorder Border(IDrawingElement child) => new() { Child = child };
    public static DrawingScrollViewer Scroll(IDrawingElement content) => new() { Content = content };
    public static DrawingGrid Grid(params IDrawingElement[] children) => new DrawingGrid().Children(children);
    public static DrawingControlTemplate ControlTemplate(Func<IDrawingTemplatedControl, IDrawingElement> create, Action<DrawingTemplateContext>? initialize = null) => new(create, initialize);
    public static DrawingDataTemplate Template<TItem>(Func<TItem, IDrawingElement> create)
    {
        if (create is null) throw new ArgumentNullException(nameof(create));
        return new DrawingDataTemplate(item => item is TItem typed ? create(typed) :
            throw new ArgumentException($"Expected template item of type {typeof(TItem)}."), typeof(TItem));
    }
}

/// <summary>Type-preserving composition shared by built-in and third-party drawing controls.</summary>
public static class MarkupExtensions
{
    public static T Configure<T>(this T control, Action<T> configure) where T : BindableObject
    {
        if (control is null) throw new ArgumentNullException(nameof(control));
        if (configure is null) throw new ArgumentNullException(nameof(configure));
        configure(control); return control;
    }
    public static T Set<T, TOwner, TValue>(this T control, BindableProperty<TOwner, TValue> property, TValue value) where T : BindableObject where TOwner : BindableObject
        => control.Configure(c => c.SetValue(property, value));
    public static T Bind<T, TOwner, TValue, TSource, TSourceValue>(this T control, BindableProperty<TOwner, TValue> property, TypedBinding<TSource, TSourceValue> binding)
        where T : BindableObject where TOwner : BindableObject where TSource : class where TSourceValue : TValue
        => control.Configure(c => c.SetBinding(property, binding));
    /// <summary>Existing data-context, source-reference, multi and resource bindings remain usable.</summary>
    public static T Bind<T>(this T control, BindableProperty property, BindingBase binding) where T : BindableObject
        => control.Configure(c => c.SetBinding(property, binding));
    public static T DynamicResource<T>(this T control, BindableProperty property, object key, object? theme = null) where T : DrawingElement
        => control.Configure(c => c.SetDynamicResource(property, key, theme));
    public static T Resource<T>(this T control, object key, object? value) where T : DrawingElement
        => control.Configure(c => c.Resources[key] = value);
    public static T Classes<T>(this T control, params string[] classes) where T : DrawingControl
    {
        if (classes is null) throw new ArgumentNullException(nameof(classes));
        foreach (var name in classes) if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A style class must not be empty.", nameof(classes));
        return control.Configure(c => { foreach (var name in classes) c.StyleClasses.Add(name); });
    }
    public static T Children<T>(this T panel, params IDrawingElement[] children) where T : DrawingPanel => panel.Children((IEnumerable<IDrawingElement>)children);
    public static T Children<T>(this T panel, IEnumerable<IDrawingElement> children) where T : DrawingPanel
    {
        if (panel is null) throw new ArgumentNullException(nameof(panel));
        if (children is null) throw new ArgumentNullException(nameof(children));
        if (panel.IsDisposed) throw new ObjectDisposedException(nameof(panel));
        // Materialize once and validate before adopting any node; never steal another owner's children.
        var pending = new List<IDrawingElement>();
        var identities = new HashSet<IDrawingElement>(IdentityComparer.Instance);
        foreach (var child in children)
        {
            if (child is null) throw new ArgumentException("A child must not be null.", nameof(children));
            if (child.IsDisposed) throw new ObjectDisposedException(nameof(children));
            if (child is IDrawingRoot || child.VisualParent is not null || child.LogicalParent is not null || !identities.Add(child))
                throw new ArgumentException("Children must be distinct, unparented drawing elements.", nameof(children));
            for (IDrawingElement? ancestor = panel; ancestor is not null; ancestor = ancestor.LogicalParent ?? ancestor.VisualParent)
                if (ReferenceEquals(ancestor, child)) throw new ArgumentException("A child would create a cycle.", nameof(children));
            pending.Add(child);
        }
        foreach (var child in pending) panel.Children.Add(child);
        return panel;
    }
    private sealed class IdentityComparer : IEqualityComparer<IDrawingElement>
    {
        internal static readonly IdentityComparer Instance = new();
        public bool Equals(IDrawingElement? x, IDrawingElement? y) => ReferenceEquals(x, y);
        public int GetHashCode(IDrawingElement item) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item);
    }
    public static DrawingGrid Rows(this DrawingGrid grid, params GridLength[] lengths)
        => grid.Configure(c => { foreach (var length in lengths) c.RowDefinitions.Add(new RowDefinition { Height = length }); });
    public static DrawingGrid Columns(this DrawingGrid grid, params GridLength[] lengths)
        => grid.Configure(c => { foreach (var length in lengths) c.ColumnDefinitions.Add(new ColumnDefinition { Width = length }); });
    public static T Cell<T>(this T control, int row, int column, int rowSpan = 1, int columnSpan = 1) where T : DrawingElement
    {
        // Validate the complete placement before changing any attached property.
        if (row < 0 || row > 4095) throw new ArgumentOutOfRangeException(nameof(row));
        if (column < 0 || column > 4095) throw new ArgumentOutOfRangeException(nameof(column));
        if (rowSpan < 1 || rowSpan > 4096) throw new ArgumentOutOfRangeException(nameof(rowSpan));
        if (columnSpan < 1 || columnSpan > 4096) throw new ArgumentOutOfRangeException(nameof(columnSpan));
        DrawingGrid.SetRow(control, row); DrawingGrid.SetColumn(control, column);
        DrawingGrid.SetRowSpan(control, rowSpan); DrawingGrid.SetColumnSpan(control, columnSpan); return control;
    }
}
