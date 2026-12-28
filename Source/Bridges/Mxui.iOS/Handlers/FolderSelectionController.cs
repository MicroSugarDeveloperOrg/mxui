using Foundation;
using MicroSugar.Mxui.Localization;
using UIKit;
using UniformTypeIdentifiers;

namespace MicroSugar.Mxui.iOS;

internal sealed class ParentDirectoryPicker : UIDocumentPickerViewController
{
    private readonly TaskCompletionSource _dismissed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal ParentDirectoryPicker() : base(new[] { UTTypes.Folder }, asCopy: false) { }

    internal Task Dismissed => _dismissed.Task;

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        if (IsBeingDismissed || PresentingViewController is null)
            _dismissed.TrySetResult();
    }
}

internal sealed class FolderSelectionController : UITableViewController
{
    private const string CellId = "Folder";
    private readonly IReadOnlyList<string> _folders;
    private readonly TaskCompletionSource<IReadOnlyList<string>?> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly UIBarButtonItem _done;
    private bool _closing;

    private FolderSelectionController(string parentName, IReadOnlyList<string> folders)
        : base(UITableViewStyle.InsetGrouped)
    {
        _folders = folders;
        Title = parentName;
        NavigationItem.LeftBarButtonItem = new UIBarButtonItem(UIBarButtonSystemItem.Cancel, (_, _) => Finish(null))
        {
            AccessibilityIdentifier = "MxuiFolderSelection.Cancel"
        };
        _done = new UIBarButtonItem(UIBarButtonSystemItem.Done, (_, _) => ConfirmChildren())
        {
            AccessibilityIdentifier = "MxuiFolderSelection.Done",
            Enabled = false
        };
        NavigationItem.RightBarButtonItem = _done;
        ToolbarItems = new[]
        {
            new UIBarButtonItem(
                ControlTextResources.GetForCurrentApplication("FileDialog.UseThisFolder"),
                UIBarButtonItemStyle.Plain, (_, _) => Finish(Array.Empty<string>()))
            {
                AccessibilityIdentifier = "MxuiFolderSelection.UseParent"
            }
        };
    }

    internal static async Task<IReadOnlyList<string>?> ShowAsync(
        UIViewController presenter, string parentName, IReadOnlyList<string> folders)
    {
        using var selector = new FolderSelectionController(parentName, folders);
        using var navigation = new UINavigationController(selector)
        {
            ModalPresentationStyle = UIModalPresentationStyle.FormSheet
        };
        navigation.SetToolbarHidden(false, false);
        presenter.PresentViewController(navigation, true, null);
        return await selector._completion.Task;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        TableView.AllowsMultipleSelection = true;
        TableView.AccessibilityIdentifier = "MxuiFolderSelection.Folders";
        if (_folders.Count == 0)
        {
            TableView.BackgroundView = new UILabel
            {
                Text = ControlTextResources.GetForCurrentApplication("FileDialog.NoSubfolders"),
                TextAlignment = UITextAlignment.Center,
                TextColor = UIColor.SecondaryLabel
            };
        }
    }

    public override nint RowsInSection(UITableView tableView, nint section) => _folders.Count;

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell(CellId) ?? new UITableViewCell(UITableViewCellStyle.Default, CellId);
        using var content = UIListContentConfiguration.CellConfiguration;
        content.Text = _folders[(int)indexPath.Row];
        cell.ContentConfiguration = content;
        cell.Accessory = tableView.IndexPathsForSelectedRows?.Contains(indexPath) == true
            ? UITableViewCellAccessory.Checkmark
            : UITableViewCellAccessory.None;
        return cell;
    }

    public override void RowSelected(UITableView tableView, NSIndexPath indexPath) =>
        UpdateSelection(tableView, indexPath, true);

    public override void RowDeselected(UITableView tableView, NSIndexPath indexPath) =>
        UpdateSelection(tableView, indexPath, false);

    private void UpdateSelection(UITableView tableView, NSIndexPath indexPath, bool selected)
    {
        if (tableView.CellAt(indexPath) is { } cell)
            cell.Accessory = selected ? UITableViewCellAccessory.Checkmark : UITableViewCellAccessory.None;
        _done.Enabled = tableView.IndexPathsForSelectedRows is { Length: > 0 };
    }

    private void ConfirmChildren()
    {
        if (TableView.IndexPathsForSelectedRows is { Length: > 0 } selection)
            Finish(selection.OrderBy(index => index.Row).Select(index => _folders[(int)index.Row]).ToArray());
    }

    private void Finish(IReadOnlyList<string>? selection)
    {
        if (_closing) return;
        _closing = true;
        (NavigationController ?? (UIViewController)this).DismissViewController(true, () => _completion.TrySetResult(selection));
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        if (!_closing && (IsBeingDismissed || NavigationController?.IsBeingDismissed == true ||
                         NavigationController?.PresentingViewController is null))
            _completion.TrySetResult(null);
    }
}
