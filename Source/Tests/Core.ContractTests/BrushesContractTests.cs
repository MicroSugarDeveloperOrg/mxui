using System;
using System.Reflection;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="Brushes"/> 与 <see cref="Colors"/> 的
/// <b>一一对应契约</b>回归护栏。
///
/// <para>
/// <see cref="Brushes"/> 存在的意义只是"把 <c>new SolidColorBrush(Colors.X)</c> 写成
/// <c>Brushes.X</c>"，所以它唯一可能出的错不是逻辑错，而是<b>漏抄</b>：
/// 往 <see cref="Colors"/> 加了一个颜色却忘了往 <see cref="Brushes"/> 加画笔。
/// 这种错编译器不管，用户在写代码时才会发现"怎么少一个"，
/// 于是这里用反射把它变成一条会红的测试。
/// </para>
///
/// <para>
/// <b>为什么测试用反射而不是逐个断言</b>：逐个写 <c>Brushes.Red</c> / <c>Colors.Red</c> 的
/// 断言等于把两张表抄第三遍 —— 漏的那个颜色同样会被漏掉第三次，测试反倒是绿的。
/// 反射遍历才能保证"新加的颜色自动被覆盖到"。
/// </para>
///
/// <para>
/// <b>为什么这些测试不需要加载平台程序集</b>：<see cref="Color"/> /
/// <see cref="SolidColorBrush"/> 的相等判断都是 Core 层的值语义。
/// 各平台是否真的把颜色映射对了，靠编译探针 + 各桥的渲染测试 + 实机验证保证 ——
/// 那是另一层的事，不是这些测试能触及的。
/// </para>
/// </summary>
[TestClass]
public class BrushesContractTests
{
    /// <summary>
    /// 取一个类型上所有"公开静态字段"。预设表的字段就该长这样，其它形态都是错。
    /// </summary>
    private static FieldInfo[] PublicStaticFields(Type type)
        => type.GetFields(BindingFlags.Public | BindingFlags.Static);

    /// <summary>
    /// <see cref="Colors"/> 里的每个颜色，在 <see cref="Brushes"/> 里都必须有<b>同名且同值</b>的画笔。
    ///
    /// <para>
    /// 断言"同值"而不只是"同名"，是因为抄错数字（<c>Brushes.Teal = new(Colors.Brown)</c>）
    /// 比漏抄更难发现 —— 名字对了、能编译、运行起来就是颜色不对。
    /// </para>
    /// </summary>
    [TestMethod]
    public void Colors的每个颜色都必须有同名同值的画笔预设()
    {
        var colorFields = PublicStaticFields(typeof(Colors));
        Assert.IsTrue(colorFields.Length > 0, "前提：Colors 里至少得有一个颜色，否则这个测试什么都没测");

        foreach (var colorField in colorFields)
        {
            var brushField = typeof(Brushes).GetField(
                colorField.Name, BindingFlags.Public | BindingFlags.Static);

            Assert.IsNotNull(brushField,
                $"Colors.{colorField.Name} 没有对应的 Brushes.{colorField.Name} —— " +
                "往 Colors 加颜色时必须同步往 Brushes 加一个同名的。");

            var expected = (Color)colorField.GetValue(null)!;
            var actual = (SolidColorBrush)brushField.GetValue(null)!;

            Assert.AreEqual(expected, actual.Color,
                $"Brushes.{colorField.Name} 的颜色与 Colors.{colorField.Name} 不一致（疑似抄错值）");
        }
    }

    /// <summary>
    /// 反向：<see cref="Brushes"/> 也不许有 <see cref="Colors"/> 里没有的字段。
    ///
    /// <para>
    /// 少了这一半，"一一对应"就只是"包含"：有人把 <c>Brushes.Teal</c> 改成手写
    /// <c>new Color(0, 128, 128)</c> 而 Colors 那边改了值，两边就悄悄分叉了；
    /// 也会有人在这里塞一个 <c>Colors</c> 里不存在的私有预设，
    /// 让"预设表只有一份真源"这个前提失效。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 画笔预设不得多出Colors中没有的字段()
    {
        foreach (var brushField in PublicStaticFields(typeof(Brushes)))
        {
            Assert.IsNotNull(
                typeof(Colors).GetField(brushField.Name, BindingFlags.Public | BindingFlags.Static),
                $"Brushes.{brushField.Name} 在 Colors 里没有同名颜色 —— " +
                "预设值的真源只有 Colors 一份，这里不该出现它没有的东西。");

            Assert.AreEqual(typeof(SolidColorBrush), brushField.FieldType,
                $"Brushes.{brushField.Name} 的类型必须正好是 SolidColorBrush —— " +
                "声明成 Brush 会让调用方读不到 .Color，声明成派生类型会让预设表不再统一。");
        }
    }

    /// <summary>
    /// 预设字段必须是 <c>static readonly</c>。
    ///
    /// <para>
    /// 锁住"它是共享的值对象，不是每次访问都新建的工厂"。
    /// <b>不能是 <c>const</c></b>（<see cref="SolidColorBrush"/> 是引用类型，C# 不允许）；
    /// <b>也不能是属性</b> —— 属性会让人以为"每次拿到的是新的、可以随便改"，
    /// 而这里的整个价值就在于它是不可变的共享实例。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 画笔预设必须是静态只读字段()
    {
        foreach (var brushField in PublicStaticFields(typeof(Brushes)))
        {
            Assert.IsTrue(brushField.IsStatic,
                $"Brushes.{brushField.Name} 必须是静态的 —— 预设是一条共享的，不是每个实例一份");
            Assert.IsTrue(brushField.IsInitOnly,
                $"Brushes.{brushField.Name} 必须是 readonly —— 预设不允许在运行期被换掉");
            Assert.IsFalse(brushField.IsLiteral,
                $"Brushes.{brushField.Name} 不能是 const —— Brush 是引用类型，做不了编译期常量");
        }
    }

    /// <summary>
    /// 共享的预设实例，必须与用户自己 <c>new</c> 出来的等价实例<b>相等且同哈希</b>。
    ///
    /// <para>
    /// 这是"预设可以直接替换掉 <c>new SolidColorBrush(Colors.X)</c>"的<b>真正依据</b>：
    /// 各平台映射层拿"新值是否等于旧值"做短路（避免每趟布局都重写原生属性）。
    /// 若 <see cref="SolidColorBrush"/> 的相等退化成引用比较，
    /// 那么"原本用 new、现在改用静态预设"就会让短路在所有旧代码上突然成立、
    /// 在所有新代码上突然不成立 —— 两种写法行为不一致才是最难查的。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 共享预设与自建的等价实例必须相等且同哈希()
    {
        var built = new SolidColorBrush(Colors.Red);

        Assert.IsTrue(Brushes.Red.Equals(built),
            "Brushes.Red 必须等于 new SolidColorBrush(Colors.Red) —— 否则两种写法会被映射层判为不同值");
        Assert.IsTrue(built.Equals(Brushes.Red), "相等必须是对称的");
        Assert.AreEqual(Brushes.Red.GetHashCode(), built.GetHashCode(),
            "相等对象的哈希必须一致（否则放进字典会找不到）");

        Assert.IsFalse(Brushes.Red.Equals(new SolidColorBrush(Colors.Blue)),
            "前提：不同颜色必须判为不等，否则上面几条断言没有意义");
    }
}
