namespace MicroSugar.Mxui;

public static class ViewHandlerExtensions
{
    extension(IViewHandler viewHandler)
    {
        public bool CanInvokeMappers()
        {
            if (viewHandler.PlatformView?.IsDisposed == true)
                return false;

            return true;
        }

    }
}
