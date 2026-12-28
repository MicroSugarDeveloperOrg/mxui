using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Ordinary model items, typed templates, two-way current slide and model command guards.</summary>
public sealed class RenderSampleCarousel : DrawingStack
{
    public CarouselExampleModel Model { get; } = new();
    public DrawingCarousel Main { get; }
    public DrawingCarousel Fade { get; }
    public DrawingCarousel Vertical { get; }
    public RenderSampleCarousel()
    {
        Width = 1000; Spacing = 16; VerticalAlignment = VerticalAlignment.Top;
        Children.Add(new DrawingTextBlock { Text = "Carousel 走马灯 · 滚动、淡入、指示条进度与 MVVM", FontSize = 24 });
        var actions = new DrawingSpace { Spacing = 8 };
        actions.Children.Add(new DrawingButton { Content = "修改当前页文字", Command = Model.Rename });
        actions.Children.Add(new DrawingButton { Content = "添加一页", Command = Model.Add });
        actions.Children.Add(new DrawingButton { Content = "允许 / 禁止切换", Command = Model.ToggleAllowed });
        Children.Add(actions);
        Main = Create(Model, 228); Main.AutomationName = "业务轮播"; Main.ShowArrows = true;
        Main.SetBinding(DrawingListBox.SelectedIndexProperty, new TypedBinding<CarouselExampleModel, int>(Model, static m => m.Current, nameof(CarouselExampleModel.Current), BindingMode.TwoWay, static (m, v) => m.Current = v));
        Main.NavigateCommand = Model.Navigate;
        Children.Add(Main);
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<CarouselExampleModel, string>(Model, static m => m.Status, nameof(CarouselExampleModel.Status))); Children.Add(status);
        var row = new DrawingSpace { Spacing = 20 };
        var fadeModel = new CarouselExampleModel(); Fade = Create(fadeModel, 210); Fade.Width = 490; Fade.AutoPlay = true; Fade.PauseOnHover = true;
        CarouselAssist.SetEffect(Fade, CarouselEffect.Fade); CarouselAssist.SetShowProgress(Fade, true);
        var fadeColumn = new DrawingStack { Spacing = 8 }; fadeColumn.Children.Add(new DrawingTextBlock { Text = "淡入 + 自动播放进度（悬停暂停）" }); fadeColumn.Children.Add(Fade); row.Children.Add(fadeColumn);
        var verticalModel = new CarouselExampleModel(); Vertical = Create(verticalModel, 210); Vertical.Width = 490; Vertical.ShowArrows = true; Vertical.DotPlacement = CarouselDotPlacement.End; Vertical.Orientation = Orientation.Vertical;
        var verticalColumn = new DrawingStack { Spacing = 8 }; verticalColumn.Children.Add(new DrawingTextBlock { Text = "纵向滚动 + End 指示条" }); verticalColumn.Children.Add(Vertical); row.Children.Add(verticalColumn); Children.Add(row);
        var positions = new DrawingSpace { Spacing = 20 };
        foreach (var placement in new[] { CarouselDotPlacement.Top, CarouselDotPlacement.Start })
        { var slide = Create(new CarouselExampleModel(), 150); slide.Width = 490; slide.DotPlacement = placement; positions.Children.Add(slide); }
        Children.Add(positions);
        Children.Add(new DrawingTextBlock { Text = "Collapse 样式核对 · 旋转箭头、尺寸、无边框、幽灵与图标触发", FontSize = 20 });
        var collapseRow = new DrawingSpace { Spacing = 20, Alignment = SpaceAlignment.Start };
        var standard = new DrawingExpander { Width = 320, Header = "Default / 图标与标题均可展开", Content = "展开状态支持双向绑定。\n正文采用 16px 间距。", IsExpanded = true };
        var small = new DrawingExpander { Width = 320, Header = "Small / 仅图标触发", Content = "点击标题文字不切换。", IsExpanded = true, Trigger = DisclosureTrigger.Icon, IconPlacement = DisclosureIconPlacement.End }; CollapseAssist.SetSize(small, CollapseSize.Small); CollapseAssist.SetVariant(small, CollapseVariant.Borderless);
        var ghost = new DrawingExpander { Width = 320, Header = "Ghost / 无箭头", Content = "透明背景与无边框。", ShowExpandIcon = false, IsExpanded = true }; CollapseAssist.SetVariant(ghost, CollapseVariant.Ghost);
        collapseRow.Children.Add(standard); collapseRow.Children.Add(small); collapseRow.Children.Add(ghost); Children.Add(collapseRow);
    }
    private static DrawingCarousel Create(CarouselExampleModel model, double height) => new()
    {
        Height = height, ItemsSource = model.Slides, CornerRadius = new CornerRadius(8),
        ItemTemplate = new DrawingDataTemplate(item =>
        {
            var slide = (CarouselExampleSlide)item!;
            var text = new DrawingTextBlock { FontSize = 28, Foreground = new SolidColorBrush(Color.FromRgb(255, 255, 255)), TextAlignment = TextLayoutAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            text.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<CarouselExampleSlide, string>(slide, static m => m.Title, nameof(CarouselExampleSlide.Title)));
            return new DrawingBorder { Background = new SolidColorBrush(slide.Color), Child = text, Padding = new Thickness(36) };
        })
    };
}
public sealed class CarouselExampleSlide(string title, Color color) : INotifyPropertyChanged
{
    private string _title = title;
    public string Title { get => _title; set { if (_title == value) return; _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
    public Color Color { get; } = color;
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class CarouselExampleModel : INotifyPropertyChanged
{
    public ObservableCollection<CarouselExampleSlide> Slides { get; } = new()
    {
        new("1 · Mxui Carousel", Color.FromRgb(54, 77, 121)), new("2 · Native + Drawing", Color.FromRgb(19, 92, 99)), new("3 · Templates & MVVM", Color.FromRgb(83, 58, 113)), new("4 · Ant Design", Color.FromRgb(135, 70, 53))
    };
    private int _current; private bool _allowed = true; private int _revision;
    public int Current { get => _current; set { if (_current == value) return; _current = value; PropertyChanged?.Invoke(this, new(nameof(Current))); PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public string Status => $"双向绑定当前页：{Current + 1} / {Slides.Count}；允许切换：{_allowed}";
    public Command Rename { get; }
    public Command Add { get; }
    public Command ToggleAllowed { get; }
    public Command<int> Navigate { get; }
    public CarouselExampleModel()
    {
        Rename = new Command(() => Slides[Math.Max(0, Math.Min(Current, Slides.Count - 1))].Title = $"MVVM 已更新 · {++_revision}");
        Add = new Command(() => { Slides.Add(new($"{Slides.Count + 1} · 新增页面", Color.FromRgb(47, 84, 150))); PropertyChanged?.Invoke(this, new(nameof(Status))); });
        Navigate = new Command<int>(_ => { }, _ => _allowed);
        ToggleAllowed = new Command(() => { _allowed = !_allowed; Navigate.RaiseCanExecuteChanged(); PropertyChanged?.Invoke(this, new(nameof(Status))); });
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
