namespace MicroSugar.Mxui;

public interface IPlatformView : IDisposable
{
    nint Handle { get; }
    object? View { get; }
    bool IsDisposed { get; }

}
