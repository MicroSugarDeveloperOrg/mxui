using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UIKit;

namespace MicroSugar.Mxui.iOS.Rendering.Tests;

internal static class IOSOwnedPreeditTests
{
    internal static void UnmarkTextCommitsOnlySystemOwnedPreedit()
    {
        ApplicationBuilder.UseMxuiApp(() => new TestApplication())
            .UseIOS()
            .UseViewHandler(() => new PreeditViewHandlerProvider())
            .Build();
        using var editor = new DrawingTextBox();
        using var scene = new DrawingScene(null) { Content = editor };
        scene.OnLoaded();
        scene.Measure(320, 64);
        scene.Arrange(new Rect(0, 0, 320, 64));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(editor.Focus());

        using var host = new IOSRenderSurfaceHost();
        var view = new OwnedPreeditView { HasOwnedPreedit = true };
        using var input = host.BindInput(view, view);
        host.SetSemanticRoot(scene);
        var commits = 0;
        using var textInput = host.BindTextInput(args =>
        {
            commits++;
            editor.OnTextInput(args);
        }, editor.OnTextComposition);
        host.SetCaretBounds(new Rect(0, 0, 1, 20));

        editor.OnTextComposition(new TextCompositionEventArgs("n", 1));
        var nativeView = ((IPlatformView<UIView>)host.PlatformView).View!;
        var document = nativeView.Subviews.OfType<UITextField>()
            .Single(field => field.MarkedTextRange is not null);

        document.UnmarkText();

        Assert.AreEqual(0, commits);
        Assert.AreEqual(string.Empty, editor.Text);
        Assert.AreEqual("n", editor.EditingState?.Text);
        Assert.IsNotNull(document.MarkedTextRange);

        view.HasOwnedPreedit = false;
        document.SetMarkedText("你", new Foundation.NSRange(1, 0));
        document.UnmarkText();

        Assert.AreEqual(1, commits);
        Assert.AreEqual("你", editor.Text);
        Assert.IsNull(document.MarkedTextRange);
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class OwnedPreeditView : PointerView, ITextInputPreeditTarget
    {
        public bool HasOwnedPreedit { get; set; }
        public void ProcessPreeditKey(KeyEventArgs args, bool isDown) { }
        public void CancelOwnedPreedit() => HasOwnedPreedit = false;
    }

    private sealed class PreeditViewHandlerProvider : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type) =>
            type == typeof(OwnedPreeditView) ? new PreeditViewHandler() : null;
    }

    private sealed class PreeditViewHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() => VirtualView = null;
        public bool Invoke(string command, object? args = null) => false;
    }
}
