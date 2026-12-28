namespace MicroSugar.Mxui;

/// <summary>
/// 平台无关的点值类型。
///
/// 与 <see cref="Size"/> / <see cref="Rect"/> 同源：netstandard2.0 下
/// <c>System.Drawing.Point</c> / <c>Windows.Foundation.Point</c> 均不可用（或与平台类型撞名），
/// 所以坐标契约必须自带一份。单位是逻辑像素。
///
/// <para>
/// <b>命名提醒（实测过，不是理论风险）</b>：本类型刻意不加框架前缀（与 <see cref="Size"/> 一致）。
/// 它的命名空间是 <c>MicroSugar.Mxui</c>，而<b>所有 Bridge 的命名空间都在它之内</b>
/// （<c>MicroSugar.Mxui.WinForms</c> / <c>MicroSugar.Mxui.GTK</c> …）。
/// C# 的名字查找里<b>外层命名空间优先于 using</b>，所以平台侧的 <c>Point</c> 会被本类型
/// <b>静默遮蔽</b> —— 不是 CS0104 二义，而是裸名直接绑到本类型上，
/// 报错形式是"类型转换失败"或"运算符不适用"，很容易看歪。
/// </para>
///
/// <para>
/// 实测：加上本类型后，<c>Mxui.WinForms</c> 的 <c>ButtonHandler</c> 里那句
/// <c>new Point(x, y)</c>（原意是 <c>System.Drawing.Point</c>）立刻编译失败。
/// 仓库里对 <see cref="Size"/> 早就有同款处理 —— 平台侧同名类型走 <c>using</c> 别名
/// （见 WinForms <c>ButtonHandler</c> 的 <c>WinFormsSize</c> / <c>WinFormsPoint</c>）。
/// <b>往 <c>MicroSugar.Mxui</c> 根命名空间加公共类型时，一定要先想一遍它会不会遮蔽
/// 某个平台的原生类型</b>。
/// </para>
/// </summary>
public readonly struct Point : IEquatable<Point>
{
    /// <summary>X 坐标。</summary>
    public double X { get; }

    /// <summary>Y 坐标。</summary>
    public double Y { get; }

    public Point(double x, double y)
    {
        X = x;
        Y = y;
    }

    public static Point Zero => new(0d, 0d);

    public bool Equals(Point other) => X == other.X && Y == other.Y;

    public override bool Equals(object? obj) => obj is Point p && Equals(p);

    public override int GetHashCode() => (X, Y).GetHashCode();

    public override string ToString() => $"{X:0.###},{Y:0.###}";
}
