using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Explicit AOT-safe lazy child loading. Expansion never performs blocking I/O.</summary>
public interface IDrawingAsyncTree
{
    Func<object, bool>? HasUnloadedChildren { get; set; }
    Func<object, CancellationToken, Task<IEnumerable?>>? LoadChildrenAsync { get; set; }
    Task<bool> ExpandAsync(object item);
    Exception? LoadError { get; }
    IMxuiDispatcher? Dispatcher { get; set; }
}
