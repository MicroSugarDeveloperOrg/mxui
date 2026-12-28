using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinUI;
using MicroSugar.Mxui.WinUI.Rendering;
using Windows.System;

namespace MicroSugar.Mxui.RenderSurface.WinUI;

internal static class NativeMenuSmoke
{
    internal static string LogPath => Path.Combine(Path.GetTempPath(), "mxui-winui-native-menu-smoke.log");

    internal static async Task RunAsync()
    {
        File.WriteAllText(LogPath, "RUNNING: WinUI native drawing menu keyboard sequence.\n");
        var application = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseWinUI()
            .UseRender(options => options.Register(new RenderBackendRegistration("WinUI:Software",
                RenderDrawingMode.Software, _ => new WinUIRenderSurfaceHost(enableDrawing: true),
                renderer => renderer.UseWin2DRender())
                { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }))
            .Build();
        application.ExitMode = AppExitMode.Never;
        using var window = new MicroSugar.Mxui.Window { Title = "WinUI native drawing menu regression", Width = 720, Height = 520 };
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        var menu = new DrawingMenu();
        var file = new DrawingMenuItem { Header = "File" };
        var export = new DrawingMenuItem { Header = "Export" };
        var png = new DrawingMenuItem { Header = "PNG" };
        var after = new DrawingButton { Content = "After" };
        export.Items.Add(png); file.Items.Add(export); menu.Items.Add(file);
        var stack = new DrawingStack { PopupPresentationMode = DrawingPopupPresentationMode.Native };
        stack.Children.Add(menu); stack.Children.Add(after); scene.Content = stack;
        using var content = new DrawingContentView(scene);
        window.Content = content;
        try
        {
            window.Show();
            var root = (FrameworkElement)content.Handler!.PlatformView!.View!;
            await WaitUntilAsync(() => root.IsLoaded && file.LayoutRect.Width > 0, "The source drawing surface did not load.");
            Check(file.Focus(), "The File menu could not acquire focus.");
            await WaitUntilAsync(() => VisualFocus(root) && ReferenceEquals(scene.FocusedElement, file),
                "The source surface did not own native and drawing focus.");
            Press(VirtualKey.Down);
            await WaitUntilAsync(() => file.IsSubMenuOpen && IsFocusedInPopup(scene, export),
                "Down did not open and focus the first native popup.");
            Press(VirtualKey.Right);
            await WaitUntilAsync(() => file.IsSubMenuOpen && export.IsSubMenuOpen && IsFocusedInPopup(scene, png),
                "Right did not keep the ancestor open and focus the native submenu.");
            Press(VirtualKey.Tab);
            await WaitUntilAsync(() => !file.IsSubMenuOpen && !export.IsSubMenuOpen &&
                ReferenceEquals(scene.FocusedElement, after) && VisualFocus(root),
                "Tab did not close both menus and transfer native and drawing focus to After.");
            File.AppendAllText(LogPath, "PASS: Down opened the native menu, Right opened its native submenu, Tab closed both and focused After.\n");

            var executed = 0;
            png.Click += (_, _) => executed++;
            Check(file.Focus(), "The File menu could not regain focus.");
            Press(VirtualKey.Down);
            await WaitUntilAsync(() => file.IsSubMenuOpen && IsFocusedInPopup(scene, export), "Down did not reopen the native menu.");
            Press(VirtualKey.Right);
            await WaitUntilAsync(() => export.IsSubMenuOpen && IsFocusedInPopup(scene, png), "Right did not reopen the native submenu.");
            Press(VirtualKey.Enter);
            await WaitUntilAsync(() => executed == 1 && !file.IsSubMenuOpen && !export.IsSubMenuOpen && VisualFocus(root),
                "Enter did not execute the leaf once, retire both menus, and return native focus to the source.");
            File.AppendAllText(LogPath, "PASS: Enter executed once and returned native focus to the source.\n");
        }
        finally { window.Close(); }
    }

    private static bool IsFocusedInPopup(DrawingScene source, DrawingMenuItem row)
        => DrawingTree.GetVisualRoot(row) is DrawingScene popup && !ReferenceEquals(popup, source) &&
            popup.IsFocused && ReferenceEquals(popup.FocusedElement, row);

    private static bool VisualFocus(FrameworkElement root)
        => root.XamlRoot is not null &&
            Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root.XamlRoot) is DependencyObject focused &&
            IsInside(root, focused);

    private static bool IsInside(DependencyObject root, DependencyObject? focused)
    {
        for (var current = focused; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            if (ReferenceEquals(current, root)) return true;
        return false;
    }

    private static async Task WaitUntilAsync(Func<bool> ready, string failure)
    {
        var clock = Stopwatch.StartNew();
        while (!ready() && clock.Elapsed < TimeSpan.FromSeconds(3))
            await Task.Delay(10);
        Check(ready(), failure);
    }

    private static void Check(bool condition, string failure)
    {
        if (!condition) throw new InvalidOperationException(failure);
    }

    private static void Press(VirtualKey key)
    {
        // Post to the test application's own focused HWND. No global input injection.
        var target = GetFocus();
        _ = GetWindowThreadProcessId(target, out var process);
        Check(target != 0 && process == Environment.ProcessId, "The keyboard target must belong to this test process.");
        var scan = MapVirtualKey((uint)key, 0);
        var flags = 1u | (scan << 16);
        if (key is VirtualKey.Right or VirtualKey.Down) flags |= 1u << 24;
        Check(PostMessage(target, 0x0100, (nuint)key, unchecked((nint)(int)flags)) &&
            PostMessage(target, 0x0101, (nuint)key, unchecked((nint)(int)(flags | 0xC0000000))),
            $"Could not post {key} to the native keyboard target.");
    }

    [DllImport("user32.dll")] private static extern nint GetFocus();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nuint key, nint flags);
}
