namespace MicroSugar.Mxui.DrawControls;

/// <summary>Repeatable paint lists. Author lists remain bounded to 16 items;
/// computed lists can contain their least-common-multiple expansion (up to 240).
/// Incompatible pairs, including an over-budget interrupted list, combine discretely.</summary>
public static class DrawingBrushInterpolation
{
    private static int Count(int a,int b)
    {
        var x=a;var y=b;while(y!=0){var remainder=x%y;x=y;y=remainder;}
        var count=a/x*b;return count<=240?count:0;
    }
    private static DrawingLength Length(DrawingLength a,DrawingLength b,double p)
    {
        if(a.Expression is not null || b.Expression is not null)
            return DrawingLength.FromExpression(DrawingLengthExpression.Operation("add",
                DrawingLengthExpression.Operation("multiply",DrawingLengthExpression.Length(a),DrawingLengthExpression.Number(1-p)),
                DrawingLengthExpression.Operation("multiply",DrawingLengthExpression.Length(b),DrawingLengthExpression.Number(p))),a.IsPercentage||b.IsPercentage);
        double Mix(double x,double y)=>x+(y-x)*p;
        return new(Mix(a.IsPercentage?a.Value:0,b.IsPercentage?b.Value:0),true,
            Mix((a.IsPercentage?0:a.Value)+a.Offset,(b.IsPercentage?0:b.Value)+b.Offset),Mix(a.Em,b.Em),Mix(a.Rem,b.Rem));
    }
    public static bool CanInterpolatePositions(DrawingBrushList<DrawingBrushPosition> a,DrawingBrushList<DrawingBrushPosition> b)
        =>Count(a.Count,b.Count)!=0;
    public static bool CanInterpolateSizes(DrawingBrushList<DrawingBrushSize> a,DrawingBrushList<DrawingBrushSize> b)
    {
        var count=Count(a.Count,b.Count);if(count==0)return false;
        for(var i=0;i<count;i++)
        {
            var x=a.Cycle(i);var y=b.Cycle(i);
            if(x.Mode!=y.Mode||x.Mode==DrawingBrushSizeMode.Explicit&&(x.Width.HasValue!=y.Width.HasValue||x.Height.HasValue!=y.Height.HasValue))return false;
        }
        return true;
    }
    public static DrawingBrushList<DrawingBrushPosition> Positions(DrawingBrushList<DrawingBrushPosition> a,DrawingBrushList<DrawingBrushPosition> b,double p)
    {
        var count=Count(a.Count,b.Count);if(count==0)return p<.5?a:b;
        if(p==0)return a;if(p==1)return b;
        var result=new DrawingBrushPosition[count];
        for(var i=0;i<count;i++){var x=a.Cycle(i);var y=b.Cycle(i);result[i]=new(Length(x.X,y.X,p),Length(x.Y,y.Y,p));}
        return DrawingBrushList<DrawingBrushPosition>.Computed(result);
    }
    public static DrawingBrushList<DrawingBrushSize> Sizes(DrawingBrushList<DrawingBrushSize> a,DrawingBrushList<DrawingBrushSize> b,double p)
    {
        if(!CanInterpolateSizes(a,b))return p<.5?a:b;
        if(p==0)return a;if(p==1)return b;
        var result=new DrawingBrushSize[Count(a.Count,b.Count)];
        for(var i=0;i<result.Length;i++)
        {
            var x=a.Cycle(i);var y=b.Cycle(i);
            result[i]=x.Mode!=DrawingBrushSizeMode.Explicit?x:new(x.Width is { } w?Length(w,y.Width!.Value,p):null,x.Height is { } h?Length(h,y.Height!.Value,p):null);
        }
        return DrawingBrushList<DrawingBrushSize>.Computed(result);
    }
}
