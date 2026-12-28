using MicroSugar.Mxui;
using MicroSugar.Mxui.HarmonyOS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Tests;

/// <summary>The parts that the system draws follow the theme of the application, and the application still knows
/// the theme of the system.</summary>
[TestClass]
[DoNotParallelize]
public sealed class HarmonyOSColorModeTests
{
    private const int Dark = 0, Light = 1, NotSet = -1;

    /// <summary>The system as measured on the emulator: it reports the mode of the application, before the command returns.</summary>
    private sealed class FakeSystem
    {
        internal readonly List<string> Commands = [];
        internal int Own = Light;
        internal int Application = NotSet;
        internal bool Refuses;
        internal bool HasListener = true;

        internal int Send(string command, long request, string payload)
        {
            if (command != "nativeTheme") return 0;
            Commands.Add(payload);
            var parts = payload.Split(',');
            if (parts.Length == 1) return 0;
            if (Refuses) return -1;
            Application = int.Parse(parts[1]);
            Report();
            Report(); // The host reads the configuration once more after setColorMode returned.
            return 0;
        }

        internal void Report() => HarmonyOSContext.NotifyColorModeChanged(Application == NotSet ? Own : Application);

        internal void Change(int mode)
        {
            Own = mode;
            if (Application == NotSet) Report(); // An application with its own mode is told nothing.
            if (HasListener) HarmonyOSContext.NotifyColorModeChanged(mode + ApplicationColorMode.OfTheSystem);
        }
    }

    private sealed class RunningApp : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(new Window());
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private Func<string, long, string, int>? _send;
    private FakeSystem _system = null!;
    private ApplicationLifeCycle _life = null!;
    private static IMxuiApplication App => MxuiApplication.SharedApplication;
    private static SystemTheme? SystemTheme => App.SystemTheme.GetCurrentTheme();

    [TestInitialize]
    public void Start()
    {
        _send = HarmonyOSHostCommands.Send;
        HarmonyOSContext.ResetForTests();
        HarmonyOSHandlerContractTests.UseBindingDispatcher();
        _system = new();
        HarmonyOSHostCommands.Send = _system.Send;
        StartAbility(1);
    }

    // The order of the host: the application, the configuration, the stage and then the application runs.
    private void StartAbility(long stage)
    {
        ApplicationBuilder.UseMxuiApp<RunningApp>().UseHarmonyOS().Build();
        _system.Report();
        _life = (ApplicationLifeCycle)App.LifeCycle!;
        Assert.IsTrue(_life.AttachStage(stage, (nint)stage, 900, 1200, 3));
        _ = App.RunAsync();
    }

    [TestCleanup]
    public void Stop()
    {
        App.RequestedThemeVariant = ThemeVariant.Default;
        HarmonyOSContext.ResetForTests();
        HarmonyOSHostCommands.Send = _send;
    }

    [TestMethod]
    public void AnApplicationThatNeverChoseAThemeNeverSetsTheMode()
    {
        _system.Change(Dark);
        Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Dark, SystemTheme);
        _system.Change(Light);
        _life.DetachStage(1);
        _life.AttachStage(1, 10, 900, 1200, 3);
        CollectionAssert.AreEqual(new[] { "light", "dark", "light", "light" }, _system.Commands, "A mode after the comma would call setColorMode.");
    }

    [TestMethod]
    public void TheChoiceOfTheApplicationIsNotTakenForTheThemeOfTheSystem()
    {
        var changes = new List<SystemTheme>();
        App.SystemTheme.Changed += Record;
        try
        {
            App.RequestedThemeVariant = ThemeVariant.Dark;
            Assert.AreEqual("dark,0", _system.Commands[^1]);
            _system.Report(); // A new language or text size reports the mode of the application too.
            Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Light, SystemTheme);
            Assert.AreEqual(0, changes.Count);

            _system.Change(Dark);
            Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Dark, SystemTheme, "Systems from API 24 say how their own mode changes.");
            CollectionAssert.AreEqual(new[] { MicroSugar.Mxui.SystemTheme.Dark }, changes);

            App.RequestedThemeVariant = ThemeVariant.Light;
            Assert.AreEqual("light,1", _system.Commands[^1]);
            Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Dark, SystemTheme);
        }
        finally { App.SystemTheme.Changed -= Record; }
        void Record(object? sender, ThemeChangedEventArgs args) => changes.Add(args.NewTheme);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FollowingTheSystemAgainTakesItsThemeOfNow(bool listener)
    {
        _system.HasListener = listener;
        App.RequestedThemeVariant = ThemeVariant.Light;
        _system.Change(Dark);
        Assert.AreEqual(listener ? MicroSugar.Mxui.SystemTheme.Dark : MicroSugar.Mxui.SystemTheme.Light, SystemTheme);

        App.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(NotSet, _system.Application);
        Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Dark, SystemTheme);
        Assert.AreEqual(ThemeVariant.Dark, App.ActualThemeVariant);
        StringAssert.StartsWith(_system.Commands[^1], "dark", "The native parts must not keep the theme from before.");
        _system.Change(Light);
        Assert.AreEqual(ThemeVariant.Light, App.ActualThemeVariant);
    }

    [TestMethod]
    public void QuickChangesEndWithTheThemeOfTheSystem()
    {
        for (var round = 0; round < 20; round++)
        {
            App.RequestedThemeVariant = ThemeVariant.Dark;
            App.RequestedThemeVariant = ThemeVariant.Default;
        }
        Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Light, SystemTheme);
        Assert.AreEqual(NotSet, _system.Application);
        StringAssert.StartsWith(_system.Commands[^1], "light");
    }

    [TestMethod]
    public void ARefusedModeLeavesTheThemeOfTheSystemAloneAndIsTriedAgain()
    {
        _system.Refuses = true;
        App.RequestedThemeVariant = ThemeVariant.Dark;
        _system.Change(Dark);
        _system.Change(Light);
        Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Light, SystemTheme);
        _system.Refuses = false;
        _life.DetachStage(1);
        _life.AttachStage(1, 10, 900, 1200, 3);
        Assert.AreEqual(Dark, _system.Application);
    }

    [TestMethod]
    public void TheModeOutlivesTheAbilityAndTheNextApplicationReleasesIt()
    {
        App.RequestedThemeVariant = ThemeVariant.Dark;
        _life.DetachStage(1);
        _life.NotifyDestroyed();
        App.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(Dark, _system.Application, "A destroyed ability sends nothing.");

        HarmonyOSContext.Windows.Clear();
        StartAbility(2); // Its configuration has the mode of the application, not the one of the system.
        Assert.AreEqual("light,-1", _system.Commands[^1]);
        Assert.AreEqual(NotSet, _system.Application);
        Assert.AreEqual(MicroSugar.Mxui.SystemTheme.Light, SystemTheme);
    }
}
