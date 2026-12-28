using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Orders all style sessions attached to one control without changing generic property priorities.</summary>
internal sealed class DrawingStyleCascade
{
    private sealed class StyleInputIdentity : IEqualityComparer<IStyleable>
    {
        internal static readonly StyleInputIdentity Instance = new();
        public bool Equals(IStyleable? left, IStyleable? right) => ReferenceEquals(left, right);
        public int GetHashCode(IStyleable value) => RuntimeHelpers.GetHashCode(value);
    }
    private static readonly IReadOnlyDictionary<string, object> EmptyVariables = new Dictionary<string, object>(StringComparer.Ordinal);
    private static readonly ConditionalWeakTable<DrawingControl, DrawingStyleCascade> ByTarget = new();
    [ThreadStatic] private static BindableInheritedReadScope? _reads;
    internal static DrawingStyleCascade For(DrawingControl target) => ByTarget.GetValue(target, key => new(key));
    internal static bool TryGet(DrawingControl target, out DrawingStyleCascade? cascade)
        => ByTarget.TryGetValue(target, out cascade);
    private bool _stateEligibilityDirty = true, _needsStateSnapshot;
    private long _stateEligibilityVersion;
    private bool HasSession(Func<DrawingStyleSession, bool> predicate)
    {
        foreach (var session in _sessions)
            if (predicate(session)) return true;
        return false;
    }
    internal bool HasVariableConsumerSession => HasSession(static session => session.IsActive && session.UsesVariables);
    internal static bool HasVariableConsumer(DrawingControl target)
        => TryGet(target, out var cascade) && cascade!.HasVariableConsumerSession;
    internal bool CanObserveSourceStates(IStyleable source,
        HashSet<(DrawingStyleSheet Sheet, IStyleable? Scope)>? checkedSheets = null)
    {
        var key = source.StyleKey;
        foreach (var session in _sessions)
        {
            if (!session.IsActive) continue;
            if (checkedSheets is not null && !checkedSheets.Add((session.Sheet, session.Scope))) continue;
            if (session.Sheet.CanObserveSourceStates(source, key, session.Scope)) return true;
        }
        return false;
    }
    // Built-in painters expose their state inputs through selectors. A foreign
    // StyleKey/GetStyleStates policy may depend on arbitrary live application state.
    internal bool NeedsStateSnapshot
    {
        get
        {
            if (!_stateEligibilityDirty && _stateEligibilityVersion == _target.StyleMetadataVersion) return _needsStateSnapshot;
            _stateEligibilityDirty = false;
            _stateEligibilityVersion = _target.StyleMetadataVersion;
            if (!_target.HasFrameworkStatePolicy) return _needsStateSnapshot = true;
            var key = _target.StyleKey;
            foreach (var session in _sessions)
                if (session.IsActive && session.Sheet.CanObserveSourceStates(_target, key, session.Scope)) return _needsStateSnapshot = true;
            return _needsStateSnapshot = false;
        }
    }

    private readonly DrawingControl _target;
    private DrawingStyleSelector.MatchContext? _typeInputs;
    private readonly List<DrawingStyleSession> _sessions = new();
    private List<DrawingStyleHost>? _typeCandidates;
    private Type? _candidateStyleKey;
    private bool _checkingTypeCandidates, _typeCandidatesDirty;
    private sealed class StyleInput
    { internal int Count = 1; internal IDisposable? Subscription; }
    private Dictionary<IStyleable, StyleInput>? _styleInputs;
    private List<DrawingResourceDictionary>? _resourceSubscriptions;
    private long[]? _singleRanks;
    private DrawingStyleSession[]? _sessionSnapshot;
    private CascadeWork? _work;

    // Reuse storage, never matches or mutable inputs. A membership change retires
    // the workspace; an in-flight pass still owns its immutable session snapshot.
    private sealed class CascadeWork
    {
        internal readonly IReadOnlyList<DrawingStyleMatch>[] Matches;
        internal readonly long[][] Ranks;
        internal bool[][][]? Selected;
        internal readonly int[] Cursors;
        internal readonly int[] Heap;
        internal readonly int[] Distances;
        internal readonly List<(int sessionOrder, DrawingStyleMatch match)> Ordered = new();
        internal CascadeWork(DrawingStyleSession[] sessions)
        {
            Matches = new IReadOnlyList<DrawingStyleMatch>[sessions.Length];
            // Unmatched sessions need no dense ranking storage. Keep allocated rows
            // for reuse after their first match, like the workspace itself.
            Ranks = new long[sessions.Length][];
            for (var i = 0; i < sessions.Length; i++) Ranks[i] = Array.Empty<long>();
            Cursors = new int[sessions.Length]; Heap = new int[sessions.Length]; Distances = new int[sessions.Length];
        }
        internal bool[][][] EnsureSelected(DrawingStyleSession[] sessions)
        {
            if (Selected is not null) return Selected;
            var selected = new bool[sessions.Length][][];
            for (var s = 0; s < sessions.Length; s++)
            {
                var session = sessions[s];
                if (!session.HasKeyframeAnimations) { selected[s] = Array.Empty<bool[]>(); continue; }
                var rules = session.Sheet.Rules;
                var rows = new bool[rules.Count][];
                for (var r = 0; r < rules.Count; r++)
                    rows[r] = rules[r].Animations.Count == 0 ? Array.Empty<bool>() : new bool[rules[r].Animations.Count];
                selected[s] = rows;
            }
            return Selected = selected;
        }
        internal void ClearMatches()
        {
            Array.Clear(Matches, 0, Matches.Length);
            Ordered.Clear(); // Don't retain rule values/factories after a failed or retired pass.
        }
        internal void Rank(DrawingStyleSession[] sessions)
        {
            Array.Clear(Cursors, 0, Cursors.Length);
            var count = 0;
            for (var i = 0; i < Matches.Length; i++)
            {
                Array.Clear(Ranks[i], 0, Ranks[i].Length);
                if (Matches[i].Count == 0) continue;
                if (Ranks[i].Length == 0) Ranks[i] = new long[sessions[i].RuleCount];
                var slot = count++;
                while (slot > 0)
                {
                    var parent = (slot - 1) / 2;
                    if (Compare(Heap[parent], i) <= 0) break;
                    Heap[slot] = Heap[parent]; slot = parent;
                }
                Heap[slot] = i;
            }
            long rank = 0;
            // Each sheet is already ordered by specificity/declaration. Merge
            // these streams in O(matches * log(sheets + 1)), not a full match sort.
            while (count > 0)
            {
                var session = Heap[0]; var match = Matches[session][Cursors[session]++];
                Ordered.Add((session, match));
                Ranks[session][match.DeclarationOrder] = ++rank;
                var next = Cursors[session] < Matches[session].Count ? session : Heap[--count];
                if (count == 0) break;
                var slot = 0;
                while (slot * 2 + 1 < count)
                {
                    var child = slot * 2 + 1;
                    if (child + 1 < count && Compare(Heap[child + 1], Heap[child]) < 0) child++;
                    if (Compare(next, Heap[child]) <= 0) break;
                    Heap[slot] = Heap[child]; slot = child;
                }
                Heap[slot] = next;
            }
        }
        private int Compare(int left, int right)
        {
            var result = Distances[right].CompareTo(Distances[left]);
            if (result == 0) result = Matches[left][Cursors[left]].Specificity.CompareTo(Matches[right][Cursors[right]].Specificity);
            // Declaration ties within a sheet are resolved by its ordered stream.
            return result != 0 ? result : left.CompareTo(right);
        }
    }

    private DrawingStyleSession[] Sessions => _sessionSnapshot ??= _sessions.ToArray();
    private bool _refreshing, _dirty, _observing, _immediateRefresh;
    private bool _inputsDirty, _ancestryDirty, _resourcesDirty;
    private long _refreshRevision;
    private Action? _flushInputs, _refresh;
    private DrawingStyleAnimationDispatch? _styleDispatch;
    private DrawingCssMotionController? _cssMotion;
    internal DrawingStyleAnimationDispatchInfo? StyleDispatchInfo => _styleDispatch?.Info;
    internal DrawingDecorationAnimation? StyleDispatchPlayback => _styleDispatch?.Playback;
    internal bool RequiresAnimatedStyleInputs(IReadOnlyList<DrawingStyleAnimation> declarations)
    {
        foreach (var session in _sessions)
            if (session.IsActive && session.Sheet.Dependencies.HasSelectorProperties)
                foreach (var declaration in declarations)
                    if (session.Sheet.Dependencies.ObservesProperty(declaration.Property.Name)) return true;
        return false;
    }

    private DrawingStyleCascade(DrawingControl target) => _target = target;

    internal event EventHandler? LayoutEligibilityChanged;
    internal IEnumerable<(DrawingStyleSheet Sheet, IStyleable? Scope)> LayoutStyleSheets
        => _sessions.Where(session => session.IsActive).Select(session => (session.Sheet, session.Scope));

    internal IReadOnlyList<(DrawingStyleSession Session, DrawingStyleMatch Match)> SnapshotMatches()
        => _sessions.Where(session => session.IsActive)
            .SelectMany(session => session.Match().Select(match => (session, match))).ToArray();

    internal void Register(DrawingStyleSession session)
    {
        _stateEligibilityDirty = true;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Input.Register", session.ScopeKind);
        // Most sheets arrive in source order. Keep equal-order sessions stable.
        var index = _sessions.Count;
        while (index > 0 && _sessions[index - 1].SourceOrder > session.SourceOrder) index--;
        if (index == _sessions.Count) _sessions.Add(session); else _sessions.Insert(index, session);
        if (session.Sheet.HasStateRules) InvalidateObservedStateEligibility();
        _sessionSnapshot = null; _work = null;
        LayoutEligibilityChanged?.Invoke(this, EventArgs.Empty);
        StartObserving();
        if (session.UsesVariables) RefreshVariableCandidateHosts();
        // A construction transaction can register several sheets and change
        // ancestry before any setter runs. Observe its final lookup chain once.
        _resourcesDirty |= session.Sheet.Dependencies.HasResources;
        Refresh();
    }

    private void InvalidateObservedStateEligibility()
    {
        if (_styleInputs is not { Count: > 0 }) return;
        foreach (var input in _styleInputs.Values)
            DrawingStyleInputObserver.InvalidateEligibility(input.Subscription);
    }

    private void RefreshVariableCandidateHosts()
    {
        if (_typeCandidates is not { Count: > 0 }) return;
        using var styles = DrawingStyleUpdateBatch.IsActive ? null : DrawingStyles.BeginUpdate();
        var batch = new DrawingNotificationBatch();
        foreach (var host in _typeCandidates.ToArray())
            if (host.HasVariables)
                batch.Run((Host: host, Target: _target), static state => state.Host.CandidateTypeChanged(state.Target));
        batch.ThrowIfAny();
    }

    private void StartObserving()
    {
        if (!_observing)
        {
            _observing = true;
            _target.StyleChanged += TargetStyleChanged;
            _target.AncestryChanged += TargetAncestryChanged;
        }
    }

    internal void ObserveTypeCandidate(DrawingStyleHost host, Type key)
    {
        var candidates = _typeCandidates ??= new();
        if (candidates.Count == 0)
        {
            _candidateStyleKey = key;
            _target.Disposed += TypeCandidateTargetDisposed;
        }
        candidates.Add(host);
        LayoutEligibilityChanged?.Invoke(this, EventArgs.Empty);
        StartObserving();
    }

    internal void ReleaseTypeCandidate(DrawingStyleHost host)
    {
        if (_typeCandidates is null || !_typeCandidates.Remove(host)) return;
        LayoutEligibilityChanged?.Invoke(this, EventArgs.Empty);
        if (_typeCandidates.Count == 0)
        {
            _typeCandidates = null; _candidateStyleKey = null;
            _target.Disposed -= TypeCandidateTargetDisposed;
        }
        StopObservingIfInactive();
    }

    private void TypeCandidateTargetDisposed(object? sender, EventArgs e)
    {
        var batch = new DrawingNotificationBatch();
        foreach (var host in _typeCandidates?.ToArray() ?? Array.Empty<DrawingStyleHost>())
            batch.Run(() => host.RemoveTypeCandidate(_target));
        batch.ThrowIfAny();
    }

    private bool RefreshTypeCandidates(bool qualifiersMayHaveChanged = false)
    {
        if (_typeCandidates is not { Count: > 0 }) return false;
        if (_checkingTypeCandidates) { _typeCandidatesDirty = true; return false; }
        _checkingTypeCandidates = true;
        var changed = false;
        try
        {
            var passes = 0;
            do
            {
                _typeCandidatesDirty = false;
                var key = ((IStyleable)_target).StyleKey;
                if (key != _candidateStyleKey || qualifiersMayHaveChanged)
                {
                    _candidateStyleKey = key; changed = true;
                    // Keep activation and existing sessions in the same transaction,
                    // including validation failures and reentrant key changes.
                    using var styles = DrawingStyleUpdateBatch.IsActive ? null : DrawingStyles.BeginUpdate();
                    var batch = new DrawingNotificationBatch();
                    foreach (var host in _typeCandidates?.ToArray() ?? Array.Empty<DrawingStyleHost>())
                        batch.Run(() => host.CandidateTypeChanged(_target));
                    if (_sessions.Count > 0) batch.Run(() => UpdateInputs(ancestry: false));
                    batch.ThrowIfAny();
                }
                if (++passes > 16 && _typeCandidatesDirty)
                    throw new InvalidOperationException("Style type candidates did not settle after 16 passes.");
            } while (_typeCandidatesDirty && _typeCandidates is { Count: > 0 } && !_target.IsDisposed);
            return changed;
        }
        finally { _checkingTypeCandidates = false; }
    }

    internal void Unregister(DrawingStyleSession session)
    {
        if (!_sessions.Remove(session)) return;
        _stateEligibilityDirty = true;
        if (session.Sheet.HasStateRules) InvalidateObservedStateEligibility();
        LayoutEligibilityChanged?.Invoke(this, EventArgs.Empty);
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Input.Unregister", session.ScopeKind);
        _sessionSnapshot = null; _work = null;
        if (_sessions.Count == 0) { _singleRanks = null; _typeInputs = null; _target.SetCssVariables(EmptyVariables); }
        StopObservingIfInactive();
        Refresh();
    }

    internal void StopObservingIfInactive()
    {
        _stateEligibilityDirty = true;
        if (_target.IsDisposed) DrawingStyleUpdateBatch.Forget(this);
        if (!HasSession(static session => session.IsActive && session.Sheet.Dependencies.HasResources))
        {
            _resourcesDirty = false;
            if (_resourceSubscriptions is not null)
            {
                foreach (var dictionary in _resourceSubscriptions) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
                _resourceSubscriptions.Clear();
            }
        }
        if (_observing && !HasSession(static session => session.IsActive))
        {
            _styleDispatch?.Dispose(); _styleDispatch = null;
            _cssMotion?.Dispose(); _cssMotion = null;
            if (_typeCandidates is { Count: > 0 } && !_target.IsDisposed) return;
            _observing = false;
            _target.StyleChanged -= TargetStyleChanged;
            _target.AncestryChanged -= TargetAncestryChanged;
        }
    }

    internal void ObserveStyleInput(IStyleable input)
    {
        _styleInputs ??= new(StyleInputIdentity.Instance);
        if (_styleInputs.TryGetValue(input, out var current)) { current.Count++; return; }
        var entry = new StyleInput();
        _styleInputs.Add(input, entry);
        try
        {
            var subscription = DrawingStyleInputObserver.Attach(input, TargetStyleChanged);
            // Third-party event accessors can reenter ancestry/teardown while attaching.
            if (_styleInputs.TryGetValue(input, out current) && ReferenceEquals(current, entry))
                entry.Subscription = subscription;
            else subscription.Dispose();
        }
        catch
        {
            if (_styleInputs.TryGetValue(input, out current) && ReferenceEquals(current, entry)) _styleInputs.Remove(input);
            throw;
        }
    }

    internal void ReleaseStyleInput(IStyleable input)
    {
        if (_styleInputs is null || !_styleInputs.TryGetValue(input, out var current)) return;
        if (--current.Count > 0) return;
        _styleInputs.Remove(input);
        current.Subscription?.Dispose();
    }
    // Every session contributes to this same cascade. A target notification must
    // update their inputs first, then rank/apply the cascade once, not once per sheet.
    // Matching is still live; nested notifications use the ordinary convergence loop.
    private void TargetStyleChanged(object? sender, EventArgs e)
    {
        // Only immutable selector eligibility is retained, never states or matches.
        // Classes/IDs/StyleKey and session membership invalidate it synchronously.
        var qualifierNotification = e is not DrawingStyleStateChange &&
            !ReferenceEquals(e, DrawingControl.StyleAncestryNotification) &&
            !ReferenceEquals(e, DrawingControl.StyleStateSourceNotification);
        if ((ReferenceEquals(sender, _target) || sender is null) && qualifierNotification)
            _stateEligibilityDirty = true;
        if (_target.IsDisposed) return;
        if ((ReferenceEquals(sender, _target) || sender is null) && RefreshTypeCandidates(qualifierNotification)) return;
        if (_sessions.Count == 0 || ReferenceEquals(e, DrawingControl.StyleAncestryNotification)) return;
        // A known pseudo-state change cannot affect selectors which never read
        // that state. Generic/custom notifications remain conservative, as do
        // resource, property and ancestry updates. No match is cached here.
        // A foreign target/ancestor can derive StyleKey from state. Recheck
        // previously used type inputs without making every custom page's hover
        // refresh all descendant sheets. Ordinary matching always samples anew.
        if (e is DrawingStyleStateChange change)
        {
            using var filtering = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Input.StateFilter", nameof(DrawingStyleCascade));
            if (!(sender is IStyleable input && input.GetType().Assembly != typeof(DrawingControl).Assembly &&
                    (_typeInputs is null || _typeInputs.StyleKeyChanged(input))) &&
                !ObservesStateChange(sender, change)) return;
        }
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin(e is DrawingStyleStateChange ? "Styles.Input.State" : "Styles.Input.Generic", nameof(DrawingStyleCascade));
        UpdateInputs(ancestry: false);
    }

    private bool ObservesStateChange(object? sender, DrawingStyleStateChange change)
    {
        foreach (var session in _sessions)
            if (session.IsActive && session.ObservesStateChange(sender, change)) return true;
        return false;
    }

    private void TargetAncestryChanged(object? sender, EventArgs e)
    {
        if (_target.IsDisposed || _sessions.Count == 0) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Input.Ancestry", nameof(DrawingStyleCascade));
        UpdateInputs(ancestry: true);
    }

    private void UpdateInputs(bool ancestry)
    {
        _inputsDirty = true;
        _ancestryDirty |= ancestry;
        if (DrawingStyleUpdateBatch.Defer(this, _flushInputs ??= FlushInputs)) return;
        FlushInputs();
    }

    private void FlushInputs()
    {
        if (_target.IsDisposed) return;
        var ancestry = _ancestryDirty;
        _inputsDirty = _ancestryDirty = false;
        var batch = new DrawingNotificationBatch();
        foreach (var session in Sessions)
            if (session.IsActive) batch.Run((Session: session, Ancestry: ancestry),
                static call => call.Session.UpdateTargetInputs(call.Ancestry));
        _resourcesDirty |= ancestry;
        if (HasSession(static session => session.IsActive)) batch.Run(this, static cascade => cascade.Refresh());
        batch.ThrowIfAny();
    }

    private void RewireResources()
    {
        if (!HasSession(static session => session.IsActive && session.Sheet.Dependencies.HasResources)) return;
        // All sheets on this target use the same lookup ancestry. Keep one weak
        // observer per dictionary and rewire it once per target ancestry update.
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Resources.Subscribe.Style", nameof(DrawingStyleCascade));
        DrawingResourceSubscriptions.Update(_target, _resourceSubscriptions ??= new(), ResourceChanged);
    }

    private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
    {
        if (_target.IsDisposed || !e.MayChangeLookup ||
            e.Theme is not null && !Equals(e.Theme, "default") && !Equals(e.Theme, _target.ActualThemeVariant.Key)) return;
        foreach (var session in _sessions)
            if (session.IsActive && session.Sheet.Dependencies.HasResources &&
                (e.Key is null || session.Sheet.Dependencies.ReferencesResource(e.Key)))
            {
                using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Input.Resource", nameof(DrawingStyleCascade));
                Refresh(); return;
            }
    }

    internal void RefreshThemeVariant()
    {
        // Only immutable, input-free declarations on built-in controls can skip
        // this notification. Resources, variables, property/state selectors,
        // ancestor policies, animations and opaque factories retain live matching.
        if (_target.HasFrameworkStatePolicy)
        {
            var observed = false;
            var key = _target.StyleKey;
            foreach (var session in _sessions)
                if (session.IsActive && session.Sheet.CanObserveThemeVariant(key)) { observed = true; break; }
            if (!observed) return;
        }
        Refresh();
    }
    internal void Refresh()
    {
        if (_target.IsDisposed) return;
        if (_sessions.Count == 0)
        {
            // Last-session withdrawal already cleared variables/observers. A
            // queued input/value pass must not retain and revisit an empty cascade.
            DrawingStyleUpdateBatch.Forget(this);
            return;
        }
        _refreshRevision++;
        if (!_immediateRefresh && DrawingStyleUpdateBatch.Defer(this, _refresh ??= () =>
            { if (_inputsDirty) FlushInputs(); else Refresh(); })) return;
        if (_refreshing) { _dirty = true; return; }
        // Resource/variant refreshes can run outside a construction/style batch.
        // Reuse ancestor contributions only for this synchronous evaluation,
        // including its callbacks. Writes and tree commits invalidate the scope;
        // default factories and foreign inheritance policies retain live reads.
        using var reads = BindableInheritedReadScope.Current is null ? (_reads ??= new(bounded: true)).Enter() : null;
        // Keep presentation deferred until the cascade has committed its template.
        // An appearance refresh can then target only the settled realization.
        using var presentation = _target.CoalesceStylePresentation && !DrawingStyleUpdateBatch.IsActive
            ? DrawingStyles.BeginUpdate() : null;
        _refreshing = true;
        try
        {
            var passes = 0;
            do
            {
                _dirty = false;
                if (_resourcesDirty)
                {
                    _resourcesDirty = false;
                    try { RewireResources(); }
                    catch { _resourcesDirty = true; throw; }
                }
                var templated = _target as DrawingTemplatedControl;
                var resolved = false;
                templated?.BeginStyleTemplateResolution();
                try
                {
                    RefreshOnce();
                    resolved = true;
                }
                finally { templated?.EndStyleTemplateResolution(resolved); }
                if (++passes > 16 && _dirty)
                    throw new InvalidOperationException("Style rules did not settle after 16 passes.");
            } while (_dirty);
        }
        finally { _refreshing = false; }
    }

    internal void FlushThemeAttachment()
    {
        // A live replacement must prove its template can be created before the
        // previous theme lease is retired, even inside an ancestry transaction.
        var previous = _immediateRefresh;
        var revision = _refreshRevision;
        _immediateRefresh = true;
        try
        {
            Refresh();
            // Successful synchronous validation already covers the queued pass.
            // Retain it if any callback requested new work, or input/resource
            // subscriptions still need to settle. Never cancel a failed pass.
            if (_refreshRevision == revision + 1 && !_inputsDirty && !_resourcesDirty)
                DrawingStyleUpdateBatch.Forget(this);
        }
        finally { _immediateRefresh = previous; }
    }

    private void RefreshOnce()
    {
        if (_sessions.Count == 0) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Cascade.Refresh", nameof(DrawingStyleCascade));
        // A conventional implicit theme is usually the only session on a cell or
        // template part. Its matches already have specificity/declaration order;
        // every rule has the same scope distance. Avoid cross-sheet matrices and
        // sorting for this case, but keep the full cascade for variables/animations.
        if (_sessions.Count == 1 && !_sessions[0].UsesVariables && !_sessions[0].HasAnimations)
        {
            _target.SetCssVariables(EmptyVariables);
            _cssMotion?.Dispose(); _cssMotion = null;
            _styleDispatch?.Update(Array.Empty<DrawingStyleAnimationDispatch.Entry>());
            var session = _sessions[0];
            var context = new DrawingStyleSelector.MatchContext();
            var singleMatches = session.Match(context);
            _typeInputs = context;
            if (!_sessions.Contains(session)) { _dirty = true; return; }
            var singleRanks = _singleRanks;
            if (singleRanks is null || singleRanks.Length != session.RuleCount)
                singleRanks = singleMatches.Count == 0 ? Array.Empty<long>() : (_singleRanks = new long[session.RuleCount]);
            else Array.Clear(singleRanks, 0, singleRanks.Length);
            long singleRank = 0;
            for (var i = 0; i < singleMatches.Count; i++)
                singleRanks[singleMatches[i].DeclarationOrder] = ++singleRank;
            session.ApplyMatches(singleMatches, singleRanks, EmptyVariables);
            return;
        }
        var sessions = Sessions;
        var work = _work;
        if (work is null)
        {
            using var storageTiming = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Cascade.Storage", nameof(DrawingStyleCascade));
            work = _work = new CascadeWork(sessions);
        }
        try { RefreshCombined(sessions, work); }
        finally { work.ClearMatches(); }
    }

    private void RefreshCombined(DrawingStyleSession[] sessions, CascadeWork work)
    {
        // No setter runs until all sheets and variable declarations have matched.
        // Share only this pass's state snapshot; reentrant notifications request
        // another pass with a fresh context, never reuse state across updates.
        var context = new DrawingStyleSelector.MatchContext();
        var matches = work.Matches;
        var ranks = work.Ranks;
        var ordered = work.Ordered;
        for (var index = 0; index < sessions.Length; index++)
        {
            var session = sessions[index];
            matches[index] = session.Match(context);
            if (matches[index].Count == 0) continue;
            // Scope distance is identical for every rule in this session. Resolve
            // ancestry once per pass, not once per match. Do not cache across
            // refreshes: setters can reparent targets and request another pass.
            work.Distances[index] = session.ScopeDistance;
        }
        _typeInputs = context;
        work.Rank(sessions);
        var anyCssMotion = _cssMotion is not null;
        if (!anyCssMotion)
            foreach (var item in ordered)
                if (item.match.Rule.CssMotion is not null) { anyCssMotion = true; break; }
        if (anyCssMotion)
        {
            var css = ordered.OrderBy(item => item.match.Rule.Priority)
                .ThenBy(item => ranks[item.sessionOrder][item.match.DeclarationOrder])
                .Select(item => item.match.Rule.CssMotion).Where(d => d is not null).Cast<DrawingCssMotion>().ToArray();
            if (css.Length == 0) { _cssMotion?.Dispose(); _cssMotion = null; }
            else (_cssMotion ??= new(_target)).Configure(css);
        }
        var usesVariables = false;
        for (var i = 0; i < ordered.Count; i++)
            if (ordered[i].match.Rule.UsesVariables) { usesVariables = true; break; }
        var variables = usesVariables ? ResolveVariables(sessions, context) : EmptyVariables;
        _target.SetCssVariables(variables);
        for (var index = 0; index < sessions.Length; index++)
        {
            if (!_sessions.Contains(sessions[index])) { _dirty = true; continue; }
            sessions[index].ApplyMatches(matches[index], ranks[index], variables);
        }
        // Ordinary themes have no keyframe animations. Avoid allocating winner
        // matrices and walking scene ancestry on every state/resource notification.
        var anyAnimations = false;
        for (var i = 0; i < sessions.Length; i++)
            if (sessions[i].HasAnimations) { anyAnimations = true; break; }
        if (!anyAnimations)
        { _styleDispatch?.Update(Array.Empty<DrawingStyleAnimationDispatch.Entry>()); return; }
        var hasMatchedKeyframes = false;
        foreach (var item in ordered)
            if (item.match.Rule.Animations.Count > 0) { hasMatchedKeyframes = true; break; }
        var hasCssMotion = _cssMotion is not null;
        if (!hasMatchedKeyframes && work.Selected is null && !hasCssMotion && _styleDispatch is null)
        {
            var anyActiveHandles = false;
            foreach (var session in sessions)
                if (session.HasActiveKeyframeAnimations) { anyActiveHandles = true; break; }
            if (!anyActiveHandles) return;
        }
        // Only the highest-ranked matching rule may animate a property. Start
        // after all setters so the target already exposes the new style value.
        var selected = work.EnsureSelected(sessions);
        foreach (var rows in selected)
            foreach (var row in rows) Array.Clear(row, 0, row.Length);
        var winners = new Dictionary<MicroSugar.Mxui.Data.BindableProperty, (int Session, int Rule, int Animation)>();
        // Retain animation declaration visitation order as well as the winners:
        // native dispatch compares the complete ordered group between passes.
        if (hasMatchedKeyframes)
            foreach (var item in ordered.OrderBy(item => item.match.Rule.Priority)
                .ThenBy(item => ranks[item.sessionOrder][item.match.DeclarationOrder]))
                for (var animationIndex = 0; animationIndex < item.match.Rule.Animations.Count; animationIndex++)
                    winners[item.match.Rule.Animations[animationIndex].Property] =
                        (item.sessionOrder, item.match.DeclarationOrder, animationIndex);
        foreach (var winner in winners.Values)
            selected[winner.Session][winner.Rule][winner.Animation] = true;
        var routed = false;
        var cssNative = _cssMotion?.NativeDeclarations() ?? Array.Empty<DrawingStyleAnimation>();
        if (_styleDispatch is not null || DrawingComposition.GetAnimationMode(_target) != DrawingAnimationMode.Shared)
        {
            var group = winners.Values.Select(winner => new DrawingStyleAnimationDispatch.Entry(
                sessions[winner.Session], winner.Rule, winner.Animation))
                .Concat(cssNative.Select(declaration => new DrawingStyleAnimationDispatch.Entry(declaration))).ToArray();
            routed = (_styleDispatch ??= new(this, _target)).Update(group, cssNative.Count == 0 && _cssMotion is { HasMotion: true });
        }
        _cssMotion?.SetNativePlayback(routed && cssNative.Count > 0, _styleDispatch?.Playback);
        for (var index = 0; index < sessions.Length; index++)
        {
            if (!_sessions.Contains(sessions[index])) { _dirty = true; continue; }
            if (routed) foreach (var row in selected[index]) Array.Clear(row, 0, row.Length);
            sessions[index].ApplyAnimations(selected[index]);
        }
        _cssMotion?.Apply();
    }

    internal void ProcessStyleDispatch(DrawingScene scene) => _styleDispatch?.Process(scene);
    internal void CancelStyleDispatch(DrawingScene scene) => _styleDispatch?.CancelPending(scene);

    private IReadOnlyDictionary<string, object> ResolveVariables(DrawingStyleSession[] sessions,
        DrawingStyleSelector.MatchContext context)
    {
        if (!sessions.Any(session => session.IsActive && session.UsesVariables))
            return EmptyVariables;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Variables.Resolve", nameof(DrawingStyleCascade));
        var chain = new List<IStyleable>();
        var seen = new HashSet<IStyleable>();
        for (IStyleable? current = _target; current is not null && seen.Add(current); current = current.StyleParent)
            chain.Add(current);
        chain.Reverse();
        IReadOnlyDictionary<string, object> resolved = EmptyVariables;
        var isComputed = true;
        var contributions = new List<(int Distance, DrawingStyleSpecificity Specificity,
            int SessionOrder, int RuleOrder, IReadOnlyList<DrawingStyleVariable> Variables)>();
        for (var nodeIndex = 0; nodeIndex < chain.Count; nodeIndex++)
        {
            var node = chain[nodeIndex];
            contributions.Clear();
            for (var sessionOrder = 0; sessionOrder < sessions.Length; sessionOrder++)
            {
                var session = sessions[sessionOrder];
                if (!session.IsActive || !session.HasVariables) continue;
                var distance = session.ScopeDistanceFrom(node);
                if (distance < 0) continue;
                if (session.Sheet.Variables.Count > 0 &&
                    (ReferenceEquals(node, session.Scope) || session.Scope is null && nodeIndex == 0))
                    contributions.Add((distance, default, sessionOrder, -1, session.Sheet.Variables));
                foreach (var match in session.MatchVariables(node, context))
                    if (match.Rule.Variables.Count > 0)
                        contributions.Add((distance, match.Specificity, sessionOrder,
                            match.DeclarationOrder, match.Rule.Variables));
            }
            // An ancestor with no declarations carries the computed values
            // forward. Resources already resolved at their declaring element
            // keep that element's theme and lookup scope.
            if (contributions.Count == 0 && isComputed) continue;
            var declarations = resolved.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            foreach (var contribution in contributions
                .OrderByDescending(item => item.Distance)
                .ThenBy(item => item.Specificity)
                .ThenBy(item => item.SessionOrder)
                .ThenBy(item => item.RuleOrder))
                foreach (var variable in contribution.Variables)
                    declarations[variable.Name] = variable.Value!;
            resolved = DrawingStyleSheet.ResolveAll(declarations, node as IDrawingElement, out isComputed);
        }
        return resolved;
    }
}
