namespace MicroSugar.Mxui.Media;

/// <summary>
/// 常用纯色画笔预设值，与 <see cref="Colors"/> <b>一一对应</b>：
/// <see cref="Colors"/> 里每一个颜色字段，这里都有一个同名的
/// <see cref="SolidColorBrush"/> 字段，颜色值完全相同。
/// 命名习惯对齐 WPF 的 <c>System.Windows.Media.Brushes</c>。
///
/// <para>
/// <b>它解决什么</b>：写 <c>Background = new SolidColorBrush(Colors.Red)</c> 时，
/// <c>new</c> 与类型名对"我想要红色"这件事没有任何信息量，只是噪音。
/// 预设之后就是 <c>Background = Brushes.Red</c>。这对本框架尤其划算 ——
/// 映射层是"新值是否等于旧值就短路"，一次属性赋值少一次分配，
/// 在每帧重设背景的自绘场景里能省掉大量短命对象。
/// </para>
///
/// <para>
/// <b>为什么可以安全地共享静态实例</b>（这是本类成立的前提，不要改成可变）：
/// <see cref="Brush"/> 在 <see cref="Brush"/> 的类型注释里就被定义为纯粹的<b>值对象</b> ——
/// 构造后不可变，没有 setter，要换颜色只能整体替换 <c>Background</c>。
/// 因此一个 <see cref="Brushes.Red"/> 被十个控件同时引用不存在"改了一个全变了"的问题；
/// 也正因为它不可变，"共享实例"与"各自 new 一个"在行为上完全等价，
/// 区别只在于前者不分配。
/// </para>
///
/// <para>
/// <b>为什么字段类型是 <see cref="SolidColorBrush"/> 而不是 <see cref="Brush"/></b>：
/// 一是可以直接读到 <c>Brushes.Red.Color</c>（只实现纯色的平台 handler
/// 经常只关心颜色本身）；二是与 WPF 的对应类保持一致。
/// 需要 <see cref="Brush"/> 的地方照常传得进去 —— 这是子类型关系，不需要额外转换。
/// </para>
///
/// <para>
/// <b>为什么类名是 <c>Brushes</c> 而不是 <c>SolidColorBrushes</c></b>：
/// 对齐 WPF 的命名，也为将来留位置。目前<b>全部</b>预设都是纯色的，原因是
/// <see cref="LinearGradientBrush"/> / <see cref="RadialGradientBrush"/> 的形态必须由
/// 方向、起止点、半径这些参数决定，给不出"一个通用的渐变预设"；
/// 将来若出现真的有意义的固定渐变（例如某种标准的高光/描边），
/// 直接加进这个类即可，不必再开一个平行的预设类让用户记两个名字。
/// </para>
///
/// <para>
/// <b>与 <see cref="Colors"/> 的一一对应是一条被测试锁住的契约</b>：
/// <c>Core.ContractTests.BrushesContractTests</c> 用反射遍历 <see cref="Colors"/> 的公开字段，
/// 逐个断言这里存在同名同值的字段。往 <see cref="Colors"/> 加颜色时，
/// <b>必须</b>同步往这里加一个 —— 否则测试会红，而不是让用户在用的时候才发现少一个。
/// </para>
///
/// <para>
/// <b>透明度</b>：<see cref="Transparent"/> 之外的预设都是完全不透明（A=255）。
/// 需要半透明请用 <c>new SolidColorBrush(new Color(a, r, g, b))</c>，
/// 各平台对 alpha 的支持程度不同，见 <see cref="SolidColorBrush.Color"/> 的说明。
/// </para>
/// </summary>
public static class Brushes
{
    public static readonly SolidColorBrush Transparent = new(Colors.Transparent);
    public static readonly SolidColorBrush Black = new(Colors.Black);
    public static readonly SolidColorBrush White = new(Colors.White);
    public static readonly SolidColorBrush Gray = new(Colors.Gray);
    public static readonly SolidColorBrush DarkGray = new(Colors.DarkGray);
    public static readonly SolidColorBrush LightGray = new(Colors.LightGray);
    public static readonly SolidColorBrush Silver = new(Colors.Silver);

    public static readonly SolidColorBrush Red = new(Colors.Red);
    public static readonly SolidColorBrush DarkRed = new(Colors.DarkRed);
    public static readonly SolidColorBrush Crimson = new(Colors.Crimson);

    public static readonly SolidColorBrush Green = new(Colors.Green);
    public static readonly SolidColorBrush DarkGreen = new(Colors.DarkGreen);
    public static readonly SolidColorBrush LightGreen = new(Colors.LightGreen);
    public static readonly SolidColorBrush Lime = new(Colors.Lime);

    public static readonly SolidColorBrush Blue = new(Colors.Blue);
    public static readonly SolidColorBrush DarkBlue = new(Colors.DarkBlue);
    public static readonly SolidColorBrush LightBlue = new(Colors.LightBlue);
    public static readonly SolidColorBrush DodgerBlue = new(Colors.DodgerBlue);
    public static readonly SolidColorBrush Navy = new(Colors.Navy);

    public static readonly SolidColorBrush Yellow = new(Colors.Yellow);
    public static readonly SolidColorBrush Gold = new(Colors.Gold);
    public static readonly SolidColorBrush Orange = new(Colors.Orange);
    public static readonly SolidColorBrush DarkOrange = new(Colors.DarkOrange);

    public static readonly SolidColorBrush Purple = new(Colors.Purple);
    public static readonly SolidColorBrush Magenta = new(Colors.Magenta);
    public static readonly SolidColorBrush Indigo = new(Colors.Indigo);

    public static readonly SolidColorBrush Pink = new(Colors.Pink);
    public static readonly SolidColorBrush Cyan = new(Colors.Cyan);
    public static readonly SolidColorBrush Brown = new(Colors.Brown);
    public static readonly SolidColorBrush Olive = new(Colors.Olive);
    public static readonly SolidColorBrush Teal = new(Colors.Teal);
    public static readonly SolidColorBrush Maroon = new(Colors.Maroon);
    public static readonly SolidColorBrush Ivory = new(Colors.Ivory);
    public static readonly SolidColorBrush Snow = new(Colors.Snow);
    public static readonly SolidColorBrush Azure = new(Colors.Azure);
    // Standard named colours (CSS / WPF Colors, as in Avalonia), 2026-11-19.
    // Standard named colours (CSS / WPF Brushes, as in Avalonia), 2026-11-19.
    public static readonly SolidColorBrush AliceBlue = new(Colors.AliceBlue);
    public static readonly SolidColorBrush AntiqueWhite = new(Colors.AntiqueWhite);
    public static readonly SolidColorBrush Aqua = new(Colors.Aqua);
    public static readonly SolidColorBrush Aquamarine = new(Colors.Aquamarine);
    public static readonly SolidColorBrush Beige = new(Colors.Beige);
    public static readonly SolidColorBrush Bisque = new(Colors.Bisque);
    public static readonly SolidColorBrush BlanchedAlmond = new(Colors.BlanchedAlmond);
    public static readonly SolidColorBrush BlueViolet = new(Colors.BlueViolet);
    public static readonly SolidColorBrush BurlyWood = new(Colors.BurlyWood);
    public static readonly SolidColorBrush CadetBlue = new(Colors.CadetBlue);
    public static readonly SolidColorBrush Chartreuse = new(Colors.Chartreuse);
    public static readonly SolidColorBrush Chocolate = new(Colors.Chocolate);
    public static readonly SolidColorBrush Coral = new(Colors.Coral);
    public static readonly SolidColorBrush CornflowerBlue = new(Colors.CornflowerBlue);
    public static readonly SolidColorBrush Cornsilk = new(Colors.Cornsilk);
    public static readonly SolidColorBrush DarkCyan = new(Colors.DarkCyan);
    public static readonly SolidColorBrush DarkGoldenrod = new(Colors.DarkGoldenrod);
    public static readonly SolidColorBrush DarkKhaki = new(Colors.DarkKhaki);
    public static readonly SolidColorBrush DarkMagenta = new(Colors.DarkMagenta);
    public static readonly SolidColorBrush DarkOliveGreen = new(Colors.DarkOliveGreen);
    public static readonly SolidColorBrush DarkOrchid = new(Colors.DarkOrchid);
    public static readonly SolidColorBrush DarkSalmon = new(Colors.DarkSalmon);
    public static readonly SolidColorBrush DarkSeaGreen = new(Colors.DarkSeaGreen);
    public static readonly SolidColorBrush DarkSlateBlue = new(Colors.DarkSlateBlue);
    public static readonly SolidColorBrush DarkSlateGray = new(Colors.DarkSlateGray);
    public static readonly SolidColorBrush DarkTurquoise = new(Colors.DarkTurquoise);
    public static readonly SolidColorBrush DarkViolet = new(Colors.DarkViolet);
    public static readonly SolidColorBrush DeepPink = new(Colors.DeepPink);
    public static readonly SolidColorBrush DeepSkyBlue = new(Colors.DeepSkyBlue);
    public static readonly SolidColorBrush DimGray = new(Colors.DimGray);
    public static readonly SolidColorBrush Firebrick = new(Colors.Firebrick);
    public static readonly SolidColorBrush FloralWhite = new(Colors.FloralWhite);
    public static readonly SolidColorBrush ForestGreen = new(Colors.ForestGreen);
    public static readonly SolidColorBrush Fuchsia = new(Colors.Fuchsia);
    public static readonly SolidColorBrush Gainsboro = new(Colors.Gainsboro);
    public static readonly SolidColorBrush GhostWhite = new(Colors.GhostWhite);
    public static readonly SolidColorBrush Goldenrod = new(Colors.Goldenrod);
    public static readonly SolidColorBrush GreenYellow = new(Colors.GreenYellow);
    public static readonly SolidColorBrush Honeydew = new(Colors.Honeydew);
    public static readonly SolidColorBrush HotPink = new(Colors.HotPink);
    public static readonly SolidColorBrush IndianRed = new(Colors.IndianRed);
    public static readonly SolidColorBrush Khaki = new(Colors.Khaki);
    public static readonly SolidColorBrush Lavender = new(Colors.Lavender);
    public static readonly SolidColorBrush LavenderBlush = new(Colors.LavenderBlush);
    public static readonly SolidColorBrush LawnGreen = new(Colors.LawnGreen);
    public static readonly SolidColorBrush LemonChiffon = new(Colors.LemonChiffon);
    public static readonly SolidColorBrush LightCoral = new(Colors.LightCoral);
    public static readonly SolidColorBrush LightCyan = new(Colors.LightCyan);
    public static readonly SolidColorBrush LightGoldenrodYellow = new(Colors.LightGoldenrodYellow);
    public static readonly SolidColorBrush LightPink = new(Colors.LightPink);
    public static readonly SolidColorBrush LightSalmon = new(Colors.LightSalmon);
    public static readonly SolidColorBrush LightSeaGreen = new(Colors.LightSeaGreen);
    public static readonly SolidColorBrush LightSkyBlue = new(Colors.LightSkyBlue);
    public static readonly SolidColorBrush LightSlateGray = new(Colors.LightSlateGray);
    public static readonly SolidColorBrush LightSteelBlue = new(Colors.LightSteelBlue);
    public static readonly SolidColorBrush LightYellow = new(Colors.LightYellow);
    public static readonly SolidColorBrush LimeGreen = new(Colors.LimeGreen);
    public static readonly SolidColorBrush Linen = new(Colors.Linen);
    public static readonly SolidColorBrush MediumAquamarine = new(Colors.MediumAquamarine);
    public static readonly SolidColorBrush MediumBlue = new(Colors.MediumBlue);
    public static readonly SolidColorBrush MediumOrchid = new(Colors.MediumOrchid);
    public static readonly SolidColorBrush MediumPurple = new(Colors.MediumPurple);
    public static readonly SolidColorBrush MediumSeaGreen = new(Colors.MediumSeaGreen);
    public static readonly SolidColorBrush MediumSlateBlue = new(Colors.MediumSlateBlue);
    public static readonly SolidColorBrush MediumSpringGreen = new(Colors.MediumSpringGreen);
    public static readonly SolidColorBrush MediumTurquoise = new(Colors.MediumTurquoise);
    public static readonly SolidColorBrush MediumVioletRed = new(Colors.MediumVioletRed);
    public static readonly SolidColorBrush MidnightBlue = new(Colors.MidnightBlue);
    public static readonly SolidColorBrush MintCream = new(Colors.MintCream);
    public static readonly SolidColorBrush MistyRose = new(Colors.MistyRose);
    public static readonly SolidColorBrush Moccasin = new(Colors.Moccasin);
    public static readonly SolidColorBrush NavajoWhite = new(Colors.NavajoWhite);
    public static readonly SolidColorBrush OldLace = new(Colors.OldLace);
    public static readonly SolidColorBrush OliveDrab = new(Colors.OliveDrab);
    public static readonly SolidColorBrush OrangeRed = new(Colors.OrangeRed);
    public static readonly SolidColorBrush Orchid = new(Colors.Orchid);
    public static readonly SolidColorBrush PaleGoldenrod = new(Colors.PaleGoldenrod);
    public static readonly SolidColorBrush PaleGreen = new(Colors.PaleGreen);
    public static readonly SolidColorBrush PaleTurquoise = new(Colors.PaleTurquoise);
    public static readonly SolidColorBrush PaleVioletRed = new(Colors.PaleVioletRed);
    public static readonly SolidColorBrush PapayaWhip = new(Colors.PapayaWhip);
    public static readonly SolidColorBrush PeachPuff = new(Colors.PeachPuff);
    public static readonly SolidColorBrush Peru = new(Colors.Peru);
    public static readonly SolidColorBrush Plum = new(Colors.Plum);
    public static readonly SolidColorBrush PowderBlue = new(Colors.PowderBlue);
    public static readonly SolidColorBrush RosyBrown = new(Colors.RosyBrown);
    public static readonly SolidColorBrush RoyalBlue = new(Colors.RoyalBlue);
    public static readonly SolidColorBrush SaddleBrown = new(Colors.SaddleBrown);
    public static readonly SolidColorBrush Salmon = new(Colors.Salmon);
    public static readonly SolidColorBrush SandyBrown = new(Colors.SandyBrown);
    public static readonly SolidColorBrush SeaGreen = new(Colors.SeaGreen);
    public static readonly SolidColorBrush SeaShell = new(Colors.SeaShell);
    public static readonly SolidColorBrush Sienna = new(Colors.Sienna);
    public static readonly SolidColorBrush SkyBlue = new(Colors.SkyBlue);
    public static readonly SolidColorBrush SlateBlue = new(Colors.SlateBlue);
    public static readonly SolidColorBrush SlateGray = new(Colors.SlateGray);
    public static readonly SolidColorBrush SpringGreen = new(Colors.SpringGreen);
    public static readonly SolidColorBrush SteelBlue = new(Colors.SteelBlue);
    public static readonly SolidColorBrush Tan = new(Colors.Tan);
    public static readonly SolidColorBrush Thistle = new(Colors.Thistle);
    public static readonly SolidColorBrush Tomato = new(Colors.Tomato);
    public static readonly SolidColorBrush Turquoise = new(Colors.Turquoise);
    public static readonly SolidColorBrush Violet = new(Colors.Violet);
    public static readonly SolidColorBrush Wheat = new(Colors.Wheat);
    public static readonly SolidColorBrush WhiteSmoke = new(Colors.WhiteSmoke);
    public static readonly SolidColorBrush YellowGreen = new(Colors.YellowGreen);
}
