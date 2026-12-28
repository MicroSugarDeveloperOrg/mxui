namespace MicroSugar.Mxui;

/// <summary>
/// Native single-content composition control. It reuses every platform's existing IPanel handler;
/// a DrawingScene must enter through DrawingContentView, never as a native child directly.
/// </summary>
public class UserControl : Panel, IUserControl
{
    private IVirtualView? _content;

    public IVirtualView? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value)) return;
            var previous = _content;
            if (previous is not null) Children.Remove(previous);
            try
            {
                if (value is not null) Children.Add(value);
                _content = value;
            }
            catch
            {
                if (previous is not null) Children.Add(previous);
                throw;
            }
        }
    }
}
