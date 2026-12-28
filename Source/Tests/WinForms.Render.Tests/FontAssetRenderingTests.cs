using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using MicroSugar.Mxui.WinForms;
using Family = MicroSugar.Mxui.Typography.FontFamily;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public partial class FontAssetRenderingTests
{
    [TestMethod]
    public void StartupDefaultReachesNativeControlAndSoftwareMeasurement()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "consola.ttf");
        if (!File.Exists(path)) { Assert.Inconclusive("Local Consolas is required."); return; }
        var saved = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<FontTestApplication>().Use(() => new ApplicationLifeCycle())
                .UseViewHandler(() => new ViewHandlerProvider()).UseFonts(fonts =>
                {
                    fonts.Register(FontAsset.FromFile("body", "Consolas", path));
                    fonts.DefaultFamily = Family.Embedded("body");
                }).Build();
            using var label = new MicroSugar.Mxui.TextBlock { Text = "WWW iii Hello" };
            var native = (System.Windows.Forms.Control)label.Handler!.PlatformView!.View!;
            Assert.AreEqual("Consolas", native.Font.FontFamily.Name);
            using var button = new MicroSugar.Mxui.Button { Content = "Application font" };
            using var editor = new MicroSugar.Mxui.TextBox { Text = "Input font" };
            var nativeButton = (System.Windows.Forms.Control)button.Handler!.PlatformView!.View!;
            var nativeEditor = (System.Windows.Forms.Control)editor.Handler!.PlatformView!.View!;
            Assert.AreEqual("Consolas", nativeButton.Font.FontFamily.Name);
            Assert.AreEqual("Consolas", nativeEditor.Font.FontFamily.Name);
            button.TextStyle = FontDescriptor.ForFamily(Family.System);
            Assert.AreEqual(System.Windows.Forms.Control.DefaultFont.FontFamily.Name, nativeButton.Font.FontFamily.Name);
            button.TextStyle = new FontDescriptor();
            Assert.AreEqual("Consolas", nativeButton.Font.FontFamily.Name);
            using var bitmap = new Bitmap(640, 128); using var graphics = Graphics.FromImage(bitmap);
            using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(640, 128), 640, 128, 1, 1), () => { });
            var context = (ITextLayoutContext)session.Context;
            using var actual = context.CreateTextLayout(new(label.Text));
            using var expected = context.CreateTextLayout(new(label.Text, new FontDescriptor("Consolas")));
            Assert.AreEqual(expected.Metrics.Size.Width, actual.Metrics.Size.Width, 0.01);
            context.DrawTextLayout(actual, new Point(0, 0), MicroSugar.Mxui.Media.Colors.Black);
        }
        finally
        {
            MxuiApplication.SharedApplication = saved;
        }
    }

    [TestMethod]
    public void MissingInstalledFamilyFallsThroughInsteadOfSilentlySelectingSystemFont()
    {
        var chain = Family.Installed("Mxui deliberately absent font").WithFallback(new(FontFamilySourceKind.Installed, "Arial"));
        using var font = WinFormsFonts.Create(FontDescriptor.ForFamily(chain, 20));
        Assert.AreEqual("Arial", font.FontFamily.Name);
    }
    [TestMethod]
    public void PrivateFamilyNamesAllowOnlyGdiFullBufferTruncationWithoutChangingAssetAliases()
    {
        const string original = "Alibaba PuHuiTi 3.0 95 ExtraBold";
        var asset = new FontAsset("long-name", "Example", new byte[] { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, [original]);
        var native = original[..31];
        Assert.IsTrue(GdiFontFactory.MatchesPrivateFamilyName(asset, original));
        Assert.IsTrue(GdiFontFactory.MatchesPrivateFamilyName(asset, native));
        Assert.IsFalse(GdiFontFactory.MatchesPrivateFamilyName(asset, original[..30]));
        Assert.IsFalse(GdiFontFactory.MatchesPrivateFamilyName(asset, native[..30] + "x"));
        Assert.IsFalse(asset.MatchesFamilyName(native), "The platform bridge must not invent aliases in the common font metadata.");
    }
    [TestMethod]
    public void PrivateAssetUsesTheSameFaceForNativeDrawingAndCaretMeasurement()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
        if (!File.Exists(path)) { Assert.Inconclusive("A local Arial font is needed; no font is redistributed."); return; }
        var saved = MxuiApplication.SharedApplication;
        var app = new FontTestApplication();
        try
        {
            ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle())
                .UseFonts(fonts => fonts.Register(FontAsset.FromFile("font-test", "Arial", path))).Build();
            var descriptor = FontDescriptor.ForFamily(Family.Embedded("font-test"), 20);
            using var native = WinFormsFonts.Create(descriptor, GraphicsUnit.Point);
            Assert.AreEqual("Arial", native.FontFamily.Name);
            using var bitmap = new Bitmap(320, 64); using var graphics = Graphics.FromImage(bitmap);
            using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(320, 64), 320, 64, 1, 1), () => { });
            var context = (ITextHitTestContext)session.Context;
            using var actual = context.CreateTextLayout(new TextLayoutRequest("Hello café Ω", descriptor));
            using var expected = context.CreateTextLayout(new TextLayoutRequest("Hello café Ω", new FontDescriptor("Arial", 20)));
            Assert.AreEqual(expected.Metrics.Size.Width, actual.Metrics.Size.Width, 0.5);
            Assert.AreEqual(context.GetCaretBounds(expected, 5).X, context.GetCaretBounds(actual, 5).X, 0.5);
            context.DrawTextLayout(actual, new Point(0, 0), MicroSugar.Mxui.Media.Colors.Black);
        }
        finally
        {
            MxuiApplication.SharedApplication = saved;
        }
    }
}
