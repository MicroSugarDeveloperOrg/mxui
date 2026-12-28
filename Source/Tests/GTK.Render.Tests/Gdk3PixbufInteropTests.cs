using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <c>Gdk3Interop</c> 的 P/Invoke 库名守卫（2026-09-30 加）。
///
/// <para>
/// <b>背景</b>：三个 <c>gdk_pixbuf_*</c> 曾被声明在 <c>libgdk-3-*</c> 下，而它们由
/// <b>独立的 gdk-pixbuf 库</b>导出 —— 本机实测 <c>libgdk-3-0.dll</c> 导出 673 个符号、
/// 一个 <c>gdk_pixbuf_*</c> 都没有；<c>libgdk_pixbuf-2.0-0.dll</c> 导出 136 个、三个都在。
/// 后果是每次调用抛 <c>EntryPointNotFoundException</c>，而它被
/// <c>GtkClipboardPlatform.SetImage</c> 的 <c>catch</c> 吞成 <c>false</c> ——
/// 症状是"文本通道一切正常、位图写入恒失败"，最容易被误判成"平台不支持位图"。
/// </para>
///
/// <para>
/// <b>本测试钉两件事</b>：① 声明必须指向 gdk-pixbuf 库（静态，任何机器都跑）；
/// ② 那个库若在本机可加载，则必须真的导出所声明的入口点（运行期，需要 PATH 上有 GTK3）。
/// 放在 <c>GTK.Render.Tests</c> 是因为它是唯一引用得到 <c>Mxui.GTK</c> 的既有测试工程
/// （<c>Mxui.GTK.Render</c> 依赖主桥，ProjectReference 传递可见；<c>InternalsVisibleTo</c> 也早已开好）。
/// </para>
/// </summary>
[TestClass]
public class Gdk3PixbufInteropTests
{
    // 直接 typeof 走 InternalsVisibleTo("GTK.Render.Tests")（在 Mxui.GTK/Properties/AssemblyInfo.cs）。
    // 比按名字反射强：将来类名改掉会变成**编译错误**，而不是让守卫静默变绿。
    private const BindingFlags Externs = BindingFlags.NonPublic | BindingFlags.Static;

    private static MethodInfo[] ExternsNamed(string prefix) =>
        typeof(Gdk3Interop).GetMethods(Externs)
               .Where(m => m.Name.StartsWith(prefix, StringComparison.Ordinal))
               .ToArray();

    private static (string Library, string EntryPoint) Declared(MethodInfo m)
    {
        var attr = m.GetCustomAttribute<DllImportAttribute>();
        Assert.IsNotNull(attr, $"{m.Name} 不是 DllImport —— 本守卫失去意义，请连同改法一起更新");
        return (attr!.Value, string.IsNullOrEmpty(attr.EntryPoint) ? m.Name : attr.EntryPoint);
    }

    [TestMethod]
    public void PixbufImportsTargetTheSeparateGdkPixbufLibrary()
    {
        foreach (var prefix in new[] { "PixbufNew", "PixbufGetRowstride", "PixbufGetPixels" })
        {
            var methods = ExternsNamed(prefix);
            Assert.IsTrue(methods.Length >= 3,
                $"{prefix} 只有 {methods.Length} 份声明，Windows/Linux/macOS 三份应在（少一份意味着某平台没有声明）");

            foreach (var m in methods)
            {
                var (library, entryPoint) = Declared(m);

                StringAssert.StartsWith(entryPoint, "gdk_pixbuf_",
                    $"{m.Name} 的入口点名不对，实际 {entryPoint}");

                StringAssert.Contains(library, "gdk_pixbuf",
                    $"{m.Name} 的库名必须指向独立的 gdk-pixbuf 库，实际 {library}");

                // 最关键的一条：别为了"看起来统一"挂回 libgdk-3（该库不导出这些符号）。
                Assert.IsFalse(library.StartsWith("libgdk-3", StringComparison.Ordinal),
                    $"{m.Name} 又挂回 libgdk-3 了（libgdk-3 不导出 gdk_pixbuf_*，这正是 2026-09-30 修的缺陷），实际 {library}");
            }
        }
    }

    [TestMethod]
    public void ObjectUnrefImportsTargetGObject()
    {
        var methods = ExternsNamed("ObjectUnref");
        Assert.IsTrue(methods.Length >= 3,
            $"ObjectUnref 只有 {methods.Length} 份声明，Windows/Linux/macOS 三份应在");

        foreach (var m in methods)
        {
            var (library, entryPoint) = Declared(m);
            Assert.AreEqual("g_object_unref", entryPoint, $"{m.Name} 的入口点名不对");
            StringAssert.Contains(library, "gobject",
                $"{m.Name} 的库名必须指向 gobject，实际 {library}");
        }
    }

    /// <summary>
    /// 运行期那一半：本机能加载到哪个原生库，就核哪个库确实导出所声明的入口点。
    /// 加载不到（例如没装 GTK3 的环境）不算失败 —— 那条腿本来就只能机器特定。
    /// </summary>
    [TestMethod]
    public void DeclaredEntryPointsExistInTheNativeLibraryWhenLoadable()
    {
        var checkedAny = false;

        var pixbufExterns = ExternsNamed("PixbufNew")
            .Concat(ExternsNamed("PixbufGetRowstride"))
            .Concat(ExternsNamed("PixbufGetPixels"))
            .Concat(ExternsNamed("ObjectUnref"));

        foreach (var m in pixbufExterns)
        {
            var (library, entryPoint) = Declared(m);

            if (!NativeLibrary.TryLoad(library, out var handle))
            {
                Console.WriteLine($"  [ 跳过 ] 本机加载不到 {library}（{m.Name}）");
                continue;
            }

            checkedAny = true;
            Assert.IsTrue(NativeLibrary.TryGetExport(handle, entryPoint, out _),
                $"{library} 里没有 {entryPoint}（{m.Name} 的声明在运行期必然抛 EntryPointNotFoundException）");
        }

        if (!checkedAny)
        {
            Assert.Inconclusive("本机加载不到任何 GTK3 原生库（PATH 上没有 GTK3）—— 只跑了静态库名守卫");
        }
    }
}
