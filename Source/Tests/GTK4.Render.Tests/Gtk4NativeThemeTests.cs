using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class Gtk4NativeThemeTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void ExplicitVariantsUseTheModernSchemeAndRestoreTheNativeDefault()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        if (Gtk.Functions.GetMajorVersion() == 4 && Gtk.Functions.GetMinorVersion() < 20)
            Assert.Inconclusive("The color-scheme setting requires GTK 4.20.");

        var settings = Gtk.Settings.GetDefault()!;
        var initialName = settings.GtkThemeName;
        var initialScheme = settings.GtkInterfaceColorScheme;
        var previous = MxuiApplication.SharedApplication;
        var legacyChanges = 0;
        GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs> notify = (_, args) =>
        {
            if (args.Pspec?.GetName() == "gtk-application-prefer-dark-theme") legacyChanges++;
        };
        settings.OnNotify += notify;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp(() => new ThemeTestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using (var session = new Gtk4NativeThemeSession(app, settings))
            {
                app.RequestedThemeVariant = ThemeVariant.Dark;
                Assert.AreEqual(Gtk.InterfaceColorScheme.Dark, settings.GtkInterfaceColorScheme);
                app.RequestedThemeVariant = ThemeVariant.Light;
                Assert.AreEqual(Gtk.InterfaceColorScheme.Light, settings.GtkInterfaceColorScheme);
                app.RequestedThemeVariant = ThemeVariant.Default;
                Assert.AreEqual(initialScheme, settings.GtkInterfaceColorScheme);
                Assert.AreEqual(initialName, settings.GtkThemeName);
                app.RequestedThemeVariant = ThemeVariant.Dark;
            }
            Assert.AreEqual(initialScheme, settings.GtkInterfaceColorScheme);
            Assert.AreEqual(initialName, settings.GtkThemeName);
            Assert.AreEqual(0, legacyChanges);
        }
        finally
        {
            settings.OnNotify -= notify;
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    private sealed class ThemeTestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
