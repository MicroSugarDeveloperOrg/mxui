using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.HarmonyOS;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using Sdcb.SimdCodecs.Jpeg;

namespace HarmonyOS.Device.Tests;

/// <summary>Checks on a device what the desktop tests cannot: the system image decoder, native images and dialogs.</summary>
internal sealed class ProbeApp : MxuiApplication
{
    internal static Action<string> Log { get; set; } = static _ => { };

    protected override Task<bool> OnStarting()
    {
        // Drawn controls have no template without a theme: nothing to see, and no caret that would open the keyboard.
        Styles.Add(new AntDesignTheme());
        return Task.FromResult(true);
    }
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        var window = new Window { Title = "MxuiProbe" };
        var page = new StackPanel { Spacing = 10 };
        AddCodecTests(page, window);
        AddDialogs(page, window);
        AddContinuations(page);
        AddImages(page);
        var scroll = new ScrollViewer(); scroll.Children.Add(page); window.Content = scroll;
        return Task.FromResult<IVirtualView?>(window);
    }

    private static TextBlock Line(StackPanel page, string text) { var line = new TextBlock { Text = text, Height = 28 }; page.Children.Add(line); return line; }

    private static Button Action(StackPanel page, string text, Action run)
    {
        var button = new Button { Content = text, Height = 44 };
        button.Click += (_, _) => run(); page.Children.Add(button); return button;
    }

    private static void AddCodecTests(StackPanel page, Window window)
    {
        var status = Line(page, "图片解码测试：等待窗口显示");
        var started = false;
        window.Shown += async (_, _) =>
        {
            if (started) return; started = true;
            var result = await Task.Run(() => CodecTests.RunAsync(message => { Log(message); SharedApplication.Dispatcher.Post(() => status.Text = message); }));
            SharedApplication.Dispatcher.Post(() => status.Text = result);
        };
    }

    private static void AddDialogs(StackPanel page, Window window)
    {
        int clicks = 0, activated = 0, deactivated = 0;
        var state = Line(page, "主窗口：点击 0 次");
        void Update() => state.Text = $"主窗口：点击 {clicks} 次，激活 {activated}，失活 {deactivated}";
        window.Activated += (_, _) => { activated++; Log($"main activated {activated}"); Update(); };
        window.Deactivated += (_, _) => { deactivated++; Log($"main deactivated {deactivated}"); Update(); };
        window.Closing += (_, _) => Log("main closing");
        Action(page, "主窗口按钮（对话框打开时应点不动）", () => { clicks++; Log($"main clicked {clicks}"); Update(); });
        page.Children.Add(new TextBox { Text = "主窗口原生输入框", Height = 44 });
        page.Children.Add(new DrawingContentView(new DrawingScene { Content = new DrawingTextBox { Text = "主窗口自绘输入框", Height = 40 } }) { Height = 48 });

        var result = Line(page, "对话框：未打开");
        async void Open(Window owner, int depth)
        {
            var dialog = new Window { Title = $"对话框 {depth}", Width = 360, Height = 320, StartPosition = StartPosition.CenterParent };
            var body = new StackPanel { Spacing = 8 };
            var text = new TextBox { Text = $"第 {depth} 层", Height = 44 };
            body.Children.Add(text);
            var count = 0; Button? click = null;
            click = Action(body, "点击计数 0", () => click!.Content = $"点击计数 {++count}");
            Action(body, "再打开一层", () => Open(dialog, depth + 1));
            Action(body, "关闭并返回输入框文字", () => dialog.Close(text.Text));
            Action(body, "隐藏", dialog.Hide);
            if (depth == 1) Action(body, "用代码关闭主窗口", window.Close);
            var scroll = new ScrollViewer(); scroll.Children.Add(body); dialog.Content = scroll;
            dialog.Closed += (_, _) => Log($"dialog {depth} closed");
            try
            {
                Log($"dialog {depth} opening"); result.Text = $"对话框 {depth}：已打开";
                var value = await dialog.ShowDialogAsync<string>(owner);
                SharedApplication.Dispatcher.Post(() => { Log($"dialog {depth} result '{value}'"); result.Text = $"对话框 {depth}：返回“{value ?? "无"}”"; });
            }
            catch (Exception error) { Log($"dialog {depth} failed: {error}"); result.Text = $"对话框 {depth} 失败：{error.Message}"; }
        }
        Action(page, "打开模态对话框", () => Open(window, 1));
    }

    // After an await the handler must be back on the UI thread, whichever system callback raised it.
    private static void AddContinuations(StackPanel page)
    {
        var state = Line(page, "await 后的线程：未测试");
        async void Check(string source)
        {
            await Task.Delay(20);
            var back = !SharedApplication.Dispatcher.IsInvokeRequired;
            Log($"await after {source}: {(back ? "PASS" : "FAIL")}");
            SharedApplication.Dispatcher.Post(() => state.Text = $"await 后的线程：{source} {(back ? "通过" : "失败")}");
        }
        var input = new DrawingTextBox { Height = 40 };
        input.TextChanged += (_, _) => Check("输入文字");
        var button = new DrawingButton { Content = "自绘按钮（开启读屏后双击）", Height = 40 };
        button.Click += (_, _) => Check("自绘按钮");
        page.Children.Add(new DrawingContentView(new DrawingScene { Content = input }) { Height = 48 });
        page.Children.Add(new DrawingContentView(new DrawingScene { Content = button }) { Height = 48 });
        Action(page, "拦截下一次系统返回键", () =>
        {
            if (HarmonyOSContext.Windows.Primary is not { } main) return;
            state.Text = "请按系统返回键";
            main.BackHandler = () => { main.BackHandler = null; Check("返回键"); return true; };
        });
    }

    private static void AddImages(StackPanel page)
    {
        var state = Line(page, "原生图片：未测试");
        var image = new Image { Width = 240, Height = 120 };
        var watch = new Stopwatch(); var ticks = 0; long longest = 0;
        image.ImageFailed += (_, args) => { Log($"image failed: {args.Error.GetType().Name}"); state.Text = $"ImageFailed：{args.Error.GetType().Name}"; };
        void Show(string name, ImageSource source) { Log($"image {name}"); state.Text = $"原生图片：{name}"; image.Source = source; }
        Action(page, "HAP rawfile 图片（左红右蓝）", () => Show("rawfile", ImageSource.FromAsset("probe/raw.png")));
        Action(page, "不存在的图片（应报 FileNotFoundException）", () => Show("missing", ImageSource.FromAsset("probe/missing.png")));
        Action(page, "损坏的图片（应报 InvalidDataException）", () => Show("damaged", ImageSource.FromBytes([0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4])));
        Action(page, "2000 万像素照片（加载时计数不应停住）", async () =>
        {
            state.Text = "正在生成照片"; var photo = await Task.Run(CreatePhoto);
            SharedApplication.Dispatcher.Post(() =>
            {
                Show("photo", ImageSource.FromBytes(photo)); watch.Restart(); ticks = 0; longest = 0; long last = 0; Tick();
                void Tick()
                {
                    var now = watch.ElapsedMilliseconds; longest = Math.Max(longest, now - last); last = now;
                    if (now < 3000) { ticks++; _ = Task.Delay(15).ContinueWith(_ => SharedApplication.Dispatcher.Post(Tick)); return; }
                    var message = $"3 秒内界面响应 {ticks} 次，最长停顿 {longest} ms"; Log(message); state.Text = message;
                }
            });
        });
        Action(page, "快速切换 50 张（最后应为绿色）", () =>
        {
            for (var i = 0; i < 50; i++) image.Source = ImageSource.FromBytes(Solid(i == 49 ? (byte)0 : (byte)(i * 5), i == 49 ? (byte)160 : (byte)40, 60));
            state.Text = "最后一张应为绿色";
        });
        Action(page, "移除图片控件", () => { page.Children.Remove(image); image.Dispose(); Log("image disposed"); state.Text = "图片控件已释放"; });
        page.Children.Add(image);
    }

    private static byte[] Solid(byte r, byte g, byte b)
    {
        const int size = 300; var pixels = new byte[size * size * 4]; var noise = new Random(r);
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = r; pixels[i + 1] = g; pixels[i + 2] = (byte)(b + noise.Next(90)); pixels[i + 3] = 255; }
        return DrawingImage.FromRgba32(size, size, pixels).Encode();
    }

    private static byte[] CreatePhoto()
    {
        const int width = 5200, height = 3900; var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        { var at = (y * width + x) * 4; pixels[at] = (byte)(x * 255 / width); pixels[at + 1] = (byte)(y * 255 / height); pixels[at + 2] = (byte)((x ^ y) & 127); pixels[at + 3] = 255; }
        return JpegEncoder.Encode(pixels, width, height, 4, new() { Quality = 90 });
    }
}
