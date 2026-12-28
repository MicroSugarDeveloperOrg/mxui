namespace MicroSugar.Mxui.DrawControls;

public enum DrawingMultiSelectMode { Multiple, Tags }

/// <summary>Template-local selection presentation. Functional selection and editing remain with the owner.</summary>
public interface IDrawingMultiSelectPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingMultiSelectPresentationContext context);
    void Synchronize();
}

public interface IDrawingMultiSelectPresentationContext
{
    bool IsActive { get; }
    IDrawingElement Scope { get; }
    IReadOnlyList<DrawingMultiSelectEntry> Selection { get; }
    IDrawingDataTemplate? ItemTemplate { get; }
    int MaxTagCount { get; }
    bool IsResponsiveTagCount { get; }
    int MaxTagTextLength { get; }
    bool CanRemove(object? value);
    bool Remove(object? value);
}

/// <summary>Immutable snapshot for templates; Item is borrowed application data.</summary>
public sealed record DrawingMultiSelectEntry(object? Value, object? Item, string Text, bool IsEnabled);
