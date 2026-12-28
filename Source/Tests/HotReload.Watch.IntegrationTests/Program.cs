using System.Collections.Concurrent;
using System.Reflection.Metadata;
using HotReloadProbe;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HotReload;

var dispatcher = new ProbeDispatcher();
using var scene = new DrawingScene(null);
using var service = new HotReloadService(dispatcher);
var styles = new DrawingStyleCollection();
var leases = new List<IDisposable>();
styles.CollectionChanged += (_, _) =>
{
    foreach (var lease in leases) lease.Dispose();
    leases.Clear();
    foreach (var style in styles) leases.Add(style.Attach(scene));
};
using var styleRegistration = service.RegisterStyles("css", styles, ProbeStyles.Create);
var host = new DrawingDecorator(); scene.Children.Add(host);
using var view = service.RegisterView("view", host, ProbePage.Create);
using var tracked = service.TrackScene(scene);
var editor = ((IDrawingContainer)host.Child!).Children.OfType<DrawingTextBox>().Single();
editor.Text = "USER_EDIT"; editor.SetSemanticSelection(7, 2); scene.RestoreLogicalFocus(editor);
var count = 0;
void Report()
{
    var root = (IDrawingContainer)host.Child!;
    var title = root.Children.OfType<DrawingTextBlock>().Single();
    var input = root.Children.OfType<DrawingTextBox>().Single();
    var template = root.Children.OfType<DrawingTemplatedControl>().Single(control => control.StyleId == "badge");
    Console.WriteLine($"PROBE pid={Environment.ProcessId} n={count++} supported={MetadataUpdater.IsSupported} title={title.Text} size={title.FontSize} template={((DrawingTextBlock)template.TemplateRoot!).Text} text={input.Text} selection={input.Selection.Start},{input.Selection.End} focus={ReferenceEquals(scene.FocusedElement, input)} csharp={ProbePage.Marker()}");
}
service.Reloaded += (_, result) =>
{
    foreach (var failure in result.Failures) Console.WriteLine("PROBE_ERROR " + failure.Error);
    Report();
};
Report();
foreach (var action in dispatcher.Queue.GetConsumingEnumerable()) action();
foreach (var lease in leases) lease.Dispose();

internal static class ProbePage
{
    internal static string Marker() => "CSHARP_BEFORE";
    internal static IDrawingElement Create()
    {
        var page = ProbeView.Create();
        foreach (var control in ((IDrawingContainer)page).Children.OfType<DrawingTemplatedControl>().Where(control => control.StyleId == "badge"))
            control.Template = ProbeTemplate.Create();
        return page;
    }
}
internal sealed class ProbeDispatcher : IMxuiDispatcher
{
    internal readonly BlockingCollection<Action> Queue = new();
    private readonly int _thread = Environment.CurrentManagedThreadId;
    public bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
    public void Invoke(Action action) { if (IsInvokeRequired) Queue.Add(action); else action(); }
    public Task InvokeAsync(Action action, CancellationToken token = default) => InvokeAsync(() => { action(); return true; }, token);
    public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken token = default)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Invoke(() => { try { token.ThrowIfCancellationRequested(); completion.SetResult(action()); } catch (Exception error) { completion.SetException(error); } });
        return completion.Task;
    }
    public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken token = default)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Invoke(async () => { try { token.ThrowIfCancellationRequested(); completion.SetResult(await action()); } catch (Exception error) { completion.SetException(error); } });
        return completion.Task;
    }
}
