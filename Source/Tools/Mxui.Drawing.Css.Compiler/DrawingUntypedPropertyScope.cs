using System.Text.Json.Nodes;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Properties whose static field is a non-generic BindableProperty. The compiler cannot use them because
/// generated code relies on the field's value type, so errors name the declaration to write instead of only
/// reporting an unregistered property.</summary>
internal static class DrawingUntypedPropertyScope
{
    private static readonly AsyncLocal<JsonObject?> current = new();
    internal static IDisposable Enter(JsonObject? table)
    {
        var previous = current.Value;
        current.Value = table;
        return new Restore(previous);
    }
    /// <param name="typeName">Fully qualified owner, as in the object tables.</param>
    /// <param name="property">CLR property name.</param>
    internal static string? Describe(string typeName, string property) => DescribeAttached(typeName + "." + property);
    /// <param name="name">Attached property as written: "Type.Name", or "{using:Namespace}Type.Name".</param>
    internal static string? DescribeAttached(string name) => current.Value?[name]?.GetValue<string>();
    private sealed class Restore(JsonObject? previous) : IDisposable { public void Dispose() => current.Value = previous; }
}
