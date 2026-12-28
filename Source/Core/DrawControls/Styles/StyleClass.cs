using System.Collections.Concurrent;
using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Conditional style classes (Avalonia <c>Classes.name</c>): a true condition or mapped value adds the class to
/// <see cref="IStyleable.StyleClasses"/>, a false one removes it, including a same-named class added by hand.</summary>
public static class StyleClass
{
    private static readonly ConcurrentDictionary<string, BindableProperty<DrawingElement, bool>> Conditions = new(StringComparer.Ordinal);

    public static readonly BindableProperty<DrawingElement, object?> ValueProperty =
        BindableProperty<DrawingElement, object?>.CreateAttached(typeof(StyleClass), "Value", null,
            propertyChanged: static (element, _, _) => UpdateMappedClass(element));

    public static readonly BindableProperty<DrawingElement, string?> PrefixProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(StyleClass), "Prefix", null,
            propertyChanged: static (element, _, _) => UpdateMappedClass(element));

    public static object? GetValue(DrawingElement element) => element.GetValue(ValueProperty);
    public static void SetValue(DrawingElement element, object? value) => element.SetValue(ValueProperty, value);
    public static string? GetPrefix(DrawingElement element) => element.GetValue(PrefixProperty);
    public static void SetPrefix(DrawingElement element, string? value) => element.SetValue(PrefixProperty, value);

    /// <summary>Gets the Boolean property that controls the given case-sensitive class on a styleable drawing element.</summary>
    public static BindableProperty<DrawingElement, bool> ConditionProperty(string name)
    {
        if (!IsClassName(name)) throw new ArgumentException("Invalid style class name.", nameof(name));
        return Conditions.GetOrAdd(name, static name =>
            BindableProperty<DrawingElement, bool>.CreateAttached(typeof(StyleClass), "Classes." + name, false,
                propertyChanged: (element, _, enabled) => element.SetConditionClass(name, enabled)));
    }

    internal static bool Matches(IStyleable target, string name) => target.StyleClasses.Contains(name);

    private static void UpdateMappedClass(DrawingElement element)
    {
        var prefix = GetPrefix(element) ?? "";
        var name = GetValue(element) switch
        {
            null or false => null,
            true => prefix,
            var value => prefix + Convert.ToString(value, CultureInfo.InvariantCulture)
        };
        element.SetMappedClass(IsClassName(name) ? name : null);
    }

    private static bool IsClassName(string? name) => name is { Length: > 0 } &&
        (IsStart(name[0]) || name[0] == '-' && name.Length > 1 && (IsStart(name[1]) || name[1] == '-')) &&
        name.All(static character => IsStart(character) || character == '-' || character is >= '0' and <= '9');

    private static bool IsStart(char character) => character is '_' or >= 'a' and <= 'z' or >= 'A' and <= 'Z';
}

public abstract partial class DrawingElement
{
    // Avalonia Classes: a condition or a mapped value adds its class to the element's StyleClasses when it becomes
    // true and removes that name (including a same-named class added by hand) when it becomes false. StyleClasses is the
    // only record, so Contains, Count, enumeration and selectors agree, and the collection reports each actual change once.
    // A class removed through StyleClasses.Remove returns the next time its condition becomes true.
    private string? _mappedStyleClass;

    internal void SetConditionClass(string name, bool enabled)
    {
        if (IsDisposed || this is not IStyleable target) return;
        if (enabled ? AddStyleClass(target, name) : RemoveStyleClass(target, name)) NotifyStyleClassesChanged(target);
    }

    internal void SetMappedClass(string? name)
    {
        if (IsDisposed || this is not IStyleable target) return;
        var previous = _mappedStyleClass;
        if (previous == name) return;
        _mappedStyleClass = name;
        var changed = previous is not null && RemoveStyleClass(target, previous);
        if (name is not null) changed |= AddStyleClass(target, name);
        if (changed) NotifyStyleClassesChanged(target);
    }

    private static bool AddStyleClass(IStyleable target, string name)
    {
        if (target.StyleClasses.Contains(name)) return false;
        target.StyleClasses.Add(name);
        return true;
    }

    private static bool RemoveStyleClass(IStyleable target, string name)
    {
        var removed = false;
        while (target.StyleClasses.Remove(name)) removed = true;
        return removed;
    }

    // DrawingControl.StyleClasses notifies its own style session; other IStyleable elements rely on the input observer.
    private static void NotifyStyleClassesChanged(IStyleable target)
    {
        if (target is not DrawingControl) DrawingStyleInputObserver.NotifyConditionalClassesChanged(target);
    }
}
