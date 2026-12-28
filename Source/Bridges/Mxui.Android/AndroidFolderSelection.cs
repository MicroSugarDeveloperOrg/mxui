using Android.App;
using Android.Content;
using Android.Provider;
using Android.Widget;
using MicroSugar.Mxui.Localization;
using System.IO;
using Uri = Android.Net.Uri;

namespace MicroSugar.Mxui.Android;

internal static class AndroidFolderSelection
{
    internal static async Task<FileDialogResult?> ShowAsync(Activity owner, Uri parent, ActivityFlags flags, CancellationToken token)
    {
        if (!SafDirectoryBookmark.IsTreeRoot(parent.ToString()) || !DocumentsContract.IsTreeUri(parent))
            throw new FormatException("DocumentsUI did not return a SAF tree root.");

        var tree = parent.ToString()!;
        var rootId = DocumentsContract.GetTreeDocumentId(parent)!;
        var resolver = owner.Application?.ContentResolver ?? throw new InvalidOperationException("The Activity has no content resolver.");
        var persisted = PickedFileBookmarkProvider.GetPersistedRights(resolver, tree);
        var effective = flags | persisted;
        if ((effective & ActivityFlags.GrantReadUriPermission) == 0)
            throw new UnauthorizedAccessException("The selected tree has no read grant.");

        var documents = await Task.Run(() =>
        {
            var root = AndroidSafDirectory.ReadFolder(resolver, parent, rootId);
            var children = AndroidSafDirectory.ReadChildren(resolver, parent, rootId, token)
                ?? throw new IOException("SAF directory listing is unavailable.");
            var folders = children.Where(child => child.IsFolder && child.Id != rootId)
                .DistinctBy(child => child.Id, StringComparer.Ordinal)
                .ToArray();
            return (root, folders);
        }, token).WaitAsync(token);

        token.ThrowIfCancellationRequested();
        var selection = await SelectAsync(owner, documents.root, documents.folders, token);
        var mayTakeRead = (flags & (ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantPersistableUriPermission)) ==
            (ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantPersistableUriPermission);
        return new FileDialogResult(selection
            .Select(folder => PickedFileBookmarkProvider.CreateSelectedDirectory(resolver, tree, folder.Id, folder.Name, effective, mayTakeRead,
                hasPersistedRead: (persisted & ActivityFlags.GrantReadUriPermission) != 0))
            .ToArray());
    }

    private static Task<AndroidSafDirectory.Document[]> SelectAsync(Activity owner,
        AndroidSafDirectory.Document root, AndroidSafDirectory.Document[] folders, CancellationToken token)
    {
        var result = new TaskCompletionSource<AndroidSafDirectory.Document[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.RunOnUiThread(() => _ = PresentAsync());
        return result.Task;

        async Task PresentAsync()
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (owner.IsDestroyed || owner.IsFinishing)
                    throw new InvalidOperationException("The file dialog Activity is no longer available.");

                using var title = new LinearLayout(owner) { Orientation = global::Android.Widget.Orientation.Vertical };
                var density = owner.Resources?.DisplayMetrics?.Density ?? 1f;
                title.SetPadding((int)(24 * density), (int)(18 * density), (int)(24 * density), (int)(12 * density));
                using var name = new TextView(owner) { Text = root.Name, TextSize = 20 };
                using var scope = new TextView(owner) { Text = ControlTextResources.GetForCurrentApplication("FileDialog.SharedFolderAccess") };
                title.AddView(name);
                title.AddView(scope);

                var selected = new TaskCompletionSource<AndroidSafDirectory.Document[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var builder = new AlertDialog.Builder(owner);
                var checkedItems = new bool[folders.Length];
                AlertDialog? dialog = null;
                builder.SetCustomTitle(title);
                builder.SetNeutralButton(ControlTextResources.GetForCurrentApplication("FileDialog.UseThisFolder"), (_, _) => selected.TrySetResult([root]));
                builder.SetNegativeButton(ControlTextResources.GetForCurrentApplication("Common.Cancel"), (_, _) => selected.TrySetResult([]));
                if (folders.Length == 0)
                {
                    builder.SetMessage(ControlTextResources.GetForCurrentApplication("FileDialog.NoSubfolders"));
                }
                else
                {
                    builder.SetMultiChoiceItems(folders.Select(folder => folder.Name).ToArray(), checkedItems, (_, args) =>
                    {
                        checkedItems[args.Which] = args.IsChecked;
                        if (dialog?.GetButton((int)DialogButtonType.Positive) is { } confirm)
                            confirm.Enabled = checkedItems.Contains(true);
                    });
                    builder.SetPositiveButton(ControlTextResources.GetForCurrentApplication("FileDialog.ConfirmSubfolders"), (_, _) =>
                        selected.TrySetResult(folders.Where((_, index) => checkedItems[index]).ToArray()));
                }

                using (dialog = builder.Create()!)
                {
                    void Dismissed(object? sender, EventArgs args) => selected.TrySetResult([]);
                    dialog.DismissEvent += Dismissed;
                    AndroidSafDirectory.Document[] choice;
                    try
                    {
                        dialog.Show();
                        if (dialog.GetButton((int)DialogButtonType.Positive) is { } confirm)
                            confirm.Enabled = false;
                        choice = await selected.Task.WaitAsync(token);
                    }
                    finally
                    {
                        dialog.DismissEvent -= Dismissed;
                        if (dialog.IsShowing) dialog.Dismiss();
                    }
                    token.ThrowIfCancellationRequested();
                    result.TrySetResult(choice);
                }
            }
            catch (OperationCanceledException) { result.TrySetCanceled(token); }
            catch (Exception error) { result.TrySetException(error); }
        }
    }
}
