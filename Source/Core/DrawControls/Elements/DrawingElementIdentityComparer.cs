using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

internal sealed class DrawingElementIdentityComparer : IEqualityComparer<IDrawingElement>
{
    internal static readonly DrawingElementIdentityComparer Instance = new();
    public bool Equals(IDrawingElement? left, IDrawingElement? right) => ReferenceEquals(left, right);
    public int GetHashCode(IDrawingElement value) => value is BindableObject bindable ? bindable.ReferenceHash : RuntimeHelpers.GetHashCode(value);
}
