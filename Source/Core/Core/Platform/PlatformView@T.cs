namespace MicroSugar.Mxui;

public class PlatformView<T>(T platformView, nint handle, Action dispose) : PlatformView(platformView, handle, dispose), IPlatformView, IPlatformView<T>
    where T : class
{
    public new T? View => base.View as T;
}
