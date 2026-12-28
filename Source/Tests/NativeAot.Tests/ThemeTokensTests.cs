using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MxuiNativeTests;

internal static class ThemeTokensTests
{
    internal static void Run()
    {
        static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        var startup = System.Diagnostics.Stopwatch.StartNew();
        var compilation = System.Runtime.JitInfo.GetCompilationTime(currentThread: true);
        var startupBytes = GC.GetAllocatedBytesForCurrentThread();
        var components = AntDesignComponentMetrics.Default.With(AntDesignComponentTokens.MenuWidth, 280d)
            .With(AntDesignComponentTokens.MenuItemHeight, 48d).With(AntDesignComponentTokens.SelectHeight, 40d)
            .With(AntDesignComponentTokens.SwitchHeight, 28d).With(AntDesignComponentTokens.SliderHandleDiameter, 14d)
            .With(AntDesignComponentTokens.OverlayPadding, new Thickness(32))
            .With(AntDesignComponentTokens.MenuMotionDuration, TimeSpan.Zero).With(AntDesignComponentTokens.SwitchMotionDuration, TimeSpan.Zero)
            .With(AntDesignComponentTokens.SelectMotionDuration, TimeSpan.Zero).With(AntDesignComponentTokens.DrawerMotionDuration, TimeSpan.Zero)
            .With(AntDesignComponentTokens.OverlayMotionDuration, TimeSpan.Zero).With(AntDesignComponentTokens.OverlayShadow, DrawingBoxShadowCollection.Empty)
            .With(AntDesignComponentTokens.InputNumberHeight, 40d).With(AntDesignComponentTokens.PickerHeight, 40d)
            .With(AntDesignComponentTokens.PaginationItemExtent, 40d).With(AntDesignComponentTokens.TabHeaderHeight, 54d);
        var theme = new AntDesignTheme(AntDesignSeed.Default.WithMetrics(AntDesignMetrics.Default.WithComponents(components)));
        Console.WriteLine($"Theme first-use probe: {startup.Elapsed.TotalMilliseconds:F2}ms; {(GC.GetAllocatedBytesForCurrentThread() - startupBytes) / 1048576d:F2}MiB; JIT {(System.Runtime.JitInfo.GetCompilationTime(currentThread: true) - compilation).TotalMilliseconds:F2}ms; dynamic-code-compiled={System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled}.");
        using var scene = new DrawingScene { AnimationsEnabled = false }; scene.Styles.Add(theme);
        var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline }; var item = new DrawingMenuItem { Header = "Menu" }; menu.Items.Add(item);
        var select = new DrawingComboBox { ItemsSource = new[] { "one", "two" }, SelectedIndex = 0, Width = 300 };
        var multiple = new DrawingMultiSelect { ItemsSource = new[] { "one", "two" }, SelectedValues = ["one"], Width = 300 };
        var toggle = new DrawingSwitch(); var slider = new DrawingSlider { Width = 300 }; var anchor = new DrawingButton { Content = "Open" };
        var number = new DrawingNumericUpDown { Value = 42, Width = 200 }; var date = new DrawingDatePicker { Width = 200 };
        var pagination = new DrawingPagination { TotalItems = 100, ShowSizeChanger = false };
        var tabs = new DrawingTabControl { ItemsSource = new[] { "One", "Two" }, SelectedIndex = 0, Height = 120 };
        var root = new DrawingStack { Children = { menu, select, multiple, toggle, slider, anchor, number, date, pagination, tabs } }; scene.Content = root;
        scene.Measure(1100, 1400); scene.Arrange(new(0, 0, 1100, 1400)); scene.OnLoaded();
        Require(menu.Width == 280 && item.MinHeight == 48, "Menu component tokens.");
        Require(select.Height == 40 && multiple.MinHeight == 40 && toggle.Height == 28, "Select/Switch component metrics.");
        Require(slider.TemplateNameScope!.Get<AntDesignSliderPresenter>("PART_Track").ThumbDiameter == 14, "Slider metric template.");
        Require(number.Height == 40 && date.Height == 40 && pagination.TemplateRoot is not null && tabs.TemplateRoot is not null, "Extended editor/navigation tokens and generated templates.");
        var old = select.TemplateRoot; root.Resources.SetToken(AntDesignComponentTokens.SelectHeight, 44d);
        Require(select.Height == 44 && ReferenceEquals(old, select.TemplateRoot), "Live subtree overrides retain templates.");
        select.IsDropDownOpen = true; scene.UpdateLayout(); Require(select.DropDownPopup.IsOpen, "Scoped Select popup template.");
        select.IsDropDownOpen = false;
        var drawer = new DrawingDrawer { Title = "Drawer", Content = "Body" }; Require(drawer.Show(anchor), "Drawer template.");
        Require(drawer.Padding == new Thickness(32), "Overlay metric inheritance."); drawer.Close(false);
        scene.RequestedThemeVariant = ThemeVariant.Dark; scene.UpdateLayout(); Require(select.Height == 44, "Variant retains local scope overrides.");
        scene.Content = null; scene.Content = root; scene.UpdateLayout(); Require(!root.IsDisposed && select.Height == 44, "Retained remount.");
        Console.WriteLine($"Component tokens, generated templates, scoped overrides, popups and retained remount: {(System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled ? "JIT" : "NativeAOT")} passed.");
        Console.WriteLine($"Component smoke total: {startup.Elapsed.TotalMilliseconds:F2}ms.");
    }
}
