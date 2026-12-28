namespace MicroSugar.Mxui.GallerySample;

public interface IGalleryWindowSession : IDisposable
{
    Task SaveAsync(bool closing);
}
