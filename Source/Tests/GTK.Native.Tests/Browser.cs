using System.Diagnostics;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.GTK.Native.WebKit;

internal static unsafe partial class Program
{
    private static void PumpUntil(Func<bool> ready, string operation)
    {
        var clock = Stopwatch.StartNew();
        while (!ready() && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            Abi.gtk_main_iteration_do(0);
            Thread.Sleep(2);
        }
        Check(ready(), operation);
    }

    private static void Browser(string remote)
    {
        int initial = finalized;
        using (var window = new Window { Title = "WebKit GTK3" })
        using (var view = new WebView())
        {
            int finished = 0, failed = 0, policies = 0, errors = 0;
            using var signals = view.Subscribe(stage => { if (stage == 3) finished++; },
                (_, uri, error) =>
                {
                    Console.WriteLine($"failure {uri} borrowed error={error != IntPtr.Zero}");
                    failed++;
                    return true;
                }, (_, _) => { policies++; return false; }, () => { },
                ex => { Console.Error.WriteLine(ex); errors++; });
            using (var borrowed = WebView.FromHandle(view.Handle, NativeOwnership.Borrowed))
                Check(borrowed.Handle == view.Handle, "borrowed web view");
            Abi.g_object_weak_ref(view.Handle, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Finalized, IntPtr.Zero);
            window.SetDefaultSize(860, 540);
            window.Add(view);
            Check(Abi.gtk_widget_get_toplevel(view.Handle) == window.Handle, "WebView toplevel");
            var original = view.GetBackground();
            view.SetBackground(0, 1, 0, 1);
            Check(view.GetBackground() == (0d, 1d, 0d, 1d), "WebView color");
            view.SetBackground(original.Red, original.Green, original.Blue, original.Alpha);
            Check(view.GetBackground() == original, "WebView restored color");
            view.SetWidthRequest(320);
            view.SetHeightRequest(200);
            Check(WidgetLayout.Request(view.Handle) == (320, 200), "WebView size request");
            view.SetSizeRequest(-1, -1);
            Console.WriteLine("WebView toplevel, color restore and size OK");
            window.ShowAll();
            void Navigate(Action begin, string name)
            {
                int count = finished;
                begin();
                PumpUntil(() => finished > count && !view.IsLoading, name);
                Console.WriteLine($"{name}: {view.Uri} failures={failed} policies={policies}");
            }
            Navigate(() => view.LoadHtml("<title>本地</title><h1>本地</h1>", "https://local.invalid/"), "html");
            var json = view.EvaluateScriptAsync("({n:6*7,title:document.title})");
            PumpUntil(() => json.IsCompleted, "script");
            Console.WriteLine(json.GetAwaiter().GetResult());
            using var parsed = System.Text.Json.JsonDocument.Parse(json.Result!);
            Check(parsed.RootElement.GetProperty("n").GetInt32() == 42 &&
                parsed.RootElement.GetProperty("title").GetString() == "本地", "JSON result");
            var bad = view.EvaluateScriptAsync("throw new Error('中文异常')");
            PumpUntil(() => bad.IsCompleted, "throw");
            Check(bad.Exception?.GetBaseException().Message.Contains("中文异常") == true, "JS exception");
            Console.WriteLine("script exception OK");
            var png = view.SnapshotAsync();
            PumpUntil(() => png.IsCompleted, "snapshot");
            Check(png.Result is { Length: > 8 } bytes && bytes[0] == 137 && bytes[1] == 80, "snapshot PNG");
            Navigate(() => view.LoadUri(remote), "remote");
            Check(failed == 0 && view.Uri?.StartsWith("http", StringComparison.Ordinal) == true, "remote load");
            Navigate(() => view.LoadUri(remote + "?mxui_history=1"), "history");
            Check(view.CanGoBack(), "back enabled");
            Navigate(view.GoBack, "back");
            Check(view.CanGoForward(), "forward enabled");
            Navigate(view.GoForward, "forward");
            Navigate(() => view.LoadUri("file:///mxui-nonexistent-page-gtk3.html"), "missing");
            Check(failed == 1 && policies >= 2 && errors == 0, "failure signal");
        }
        PumpUntil(() => finalized == initial + 1, "WebView finalization");
        Console.WriteLine("WebView released 1/1");
    }
}
