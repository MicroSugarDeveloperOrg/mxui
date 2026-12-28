namespace MicroSugar.Mxui.Markups;

/// <summary>Provides a XAML value without requiring a particular base class.
/// Return an ordinary value, a local BindingBase, or an IBindableValueSource.</summary>
public interface IMarkupExtension
{
    object? ProvideValue(IServiceProvider serviceProvider);
}
