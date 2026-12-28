using System.Drawing;

namespace MicroSugar.Mxui.Rendering.Gdi;

/// <summary>What a GDI+ session draws to.</summary>
public enum GdiDrawingPurpose
{
    /// <summary>Windows and images. Large fills, repeated grid lines and text in full-surface opacity layers
    /// use pixel-aligned fast paths.</summary>
    Screen,
    /// <summary>Printers and other device-independent targets. Everything goes through GDI+ unchanged,
    /// so the driver receives vector commands instead of masks.</summary>
    Print
}

/// <summary>Draws Mxui content to any GDI+ target. Needs neither a window nor WinForms.</summary>
public static class GdiDrawing
{
    /// <summary>Starts drawing to <paramref name="target"/>, which stays owned by the caller. The logical size and scale of
    /// <paramref name="info"/> define the coordinates. Disposing the session restores the target's state;
    /// use the session, its context and its text layouts on one thread.</summary>
    public static IDrawingSession Begin(Graphics target, RenderSurfaceInfo info, GdiDrawingPurpose purpose = GdiDrawingPurpose.Screen)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (info is null) throw new ArgumentNullException(nameof(info));
        return purpose switch
        {
            GdiDrawingPurpose.Screen => new GdiDrawingSession(target, info, static () => { }),
            GdiDrawingPurpose.Print => new GdiDrawingSession(target, info, static () => { }, screen: false),
            _ => throw new ArgumentOutOfRangeException(nameof(purpose))
        };
    }
}
