using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class EmptyAlertContractTests
{
    [TestMethod]
    public void BreadcrumbUsesOrdinaryModelsCollectionChangesAndCommandCanExecute()
    {
        var nodes = new System.Collections.ObjectModel.ObservableCollection<RouteNode> { new("Home"), new("Components"), new("Detail") };
        object? navigated = null; var allowed = true;
        var command = new Command<object?>(value => navigated = value, _ => allowed);
        var breadcrumb = new DrawingBreadcrumb { Theme = null, ItemsSource = nodes, NavigateCommand = command,
            ItemTemplate = new DrawingDataTemplate(value =>
            {
                var label = new DrawingTextBlock();
                label[!DrawingTextBlock.TextProperty] = TypedBinding.Create((RouteNode)value!, static source => source.Title, nameof(RouteNode.Title));
                return label;
            }) };
        breadcrumb.Measure(600, 100);
        Assert.AreEqual(3, breadcrumb.ItemContainers.Count);
        var items = breadcrumb.ItemContainers.Select(container => (DrawingBreadcrumbItem)container.TemplateRoot!).ToArray();
        Assert.IsTrue(items[2].IsCurrent); Assert.IsFalse(items[2].HasSeparator); Assert.IsFalse(breadcrumb.NavigateTo(2));
        Assert.IsTrue(breadcrumb.NavigateTo(0)); Assert.AreSame(nodes[0], navigated); Assert.AreEqual(0, breadcrumb.CurrentIndex);
        nodes[0].Title = "Renamed"; nodes.Add(new("Added")); breadcrumb.Measure(600, 100);
        Assert.AreEqual(4, breadcrumb.ItemContainers.Count);
        breadcrumb.Separator = ">"; Assert.IsTrue(breadcrumb.ItemContainers.All(container => ((DrawingBreadcrumbItem)container.TemplateRoot!).Separator == ">"));
        allowed = false; command.RaiseCanExecuteChanged(); Assert.IsFalse(breadcrumb.NavigateTo(1)); Assert.AreEqual(0, breadcrumb.CurrentIndex);
        nodes.RemoveAt(0); breadcrumb.Measure(600, 100); Assert.AreEqual(3, breadcrumb.ItemContainers.Count);
    }
    [TestMethod]
    public void AlertCloseUsesBusinessCommandAndSupportsCancellationWithoutAntDesign()
    {
        var allowed = false; var invoked = 0; var parameter = new object();
        var command = new Command<object?>(value => { Assert.AreSame(parameter, value); invoked++; }, _ => allowed);
        var alert = new DrawingAlert { Theme = null, IsClosable = true, CloseCommand = command, CloseCommandParameter = parameter };
        Assert.IsFalse(alert.Close()); allowed = true; command.RaiseCanExecuteChanged(); Assert.IsTrue(alert.CanClose);
        EventHandler<DrawingAlertClosingEventArgs> cancel = (_, args) => args.Cancel = true;
        alert.Closing += cancel; Assert.IsFalse(alert.Close()); Assert.IsFalse(alert.IsClosed); Assert.AreEqual(0, invoked);
        alert.Closing -= cancel; var model = new CloseModel();
        alert[!DrawingAlert.IsClosedProperty] = TypedBinding.Create(model, static source => source.Closed, nameof(CloseModel.Closed), static (source, value) => source.Closed = value);
        Assert.IsTrue(alert.Close()); Assert.IsTrue(model.Closed); Assert.AreEqual(1, invoked); Assert.IsFalse(alert.Close());
        model.Closed = false; Assert.IsFalse(alert.IsClosed);
        var parent = new DrawingStack { IsEnabled = false }; parent.Children.Add(alert); Assert.IsFalse(alert.Close());
    }

    [TestMethod]
    public void FeedbackSlotsWorkWithAnIndependentTemplateAndBorrowUserContent()
    {
        var text = new DrawingTextBlock { Text = "Custom description" };
        var empty = new DrawingEmpty { Theme = null, Header = text };
        DrawingHeaderContentPresenter? presenter = null;
        empty.Template = new DrawingControlTemplate(_ => presenter = new DrawingHeaderContentPresenter(), context => context.RegisterName("PART_HeaderPresenter", context.Root));
        empty.Measure(400, 200); Assert.IsNotNull(presenter); Assert.AreSame(text, presenter.PresentedContent);
        empty.Template = new DrawingControlTemplate(_ => new DrawingBorder()); empty.Measure(400, 200);
        Assert.IsFalse(text.IsDisposed); Assert.AreSame(empty, text.LogicalParent);
        empty.Header = null; Assert.IsNull(text.LogicalParent);
    }

    private sealed class CloseModel : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _closed;
        public bool Closed { get => _closed; set { if (_closed == value) return; _closed = value; PropertyChanged?.Invoke(this, new(nameof(Closed))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }
    private sealed class RouteNode(string title) : System.ComponentModel.INotifyPropertyChanged
    {
        private string _title = title;
        public string Title { get => _title; set { _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }
}
