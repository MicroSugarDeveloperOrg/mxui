using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
namespace MicroSugar.Mxui.RenderSample;
/// <summary>Ordinary view models share committed values across the standard date/time presentations.</summary>
public sealed class RenderSampleAntDateTime : DrawingStack
{
    public AntDateTimeModel Model { get; } = new();
    public RenderSampleAntDateTime(int section)
    {
        Spacing = 12;
        if (section == 0)
        {
            Children.Add(new DrawingTextBlock { Text = "Calendar：完整日历与卡片日历；年月切换、业务日期模板和禁用日期。" });
            var calendar = new DrawingCalendar { Height = 500, FirstDayOfWeek = DayOfWeek.Monday, CultureName = "zh-CN", DisabledDate = d => d.DayOfWeek == DayOfWeek.Sunday };
            BindCalendar(calendar); calendar.CellContentSelector = d => d.Day % 5 == 0 ? "• 项目评审" : "";
            calendar.CellTemplate = new DrawingDataTemplate(value => new DrawingTextBlock { Text = value as string ?? "", Wrapping = Rendering.TextLayoutWrapping.Wrap }); Children.Add(calendar);
            var card = new DrawingCalendar { Width = 300, HorizontalAlignment = HorizontalAlignment.Left,
                FirstDayOfWeek = DayOfWeek.Monday, SelectionMode = CalendarSelectionMode.SingleRange }; CalendarAssist.SetIsFullscreen(card, false); BindCalendar(card); Children.Add(card);
        }
        else if (section == 1)
        {
            Children.Add(new DrawingTextBlock { Text = "DatePicker：日 / 周 / 月 / 季 / 年；确认后提交、清空、禁用日期及大小与外观。" });
            Children.Add(new RenderSampleDateRangeBindings());
            Children.Add(new RenderSamplePickerBindings(false));
            foreach (var kind in Enum.GetValues<DrawingDatePickerKind>())
            {
                var row = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 12 };
                row.Children.Add(new DrawingTextBlock { Text = kind.ToString(), Width = 80, VerticalAlignment = VerticalAlignment.Center });
                var picker = new DrawingDatePicker { PickerKind = kind, Width = 260, HorizontalAlignment = HorizontalAlignment.Left, PlaceholderText = "选择" + kind, FirstDayOfWeek = DayOfWeek.Monday, NeedConfirm = kind == DrawingDatePickerKind.Date };
                picker.SetBinding(DrawingDatePicker.SelectedDateProperty, new TypedBinding<AntDateTimeModel, DateTime?>(Model, m => m.Date, nameof(AntDateTimeModel.Date), BindingMode.TwoWay, (m, v) => m.Date = v));
                row.Children.Add(picker); Children.Add(row);
            }
            foreach (var variant in Enum.GetValues<InputVariant>()) { var picker = new DrawingDatePicker { Width = 280, PlaceholderText = variant.ToString(), SelectedDate = DateTime.Today, DisabledDate = d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday }; PickerAssist.SetVariant(picker, variant); Children.Add(picker); }
            var large = new DrawingDatePicker { Width = 280, PlaceholderText = "Large / warning" }; PickerAssist.SetSize(large, InputSize.Large); PickerAssist.SetStatus(large, InputStatus.Warning); Children.Add(large);
        }
        else
        {
            Children.Add(new DrawingTextBlock { Text = "TimePicker：滚动列、12/24 小时、分钟/秒步进、禁用时间；确认前独立草稿。" });
            Children.Add(new RenderSamplePickerBindings(true));
            foreach (var clock in new[] { "24HourClock", "12HourClock" })
            {
                var picker = new DrawingTimePicker { Width = 240, ClockIdentifier = clock, MinuteIncrement = 5, SecondIncrement = 10, UseSeconds = true, PlaceholderText = clock };
                picker.SetBinding(DrawingTimePicker.SelectedTimeProperty, new TypedBinding<AntDateTimeModel, TimeSpan?>(Model, m => m.Time, nameof(AntDateTimeModel.Time), BindingMode.TwoWay, (m, v) => m.Time = v)); Children.Add(picker);
            }
            var immediate = new DrawingTimePicker { Width = 240, NeedConfirm = false, UseSeconds = false, PlaceholderText = "HH:mm / 无需确认", DisabledHours = h => h < 9 || h > 18, DisabledMinutes = (h, m) => h == 18 && m > 30 }; PickerAssist.SetVariant(immediate, InputVariant.Filled); Children.Add(immediate);
            var small = new DrawingTimePicker { Width = 240, PlaceholderText = "Small" }; PickerAssist.SetSize(small, InputSize.Small); Children.Add(small);
            Children.Add(new DrawingTimePicker { Width = 240, IsEnabled = false, SelectedTime = new TimeSpan(12, 30, 0) });
        }
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<AntDateTimeModel, string>(Model, m => $"Date={m.Date:yyyy-MM-dd}; Time={m.Time}", nameof(AntDateTimeModel.Status))); Children.Add(status);
    }
    private void BindCalendar(DrawingCalendar calendar) => calendar.SetBinding(DrawingCalendar.SelectedDateProperty, new TypedBinding<AntDateTimeModel, DateTime?>(Model, m => m.Date, nameof(AntDateTimeModel.Date), BindingMode.TwoWay, (m, v) => m.Date = v));
}
public sealed class AntDateTimeModel : INotifyPropertyChanged
{
    private DateTime? _date = DateTime.Today; private TimeSpan? _time = new(13, 30, 0);
    public DateTime? Date { get => _date; set { if (_date == value) return; _date = value; PropertyChanged?.Invoke(this, new(nameof(Date))); PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public TimeSpan? Time { get => _time; set { if (_time == value) return; _time = value; PropertyChanged?.Invoke(this, new(nameof(Time))); PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public string Status => $"Date={Date:yyyy-MM-dd}; Time={Time}";
    public event PropertyChangedEventHandler? PropertyChanged;
}
