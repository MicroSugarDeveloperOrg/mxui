namespace MicroSugar.Mxui.Headless;

/// <summary>Specifies the application created for each headless test in this assembly.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class HeadlessTestApplicationAttribute(Type applicationType) : Attribute
{
    public Type ApplicationType { get; } = applicationType ?? throw new ArgumentNullException(nameof(applicationType));
}
