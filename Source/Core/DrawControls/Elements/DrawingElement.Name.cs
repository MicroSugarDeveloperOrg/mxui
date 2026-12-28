namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    private string _name = string.Empty;

    /// <summary>The declared name. Setting it does not register or rename an entry in a name scope.</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value ?? throw new ArgumentNullException(nameof(value)));
    }

    /// <summary>Find an element or other object in this element's nearest name scope.</summary>
    public object? FindName(string name)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        return DrawingTree.GetNearestNameScope(this)?.FindObject(name);
    }

    /// <summary>Register an object in this element's nearest name scope.</summary>
    public void RegisterName(string name, object scopedObject) =>
        RequireNameScope().RegisterObject(name, scopedObject);

    /// <summary>Remove the name from this element's nearest name scope.</summary>
    public void UnregisterName(string name)
    {
        var scope = RequireNameScope();
        var value = scope.FindObject(name);
        if (value is null || !scope.UnregisterObject(name, value))
            throw new ArgumentException($"Name '{name}' is not registered in this scope.", nameof(name));
    }

    private DrawingNameScope RequireNameScope() => DrawingTree.GetNearestNameScope(this)
        ?? throw new InvalidOperationException("The element has no name scope. Attach a DrawingNameScope to its logical tree first.");
}
