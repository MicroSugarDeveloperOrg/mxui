namespace MicroSugar.Mxui.Input;

/// <summary>跨平台鼠标指针形状，可由 View.Cursor 或自绘控件 Cursor 样式设置。
/// WinForms、WinUI、GTK3/GTK4 和浏览器映射到各自的系统指针。
/// Android API 24+ 在鼠标场景使用 PointerIcon；纯触摸输入没有鼠标指针。
/// macOS 使用 NSCursor，部分形状采用近似映射；iOS 当前没有形状设置实现。
/// 不支持的形状由平台回退，不保证各系统的图案完全一致。
/// </summary>
[MicroSugar.Mxui.Markup.XamlValue("cursor-shape")]
public enum CursorShape
{
    /// <summary>默认光标。交还平台决定 —— 通常等价于 Arrow，
    /// 但在某些控件上平台可能用 IBeam（输入框）等更合适的光标，
    /// 所以"默认"与"箭头"语义上分开。</summary>
    Default,

    /// <summary>箭头（普通指向）。</summary>
    Arrow,

    /// <summary> I-beam（文本输入）。</summary>
    IBeam,

    /// <summary>等待（沙漏/转圈）。部分平台上同时保留箭头。</summary>
    Wait,

    /// <summary>十字准星。</summary>
    Cross,

    /// <summary>上下双箭头（垂直调整大小）。</summary>
    SizeUpDown,

    /// <summary>左右双箭头（水平调整大小）。</summary>
    SizeLeftRight,

    /// <summary>四向箭头（移动/全方向调整大小）。</summary>
    SizeAll,

    /// <summary>禁止（圆圈带斜线）。</summary>
    No,

    /// <summary>手形（链接/可点击）。</summary>
    Hand,

    /// <summary>帮助（箭头带问号）。</summary>
    Help,

    /// <summary>上箭头。</summary>
    UpArrow,
    /// <summary>North-west / south-east diagonal resize.</summary>
    SizeNorthWestSouthEast,
    /// <summary>North-east / south-west diagonal resize.</summary>
    SizeNorthEastSouthWest,
    /// <summary>No cursor: the pointer is hidden while over the element (standard StandardCursorType.None).</summary>
    None,
}
