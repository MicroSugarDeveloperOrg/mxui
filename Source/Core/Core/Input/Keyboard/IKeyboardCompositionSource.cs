namespace MicroSugar.Mxui.Input;

/// <summary>Optional synchronous IME state supplied by a native input handler. No global subscriptions.</summary>
public interface IKeyboardCompositionSource
{
    bool IsComposing { get; }
}
