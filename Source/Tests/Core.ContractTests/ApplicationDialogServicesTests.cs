using System.Runtime.ExceptionServices;
using System.Collections.Concurrent;
using MicroSugar.Mxui.Contexts;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class ApplicationDialogServicesTests
{
    private IMxuiApplication _previous = null!;

    [TestInitialize]
    public void SaveApplication() => _previous = MxuiApplication.SharedApplication;

    [TestCleanup]
    public void RestoreApplication() => MxuiApplication.SharedApplication = _previous;

    [TestMethod]
    public void UiSupportProbeIsLazyAndCachedIndependentlyForEachApp()
    {
        var app = new TestApplication();
        Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
        Assert.IsFalse(app.MessageBoxes.IsSupported);

        var provider = new DialogProvider();
        var first = Builder(provider).Build();
        Assert.IsFalse(first.FileDialogs.IsSupported((FileDialogMode)(-1)));
        Assert.HasCount(0, provider.Files);
        Assert.IsTrue(first.FileDialogs.IsSupported(FileDialogMode.Open));
        Assert.IsTrue(first.FileDialogs.IsSupported(FileDialogMode.Save));
        Assert.IsTrue(first.FileDialogs.IsSupported(FileDialogMode.SelectFolder));
        Assert.HasCount(1, provider.Files);
        Assert.IsTrue(provider.Files[0].Disconnected);
        Assert.IsTrue(first.MessageBoxes.IsSupported);
        Assert.IsTrue(first.MessageBoxes.IsSupported);
        Assert.HasCount(1, provider.Messages);
        Assert.IsTrue(provider.Messages[0].Disconnected);

        var secondProvider = new DialogProvider();
        var second = Builder(secondProvider).Build();
        Assert.IsTrue(second.FileDialogs.IsSupported(FileDialogMode.Open));
        Assert.IsTrue(second.MessageBoxes.IsSupported);
        Assert.HasCount(1, secondProvider.Files);
        Assert.HasCount(1, secondProvider.Messages);
        Assert.IsFalse(first.FileDialogs.IsSupported(FileDialogMode.Open));
    }

    [TestMethod]
    public void WorkerFirstQueriesCoalesceAndPublishOnTheUiThread()
    {
        var dispatcher = new QueueDispatcher();
        var provider = new DialogProvider();
        var app = Builder(provider, dispatcher).Build();
        OnWorker(() =>
        {
            for (var index = 0; index < 3; index++)
            {
                Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.SelectFolder));
                Assert.IsFalse(app.MessageBoxes.IsSupported);
            }
        });
        Assert.HasCount(0, provider.Files);
        Assert.HasCount(0, provider.Messages);
        Assert.AreEqual(2, dispatcher.Pending);
        Assert.IsTrue(app.FileDialogs.IsSupported(FileDialogMode.Save));
        dispatcher.Drain();
        Assert.HasCount(1, provider.Files);
        Assert.HasCount(1, provider.Messages);
        OnWorker(() =>
        {
            Assert.IsTrue(app.FileDialogs.IsSupported(FileDialogMode.Open));
            Assert.IsTrue(app.MessageBoxes.IsSupported);
        });
        Assert.AreEqual(0, dispatcher.Pending);
    }

    [TestMethod]
    public void WorkerCannotCreateDialogControlsWithoutAUiDispatcher()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var provider = new DialogProvider();
            var app = Builder(provider).Build();
            OnWorker(() =>
            {
                Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
                Assert.IsFalse(app.MessageBoxes.IsSupported);
                Assert.IsNull(app.FileDialogs.ShowAsync(new()).GetAwaiter().GetResult());
                Assert.IsNull(app.MessageBoxes.ShowAsync(new()).GetAwaiter().GetResult());
            });
            Assert.HasCount(0, provider.Files);
            Assert.HasCount(0, provider.Messages);
            Assert.IsTrue(app.FileDialogs.IsSupported(FileDialogMode.Open));
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    [TestMethod]
    public async Task UnregisteredServicesAreUnavailableAndLegacyConstructorsStillRequireAHandler()
    {
        var app = Builder().Build();
        Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
        Assert.IsFalse(app.MessageBoxes.IsSupported);
        Assert.IsNull(await app.FileDialogs.ShowAsync(new()));
        Assert.IsNull(await app.MessageBoxes.ShowAsync(new()));
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new OpenFileDialog());
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new MessageBox());
    }

    [TestMethod]
    public void UnsupportedProbePreventsEvenWorkerDispatch()
    {
        var dispatcher = new QueueDispatcher();
        Builder(dispatcher: dispatcher).Build();
        var app = MxuiApplication.SharedApplication;
        Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
        Assert.IsFalse(app.MessageBoxes.IsSupported);
        OnWorker(() =>
        {
            Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
            Assert.IsFalse(app.MessageBoxes.IsSupported);
            var file = app.FileDialogs.ShowAsync(new());
            var message = app.MessageBoxes.ShowAsync(new());
            Assert.AreEqual(0, dispatcher.Pending);
            Assert.IsTrue(file.IsCompletedSuccessfully && message.IsCompletedSuccessfully);
            Assert.IsNull(file.GetAwaiter().GetResult());
            Assert.IsNull(message.GetAwaiter().GetResult());
        });
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("context")]
    public void HeadlessWorkerReturnsWithoutPumping(string mode)
    {
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(mode == "context" ? new PoolContext() : null);
            Builder().Build();
            var app = MxuiApplication.SharedApplication;
            OnWorker(() =>
            {
                Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
                Assert.IsFalse(app.MessageBoxes.IsSupported);
                var file = app.FileDialogs.ShowAsync(new());
                var message = app.MessageBoxes.ShowAsync(new());
                Task.WhenAll(file, message).WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
                Assert.IsNull(file.GetAwaiter().GetResult());
                Assert.IsNull(message.GetAwaiter().GetResult());
            });
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void QueuedRequestWaitsForTheDispatcherLikeWpf()
    {
        // An unknown capability cannot be answered off the UI thread, so the request waits for the dispatcher.
        var dispatcher = new QueueDispatcher();
        var app = Builder(dispatcher: dispatcher).Build();
        Task<FileDialogResult?> file = null!;
        Task<MessageBoxResult?> message = null!;
        OnWorker(() =>
        {
            Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
            Assert.IsFalse(app.MessageBoxes.IsSupported);
            file = app.FileDialogs.ShowAsync(new());
            message = app.MessageBoxes.ShowAsync(new());
        });
        Assert.IsFalse(Task.WhenAny(file, message).Wait(200));
        Assert.AreEqual(4, dispatcher.Pending);
        dispatcher.Drain();
        Assert.IsTrue(Task.WhenAll(file, message).Wait(TimeSpan.FromSeconds(1)));
        Assert.IsNull(file.Result);
        Assert.IsNull(message.Result);
    }

    [TestMethod]
    public async Task DispatchedDialogIsNotTimeLimited()
    {
        var dispatcher = new QueueDispatcher();
        var reply = new TaskCompletionSource<FileDialogResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new DialogProvider { Reply = reply.Task };
        var app = Builder(provider, dispatcher).Build();
        Task<FileDialogResult?> pending = null!;
        OnWorker(() => pending = app.FileDialogs.ShowAsync(new()));
        dispatcher.Drain();
        Assert.HasCount(1, provider.Files);
        await Task.Delay(1100);
        Assert.IsFalse(pending.IsCompleted);
        var result = new FileDialogResult([]);
        reply.SetResult(result);
        Assert.AreSame(result, await pending.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    // A test runner context can post work without guaranteeing the original UI thread.
    private sealed class PoolContext : SynchronizationContext { }

    [TestMethod]
    public void FileOptionsAndEveryFilterFaceAreSnapshottedBeforeWorkerDispatch()
    {
        var dispatcher = new QueueDispatcher();
        var provider = new DialogProvider();
        var app = Builder(provider, dispatcher).Build();
        var fromExtensions = FileTypeFilter.FromExtensions("Text", ".txt");
        var explicitFaces = new FileTypeFilter("Image");
        explicitFaces.Extensions.Add(".png");
        explicitFaces.MimeTypes.Add("image/png");
        explicitFaces.ContentTypes.Add("public.png");
        var filters = new List<FileTypeFilter> { fromExtensions, explicitFaces };
        var owner = new TestOwner();
        Task<FileDialogResult?> pending = null!;
        OnWorker(() => pending = app.FileDialogs.ShowAsync(new()
        {
            Mode = FileDialogMode.Save, Title = "Export", AllowMultiple = true, InitialDirectory = "work",
            SuggestedStartLocation = FilePickerLocation.Downloads, SuggestedFileName = "report",
            CommitButtonText = "Export", ViewMode = FilePickerViewMode.Thumbnail, Filters = filters
        }, owner));

        Assert.HasCount(0, provider.Files);
        filters.Clear();
        fromExtensions.Name = "Other";
        fromExtensions.Extensions.Clear();
        fromExtensions.MimeTypes.Clear();
        fromExtensions.ContentTypes.Add("other");
        explicitFaces.ContentTypes.Clear();
        dispatcher.Drain();

        var handler = provider.Files.Single();
        var view = (OpenFileDialog)handler.VirtualView!;
        Assert.AreSame(owner, handler.Owner);
        Assert.AreEqual(FileDialogMode.Save, view.Mode);
        Assert.AreEqual("Export", view.Title);
        Assert.IsTrue(view.AllowMultiple);
        Assert.AreEqual("work", view.InitialDirectory);
        Assert.AreEqual(FilePickerLocation.Downloads, view.SuggestedStartLocation);
        Assert.AreEqual("report", view.SuggestedFileName);
        Assert.AreEqual("Export", view.CommitButtonText);
        Assert.AreEqual(FilePickerViewMode.Thumbnail, view.ViewMode);
        Assert.HasCount(2, view.Filters);
        Assert.AreNotSame(fromExtensions, view.Filters[0]);
        Assert.AreEqual("Text", view.Filters[0].Name);
        CollectionAssert.AreEqual(new[] { ".txt" }, view.Filters[0].Extensions.ToArray());
        CollectionAssert.AreEqual(new[] { "text/plain" }, view.Filters[0].MimeTypes.ToArray());
        Assert.HasCount(0, view.Filters[0].ContentTypes);
        Assert.IsTrue(view.Filters[0].ContentTypesAreDerived);
        CollectionAssert.AreEqual(new[] { "public.png" }, view.Filters[1].ContentTypes.ToArray());
        Assert.IsFalse(view.Filters[1].ContentTypesAreDerived);
        Assert.AreSame(handler.Result, pending.GetAwaiter().GetResult());
        Assert.IsTrue(handler.Result.IsCanceled);
        Assert.IsTrue(handler.Disconnected);
    }

    [TestMethod]
    public async Task MessageOptionsAndOwnerReachTheExistingPresenter()
    {
        var provider = new DialogProvider();
        var app = Builder(provider).Build();
        var owner = new TestOwner();
        var answer = await app.MessageBoxes.ShowAsync(new()
        {
            Title = "Delete", Message = "Remove the item?", Detail = "Can be restored later",
            Buttons = MessageBoxButtons.YesNo, Icon = MessageBoxIcon.Information,
            DefaultResult = MessageBoxResult.No, OkText = "Done", CancelText = "Back",
            YesText = "Remove", NoText = "Keep"
        }, owner);
        Assert.AreEqual(MessageBoxResult.None, answer);
        var handler = provider.Messages.Single();
        var view = (MessageBox)handler.VirtualView!;
        Assert.AreSame(owner, handler.Owner);
        Assert.AreEqual("Delete", view.Title);
        Assert.AreEqual("Remove the item?", view.Message);
        Assert.AreEqual("Can be restored later", view.Detail);
        Assert.AreEqual(MessageBoxButtons.YesNo, view.Buttons);
        Assert.AreEqual(MessageBoxIcon.Information, view.Icon);
        Assert.AreEqual(MessageBoxResult.No, view.DefaultResult);
        Assert.AreEqual("Done", view.OkText);
        Assert.AreEqual("Back", view.CancelText);
        Assert.AreEqual("Remove", view.YesText);
        Assert.AreEqual("Keep", view.NoText);
        Assert.IsTrue(handler.Disconnected);
    }

    [TestMethod]
    public async Task WasmFileDialogInvokesOnTheUiStackAndRejectsWorkerPresentation()
    {
        var provider = new DialogProvider();
        var dispatcher = new QueueDispatcher();
        var app = Builder(provider, dispatcher).UsePlatform("Wasm:test", _ => { }).Build();
        Task<FileDialogResult?> worker = null!;
        OnWorker(() => worker = app.FileDialogs.ShowAsync(new()));
        Assert.IsNull(await worker);
        Assert.AreEqual(0, dispatcher.Pending);
        Assert.HasCount(0, provider.Files);
        var ui = app.FileDialogs.ShowAsync(new());
        Assert.HasCount(1, provider.Files);
        Assert.IsTrue((await ui)!.IsCanceled);
    }

    [TestMethod]
    public void ShutdownCancelsQueuedWorkAndHidesCachedSupport()
    {
        var dispatcher = new QueueDispatcher();
        var provider = new DialogProvider();
        var app = Builder(provider, dispatcher).Build();
        Assert.IsTrue(app.FileDialogs.IsSupported(FileDialogMode.Open));
        Task<FileDialogResult?> queuedFile = null!;
        Task<MessageBoxResult?> queuedMessage = null!;
        OnWorker(() =>
        {
            Assert.IsFalse(app.MessageBoxes.IsSupported);
            queuedFile = app.FileDialogs.ShowAsync(new());
            queuedMessage = app.MessageBoxes.ShowAsync(new());
        });

        Assert.IsFalse(app.RunAsync().GetAwaiter().GetResult());
        Assert.IsNull(queuedFile.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult());
        Assert.IsNull(queuedMessage.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult());
        dispatcher.Drain();
        Assert.IsFalse(app.FileDialogs.IsSupported(FileDialogMode.Open));
        Assert.IsFalse(app.MessageBoxes.IsSupported);
        Assert.IsNull(app.FileDialogs.ShowAsync(new()).GetAwaiter().GetResult());
        Assert.IsNull(app.MessageBoxes.ShowAsync(new()).GetAwaiter().GetResult());
        Assert.HasCount(1, provider.Files);
        Assert.HasCount(0, provider.Messages);
    }

    [TestMethod]
    public void LastReplacementFactoryWinsAndNullFactoriesAreRejected()
    {
        var files = new FakeFiles();
        var messages = new FakeMessages();
        var fileCalls = 0;
        var messageCalls = 0;
        var provider = new DialogProvider();
        var builder = Builder(provider)
            .UseFileDialogs(() => throw new AssertFailedException("Superseded file factory ran"))
            .UseMessageBoxes(() => throw new AssertFailedException("Superseded message factory ran"))
            .UseFileDialogs(() => { fileCalls++; return files; })
            .UseMessageBoxes(() => { messageCalls++; return messages; });
        var app = builder.Build();
        Assert.AreSame(files, app.FileDialogs);
        Assert.AreSame(messages, app.MessageBoxes);
        Assert.AreEqual(1, fileCalls);
        Assert.AreEqual(1, messageCalls);
        OnWorker(() =>
        {
            Assert.IsTrue(app.FileDialogs.IsSupported(FileDialogMode.Open));
            Assert.IsTrue(app.MessageBoxes.IsSupported);
        });
        Assert.HasCount(0, provider.Files);
        Assert.HasCount(0, provider.Messages);
        builder.Build();
        Assert.AreEqual(2, fileCalls);
        Assert.AreEqual(2, messageCalls);
        Assert.ThrowsExactly<ArgumentNullException>(() => Builder().UseFileDialogs(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Builder().UseMessageBoxes(null!));
        Assert.ThrowsExactly<InvalidOperationException>(() => Builder().UseFileDialogs(() => null!).Build());
        Assert.ThrowsExactly<InvalidOperationException>(() => Builder().UseMessageBoxes(() => null!).Build());
    }

    private static void OnWorker(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception exception) { failure = ExceptionDispatchInfo.Capture(exception); }
        }) { IsBackground = true };
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)));
        failure?.Throw();
    }

    private static ApplicationBuilder Builder(DialogProvider? provider = null, QueueDispatcher? dispatcher = null)
    {
        var builder = ApplicationBuilder.UseMxuiApp<TestApplication>().Use(() => new TestLifeCycle());
        if (provider is not null) builder.UseViewHandler(() => provider);
        if (dispatcher is not null) builder.UseDispatcher(() => dispatcher);
        return builder;
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(false);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class TestLifeCycle : IApplicationLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
    }

    private sealed class QueueDispatcher : MxuiDispatcherBase
    {
        private readonly int _ownerThread = Environment.CurrentManagedThreadId;
        private readonly ConcurrentQueue<Action> _items = new();

        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _ownerThread;
        public int Pending => _items.Count;
        protected override void Post(Action action) => _items.Enqueue(action);

        public void Drain()
        {
            Assert.IsFalse(IsInvokeRequired);
            while (_items.TryDequeue(out var action)) action();
        }
    }

    private sealed class TestOwner : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    private sealed class DialogProvider : ViewHandlerProviderBase
    {
        public Task<FileDialogResult?>? Reply { get; init; }
        public List<FileHandler> Files { get; } = [];
        public List<MessageHandler> Messages { get; } = [];

        protected override IViewHandler? OnCreateViewHandler(Type type)
        {
            if (type == typeof(OpenFileDialog))
            {
                var handler = new FileHandler(Reply);
                Files.Add(handler);
                return handler;
            }
            if (type == typeof(MessageBox))
            {
                var handler = new MessageHandler();
                Messages.Add(handler);
                return handler;
            }
            return null;
        }
    }

    private abstract class TestHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public IVirtualView? Owner { get; protected set; }
        public bool Disconnected { get; private set; }
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => false;
        public void DisconnectHandler() => Disconnected = true;
    }

    private sealed class FileHandler(Task<FileDialogResult?>? reply) : TestHandler, IFileDialogPresenter
    {
        public FileDialogResult Result { get; } = new([]);
        public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
        {
            Owner = owner;
            return reply ?? Task.FromResult<FileDialogResult?>(Result);
        }
    }

    private sealed class MessageHandler : TestHandler, IMessageBoxPresenter
    {
        public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
        {
            Owner = owner;
            return Task.FromResult<MessageBoxResult?>(MessageBoxResult.None);
        }
    }

    private sealed class FakeFiles : IFileDialogService
    {
        public bool IsSupported(FileDialogMode mode) => true;
        public Task<FileDialogResult?> ShowAsync(FileDialogOptions options, IVirtualView? owner = null)
            => Task.FromResult<FileDialogResult?>(null);
    }

    private sealed class FakeMessages : IMessageBoxService
    {
        public bool IsSupported => true;
        public Task<MessageBoxResult?> ShowAsync(MessageBoxOptions options, IVirtualView? owner = null)
            => Task.FromResult<MessageBoxResult?>(null);
    }
}
