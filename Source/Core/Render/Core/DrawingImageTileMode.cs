namespace MicroSugar.Mxui.Rendering;

/// <summary>Controls how an image brush extends its centered base tile along one axis.</summary>
public enum DrawingImageTileMode
{
    /// <summary>Draw only the centered base tile.</summary>
    None,

    /// <summary>Repeat the tile without changing sample orientation.</summary>
    Repeat,

    /// <summary>Repeat the tile and reverse every odd tile along this axis.</summary>
    Mirror
}

