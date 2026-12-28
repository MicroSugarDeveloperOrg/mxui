using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>A picture that an <see cref="Image"/> cannot show.</summary>
public sealed class ImageFailedEventArgs(ImageSource source, Exception error) : EventArgs
{
    /// <summary>The source that failed. It may no longer be the control's current one when handlers change it.</summary>
    public ImageSource Source { get; } = source ?? throw new ArgumentNullException(nameof(source));

    /// <summary>
    /// Why it cannot be shown: an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when it cannot be
    /// opened, an <see cref="InvalidDataException"/> when it cannot be decoded.
    /// </summary>
    public Exception Error { get; } = error ?? throw new ArgumentNullException(nameof(error));
}
