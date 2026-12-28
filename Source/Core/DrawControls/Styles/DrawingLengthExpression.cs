using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable, statically compiled length math. No runtime text parsing.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingLengthExpression
{
    private readonly string _operation;
    private readonly DrawingLength _literal;
    private readonly double _number;
    private readonly string? _name;
    private readonly DrawingLengthExpression[] _arguments;
    private DrawingLengthExpression(string operation,DrawingLength literal=default,double number=0,string? name=null,params DrawingLengthExpression[] arguments)
    { _operation=operation;_literal=literal;_number=number;_name=name;_arguments=arguments; }
    public static DrawingLengthExpression Length(DrawingLength value)=>DrawingLength.IsFinite(value)?new("length",literal:value):throw new ArgumentOutOfRangeException(nameof(value));
    public static DrawingLengthExpression Number(double value)=>double.IsNaN(value)||double.IsInfinity(value)?throw new ArgumentOutOfRangeException(nameof(value)):new("number",number:value);
    public static DrawingLengthExpression Viewport(double width,double height)=>DrawingLength.IsFinite(new DrawingLength(width,false,0,height,0))?new("viewport",literal:new DrawingLength(width,false,0,height,0)):throw new ArgumentOutOfRangeException(nameof(width));
    public static DrawingLengthExpression Variable(string name,DrawingLengthExpression? fallback=null)=>new("variable",name:DrawingStyleVariableReference.ValidName(name),arguments:fallback is null?[]:[fallback]);
    public static DrawingLengthExpression Operation(string operation,params DrawingLengthExpression[] arguments)
    {
        if(arguments is null||arguments.Any(value=>value is null)||operation switch {
            "add" or "subtract" or "multiply" or "divide"=>arguments.Length!=2,
            "min" or "max"=>arguments.Length is <1 or >256,
            "clamp"=>arguments.Length!=3,_=>true })throw new ArgumentException("Invalid compiled length operation.");
        return new(operation,arguments:(DrawingLengthExpression[])arguments.Clone());
    }
    internal DrawingLengthExpression Bind(DrawingElement target,double font,double root,int depth=0,HashSet<string>? active=null)
    {
        if(depth>64)throw new ArgumentOutOfRangeException(nameof(depth),"CSS length expression exceeds its context budget.");
        if(_operation=="length")return Length(_literal.WithContext(target,font,root));
        if(_operation=="number")return this;
        if(_operation=="viewport")
        {
            var scene=DrawingTree.GetVisualRoot(target) as DrawingScene??DrawingTree.GetVisualTreeRoot(target) as DrawingScene;
            var size=scene?.SurfaceInfo?.LogicalSize??new Size(scene?.LayoutRect.Width??0,scene?.LayoutRect.Height??0);
            return Length(new(_literal.Value*size.Width/100+_literal.Em*size.Height/100));
        }
        if(_operation=="variable")
        {
            active??=new(StringComparer.Ordinal);
            if(active.Add(_name!))
            {
                try
                {
                    if(DrawingStyleSheet.TryResolveVariable(new DrawingStyleVariableReference(_name!),target.CssVariables,target,out var value))
                    {
                        var expression=value switch {DrawingCssLengthValue scalar=>scalar.Length.Expression??Length(scalar.Length),DrawingLength length=>length.Expression??Length(length),
                            double number=>Number(number),int number=>Number(number),DrawingStyleLiteral {Value:double number}=>Number(number),_=>null};
                        if(expression is not null)return expression.Bind(target,font,root,depth+1,active);
                        throw new ArgumentOutOfRangeException(nameof(value),"The defined CSS variable has incompatible dimensions.");
                    }
                }
                finally{active.Remove(_name!);}
            }
            if(_arguments.Length!=0)return _arguments[0].Bind(target,font,root,depth+1,active);
            throw new ArgumentOutOfRangeException(nameof(_name),"Missing, cyclic or incompatible CSS length variable.");
        }
        return new(_operation,arguments:_arguments.Select(value=>value.Bind(target,font,root,depth+1,active)).ToArray());
    }
    internal bool HasPercentage=>_operation=="length"? _literal.IsPercentage&&_literal.Value!=0 :_arguments.Any(value=>value.HasPercentage);
    internal IEnumerable<object> Inputs
    { get {if(_operation=="variable")yield return new DrawingStyleVariableReference(_name!);foreach(var argument in _arguments)foreach(var input in argument.Inputs)yield return input;} }
    private (double Value,bool Length) Calculate(double basis,double font,double root,int depth)
    {
        if(depth>64)throw new ArgumentOutOfRangeException(nameof(depth));
        if(_operation=="number")return(_number,false);
        if(_operation=="length")return(_literal.Resolve(basis,font,root),true);
        if(_operation is "variable" or "viewport")throw new ArgumentOutOfRangeException(nameof(basis),"A context-dependent length must be bound before layout.");
        var first=_arguments[0].Calculate(basis,font,root,depth+1);
        var result=first.Value;
        for(var i=1;i<_arguments.Length;i++)
        {
            var next=_arguments[i].Calculate(basis,font,root,depth+1);
            if(_operation is "multiply" or "divide")
            {
                if(_operation=="divide"&&(next.Length||next.Value==0)||_operation=="multiply"&&first.Length&&next.Length)throw new ArgumentOutOfRangeException(nameof(basis),"Invalid CSS length dimensions or zero divisor.");
                result=_operation=="divide"?result/next.Value:result*next.Value;first=(result,first.Length||next.Length);
            }
            else
            {
                if(first.Length!=next.Length)throw new ArgumentOutOfRangeException(nameof(basis),"CSS math cannot mix a number with a length.");
                result=_operation switch {"add"=>result+next.Value,"subtract"=>result-next.Value,"min"=>Math.Min(result,next.Value),"max"=>Math.Max(result,next.Value),
                    "clamp" when i==1=>next.Value,"clamp"=>Math.Max(first.Value,Math.Min(result,next.Value)),_=>throw new InvalidOperationException()};
            }
        }
        if(double.IsNaN(result)||double.IsInfinity(result))throw new ArgumentOutOfRangeException(nameof(basis));
        return(result,first.Length);
    }
    internal double Resolve(double basis,double font,double root)
    {
        var value=Calculate(basis,font,root,0);
        if(double.IsNaN(value.Value)||double.IsInfinity(value.Value))throw new ArgumentOutOfRangeException(nameof(basis));
        if(!value.Length&&value.Value!=0)throw new ArgumentOutOfRangeException(nameof(basis),"A CSS length expression produced a nonzero number.");
        return value.Value;
    }
}

public abstract partial class DrawingElement
{
    private static readonly IReadOnlyDictionary<string,object> EmptyCssVariables=new Dictionary<string,object>();
    internal IReadOnlyDictionary<string,object> CssVariables {get;private set;}=EmptyCssVariables;
    internal event Action? CssVariablesChanged;
    internal void SetCssVariables(IReadOnlyDictionary<string,object> values)
    {
        // Most template parts have no CSS variables. Keep that settlement
        // allocation-free; nonempty declarations still compare current values.
        if (CssVariables.Count == values.Count)
        {
            if (values.Count == 0) return;
            var equal = true;
            foreach (var pair in CssVariables)
                if (!values.TryGetValue(pair.Key, out var value) || !Equals(pair.Value, value))
                { equal = false; break; }
            if (equal) return;
        }
        CssVariables=values;CssVariablesChanged?.Invoke();
    }
}
internal interface IDrawingCssInputs { IEnumerable<object> CssInputs {get;} }
