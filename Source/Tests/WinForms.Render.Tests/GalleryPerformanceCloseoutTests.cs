using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryPerformanceCloseoutExercisesDateMenuCommandsEffectsAndMultiSelect(bool skia)
    {
        var saved = MxuiApplication.SharedApplication;
        try
        {
            Console.WriteLine($"Closeout {(skia ? "Skia" : "GDI")}, ordinary Gallery 1100x1400 DIP @125%.");
            var app = new GallerySampleApp(); ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).Build();
            using var f = new InputRasterFixture(skia); f.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var css = GalleryAppearance.Create().AttachScope(f.Scene);
            var model = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(model); f.Scene.Content = shell; f.Paint();
            void Navigate(string key)
            {
                ProfileGalleryWork("closeout-page-" + key, () => { model.SelectedKey = key; f.Paint(); });
                Assert.AreEqual(key, model.SelectedKey); Assert.IsGreaterThan(0, shell.PageHost.Children.Count);
            }
            Navigate("date-picker");
            var date = SelectWalk(shell.PageHost).OfType<DrawingDatePicker>().First();
            ProfileGalleryWork("closeout-date-first", () => { f.Click(date); f.Paint(); }); Assert.IsTrue(date.IsDropDownOpen);
            // A real key press ends with a key up; the popup Escape guard swallows further Escape downs until then.
            f.Scene.OnKeyDown(new(Key.Escape)); f.Scene.OnKeyUp(new(Key.Escape)); f.Paint(); Assert.IsFalse(date.IsDropDownOpen);
            ProfileGalleryWork("closeout-date-warm", () => { f.Click(date); f.Paint(); }); Assert.IsTrue(date.IsDropDownOpen);
            Navigate("toolbar"); Assert.IsFalse(date.IsDropDownOpen);
            var commands = SelectWalk(shell.PageHost).OfType<RenderSampleCommands>().Single();
            ProfileGalleryWork("closeout-command-hover", () => { f.Pointer(commands.Split, PointerPhase.Moved); f.Paint(); });
            ProfileGalleryWork("closeout-command-click", () => { f.Click(commands.Split); f.Paint(); });
            StringAssert.Contains(commands.Status.Text!, "split primary");
            Navigate("menu");
            var item = SelectWalk(shell.PageHost).OfType<DrawingMenuItem>().First(node => node.HasSubMenu && node.SemanticExpansionState == DrawingSemanticExpansionState.Collapsed && node.IsInputEnabled && node.LayoutRect.Height > 0);
            ProfileGalleryWork("closeout-menu-expand", () => { f.Click(item); f.Paint(); }); Assert.AreEqual(DrawingSemanticExpansionState.Expanded, item.SemanticExpansionState);
            ProfileGalleryWork("closeout-menu-collapse", () => { if (item.IsSubMenuOpen) { f.Scene.OnKeyDown(new(Key.Escape)); f.Scene.OnKeyUp(new(Key.Escape)); } else f.Click(item); f.Paint(); }); Assert.AreEqual(DrawingSemanticExpansionState.Collapsed, item.SemanticExpansionState);
            Navigate("multi-select"); var multi = SelectWalk(shell.PageHost).OfType<DrawingMultiSelect>().First();
            ProfileGalleryWork("closeout-multi-first", () => { f.Click(multi); f.Paint(); }); Assert.IsTrue(multi.IsDropDownOpen);
            var popup = multi.LogicalChildren.OfType<DrawingPopup>().Single();
            Assert.IsTrue(SelectWalk((IDrawingElement)popup.Content!).OfType<DrawingTextBlock>().Any(text => !string.IsNullOrWhiteSpace(text.Text) && text.Text!.Length > 1), "Opened multi-select must contain visible item captions.");
            Navigate("effects"); Assert.IsFalse(multi.IsDropDownOpen);
            Navigate("button"); Navigate("effects");
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }
}
