using MicroSugar.Mxui.Media;
using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class BindingPathPerson(string name) : ObservableObject
{
    private string _name = name;
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    private double _cardWidth = 280, _gap = 6, _tileOpacity = 1;
    private Thickness _insets = new(8);
    private int _cellSpan = 1;
    private Brush? _fill;
    public Brush? Fill { get => _fill; set => SetProperty(ref _fill, value); }
    public double CardWidth { get => _cardWidth; set => SetProperty(ref _cardWidth, value); }
    public double Gap { get => _gap; set => SetProperty(ref _gap, value); }
    public double TileOpacity { get => _tileOpacity; set => SetProperty(ref _tileOpacity, value); }
    public Thickness Insets { get => _insets; set => SetProperty(ref _insets, value); }
    public int CellSpan { get => _cellSpan; set => SetProperty(ref _cellSpan, value); }
}

public sealed class BindingPathsPageViewModel : PageViewModelBase
{
    private ObservableCollection<BindingPathPerson> _people = [new("上海"), new("北京")];
    private Dictionary<string, BindingPathPerson> _contacts = new() { ["primary"] = new("主联系人") };
    private bool _isBusy;
    private string _templateContact = "模板联系人";
    public string TemplateContact { get => _templateContact; set => SetProperty(ref _templateContact, value); }
    public RelayCommand RenameTemplateContact { get; }
    public IReadOnlyList<string> TemplateChoices { get; } = ["项目联系人", "值班联系人", "支持联系人"];
    public RelayCommand ToggleBusy { get; }
    private int _next = 1;
    public ObservableCollection<BindingPathPerson> People { get => _people; private set { if (SetProperty(ref _people, value)) OnPropertyChanged(nameof(IsEmpty)); } }
    public Dictionary<string, BindingPathPerson> Contacts { get => _contacts; private set => SetProperty(ref _contacts, value); }
    public bool IsEmpty => People.Count == 0;
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }
    public ObservableCollection<BindingPathPerson> LayoutSamples { get; } = new(
        Enumerable.Range(1, 12).Select(index => new BindingPathPerson("布局条目 " + index)));
    public RelayCommand ToggleLayout { get; }
    public RelayCommand TogglePaint { get; }
    private bool _gradient;
    private bool _expanded;
    public RelayCommand Insert { get; }
    public RelayCommand Remove { get; }
    public RelayCommand Replace { get; }
    public RelayCommand Rename { get; }
    public RelayCommand ReplaceContact { get; }
    public BindingPathsPageViewModel() : base("Binding Paths 绑定路径", "集合索引、字典键、当前 DataContext 与布尔取反；普通 ViewModel 和命令即可使用")
    {
        RenameTemplateContact = new(() => TemplateContact = "模型更新模板联系人");
        ToggleBusy = new(() => IsBusy = !IsBusy);
        TogglePaint = new(() =>
        {
            _gradient = !_gradient;
            foreach (var item in LayoutSamples)
                item.Fill = _gradient ? new LinearGradientBrush(Colors.LightBlue, Colors.LightGreen) : new SolidColorBrush(Colors.LightBlue);
        });
        ToggleLayout = new(() =>
        {
            _expanded = !_expanded;
            foreach (var item in LayoutSamples)
            {
                item.CardWidth = _expanded ? 340 : 280; item.Insets = new(_expanded ? 16 : 8);
                item.Gap = _expanded ? 12 : 6; item.CellSpan = _expanded ? 2 : 1;
                item.TileOpacity = _expanded ? .7 : 1;
            }
        });
        Insert = new(() => { People.Insert(0, new("插入条目 " + _next++)); OnPropertyChanged(nameof(IsEmpty)); });
        Remove = new(() => { if (People.Count > 0) People.RemoveAt(0); OnPropertyChanged(nameof(IsEmpty)); });
        Replace = new(() => People = [new("替换后的集合"), new("另一个条目")]);
        Rename = new(() => { if (People.Count > 0) People[0].Name = "模型修改 " + _next++; });
        ReplaceContact = new(() => Contacts = new() { ["primary"] = new("替换联系人 " + _next++) });
    }
}
