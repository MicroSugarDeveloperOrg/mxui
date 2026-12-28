namespace MicroSugar.Mxui.Markups;

/// <summary>Constructed by generated XAML code, never by runtime reflection.
/// Return an ordinary value, a local BindingBase, or an IBindableValueSource.</summary>
public abstract class MarkupExtension : IMarkupExtension
{
    public abstract object? ProvideValue(IServiceProvider serviceProvider);
}

public interface IProvideValueTarget
{
    object TargetObject { get; }
    /// <summary>A BindableProperty, or a CLR property name for a non-bindable value slot.</summary>
    object TargetProperty { get; }
}

public interface IRootObjectProvider { object RootObject { get; } }

/// <summary>Resolved lookup. Null is a valid resource value; false means missing.</summary>
public interface IResourceResolver { bool TryFindResource(object key, out object? value); }

/// <summary>A host may supply this service for live resources without implementing a drawing control.</summary>
public interface IResourceObservable : IResourceResolver
{
    IDisposable Subscribe(object key, Action<bool, object?> publish);
}
