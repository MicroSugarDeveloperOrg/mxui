using System.Diagnostics;
using System.Globalization;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Localization;
using MicroSugar.Mxui.PlatformPreferences;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace ApplicationServices.Tests;

[TestClass, DoNotParallelize]
public sealed partial class SystemLanguageControlTextTests
{
    [TestMethod]
    public async Task FolderSelectionUsesEnglishOnAChineseSystemWithoutLocalization()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            var app = new App();
            ApplicationBuilder.UseMxuiApp(() => app).Use(() => new Life()).UseDispatcher(() => app.TestDispatcher).Build();

            await Run(app, () =>
            {
                Assert.IsNull(ControlTextResources.For(app));
                foreach (var (key, english, _) in FolderSelectionText)
                {
                    Assert.AreEqual(english, ControlTextResources.Get(key, app), key);
                    Assert.AreEqual(english, ControlTextResources.GetForCurrentApplication(key), key);
                }
                return Task.CompletedTask;
            });
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
    [TestMethod]
    public void PlatformRefreshNormalizesAndDeduplicatesAndIsolatesCallbacks()
    {
        using var source=new Source{Language="zh_CN.UTF-8"};var count=0;
        source.Changed+=(_,_)=>throw new InvalidOperationException("observer");source.Changed+=(_,_)=>count++;
        source.Start();Assert.AreEqual("zh-CN",source.Current.Name);var old=count;
        var timer=Stopwatch.StartNew();for(var i=0;i<10000;i++)source.Refresh();Assert.AreEqual(old,count);Assert.IsTrue(timer.ElapsedMilliseconds<2000);
        source.Change("en-US");Assert.AreEqual(old+1,count);source.Change("C.UTF-8");Assert.AreEqual("en",source.Current.Name);
        source.Dispose();source.Change("fr");Assert.AreEqual(old+2,count);
    }
    [TestMethod]
    public void LinuxLanguageResolutionDoesNotUseRegionalFormatAsUiLanguage()
    {
        Assert.AreEqual("zh-CN",SystemLanguageTags.Parse("C:zh_CN.UTF-8:en_US")!.Name);
        Assert.AreEqual("sr-Latn-RS",SystemLanguageTags.Parse("sr_RS.UTF-8@latin")!.Name);
        Assert.AreEqual("en",SystemLanguageTags.Parse("POSIX")!.Name);Assert.IsNull(SystemLanguageTags.Parse(new string('a',513)));
        Assert.AreEqual("en-GB",LinuxLanguagePreferences.FromAssignments(new[]{"LC_TIME=fr_FR.UTF-8","LANG=en_GB.UTF-8"}));
        Assert.AreEqual("zh-CN",LinuxLanguagePreferences.FromAssignments(new[]{"LANG=en_US.UTF-8","LANGUAGE=zh_CN:en_US"}));
        Assert.AreEqual("de-DE",LinuxLanguagePreferences.FromKde(new[]{"[Formats]","LANG=fr_FR","[Translations]","LANGUAGE=de_DE:en_US"}));
    }
}
