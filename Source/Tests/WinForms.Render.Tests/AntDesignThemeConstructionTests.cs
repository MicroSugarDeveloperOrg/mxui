using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using System.Diagnostics;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void AntDesignThemeConstructionSeparatesFirstUseFromWarmAssembly()
    {
        var themes = new List<AntDesignTheme>();
        for (var index = 0; index < 4; index++)
        {
            var compilation = System.Runtime.JitInfo.GetCompilationTime(currentThread: true);
            var methods = System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true);
            var il = System.Runtime.JitInfo.GetCompiledILBytes(currentThread: true);
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            var theme = new AntDesignTheme();
            Console.WriteLine($"Ant Design construction {index}: {clock.Elapsed.TotalMilliseconds:F2}ms; {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1048576d:F2}MiB; JIT {(System.Runtime.JitInfo.GetCompilationTime(currentThread: true) - compilation).TotalMilliseconds:F2}ms, {System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true) - methods} methods, {System.Runtime.JitInfo.GetCompiledILBytes(currentThread: true) - il} IL bytes.");
            themes.Add(theme);
            Assert.IsTrue(theme.Resources.TryFindResource(typeof(DrawingButton), out var buttonTheme));
            Assert.IsInstanceOfType<DrawingControlTheme>(buttonTheme);
            Assert.AreEqual(2, theme.Snapshot.Variants.Count);
        }
        themes[0].Overrides["construction-isolation"] = 17d;
        foreach (var theme in themes.Skip(1))
            Assert.IsFalse(theme.Resources.TryFindResource("construction-isolation", out _));
    }
}
