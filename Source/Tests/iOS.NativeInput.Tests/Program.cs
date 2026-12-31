using CoreGraphics;
using Foundation;
using UIKit;
using MicroSugar.Mxui;
using MicroSugar.Mxui.iOS;

UIApplication.Main(args, null, typeof(ProbeDelegate));

[Register("ProbeDelegate")]
public sealed class ProbeDelegate : UIApplicationDelegate
{
    public override UIWindow? Window { get; set; }
    private TextBox _model = null!;
    private TextBoxHandler _handler = null!;
    private TextBoxHandler _copyHandler = null!;
    private Grid _root = null!;
    private readonly UILabel _status = new();

    public override bool FinishedLaunching(UIApplication application, NSDictionary? options)
    {
        ApplicationBuilder.UseMxuiApp<ProbeApplication>().UseIOS().Build();
        _model = new TextBox { Width = 340, Height = 44, Margin = new Thickness(20, 100, 0, 0), Text = "Read only 文本", IsReadOnly = true };
        _handler = (TextBoxHandler)_model.Handler!;
        _copyHandler = (TextBoxHandler)new TextBox { Width = 340, Height = 44, Margin = new Thickness(20, 164, 0, 0), Text = "" }.Handler!;
        return true;
    }

    public UIWindow CreateWindow(UIWindowScene scene)
    {
        var field = _handler.PlatformView!.View!;
        var target = _copyHandler.PlatformView!.View!;
        Window = new UIWindow(scene);
        _root = new Grid { Width = Window.Bounds.Width, Height = Window.Bounds.Height };
        _root.Children.Add(_model);
        _root.Children.Add((TextBox)_copyHandler.VirtualView!);
        Exception? failure = null;
        bool popups = NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-popups");
        bool casing = NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-preedit") || NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-casing") || NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-replacement");
        try { if (!popups && !casing) Verify(field); }
        catch (Exception error) { failure = error; Console.Error.WriteLine(error); }
        field.AccessibilityIdentifier = "ReadOnlyField";
        target.AccessibilityIdentifier = "CopyTarget";
        field.BorderStyle = target.BorderStyle = UITextBorderStyle.RoundedRect;
        var view = ((PanelHandler)_root.Handler!).PlatformView!.View!;
        view.BackgroundColor = UIColor.SystemBackground;
        var toggle = UIButton.FromType(UIButtonType.System);
        toggle.SetTitle("Toggle read only", UIControlState.Normal); toggle.Frame = new CGRect(20, 230, 340, 44);
        toggle.TouchUpInside += (_, _) => { _model.IsReadOnly = !_model.IsReadOnly; UpdateStatus(); };
        var assign = UIButton.FromType(UIButtonType.System);
        assign.SetTitle("Assign model text", UIControlState.Normal); assign.Frame = new CGRect(20, 290, 340, 44);
        assign.TouchUpInside += (_, _) => _model.Text = "VM updated";
        _status.Frame = new CGRect(20, 350, 340, 180); _status.Lines = 0; _status.AccessibilityIdentifier = "ProbeStatus";
        view.AddSubviews(toggle, assign, _status);
        Window.RootViewController = new UIViewController { View = view };
        Window.MakeKeyAndVisible();
        if (popups)
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => PopupTests.Run(_model, Window));
        else if (casing || NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-editing"))
        {
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(async () =>
            {
                try
                {
                    if (failure is not null) throw failure;
                    var model = (TextBox)_copyHandler.VirtualView!;
                    model.Text = "alpha beta gamma";
                    if (!target.BecomeFirstResponder()) throw new InvalidOperationException("Field did not gain focus");
                    if (NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-preedit")) AppleTextBoxEditingTests.VerifyPreedit(model);
                    else if (NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-replacement")) AppleTextBoxEditingTests.VerifyReplacement(model);
                    else if (casing) await AppleTextBoxEditingTests.VerifyCasing(model);
                    else AppleTextBoxEditingTests.Verify(model);
                    Environment.Exit(0);
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                    Environment.Exit(1);
                }
            });
        }
        if (failure is null) UpdateStatus(); else _status.Text = "FAIL: " + failure;
        return Window;
    }

    private void UpdateStatus() => _status.Text = "PASS native guards; " + (_model.IsReadOnly ? "readonly" : "writable");
    private void Verify(UITextField field)
    {
        var images = new MicroSugar.Mxui.iOS.Rendering.Tests.AppleImageDrawingTests();
        images.ImageAndBrushKeepTopAndBottomRowsWhenCroppedAndScaled();
        images.VerticalMirrorTilesPreserveTheirDeclaredOrder();
        Console.WriteLine("MXUI_IOS_IMAGE_PIXELS_PASS");
        static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        Check(field.Enabled && field.UserInteractionEnabled, "Read only must remain enabled");
        var original = field.Text;
        field.InsertText("x"); field.DeleteBackward(); field.SetMarkedText("draft", new NSRange(0, 5));
        Check(field.Text == original && field.MarkedTextRange is null, "Native input changed read-only text");
        if (field.GetTextRange(field.BeginningOfDocument, field.EndOfDocument) is { } range)
            field.ReplaceText(range, "replacement");
        field.Cut(field); field.Paste(field);
        Check(field.Text == original, "Range/cut/paste changed read-only text");
        Check(!field.ShouldChangeCharacters!(field, new NSRange(0, 1), ""), "Read-only delegate allowed deletion");
        Check(_handler.SetSoftKeyboardVisible(true) == MicroSugar.Mxui.Input.SoftKeyboardResult.Rejected, "Read-only keyboard request accepted");
        _model.Text = "VM updated"; Check(field.Text == _model.Text, "Model update blocked by read-only guard");
        field.Text = "stale platform event"; field.SendActionForControlEvents(UIControlEvent.EditingChanged);
        Check(field.Text == "VM updated" && _model.Text == "VM updated", "Stale native event changed model");
        _model.IsReadOnly = false; _model.MaxLength = 3;
        Check(!field.ShouldChangeCharacters!(field, new NSRange(0, 0), "long"), "MaxLength guard lost");
        Check(field.ShouldChangeCharacters!(field, new NSRange(0, 1), ""), "Deletion from an over-limit model blocked");
        var disabledModel = new TextBox();
        var disabledField = ((TextBoxHandler)disabledModel.Handler!).PlatformView!.View!;
        disabledField.Enabled = false; disabledModel.IsReadOnly = true; disabledModel.IsReadOnly = false;
        Check(!disabledField.Enabled, "Read-only toggle re-enabled a disabled native field");
        _model.MaxLength = 0; _model.Text = "Read only 文本"; _model.IsReadOnly = true;
        Check(field.Enabled && field.UserInteractionEnabled, "Read-only editor became disabled");
        Check(field.InputView is not null, "Read-only editor did not suppress the keyboard");
        Console.WriteLine("MXUI_NATIVE_READONLY_PASS");
    }
}

public sealed class ProbeApplication : MxuiApplication
{
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);
}

[Register("ProbeScene")]
[Preserve(AllMembers = true)]
public sealed class ProbeScene : UIWindowSceneDelegate
{
    public override UIWindow? Window { get; set; }
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions options)
    {
        if (scene is UIWindowScene windowScene && UIApplication.SharedApplication.Delegate is ProbeDelegate owner)
            Window = owner.CreateWindow(windowScene);
    }
}
