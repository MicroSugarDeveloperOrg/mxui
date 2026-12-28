using System.Runtime.ExceptionServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>An explicit, ordinal name table for one drawing template or content scope.</summary>
public sealed class DrawingNameScope
{
    private readonly Dictionary<string, object> _objects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IDrawingElement> _elements = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EventHandler> _disposeHandlers = new(StringComparer.Ordinal);

    /// <summary>Raised after a name is added, removed, or replaced by unregistering and registering.</summary>
    public event EventHandler<DrawingNameChangedEventArgs>? Changed;

    public void Register(string name, IDrawingElement element)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A nonempty name is required.", nameof(name));
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed) throw new ObjectDisposedException(nameof(element));
        if (_elements.ContainsKey(name)||_objects.ContainsKey(name)) throw new InvalidOperationException($"Name '{name}' is already registered in this scope.");
        EventHandler onDisposed = (_, _) => Unregister(name, element);
        try { element.Disposed += onDisposed; }
        catch (Exception attachError)
        {
            try { element.Disposed -= onDisposed; }
            catch (Exception cleanupError) { throw new AggregateException(attachError, cleanupError); }
            throw;
        }
        _disposeHandlers.Add(name, onDisposed);
        _elements.Add(name, element);
        RaiseChanged(name);
    }

    public bool Unregister(string name, IDrawingElement element)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (!_elements.TryGetValue(name, out var current) || !ReferenceEquals(current, element)) return false;
        _elements.Remove(name);
        var onDisposed = _disposeHandlers[name];
        _disposeHandlers.Remove(name);
        Exception? detachError = null;
        try { element.Disposed -= onDisposed; }
        catch (Exception error) { detachError = error; }
        try { RaiseChanged(name); }
        catch (Exception error)
        {
            if (detachError is not null) throw new AggregateException(detachError, error);
            throw;
        }
        if (detachError is not null) ExceptionDispatchInfo.Capture(detachError).Throw();
        return true;
    }

    /// <summary>Register a nonvisual object, such as a declarative column, in this same scope.</summary>
    public void RegisterObject(string name,object value)
    {
        if(value is IDrawingElement element){Register(name,element);return;}
        if(string.IsNullOrWhiteSpace(name))throw new ArgumentException("A nonempty name is required.",nameof(name));
        if(value is null)throw new ArgumentNullException(nameof(value));
        if(_objects.ContainsKey(name)||_elements.ContainsKey(name))throw new InvalidOperationException($"Name '{name}' is already registered in this scope.");
        _objects.Add(name,value);RaiseChanged(name);
    }
    public bool UnregisterObject(string name,object value)
    {
        if(value is IDrawingElement element)return Unregister(name,element);
        if(name is null)throw new ArgumentNullException(nameof(name));
        if(!_objects.TryGetValue(name,out var current)||!ReferenceEquals(current,value))return false;
        _objects.Remove(name);RaiseChanged(name);return true;
    }
    public object? FindObject(string name)=>Find(name)??(_objects.TryGetValue(name,out var value)?value:null);

    public IDrawingElement? Find(string name)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        return _elements.TryGetValue(name, out var element) && !element.IsDisposed ? element : null;
    }

    /// <summary>Find an optional typed template part; a missing or incompatible part returns null.</summary>
    public T? Find<T>(string name) where T : class, IDrawingElement => Find(name) as T;

    /// <summary>Find a live element's registered identity without scanning its type.</summary>
    public string? FindName(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed) return null;
        foreach (var entry in _elements)
            if (ReferenceEquals(entry.Value, element)) return entry.Key;
        return null;
    }

    /// <summary>Get a required typed template part, reporting missing or incompatible declarations.</summary>
    public T Get<T>(string name) where T : class, IDrawingElement => Find<T>(name) ??
        throw new InvalidOperationException($"Template part '{name}' is missing or is not a {typeof(T).Name}.");

    private void RaiseChanged(string name)
    {
        if (Changed is null) return;
        var args = new DrawingNameChangedEventArgs(name);
        List<Exception>? errors = null;
        foreach (EventHandler<DrawingNameChangedEventArgs> handler in Changed.GetInvocationList())
        {
            try { handler(this, args); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        if (errors is null) return;
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        throw new AggregateException(errors);
    }
}

public sealed class DrawingNameChangedEventArgs : EventArgs
{
    public DrawingNameChangedEventArgs(string name) => Name = name;
    public string Name { get; }
}
