using System.ComponentModel;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.PlatformInput;
using Microsoft.UI.Dispatching;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Owns the notification icon and its callback window on the WinUI dispatcher.</summary>
public sealed class WinUITrayIcon : IDisposable
{
    private const uint CallbackMessage = WM.WM_APP + 1;
    private const uint AddIcon = 0, ModifyIcon = 1, DeleteIcon = 2, SetIconFocus = 3, SetIconVersion = 4;
    private const uint MessageIconAndTip = 0x01 | 0x02 | 0x04 | 0x80; // NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP
    private const ushort SelectIcon = 0x400, KeyboardSelectIcon = 0x401; // NIN_SELECT / NIN_KEYSELECT
    private static readonly uint TaskbarCreated = RegisterTaskbarMessage();
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread()
        ?? throw new InvalidOperationException("The tray icon must be created on the WinUI dispatcher.");
    private HWND _window;
    private HICON _icon;
    private bool _registered;
    private bool _version4;
    private bool _menuOpen;
    private int _iconVersion;

    internal ITrayIcon? View { get; set; }
    public nint Handle => (nint)_window;

    internal unsafe WinUITrayIcon()
    {
        // A hidden top-level window receives TaskbarCreated broadcasts when Explorer restarts.
        fixed (char* className = "STATIC")
            _window = CreateWindowExW(0, className, null, WS.WS_POPUP, 0, 0, 0, 0, default, default, default, null);
        if (_window == default) throw new Win32Exception(Marshal.GetLastPInvokeError());

        try { _ = new WindowsSubclass(Handle, WindowProc); }
        catch { DestroyWindow(_window); throw; }
    }

    internal void SetIcon(ImageSource? source)
    {
        var version = ++_iconVersion;
        if (source is null) ReplaceIcon(default);
        else _ = LoadIconAsync(source, version);
    }

    private async Task LoadIconAsync(ImageSource source, int version)
    {
        var pixels = await WinUITrayImage.DecodeAsync(source).ConfigureAwait(false);
        if (pixels is not { } image) return;
        _dispatcher.TryEnqueue(() =>
        {
            if (_window == default || version != _iconVersion) return;
            var icon = WinUITrayImage.CreateIcon(image);
            if (icon != default) ReplaceIcon(icon);
        });
    }

    private void ReplaceIcon(HICON icon)
    {
        var previous = _icon;
        _icon = icon;
        Update();
        if (previous != default) DestroyIcon(previous);
    }

    internal unsafe void Update()
    {
        if (_window == default) return;
        var data = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = _window, uID = 1 };
        if (View is not { IsVisible: true } view || _icon == default)
        {
            if (_registered) Shell_NotifyIconW(DeleteIcon, &data);
            _registered = false;
            return;
        }

        data.uFlags = MessageIconAndTip;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icon;
        Span<char> tooltip = data.szTip;
        var text = view.ToolTip.AsSpan();
        var length = Math.Min(text.Length, tooltip.Length - 1);
        if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
        text[..length].CopyTo(tooltip);
        if (_registered && Shell_NotifyIconW(ModifyIcon, &data)) return;

        _registered = Shell_NotifyIconW(AddIcon, &data);
        data.Anonymous.uVersion = 4;
        _version4 = _registered && Shell_NotifyIconW(SetIconVersion, &data);
    }

    internal void RefreshMenu()
    {
        if (_menuOpen) EndMenu();
    }

    private unsafe void ShowMenu(POINT position)
    {
        if (_menuOpen || View is not { } view || view.Menu.Items.Count == 0) return;
        var items = new List<ITrayMenuItem>();
        var menu = CreateMenu(view.Menu.Items, items);
        var window = _window;
        int selection;
        _menuOpen = true;
        try
        {
            if (position.x == -1 && position.y == -1) GetCursorPos(&position);
            SetForegroundWindow(window);
            selection = TrackPopupMenuEx(menu, TPM.TPM_RIGHTBUTTON | TPM.TPM_RETURNCMD | TPM.TPM_NONOTIFY,
                position.x, position.y, window, null).Value;
        }
        finally
        {
            _menuOpen = false;
            DestroyMenu(menu);
            if (_window != default)
            {
                PostMessageW(window, WM.WM_NULL, default, default);
                var data = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = window, uID = 1 };
                Shell_NotifyIconW(SetIconFocus, &data);
            }
        }

        if (ReferenceEquals(View, view) && selection > 0 && selection <= items.Count &&
            items[selection - 1] is { IsEnabled: true, Command: { } command } && command.CanExecute(null))
            command.Execute(null);
    }

    private static unsafe HMENU CreateMenu(IList<ITrayMenuItemBase> source, List<ITrayMenuItem> items)
    {
        var menu = CreatePopupMenu();
        if (menu == default) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            foreach (var item in source)
            {
                if (item is ITrayMenuSeparator)
                {
                    AppendItem(menu, MF.MF_SEPARATOR, 0, null);
                    continue;
                }
                if (item is not ITrayMenuItem entry)
                    throw new NotSupportedException($"Unsupported tray menu item: {item.GetType().FullName}.");

                var flags = (uint)(entry.IsChecked ? MF.MF_CHECKED : MF.MF_UNCHECKED);
                if (!entry.IsEnabled || entry.Command?.CanExecute(null) == false) flags |= MF.MF_GRAYED;
                if (entry.Items.Count == 0)
                {
                    items.Add(entry);
                    AppendItem(menu, flags, (nuint)items.Count, entry.Text);
                    continue;
                }
                var child = CreateMenu(entry.Items, items);
                try { AppendItem(menu, flags | MF.MF_POPUP, (nuint)child, entry.Text); }
                catch { DestroyMenu(child); throw; }
            }
            return menu;
        }
        catch { DestroyMenu(menu); throw; }
    }

    private static unsafe void AppendItem(HMENU menu, uint flags, nuint id, string? text)
    {
        fixed (char* label = text)
            if (!AppendMenuW(menu, flags, id, label)) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private void ReceiveNotification(nint position, nint notification)
    {
        var message = (ushort)(nuint)notification;
        if (message is SelectIcon or KeyboardSelectIcon || (!_version4 && message == WM.WM_LBUTTONUP))
            View?.OnActivated(EventArgs.Empty);
        else if (message == WM.WM_CONTEXTMENU || (!_version4 && message == WM.WM_RBUTTONUP))
            ShowMenu(_version4 ? new POINT((short)(nuint)position, (short)((nuint)position >> 16)) : new POINT(-1, -1));
    }

    public void Dispose()
    {
        if (_window == default) return;
        View = null;
        RefreshMenu();
        SetIcon(null);
        if (!DestroyWindow(_window)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        _window = default;
    }

    private void WindowProc(ref WindowsSubclass.Message message)
    {
        if (message.Msg == TaskbarCreated)
        {
            _registered = false;
            Update();
        }
        else if (message.Msg == CallbackMessage)
        {
            ReceiveNotification(message.WParam, message.LParam);
            return;
        }
        message.Forward();
    }

    private static unsafe uint RegisterTaskbarMessage()
    {
        fixed (char* name = "TaskbarCreated") return RegisterWindowMessageW(name);
    }
}
