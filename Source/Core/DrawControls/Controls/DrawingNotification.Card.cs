using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard XAML NotificationCard names on DrawingNotification: NotificationType (= Kind), IsClosed, CloseOnClick,
// NotificationClosed and the :information / :success / :warning / :error pseudo-classes.
[DrawingPseudoClasses("information", "success", "warning", "error")]
public partial class DrawingNotification
{
    public static readonly BindableProperty<DrawingNotification, bool> CloseOnClickProperty =
        BindableProperty<DrawingNotification, bool>.Create(nameof(CloseOnClick), false);
    private static readonly BindablePropertyKey<DrawingNotification, bool> IsClosedKey =
        BindableProperty<DrawingNotification, bool>.CreateReadOnly(nameof(IsClosed), false);
    public static readonly BindableProperty<DrawingNotification, bool> IsClosedProperty = IsClosedKey.BindableProperty;

    public NotificationKind NotificationType { get => Kind; set => Kind = value; }
    /// <summary>Closes the notification when it is clicked (outside its own buttons).</summary>
    public bool CloseOnClick { get => GetValue(CloseOnClickProperty); set => SetValue(CloseOnClickProperty, value); }
    /// <summary>True once the notification has closed (false again while it is open).</summary>
    public bool IsClosed => GetValue(IsClosedProperty);
    /// <summary>Raised after the notification closes.</summary>
    public event EventHandler? NotificationClosed;

    private void InitializeStandardCard()
    {
        Opened += static (s, _) => ((DrawingNotification)s!).SetValue(IsClosedKey, false);
        Closed += static (s, _) => { var card = (DrawingNotification)s!; card.SetValue(IsClosedKey, true); card.NotificationClosed?.Invoke(card, EventArgs.Empty); };
        PointerReleased += static (s, e) =>
        {
            var card = (DrawingNotification)s!;
            if (card.CloseOnClick && card.IsOpen && !e.Handled && !e.IsSecondaryMouseButton) card.Close();
        };
    }

    protected override bool IsPseudoClassSource(BindableProperty property) => property == KindProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        yield return Kind switch
        { NotificationKind.Success => "success", NotificationKind.Warning => "warning", NotificationKind.Error => "error", _ => "information" };
    }
}

/// <summary>
/// Standard XAML WindowNotificationManager: place one in a page (it takes no space) and call <see cref="Show"/>; each
/// call opens a <see cref="DrawingNotification"/> card at <see cref="Position"/>. At most <see cref="MaxItems"/> cards
/// stay open (the oldest closes first); closed cards are disposed by the manager.
/// </summary>
[DrawingPseudoClasses("topleft", "topright", "bottomleft", "bottomright", "top", "bottom", "topcenter", "bottomcenter")]
public class DrawingNotificationManager : DrawingControl
{
    public static readonly BindableProperty<DrawingNotificationManager, NotificationPlacement> PositionProperty =
        BindableProperty<DrawingNotificationManager, NotificationPlacement>.Create(nameof(Position), NotificationPlacement.TopRight,
            propertyChanged: static (m, _, _) => m.InvalidateVisual()); // refreshes the position pseudo-classes
    public static readonly BindableProperty<DrawingNotificationManager, int> MaxItemsProperty =
        BindableProperty<DrawingNotificationManager, int>.Create(nameof(MaxItems), 5, validateValue: static (_, v) => v > 0,
            propertyChanged: static (m, _, _) => m.Trim());

    public NotificationPlacement Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public int MaxItems { get => GetValue(MaxItemsProperty); set => SetValue(MaxItemsProperty, value); }

    // Includes exiting cards until Closed, in creation order even if an exit is canceled.
    private readonly List<DrawingNotification> _owned = new();
    private bool _trimming;
    private readonly List<DrawingNotification> _open = new();
    private readonly List<DrawingNotification> _closed = new();
    private void DisposeClosed() { foreach (var card in _closed) card.Dispose(); _closed.Clear(); }
    /// <summary>The cards currently open, oldest first.</summary>
    public IReadOnlyList<DrawingNotification> OpenNotifications => _open;

    public DrawingNotificationManager() { IsHitTestVisible = false; Focusable = false; }

    protected override Size MeasureOverride(Size constraint) => new(0, 0);

    /// <summary>Opens a card. <paramref name="expiration"/> null uses the card default; <see cref="TimeSpan.Zero"/> keeps it open.
    /// Returns the card, or null when the manager is not in a live tree.</summary>
    public DrawingNotification? Show(object? content, NotificationKind type = NotificationKind.Information, TimeSpan? expiration = null,
        object? title = null, Action? onClick = null, Action? onClose = null)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingNotificationManager));
        DisposeClosed();
        var card = new DrawingNotification { Content = content, Title = title, Kind = type, Position = Position, CloseOnClick = onClick is not null };
        if (expiration is { } duration) card.Duration = duration;
        if (onClick is not null) card.PointerReleased += (_, e) => { if (!e.Handled && !e.IsSecondaryMouseButton) onClick(); };
        if (!card.Show(this)) { card.Dispose(); return null; }
        _owned.Add(card);
        _open.Add(card);
        card.Closing += OnClosing;
        card.Opened += OnReopened;
        card.Closed += OnClosed;
        Trim();
        return card;

        void OnClosing(object? sender, DrawingPopupClosingEventArgs args) => _open.Remove(card);

        void OnReopened(object? sender, EventArgs args)
        {
            var index = _owned.IndexOf(card);
            if (index < 0 || _open.Contains(card)) return;
            for (var i = index - 1; i >= 0; i--)
            {
                var previous = _open.IndexOf(_owned[i]);
                if (previous < 0) continue;
                _open.Insert(previous + 1, card);
                return;
            }
            _open.Insert(0, card);
        }

        void OnClosed(object? sender, EventArgs args)
        {
            card.Closing -= OnClosing;
            card.Opened -= OnReopened;
            card.Closed -= OnClosed;
            _open.Remove(card);
            _owned.Remove(card);
            try { onClose?.Invoke(); }
            finally
            {
                if (IsDisposed) card.Dispose();
                else _closed.Add(card);
            }
        }
    }

    /// <summary>Closes every open card.</summary>
    public void CloseAll()
    {
        foreach (var card in _open.ToArray())
            if (card.IsOpen) card.Close();
    }

    private void Trim()
    {
        if (_trimming || _open.Count <= MaxItems) return;
        _trimming = true;
        try
        {
            // A callback can reopen a card or show another one. Visit each original card at most once.
            foreach (var card in _open.ToArray())
            {
                if (_open.Count <= MaxItems) break;
                if (card.IsOpen) card.Close();
            }
        }
        finally { _trimming = false; }
    }

    protected override bool IsPseudoClassSource(BindableProperty property) => property == PositionProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        yield return Position switch
        { NotificationPlacement.TopLeft => "topleft", NotificationPlacement.BottomLeft => "bottomleft", NotificationPlacement.BottomRight => "bottomright",
            NotificationPlacement.TopCenter => "top", NotificationPlacement.BottomCenter => "bottom", _ => "topright" };
        // Standard WindowNotificationManager :topcenter / :bottomcenter (Mxui themes also read :top / :bottom).
        if (Position == NotificationPlacement.TopCenter) yield return "topcenter";
        else if (Position == NotificationPlacement.BottomCenter) yield return "bottomcenter";
    }

    protected override void OnDispose()
    {
        foreach (var card in _owned.ToArray()) card.Dispose();
        _owned.Clear();
        _open.Clear();
        DisposeClosed();
        base.OnDispose();
    }
}
