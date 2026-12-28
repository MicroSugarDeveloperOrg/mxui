using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Win2D;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass, DoNotParallelize]
public sealed partial class FontSelectionTests
{
    // Standard FontFallbacks on Win2D (DirectWrite through the native layout): primary KaTeX AMS (no lowercase Latin), Consolas mapped by Unicode range.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ApplicationFallbackIsUsedOnlyInsideItsRange(bool boundedSingleLine)
    {
        var consolas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "consola.ttf");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "Source", "Core"))) root = root.Parent;
        var ams = Path.Combine(root?.FullName ?? "", "Source", "Core", "Mxui.DrawingDocuments.RaTeX", "Fonts", "KaTeX_AMS-Regular.ttf");
        if (!File.Exists(consolas) || !File.Exists(ams)) { Assert.Inconclusive("Local Consolas and the repository KaTeX AMS font are needed."); return; }
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        double Width(Typography.UnicodeRange? range, FontDescriptor? descriptor = null)
        {
            var app = new FontApplication();
            ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).UseFonts(fonts =>
            {
                fonts.Register(FontAsset.FromFile("fallback-primary", "KaTeX_AMS", ams));
                if (range is { } value)
                    fonts.Fallbacks = new[] { new FontFallback(Typography.FontFamily.Installed("Consolas"), value) };
            }).Build();
            using var device = new Direct3D11Device();
            using var backend = new Win2DGpuDrawingBackend((_, _) => { }, device);
            using var session = backend.BeginGpuDraw(new RenderSurfaceInfo(new Size(320, 64), 320, 64, 1, 1), new(1, TimeSpan.Zero, TimeSpan.Zero));
            var text = (ITextHitTestContext)session.Context;
            var constraint = boundedSingleLine ? new Size(192, 40) : (Size?)null;
            using var layout = text.CreateTextLayout(new TextLayoutRequest("xyz",
                descriptor ?? FontDescriptor.ForFamily(Typography.FontFamily.Embedded("fallback-primary"), 20), constraint));
            return boundedSingleLine ? layout.Metrics.Lines.Single().Width : layout.Metrics.Size.Width;
        }
        try
        {
            var consolasWidth = Width(null, new FontDescriptor("Consolas", 20));
            var platform = Width(null);
            Assert.IsTrue(Math.Abs(platform - consolasWidth) > 0.5, "The system fallback should not pick Consolas for this probe.");
            Assert.AreEqual(consolasWidth, Width(Typography.UnicodeRange.Parse("U+0000-007F")), 0.01, "In range: the application fallback is used.");
            Assert.AreEqual(platform, Width(Typography.UnicodeRange.Parse("U+4E00-9FFF")), 0.01, "Out of range: the system fallback is used.");
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp<FontApplication>().Use(() => new ApplicationLifeCycle()).Build();
        }
    }

    [TestMethod]
    public void EmbeddedBytesUsePrivateFileForGpuLayoutCaretAndDrawingWithoutPackagedUri()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "consola.ttf");
        if (!File.Exists(path)) { Assert.Inconclusive("Local Consolas is required; no font is redistributed."); return; }
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<FontApplication>().Use(() => new ApplicationLifeCycle()).UseFonts(fonts =>
            {
                fonts.Register(FontAsset.FromFile("body", "Consolas", path));
                fonts.DefaultFamily = Typography.FontFamily.Embedded("body").WithFallback(new(FontFamilySourceKind.Installed, "Arial"));
            }).Build();
            var request = new TextLayoutRequest("WWW iii Hello café Ω", new FontDescriptor(fontSize: 20));
            var selected = Win2DFonts.Select(request.Style);
            Assert.IsNotNull(selected.File); Assert.IsTrue(File.Exists(selected.File.Path));
            StringAssert.StartsWith(selected.Family!, "file:///");
            StringAssert.EndsWith(selected.Family!, "#Consolas");
            using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
            using var backend = new Win2DGpuDrawingBackend((lease, _) => output = lease, device);
            var info = new RenderSurfaceInfo(new Size(640, 128), 640, 128, 1, 1);
            using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            {
                var text = (ITextHitTestContext)session.Context;
                using var actual = text.CreateTextLayout(request);
                using var expected = text.CreateTextLayout(new(request.Text, new FontDescriptor("Consolas", 20)));
                using var other = text.CreateTextLayout(new(request.Text, new FontDescriptor("Arial", 20)));
                Assert.AreEqual(expected.Metrics.Size.Width, actual.Metrics.Size.Width, 0.01);
                Assert.IsTrue(Math.Abs(other.Metrics.Size.Width - actual.Metrics.Size.Width) > 0.5,
                    "The embedded candidate must not silently use the installed Arial fallback.");
                Assert.AreEqual(text.GetCaretBounds(expected, 5).X, text.GetCaretBounds(actual, 5).X, 0.01);
                text.DrawTextLayout(actual, new Point(4, 4), Media.Colors.White);
            }
            Assert.IsNotNull(output);
            var pixels = GpuPixelProbe.Read(device, output);
            Assert.IsTrue(Enumerable.Range(0, pixels.Length / 4).Any(index => pixels[index * 4 + 3] > 0), "GPU output must contain actual font ink.");
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp<FontApplication>().Use(() => new ApplicationLifeCycle()).Build();
        }
    }

    [TestMethod]
    public void InvalidAssetSkipsToDeclaredInstalledCandidate()
    {
        var saved = MxuiApplication.SharedApplication as MxuiApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<FontApplication>().Use(() => new ApplicationLifeCycle())
                .UseFonts(fonts => fonts.Register(new FontAsset("invalid", "Not a font", [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]))).Build();
            var family = Typography.FontFamily.Embedded("invalid").WithFallback(new(FontFamilySourceKind.Installed, "Arial"));
            var selection = Win2DFonts.Select(FontDescriptor.ForFamily(family));
            Assert.AreEqual("Arial", selection.Family); Assert.IsNull(selection.File);
        }
        finally
        {
            if (saved is not null) ApplicationBuilder.UseMxuiApp(() => saved).Use(() => saved.LifeCycle).Build();
            else ApplicationBuilder.UseMxuiApp<FontApplication>().Use(() => new ApplicationLifeCycle()).Build();
        }
    }
}
