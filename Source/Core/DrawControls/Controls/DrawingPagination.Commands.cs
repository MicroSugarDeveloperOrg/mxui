using System.Windows.Input;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingPagination
{
    private Command? _previousCommand, _nextCommand;
    private Command<object?>? _navigateCommand, _sizeCommand;
    public ICommand PreviousCommand => _previousCommand ??= new Command(() => NavigateTo(CurrentPage - 1), () => IsInputEnabled && CanGoPrevious);
    public ICommand NextCommand => _nextCommand ??= new Command(() => { if (CanGoNext) NavigateTo(CurrentPage + 1); }, () => IsInputEnabled && CanGoNext);
    public ICommand NavigateCommand => _navigateCommand ??= new Command<object?>(parameter => { if (parameter is int page) NavigateTo(page); }, parameter => IsInputEnabled && parameter is int page && page >= 1 && page <= PageCount);
    public ICommand ChangePageSizeCommand => _sizeCommand ??= new Command<object?>(parameter => { if (IsInputEnabled && parameter is int size && size > 0) PageSize = size; }, parameter => IsInputEnabled && parameter is int size && size > 0);
    private void RefreshPaginationCommands() { _previousCommand?.RaiseCanExecuteChanged(); _nextCommand?.RaiseCanExecuteChanged(); _navigateCommand?.RaiseCanExecuteChanged(); _sizeCommand?.RaiseCanExecuteChanged(); }
    protected override void OnEffectiveInputStateChanged() { RefreshPaginationCommands(); base.OnEffectiveInputStateChanged(); }
}
