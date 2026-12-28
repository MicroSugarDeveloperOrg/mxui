namespace MicroSugar.Mxui.Rendering;

/// <summary>Recognizes failures that only a new graphics device can fix: the system removed or reset the
/// device, or Direct2D asks for its target to be recreated.</summary>
internal static class GraphicsDeviceLoss
{
    internal static bool Matches(Exception? error) => error is not null &&
        (unchecked((uint)error.HResult) is 0x887A0005 or 0x887A0006 or 0x887A0007 or 0x887A0020 or 0x8899000C ||
            (error is AggregateException aggregate ? aggregate.InnerExceptions.Any(Matches) : Matches(error.InnerException)));
}
