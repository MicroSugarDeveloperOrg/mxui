#if NET10_0_OR_GREATER
namespace MicroSugar.Mxui.GTK4;

public sealed partial class Gtk4ClipboardPlatform : IClipboardContent, IClipboardContentLifetime
#else
namespace MicroSugar.Mxui.GTK;

public sealed partial class GtkClipboardPlatform : IClipboardContent, IClipboardContentLifetime
#endif
{
    ClipboardCapabilities IClipboardContent.Capabilities => this.GetCapabilities();
    public bool SupportsCombinedWrite => true;
    public bool SupportsLocalObjects => true;
    private sealed class Publication
    {
        internal nint Owner;
        internal ClipboardObjects Objects = ClipboardObjects.Empty;
        internal FileExportBatch? Files;
#if NET10_0_OR_GREATER
        internal Gdk.ContentProvider? Provider;
#endif
    }

    private Publication? _publication;
    void IClipboardContentLifetime.ReleaseOwnership() => ReleaseContent();

    private void ReleaseContent()
    {
        var item = _publication;
        if (item is null) return;
        _publication = null;
        item.Objects = ClipboardObjects.Empty;
#if NET10_0_OR_GREATER
        if (_clipboard is not null) _clipboard.OnChanged -= CheckPublication;
        item.Provider?.Dispose();
#endif
        item.Files?.Dispose();
    }

#if NET10_0_OR_GREATER
    private void CheckPublication(Gdk.Clipboard clipboard, EventArgs args)
    {
        if (_publication?.Owner != Gtk4ClipboardData.Content(clipboard.Handle.DangerousGetHandle())) ReleaseContent();
    }
#endif

    private ClipboardObjects LocalObjects()
    {
        var item = _publication;
        if (item is null) return ClipboardObjects.Empty;
#if NET10_0_OR_GREATER
        if (_clipboard is not null && Gtk4ClipboardData.Content(_clipboard.Handle.DangerousGetHandle()) == item.Owner)
#else
        if (item.Objects.IsEmpty || _clipboard?.Owner == item.Owner)
#endif
            return item.Objects;
        ReleaseContent();
        return ClipboardObjects.Empty;
    }

    public async Task<ClipboardReadResult> ReadAsync(ClipboardRequest request, CancellationToken cancellationToken = default)
    {
        var copy = ClipboardRequest.Normalize(request);
        cancellationToken.ThrowIfCancellationRequested();
#if NET10_0_OR_GREATER
        if (copy.IncludeImage)
        {
            if (copy.IncludeFiles || copy.Formats.Count != 0 || copy.Objects?.Count > 0)
                return new(ClipboardStatus.Unsupported, null);
            return await new LegacyClipboardContent(this).ReadAsync(copy, cancellationToken);
        }

#else
        if (copy.IncludeImage && !copy.IncludeFiles && copy.Formats.Count == 0 && !(copy.Objects?.Count > 0))
            return await new LegacyClipboardContent(this).ReadAsync(copy, cancellationToken);
#endif
        var formats = copy.Formats.ToList();
#if !NET10_0_OR_GREATER
        if (copy.IncludeImage && !formats.Contains("image/png")) formats.Add("image/png");
#endif
        if (copy.IncludeFiles && !formats.Contains(TransferUriList.Format)) formats.Add(TransferUriList.Format);
        if (formats.Count > DataTransferPackage.MaximumFormats) return new(ClipboardStatus.Unsupported, null);
        try
        {
            if (ClipboardOrNull() is null) return new(ClipboardStatus.Unsupported, null);
            var objects = LocalObjects().Select(copy.Objects);
            // Both native byte readers monitor owner changes across all requested targets.
            var changed = false;
            var data = formats.Count == 0 ? DataTransferPackage.Empty : await ReadTargets(formats, cancellationToken, () => changed = true);
            cancellationToken.ThrowIfCancellationRequested();
            if (data is null) return new(changed ? ClipboardStatus.Changed : ClipboardStatus.Failed, null);
            using var files = copy.IncludeFiles ? NativeFileImports.UriList(data.GetText(TransferUriList.Format)) : null;
            ClipboardImage? image = null;
#if !NET10_0_OR_GREATER
            if (copy.IncludeImage && data.GetBytes("image/png") is { Length: > 0 } png)
            {
                using var stream = new System.IO.MemoryStream(png, writable: false);
                using var decoded = new Native.Pixbuf(stream);
                image = ReadPixels(decoded.Handle);
            }
#endif
            var selected = data.Select(copy.Formats);
            if (image is null && selected.Formats.Count == 0 && objects.IsEmpty && !(files?.Files.Count > 0))
                return new(ClipboardStatus.NoMatch, null);
            return new(ClipboardStatus.Success, ClipboardSnapshot.Create(selected, image, files: files, objects: objects));
        }
        catch (UnauthorizedAccessException) { return new(ClipboardStatus.AccessDenied, null); }
        catch (Exception error) when (error is not OperationCanceledException) { return new(ClipboardStatus.Failed, null); }
    }

    public Task<ClipboardStatus> WriteAsync(ClipboardOffer offer, CancellationToken cancellationToken = default)
    {
        int count = ClipboardOffer.Validate(offer);
        cancellationToken.ThrowIfCancellationRequested();
#if NET10_0_OR_GREATER
        if (offer.Image is not null)
            return count == 1 ? new LegacyClipboardContent(this).WriteAsync(offer, cancellationToken)
                : Task.FromResult(ClipboardStatus.Unsupported);
#else
        if (offer.Image is not null && count == 1) return new LegacyClipboardContent(this).WriteAsync(offer, cancellationToken);
        if (offer.Image is not null && offer.Data.Contains("image/png")) return Task.FromResult(ClipboardStatus.Unsupported);
#endif
        var clipboard = ClipboardOrNull();
        if (clipboard is null) return Task.FromResult(ClipboardStatus.Unsupported);
        var item = new Publication { Objects = offer.Objects ?? ClipboardObjects.Empty };
        try
        {
            var data = offer.Data;
            if (offer.Files is not null)
            {
                if (data.Contains(TransferUriList.Format)) return Task.FromResult(ClipboardStatus.Unsupported);
                item.Files = offer.Files.Retain();
                data = data.WithBytes(TransferUriList.Format, item.Files.GetUriData().GetBytes(TransferUriList.Format));
            }
            // The marker is not an identifier. Never resolve it into an object.
            if (data.Formats.Count == 0) data = data.WithBytes("application/x-mxui-local", new byte[] { 1 });
#if NET10_0_OR_GREATER
            item.Provider = Gtk4ClipboardData.CreateProvider(data);
            if (item.Provider is null) return Task.FromResult(ClipboardStatus.Failed);
            item.Owner = item.Provider.Handle.DangerousGetHandle();
            var handle = clipboard.Handle.DangerousGetHandle();
            if (!Gtk4ClipboardData.Publish(handle, item.Owner)) return Task.FromResult(ClipboardStatus.Failed);
            if (Gtk4ClipboardData.Content(handle) != item.Owner) return Task.FromResult(ClipboardStatus.Changed);
            ReleaseContent();
            clipboard.OnChanged += CheckPublication;
#else
            // Ordinary image offers use one GTK data publication. Local objects
            // require the owner variant so foreign MIME data cannot impersonate them.
            bool useData = offer.Image is not null && item.Objects.IsEmpty;
            if (offer.Image is not null) data = data.WithBytes("image/png", EncodePng(offer.Image));
            var formats = data.Formats.ToArray();
            var targets = data.Contains(DataTransferPackage.Text) ? formats.Concat(new[] { "UTF8_STRING" }).ToArray() : formats;
            if (!clipboard.Offer(targets, i => data.GetBytes(i < formats.Length ? formats[i] : DataTransferPackage.Text)!,
                () => { if (_publication == item) ReleaseContent(); }, out item.Owner, useData)) return Task.FromResult(ClipboardStatus.Failed);
            if (useData ? !Native.Clipboard.IsPublished(item.Owner) : clipboard.Owner != item.Owner) return Task.FromResult(ClipboardStatus.Changed);
            ReleaseContent();
#endif
            _publication = item;
            return Task.FromResult(ClipboardStatus.Success);
        }
        catch (UnauthorizedAccessException) { return Task.FromResult(ClipboardStatus.AccessDenied); }
        catch (Exception error) when (error is not OperationCanceledException) { return Task.FromResult(ClipboardStatus.Failed); }
        finally
        {
            if (_publication != item)
            {
                item.Files?.Dispose();
#if NET10_0_OR_GREATER
                item.Provider?.Dispose();
#endif
            }
        }
    }

    public Task<ClipboardStatus> ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var clipboard = ClipboardOrNull();
        if (clipboard is null) return Task.FromResult(ClipboardStatus.Unsupported);
#if NET10_0_OR_GREATER
        if (!Gtk4ClipboardData.Publish(clipboard.Handle.DangerousGetHandle(), 0)) return Task.FromResult(ClipboardStatus.Failed);
#else
        // GTK3 cannot clear a selection owned by another application.
        if (clipboard.Owner == IntPtr.Zero && _publication is null) return Task.FromResult(ClipboardStatus.Unsupported);
        clipboard.ClearContent();
#endif
        ReleaseContent();
#if NET10_0_OR_GREATER
        // On X11 an outstanding selection-clear event can discard the next
        // offer. Wait for the server and let GDK dispatch it before completing.
        clipboard.GetDisplay().Sync();
        var completion = new TaskCompletionSource<ClipboardStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (GLib.Functions.IdleAdd(200, () =>
        {
            completion.TrySetResult(ClipboardStatus.Success);
            return false;
        }) == 0) return Task.FromResult(ClipboardStatus.Failed);
        return completion.Task;
#else
        return Task.FromResult(ClipboardStatus.Success);
#endif
    }
}
