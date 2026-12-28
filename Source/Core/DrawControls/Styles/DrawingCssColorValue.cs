using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A compiled keyframe color reference, resolved at the current timeline sample.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssColorValue(object input) : IDrawingCssContextValue, IDrawingCssInputs
{
    IEnumerable<object> IDrawingCssInputs.CssInputs => [input];
    public object Resolve(DrawingElement target, BindableProperty property)
    {
        var color=ResolveColor(input,target,property,0);
        return typeof(Brush).IsAssignableFrom(property.PropertyType)?new SolidColorBrush(color):color;
    }
    internal static Color ResolveColor(object? value,DrawingElement target,BindableProperty property,int depth)
    {
        if(depth>64)throw new ArgumentOutOfRangeException(nameof(depth));
        if(value is DrawingStyleVariableReference variable)
            return DrawingStyleSheet.TryResolveVariable(variable,target.CssVariables,target,out var result)?ResolveColor(result,target,property,depth+1):throw new ArgumentOutOfRangeException(nameof(value));
        if(value is DrawingStyleResourceReference resource)
            return target.TryFindResource(resource.Key,target.ActualThemeVariant,out var result)?ResolveColor(resource.ConvertValue(result),target,property,depth+1):throw new ArgumentOutOfRangeException(nameof(value));
        if(value is DrawingStyleLiteral literal)return ResolveColor(literal.Value,target,property,depth+1);
        if(value is DrawingCurrentColor)
        {
            var seen=new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
            for(IDrawingElement? node=property.Name=="Foreground"?target.LogicalParent??target.TemplatedParent:target;node is not null&&seen.Add(node);node=node.LogicalParent??node.TemplatedParent)
                if(node is BindableObject owner&&BindableProperty.FindRegistered(owner.GetType(),"Foreground") is {} foreground)
                { var color=owner.GetValue(foreground);if(color is Brush brush)return DrawingTextBrush.SolidColor(brush);if(color is Color direct)return direct; }
            return Colors.Black;
        }
        return value switch {Color color=>color,SolidColorBrush brush=>brush.Color,DrawingCssPaint paint=>paint.MotionColor(target,property,depth+1),_=>throw new ArgumentOutOfRangeException(nameof(value),"A dynamic color endpoint is unresolved or incompatible.")};
    }
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed partial class DrawingCssPaint
{
    internal Color MotionColor(DrawingElement target,BindableProperty property,int depth)
    {
        if(_kind!=PaintKind.Color)throw new ArgumentOutOfRangeException(nameof(property));
        var first=DrawingCssColorValue.ResolveColor(_colors[0],target,property,depth+1);
        var second=DrawingCssColorValue.ResolveColor(_colors[1],target,property,depth+1);
        return Color.Mix(first,second,_firstWeight,_secondWeight,_space,_hue);
    }
}
