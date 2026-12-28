namespace MicroSugar.Mxui.DrawControls;

/// <summary>A reusable drawing style or theme package. Native views are not styled by this contract.</summary>
public interface IDrawingStyle
{
    DrawingResourceDictionary? Resources { get; }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="root"></param>
    /// <param name="applicationScope"></param>
    /// <param name="scopeDepth">For external scopes: zero is Application; larger values are nearer native containers.</param>
    /// <returns></returns>
    IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0);
}
