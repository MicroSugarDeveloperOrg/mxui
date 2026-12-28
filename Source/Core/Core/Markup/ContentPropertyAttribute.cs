namespace MicroSugar.Mxui.Markup;

/// <summary>Declares the default XAML child slot. Read only by the build-time compiler.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class ContentPropertyAttribute : Attribute
{
    public string Name { get; }
    public ContentPropertyAttribute(string name) => Name = name;
}
