using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Compiler adapter: independently cascaded axes compose into the shared position value.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssBackgroundPosition : IBindableValueDeclaration
{
    public static DrawingCssBackgroundPosition Instance {get;}=new();
    private DrawingCssBackgroundPosition() { }
    public object Evaluate(BindableObject target,BindableProperty property)=>target is DrawingElement element?new Stream(element):throw new ArgumentException("A background position needs a drawing element.");
    private sealed class Stream(DrawingElement target):IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool,object?> publish)
        {
            void Refresh()
            {
                var x=target.GetValue(DrawingCssBackground.PositionXProperty);var y=target.GetValue(DrawingCssBackground.PositionYProperty);
                var a=x.Count;var b=y.Count;while(b!=0){var next=a%b;a=b;b=next;}
                var count=x.Count/a*y.Count;
                // Author lists are <=16; interrupted animation lists can exceed the composition budget.
                count=Math.Min(count,240);
                publish(true,DrawingBrushList<DrawingBrushPosition>.Computed(Enumerable.Range(0,count).Select(i=>new DrawingBrushPosition(x.Cycle(i).X,y.Cycle(i).Y)).ToArray()));
            }
            System.ComponentModel.PropertyChangedEventHandler changed=(_,args)=>{if(args.PropertyName is "CssBackgroundPositionX" or "CssBackgroundPositionY")Refresh();};
            target.PropertyChanged+=changed;try{Refresh();return new Lease(()=>target.PropertyChanged-=changed);}catch{target.PropertyChanged-=changed;throw;}
        }
    }
    private sealed class Lease(Action close):IDisposable { private Action? _close=close;public void Dispose(){var action=_close;_close=null;action?.Invoke();} }
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssBackgroundAxis(object input,bool horizontal):IBindableValueDeclaration,IDrawingCssContextValue,IDrawingCssInputs
{
    internal object Input => input;
    IEnumerable<object> IDrawingCssInputs.CssInputs => input is IDrawingCssInputs inputs?inputs.CssInputs:[];
    public object Resolve(DrawingElement target,BindableProperty property)
    {
        var list=(DrawingBrushList<DrawingBrushPosition>)(input is IDrawingCssContextValue context?context.Resolve(target,property):input);
        return DrawingBrushList<DrawingBrushPosition>.Computed(list.Select(position=>horizontal?new DrawingBrushPosition(position.X,default):new DrawingBrushPosition(default,position.Y)).ToArray());
    }
    public object Evaluate(BindableObject target,BindableProperty property)=>target is DrawingElement element?new DrawingCssContextValueSource(this,element,property,true,false):throw new ArgumentException("A background axis needs a drawing element.");
}
