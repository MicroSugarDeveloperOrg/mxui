using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.GallerySample;

/// <summary>Ordinary drawn controls, slot content and a TwoWay business close state.</summary>
public sealed class FeedbackPage : DrawingStack
{
    public FeedbackPage(bool alerts) : this(alerts ? "alert" : "empty") { }
    public FeedbackPage(string kind)
    {
        var alerts = kind == "alert";
        var model = new FeedbackExampleModel();
        Spacing = 16;
        Children.Add(new DrawingTextBlock { Text = ViewModels.Pages.FeedbackPageViewModel.TitleFor(kind), FontSize = 28 });
        if (kind == "drag-preview")
        {
            var position = new PreviewPosition();
            var canvas = new DrawingCanvas { Height = 240 };
            var preview = new DrawingDragPreview { Content = "可替换的拖拽预览", Width = 220, Height = 44 };
            preview[!DrawingCanvas.LeftProperty] = TypedBinding.Create(position, static model => model.X, nameof(PreviewPosition.X));
            preview[!DrawingCanvas.TopProperty] = TypedBinding.Create(position, static model => model.Y, nameof(PreviewPosition.Y));
            canvas.Children.Add(preview); Children.Add(canvas);
            var thumb = new DrawingThumb { Width = 160, Height = 36 };
            thumb.DragDelta += (_, args) => { position.X = Math.Max(0, position.X + args.HorizontalChange); position.Y = Math.Max(0, position.Y + args.VerticalChange); };
            Children.Add(new DrawingTextBlock { Text = "拖动下方滑块；预览位置由普通模型绑定更新，预览自身不拦截输入。" });
            Children.Add(thumb); return;
        }
        if (kind == "breadcrumb")
        {
            var routes = new System.Collections.ObjectModel.ObservableCollection<string> { "首页", "组件", "导航", "Breadcrumb" };
            model.Status = "点击上级路径进行导航。";
            var status = new DrawingTextBlock();
            status[!DrawingTextBlock.TextProperty] = TypedBinding.Create(model, static source => source.Status, nameof(FeedbackExampleModel.Status));
            var breadcrumb = new DrawingBreadcrumb { AutomationName = "页面路径", ItemsSource = routes, NavigateCommand = new Command<object?>(value => model.Status = "已导航：" + value) };
            breadcrumb[!DrawingBreadcrumb.CurrentIndexProperty] = TypedBinding.Create(model, static source => source.CurrentIndex, nameof(FeedbackExampleModel.CurrentIndex), static (source, value) => source.CurrentIndex = value);
            breadcrumb[!DrawingBreadcrumb.SeparatorProperty] = TypedBinding.Create(model, static source => source.Separator, nameof(FeedbackExampleModel.Separator));
            Children.Add(breadcrumb); Children.Add(status);
            Children.Add(new DrawingButton { Content = "增加层级", Command = new Command(() => { routes.Add("详情 " + routes.Count); model.CurrentIndex = -1; }) });
            Children.Add(new DrawingButton { Content = "切换分隔符", Command = new Command(() => model.Separator = model.Separator == "/" ? ">" : "/") });
            Children.Add(new DrawingTextBlock { Text = "独立下拉路径：当前层级也可展开候选；候选集合与路径集合独立，选择后由业务命令更新标题。" });
            var workspace = new BreadcrumbRoute("工作台");
            workspace.Options.Add(new("设计项目")); workspace.Options.Add(new("工程项目"));
            var detail = new BreadcrumbRoute("当前项目");
            detail.Options.Add(new("项目设置")); detail.Options.Add(new("项目成员"));
            var menuRoutes = new System.Collections.ObjectModel.ObservableCollection<BreadcrumbRoute> { workspace, detail };
            var routeTemplate = new DrawingDataTemplate(value =>
            {
                var label = new DrawingTextBlock();
                label[!DrawingTextBlock.TextProperty] = TypedBinding.Create((BreadcrumbRoute)value!, static source => source.Title, nameof(BreadcrumbRoute.Title));
                return label;
            });
            Children.Add(new DrawingBreadcrumb { AutomationName = "带候选的路径", ItemsSource = menuRoutes, ItemTemplate = routeTemplate, MenuItemTemplate = routeTemplate,
                ItemMenuSourceSelector = static value => ((BreadcrumbRoute)value!).Options,
                MenuNavigateCommand = new Command<object?>(value =>
                {
                    if (value is DrawingBreadcrumbMenuSelection { Route: BreadcrumbRoute route, Item: BreadcrumbRoute option })
                    { route.Title = option.Title; model.Status = "已选择下拉路径：" + option.Title; }
                }) });
            Children.Add(new DrawingButton { Content = "追加下拉候选", Command = new Command(() => detail.Options.Add(new("新增候选 " + detail.Options.Count))) });
            Children.Add(new DrawingButton { Content = "替换下拉集合", Command = new Command(() => detail.Options = new() { new("替换后的路径") }) });
            return;
        }
        if (kind == "result")
        {
            foreach (var status in new[] { ResultStatus.Success, ResultStatus.Info, ResultStatus.Warning, ResultStatus.Error, ResultStatus.Forbidden, ResultStatus.NotFound, ResultStatus.InternalError })
                Children.Add(new DrawingResult { Status = status, Header = status.ToString(), Content = "处理结果与说明由业务模型提供，封面与操作区支持自定义内容。" });
            return;
        }
        if (!alerts)
        {
            var creationStatus = new DrawingTextBlock();
            creationStatus[!DrawingTextBlock.TextProperty] = TypedBinding.Create(model, static source => source.Status, nameof(FeedbackExampleModel.Status));
            Children.Add(new DrawingEmpty { Header = "暂无数据", Content = creationStatus, Footer = new DrawingButton { Content = "创建项目", Command = new Command(() => model.Status = "已创建示例项目") } });
            var simple = new DrawingEmpty { Header = "未找到匹配结果", Content = "尝试其他搜索条件" }; EmptyAssist.SetIllustration(simple, EmptyIllustration.Simple); Children.Add(simple);
            var custom = new DrawingEmpty { Header = "自定义空状态", Cover = new DrawingTextBlock { Text = "◇", FontSize = 42 }, Content = "封面、说明与操作区均可替换模板或绑定业务数据。" }; EmptyAssist.SetIllustration(custom, EmptyIllustration.None); Children.Add(custom);
            return;
        }
        foreach (var status in new[] { AlertStatus.Info, AlertStatus.Success, AlertStatus.Warning, AlertStatus.Error })
        {
            var alert = new DrawingAlert { Status = status, Header = status.ToString(), Content = "页面内的状态说明，支持普通内容模板和业务命令。" };
            AlertAssist.SetShowIcon(alert, true); Children.Add(alert);
        }
        var banner = new DrawingAlert { Status = AlertStatus.Warning, Header = "Banner：用于页面顶部的提示" }; AlertAssist.SetIsBanner(banner, true); AlertAssist.SetShowIcon(banner, true); Children.Add(banner);
        var dismissible = new DrawingAlert { Header = "可关闭提示", Content = "关闭后可通过业务状态重新显示；全局关闭动效时立即收起。", IsClosable = true }; AlertAssist.SetShowIcon(dismissible, true);
        dismissible[!DrawingAlert.IsClosedProperty] = TypedBinding.Create(model, static source => source.IsClosed, nameof(FeedbackExampleModel.IsClosed), static (source, value) => source.IsClosed = value);
        Children.Add(dismissible);
        Children.Add(new DrawingButton { Content = "重新显示提示", Command = new Command(() => model.IsClosed = false), HorizontalAlignment = HorizontalAlignment.Left });
    }
    private sealed class BreadcrumbRoute(string title) : System.ComponentModel.INotifyPropertyChanged
    {
        private string _title = title;
        private System.Collections.ObjectModel.ObservableCollection<BreadcrumbRoute> _options = new();
        public string Title { get => _title; set { _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
        public System.Collections.ObjectModel.ObservableCollection<BreadcrumbRoute> Options { get => _options; set { _options = value; PropertyChanged?.Invoke(this, new(nameof(Options))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public override string ToString() => Title;
    }
    private sealed class FeedbackExampleModel : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _closed;
        private string _status = "";
        private int _currentIndex = -1;
        private string _separator = "/";
        public int CurrentIndex { get => _currentIndex; set { if (_currentIndex == value) return; _currentIndex = value; PropertyChanged?.Invoke(this, new(nameof(CurrentIndex))); } }
        public string Separator { get => _separator; set { if (_separator == value) return; _separator = value; PropertyChanged?.Invoke(this, new(nameof(Separator))); } }
        public string Status { get => _status; set { if (_status == value) return; _status = value; PropertyChanged?.Invoke(this, new(nameof(Status))); } }
        public bool IsClosed { get => _closed; set { if (_closed == value) return; _closed = value; PropertyChanged?.Invoke(this, new(nameof(IsClosed))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }
    private sealed class PreviewPosition : System.ComponentModel.INotifyPropertyChanged
    {
        private double _x = 20, _y = 20;
        public double X { get => _x; set { if (_x == value) return; _x = value; PropertyChanged?.Invoke(this, new(nameof(X))); } }
        public double Y { get => _y; set { if (_y == value) return; _y = value; PropertyChanged?.Invoke(this, new(nameof(Y))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }
}
