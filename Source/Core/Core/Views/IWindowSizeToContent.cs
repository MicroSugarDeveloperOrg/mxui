namespace MicroSugar.Mxui;

/// <summary>Optional standard SizeToContent on a window. Third-party IWindow implementations without it keep manual sizing.</summary>
public interface IWindowSizeToContent
{
    SizeToContent SizeToContent { get; set; }
}

internal interface IWindowSizeToContentFrame
{
    void SetInitialSizeToContentFrame(Size frame);
}

/// <summary>Lets native content request a new window measure after its first rendered frame.</summary>
internal interface IWindowProvisionalContentMeasure
{
    WindowContentMeasure GetSizeToContentMeasure();
    void PrepareFirstShow();
}

internal enum WindowContentMeasure { Ready, AwaitingFrame, Provisional }
