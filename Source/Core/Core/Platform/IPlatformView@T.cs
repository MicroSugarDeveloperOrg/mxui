namespace MicroSugar.Mxui;

public interface IPlatformView<T> : IPlatformView where T : class
{
    new T? View { get; }
}
