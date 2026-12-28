using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using WpfRect = System.Windows.Rect;

namespace MicroSugar.Mxui.WinForms.Rendering;

public sealed partial class WinFormsRenderSurfaceHost
{
    private sealed partial class SurfaceControl
    {
        private DrawingUiaRoot? _uiaRoot;
        private bool _drawingUiaUnavailable;

        internal void UpdateUiaRoot(IDrawingContent? content) => _uiaRoot?.SetRoot(content);
        internal void ResetUiaRoot() { _uiaRoot?.Dispose(); _uiaRoot = null; }

        protected override void WndProc(ref Message m)
        {
            // Candidate selection can send IME completion directly to this HWND.
            // Observe queued and sent messages here, before WinForms handles the text.
            if (m.Msg is 0x010D or 0x010E or 0x010F) _input?.OnImeMessage(m);
            if (_readNativeDamage && m.Msg == WmPaint && m.WParam == IntPtr.Zero)
            {
                PaintWithUpdateRegion(ref m);
                return;
            }
            const int wmDestroy = 0x0002;
            if (_ownDc && m.Msg == wmDestroy)
            {
                try { NotifySurfaceDestroying(); }
                finally { base.WndProc(ref m); }
                return;
            }
            const int wmGetObject = 0x003D;
            // WM_GETOBJECT carries a 32-bit object ID. UIA clients can zero-extend
            // it on x64; comparing the whole LPARAM would fall back to MSAA.
            if (!_drawingUiaUnavailable && m.Msg == wmGetObject &&
                unchecked((int)m.LParam.ToInt64()) == AutomationInteropProvider.RootObjectId &&
                SemanticRoot is not null && !IsDisposed)
            {
                _uiaRoot ??= new DrawingUiaRoot(this);
                try
                {
                    m.Result = AutomationInteropProvider.ReturnRawElementProvider(Handle, m.WParam, m.LParam, _uiaRoot);
                    if (m.Result != IntPtr.Zero) return;
                }
                catch (NotSupportedException) when (!RuntimeFeature.IsDynamicCodeSupported)
                {
                    // Without a compatible COM marshaller, let WinForms handle the query
                    // through its existing accessibility object instead.
                    _drawingUiaUnavailable = true;
                    ResetUiaRoot();
                }
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ResetUiaRoot();
            base.Dispose(disposing);
        }
    }

    /// <summary>A separate UIA fragment for the draw tree. WinForms AccessibleObject remains
    /// responsible for the legacy OBJID_CLIENT/MSAA path, whose pattern-registration hooks are internal.</summary>
    private sealed partial class DrawingUiaRoot : IRawElementProviderSimple, IRawElementProviderFragmentRoot, IDisposable
    {
        private readonly SurfaceControl _owner;
        private readonly IntPtr _handle;
        private readonly DrawingSemanticBridge _semantics;
        private readonly Dictionary<int, DrawingUiaElement> _elements = new();
        private readonly Dictionary<int, DrawingSemanticTextState> _textStates = new();
        private readonly Dictionary<int, bool?> _checkStates = new();
        private readonly Dictionary<int, DrawingSemanticNode> _patternStates = new();
        private int _focusedId;
        private bool _disposed;

        internal DrawingUiaRoot(SurfaceControl owner)
        {
            _owner = owner;
            _handle = owner.Handle;
            _semantics = new DrawingSemanticBridge(() => { }, false, text =>
            {
                if (!_disposed && !_owner.IsDisposed && AutomationInteropProvider.ClientsAreListening)
                    AutomationInteropProvider.RaiseAutomationEvent(AutomationElementIdentifiers.NotificationEvent, this,
                        new NotificationEventArgs(AutomationNotificationKind.Other, AutomationNotificationProcessing.CurrentThenMostRecent, text, "Mxui.Status"));
            });
            _semantics.SetRoot(owner.SemanticRoot);
            CaptureTextStates();
        }
        internal DrawingSemanticBridge Semantics => _semantics;
        internal T OnUi<T>(Func<T> action)
        {
            if (_disposed || _owner.IsDisposed || !_owner.IsHandleCreated)
                throw new InvalidOperationException("Drawing UIA surface is unavailable.");
            return _owner.InvokeRequired ? (T)_owner.Invoke(action)! : action();
        }
        internal bool TryNode(int id, out DrawingSemanticNode node)
        {
            var result = OnUi(() =>
            {
                var found = _semantics.TryGetNode(id, out var current);
                return (found, current);
            });
            node = result.current;
            return result.found;
        }
        internal IReadOnlyList<DrawingSemanticNode> Children(int parentId)
            => OnUi(() => _semantics.Snapshot().Where(node => node.ParentId == parentId).ToArray());
        internal DrawingUiaElement Element(int id)
        {
            if (!_elements.TryGetValue(id, out var element))
                _elements.Add(id, element = new DrawingUiaElement(this, id));
            return element;
        }
        internal WpfRect ScreenBounds(MicroSugar.Mxui.Rect logical)
            => OnUi(() =>
        {
            var scale = _owner.DeviceDpi / 96d;
            var bounds = Rectangle.FromLTRB((int)Math.Floor(logical.Left * scale),
                (int)Math.Floor(logical.Top * scale), (int)Math.Ceiling(logical.Right * scale),
                (int)Math.Ceiling(logical.Bottom * scale));
            var screen = _owner.RectangleToScreen(bounds);
            return new WpfRect(screen.X, screen.Y, screen.Width, screen.Height);
        });
        internal void SetRoot(IDrawingContent? content)
        { _semantics.SetRoot(content); _elements.Clear(); _patternStates.Clear(); _focusedId = 0; CaptureTextStates(); }

        private void CaptureTextStates()
        {
            _textStates.Clear();
            _checkStates.Clear();
            foreach (var node in _semantics.Snapshot())
            {
                if (node.IsCheckable) _checkStates[node.Id] = node.IsChecked;
                if (node.Role == DrawingSemanticRole.TextBox && _semantics.TryGetTextState(node.Id, out var state))
                    _textStates[node.Id] = state;
            }
        }

        internal void RefreshEvents()
        {
            if (!AutomationInteropProvider.ClientsAreListening)
            { _textStates.Clear(); _checkStates.Clear(); _patternStates.Clear(); _focusedId = 0; return; }
            var current = new Dictionary<int, DrawingSemanticTextState>();
            var checks = new Dictionary<int, bool?>();
            var patterns = new Dictionary<int, DrawingSemanticNode>();
            var listening = AutomationInteropProvider.ClientsAreListening;
            var focusedId = 0;
            foreach (var node in _semantics.Snapshot())
            {
                patterns[node.Id] = node;
                if (node.IsFocused) focusedId = node.Id;
                if (_patternStates.TryGetValue(node.Id, out var oldPattern)) RefreshPatternEvents(node, oldPattern);
                if (node.IsCheckable)
                {
                    checks[node.Id] = node.IsChecked;
                    if (listening && _checkStates.TryGetValue(node.Id, out var oldChecked) && oldChecked != node.IsChecked)
                    {
                        var checkElement = Element(node.Id);
                        if (node.Role == DrawingSemanticRole.RadioButton)
                        {
                            TryNotify(() => AutomationInteropProvider.RaiseAutomationPropertyChangedEvent(checkElement,
                                new AutomationPropertyChangedEventArgs(SelectionItemPatternIdentifiers.IsSelectedProperty,
                                    oldChecked == true, node.IsChecked == true)));
                            if (node.IsChecked == true)
                                TryNotify(() => AutomationInteropProvider.RaiseAutomationEvent(SelectionItemPatternIdentifiers.ElementSelectedEvent,
                                    checkElement, new AutomationEventArgs(SelectionItemPatternIdentifiers.ElementSelectedEvent)));
                        }
                        else TryNotify(() => AutomationInteropProvider.RaiseAutomationPropertyChangedEvent(checkElement,
                            new AutomationPropertyChangedEventArgs(TogglePatternIdentifiers.ToggleStateProperty,
                                CheckState(oldChecked), CheckState(node.IsChecked))));
                    }
                }
                if (node.Role != DrawingSemanticRole.TextBox || !_semantics.TryGetTextState(node.Id, out var state))
                    continue;
                current[node.Id] = state;
                if (!listening || !_textStates.TryGetValue(node.Id, out var previous)) continue;
                var element = Element(node.Id);
                if (previous.IsReadOnly != state.IsReadOnly)
                    TryNotify(() => AutomationInteropProvider.RaiseAutomationPropertyChangedEvent(element,
                        new AutomationPropertyChangedEventArgs(ValuePatternIdentifiers.IsReadOnlyProperty,
                            previous.IsReadOnly, state.IsReadOnly)));
                if (previous.Text != state.Text)
                {
                    TryNotify(() => AutomationInteropProvider.RaiseAutomationPropertyChangedEvent(element,
                        new AutomationPropertyChangedEventArgs(ValuePatternIdentifiers.ValueProperty,
                            previous.Text, state.Text)));
                    TryNotify(() => AutomationInteropProvider.RaiseAutomationEvent(TextPatternIdentifiers.TextChangedEvent,
                        element, new AutomationEventArgs(TextPatternIdentifiers.TextChangedEvent)));
                }
                if (previous.Selection != state.Selection || previous.Caret != state.Caret)
                    TryNotify(() => AutomationInteropProvider.RaiseAutomationEvent(TextPatternIdentifiers.TextSelectionChangedEvent,
                        element, new AutomationEventArgs(TextPatternIdentifiers.TextSelectionChangedEvent)));
            }
            _textStates.Clear();
            foreach (var pair in current) _textStates.Add(pair.Key, pair.Value);
            _checkStates.Clear();
            foreach (var pair in checks) _checkStates.Add(pair.Key, pair.Value);
            var structureChanged = !_patternStates.Keys.SequenceEqual(patterns.Keys) ||
                patterns.Any(pair => _patternStates[pair.Key].ParentId != pair.Value.ParentId);
            _patternStates.Clear(); foreach (var pair in patterns) _patternStates.Add(pair.Key, pair.Value);
            foreach (var id in _elements.Keys.Where(id => !patterns.ContainsKey(id)).ToArray()) _elements.Remove(id);
            if (structureChanged)
                TryNotify(() => AutomationInteropProvider.RaiseStructureChangedEvent(this,
                    new StructureChangedEventArgs(StructureChangeType.ChildrenInvalidated, new[] { 0 })));
            // A newly mounted editor has no previous pattern state. Publish its focus
            // after the complete tree is available, including the first focused frame.
            if (focusedId != _focusedId)
            {
                _focusedId = focusedId;
                IRawElementProviderSimple provider = focusedId > 0 ? Element(focusedId) : this;
                if (focusedId > 0 || _owner.Focused)
                    TryNotify(() => AutomationInteropProvider.RaiseAutomationEvent(AutomationElementIdentifiers.AutomationFocusChangedEvent,
                        provider, new AutomationEventArgs(AutomationElementIdentifiers.AutomationFocusChangedEvent)));
            }
        }
        private static ToggleState CheckState(bool? value) => value switch
        { true => ToggleState.On, false => ToggleState.Off, null => ToggleState.Indeterminate };

        private static void TryNotify(Action notify)
        {
            // Accessibility subscribers can disappear while editing; reporting must not abort the edit.
            try { notify(); }
            catch (COMException) { }
            catch (InvalidOperationException) { }
        }

        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider;
        public IRawElementProviderSimple HostRawElementProvider
            => AutomationInteropProvider.HostProviderFromHandle(_handle);
        public object? GetPatternProvider(int patternId) => null;
        public object? GetPropertyValue(int propertyId)
        {
            if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id) return ControlType.Pane.Id;
            if (propertyId == AutomationElementIdentifiers.IsControlElementProperty.Id) return true;
            if (propertyId == AutomationElementIdentifiers.IsContentElementProperty.Id) return false;
            return null;
        }
        public IRawElementProviderFragment? Navigate(NavigateDirection direction)
        {
            var children = Children(0);
            return direction switch
            {
                NavigateDirection.FirstChild when children.Count > 0 => Element(children[0].Id),
                NavigateDirection.LastChild when children.Count > 0 => Element(children[children.Count - 1].Id),
                _ => null
            };
        }
        public int[] GetRuntimeId() => null!; // HWND provides the root runtime ID.
        public WpfRect BoundingRectangle
        {
            get => OnUi(() =>
            {
                var bounds = _owner.RectangleToScreen(_owner.ClientRectangle);
                return new WpfRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            });
        }
        public IRawElementProviderSimple[] GetEmbeddedFragmentRoots() => Array.Empty<IRawElementProviderSimple>();
        public void SetFocus() => OnUi(() => _owner.Focus());
        public IRawElementProviderFragmentRoot FragmentRoot => this;
        public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y)
        {
            return OnUi<IRawElementProviderFragment?>(() =>
            {
                var origin = _owner.PointToScreen(System.Drawing.Point.Empty);
                var scale = _owner.DeviceDpi / 96d;
                var point = new MicroSugar.Mxui.Point((x - origin.X) / scale, (y - origin.Y) / scale);
                foreach (var node in _semantics.Snapshot().Reverse())
                    if (_semantics.ContainsPoint(node.Id, point)) return Element(node.Id);
                return this;
            });
        }
        public IRawElementProviderFragment? GetFocus()
        {
            foreach (var node in OnUi(() => _semantics.Snapshot()).Reverse())
                if (node.IsFocused) return Element(node.Id);
            return null;
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _semantics.Dispose(); _patternStates.Clear();
        }
    }

    private sealed partial class DrawingUiaElement : IRawElementProviderSimple,
        IRawElementProviderFragment, IInvokeProvider, IValueProvider, ITextProvider, IToggleProvider, ISelectionItemProvider, IGridProvider, IGridItemProvider,
        IRangeValueProvider, ISelectionProvider, IExpandCollapseProvider, IItemContainerProvider, IVirtualizedItemProvider, IScrollProvider
    {
        private readonly DrawingUiaRoot _root;
        private readonly int _id;
        internal DrawingUiaElement(DrawingUiaRoot root, int id) { _root = root; _id = id; }
        private bool TryNode(out DrawingSemanticNode node) => _root.TryNode(_id, out node);
        private DrawingSemanticBridge Semantics => _root.Semantics;
        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider;
        public IRawElementProviderSimple HostRawElementProvider => null!;
        public object? GetPatternProvider(int patternId)
        {
            if (!TryNode(out var node)) return null;
            if (node.Role == DrawingSemanticRole.ScrollViewer && patternId == ScrollPatternIdentifiers.Pattern.Id) return this;
            if (node.HasVirtualItems && patternId == ItemContainerPatternIdentifiers.Pattern.Id) return this;
            if (node.IsVirtual && patternId == VirtualizedItemPatternIdentifiers.Pattern.Id) return this;
            if (node.RangeState is { HasValue: true, IsIndeterminate: false } && patternId == RangeValuePatternIdentifiers.Pattern.Id) return this;
            if (node.HasSelection && patternId == SelectionPatternIdentifiers.Pattern.Id) return this;
            if (node.ValueState.HasValue && patternId == ValuePatternIdentifiers.Pattern.Id) return this;
            if (node.SelectionOwnerId > 0 && patternId == SelectionItemPatternIdentifiers.Pattern.Id) return this;
            if (node.ExpansionState.HasValue && patternId == ExpandCollapsePatternIdentifiers.Pattern.Id) return this;
            if (node.Role is DrawingSemanticRole.Button or DrawingSemanticRole.ColumnHeader or DrawingSemanticRole.Cell && patternId == InvokePatternIdentifiers.Pattern.Id)
                return this;
            if (node.Role is DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid && patternId == GridPatternIdentifiers.Pattern.Id) return this;
            if (node.Role == DrawingSemanticRole.Cell && patternId is var gridPattern &&
                (gridPattern == GridItemPatternIdentifiers.Pattern.Id || gridPattern == ValuePatternIdentifiers.Pattern.Id)) return this;
            if (node.TableId > 0 && node.RowIndex >= 0 && patternId == SelectionItemPatternIdentifiers.Pattern.Id) return this;
            if (node.IsCheckable && patternId == TogglePatternIdentifiers.Pattern.Id && node.Role != DrawingSemanticRole.RadioButton) return this;
            if (node.Role == DrawingSemanticRole.RadioButton && patternId == SelectionItemPatternIdentifiers.Pattern.Id) return this;
            if (node.Role == DrawingSemanticRole.TextBox &&
                (patternId == ValuePatternIdentifiers.Pattern.Id || patternId == TextPatternIdentifiers.Pattern.Id))
                return this;
            return null;
        }
        // Standard AutomationProperties on UIA (property ids from UIAutomationClient.h).
        private object? AutomationProperty(DrawingSemanticAutomationInfo automation, int propertyId) => propertyId switch
        {
            30013 => automation.HelpText, 30011 => automation.AutomationId, 30006 => automation.AcceleratorKey, 30007 => automation.AccessKey,
            30026 => automation.ItemStatus, 30021 => automation.ItemType, 30012 => automation.ClassName,
            30025 => automation.IsRequiredForForm ? true : null,
            30018 => automation.LabeledById > 0 ? _root.Element(automation.LabeledById) : null, // LabeledBy
            30173 => automation.HeadingLevel > 0 ? 80050 + automation.HeadingLevel : null, // HeadingLevel1..9 = 80051..80059
            30157 => automation.LandmarkType switch // LandmarkType: Custom 80000, Form 80001, Main 80002, Navigation 80003, Search 80004
            {
                AutomationLandmarkType.Form => 80001, AutomationLandmarkType.Main => 80002, AutomationLandmarkType.Navigation => 80003,
                AutomationLandmarkType.Search => 80004, null => null, _ => 80000
            },
            30158 => automation.LandmarkType is AutomationLandmarkType.Banner or AutomationLandmarkType.Complementary or
                AutomationLandmarkType.ContentInfo or AutomationLandmarkType.Region ? automation.LandmarkType.ToString() : null, // LocalizedLandmarkType
            _ => null
        };
        private static int? UiaControlType(AutomationControlType type) => type switch
        {
            AutomationControlType.Button => ControlType.Button.Id, AutomationControlType.Calendar => ControlType.Calendar.Id,
            AutomationControlType.CheckBox => ControlType.CheckBox.Id, AutomationControlType.ComboBox => ControlType.ComboBox.Id,
            AutomationControlType.ComboBoxItem or AutomationControlType.ListItem => ControlType.ListItem.Id, AutomationControlType.Edit => ControlType.Edit.Id,
            AutomationControlType.Hyperlink => ControlType.Hyperlink.Id, AutomationControlType.Image => ControlType.Image.Id, AutomationControlType.List => ControlType.List.Id,
            AutomationControlType.Menu => ControlType.Menu.Id, AutomationControlType.MenuBar => ControlType.MenuBar.Id, AutomationControlType.MenuItem => ControlType.MenuItem.Id,
            AutomationControlType.ProgressBar => ControlType.ProgressBar.Id, AutomationControlType.RadioButton => ControlType.RadioButton.Id,
            AutomationControlType.ScrollBar => ControlType.ScrollBar.Id, AutomationControlType.Slider => ControlType.Slider.Id, AutomationControlType.Spinner => ControlType.Spinner.Id,
            AutomationControlType.StatusBar => ControlType.StatusBar.Id, AutomationControlType.Tab => ControlType.Tab.Id, AutomationControlType.TabItem => ControlType.TabItem.Id,
            AutomationControlType.Text => ControlType.Text.Id, AutomationControlType.ToolBar => ControlType.ToolBar.Id, AutomationControlType.ToolTip => ControlType.ToolTip.Id,
            AutomationControlType.Tree => ControlType.Tree.Id, AutomationControlType.TreeItem => ControlType.TreeItem.Id, AutomationControlType.Custom => ControlType.Custom.Id,
            AutomationControlType.Group or AutomationControlType.Expander => ControlType.Group.Id, AutomationControlType.Thumb => ControlType.Thumb.Id,
            AutomationControlType.DataGrid => ControlType.DataGrid.Id, AutomationControlType.DataItem => ControlType.DataItem.Id, AutomationControlType.Document => ControlType.Document.Id,
            AutomationControlType.SplitButton => ControlType.SplitButton.Id, AutomationControlType.Window => ControlType.Window.Id,
            AutomationControlType.Pane or AutomationControlType.ScrollViewer => ControlType.Pane.Id, AutomationControlType.Header => ControlType.Header.Id,
            AutomationControlType.HeaderItem => ControlType.HeaderItem.Id, AutomationControlType.Table => ControlType.Table.Id, AutomationControlType.TitleBar => ControlType.TitleBar.Id,
            AutomationControlType.Separator => ControlType.Separator.Id, _ => null
        };
        public object? GetPropertyValue(int propertyId)
        {
            if (!TryNode(out var node)) return null;
            if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id && node.Automation?.ControlType is { } controlOverride && UiaControlType(controlOverride) is { } overrideId)
                return overrideId;
            if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id)
                return node.Role switch
                { DrawingSemanticRole.Button => ControlType.Button.Id,
                  DrawingSemanticRole.Slider => ControlType.Slider.Id,
                  DrawingSemanticRole.ScrollBar => ControlType.ScrollBar.Id,
                  DrawingSemanticRole.ProgressBar => ControlType.ProgressBar.Id,
                  DrawingSemanticRole.SpinButton => ControlType.Spinner.Id,
                  DrawingSemanticRole.List => ControlType.List.Id,
                  DrawingSemanticRole.ComboBox => ControlType.ComboBox.Id,
                  DrawingSemanticRole.ScrollViewer => ControlType.Pane.Id,
                  DrawingSemanticRole.ListItem => ControlType.ListItem.Id,
                  DrawingSemanticRole.Tree => ControlType.Tree.Id,
                  DrawingSemanticRole.TreeItem => ControlType.TreeItem.Id,
                  DrawingSemanticRole.Tab => ControlType.Tab.Id,
                  DrawingSemanticRole.TabItem => ControlType.TabItem.Id,
                  DrawingSemanticRole.Expander or DrawingSemanticRole.Group => ControlType.Group.Id,
                  DrawingSemanticRole.ToggleButton or DrawingSemanticRole.CheckBox => ControlType.CheckBox.Id,
                  DrawingSemanticRole.RadioButton => ControlType.RadioButton.Id,
                  DrawingSemanticRole.TextBox => ControlType.Edit.Id,
                  DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid => ControlType.DataGrid.Id,
                  DrawingSemanticRole.Row or DrawingSemanticRole.Cell => ControlType.DataItem.Id,
                  DrawingSemanticRole.ColumnHeader => ControlType.HeaderItem.Id,
                  _ => ControlType.Image.Id };
            if (propertyId == AutomationElementIdentifiers.PositionInSetProperty.Id) return node.HierarchyState?.PositionInSet ?? node.ItemIndex + 1;
            if (propertyId == AutomationElementIdentifiers.SizeOfSetProperty.Id) return node.HierarchyState?.SetSize ?? _root.OnUi(() => node.SelectionOwnerId > 0 && Semantics.TryGetNode(node.SelectionOwnerId, out var container) ? container.ItemCount : 0);
            if (node.RangeState is { } range) {
                if (propertyId == RangeValuePatternIdentifiers.ValueProperty.Id) return range.HasValue && !range.IsIndeterminate ? range.Value : double.NaN;
                if (propertyId == RangeValuePatternIdentifiers.MinimumProperty.Id) return range.Minimum;
                if (propertyId == RangeValuePatternIdentifiers.MaximumProperty.Id) return range.Maximum;
                if (propertyId == RangeValuePatternIdentifiers.SmallChangeProperty.Id) return range.SmallChange;
                if (propertyId == RangeValuePatternIdentifiers.LargeChangeProperty.Id) return range.LargeChange;
                if (propertyId == RangeValuePatternIdentifiers.IsReadOnlyProperty.Id) return range.IsReadOnly;
            }
            if (propertyId == ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty.Id && node.ExpansionState.HasValue) return ExpandCollapseState;
            if (propertyId == SelectionPatternIdentifiers.CanSelectMultipleProperty.Id && node.HasSelection) return node.CanSelectMultiple;
            if (propertyId == SelectionPatternIdentifiers.IsSelectionRequiredProperty.Id && node.HasSelection) return node.IsSelectionRequired;
            if (propertyId == AutomationElementIdentifiers.NameProperty.Id) return node.Name;
            if (node.Automation is { } automation && AutomationProperty(automation, propertyId) is { } automationValue) return automationValue;
            if (propertyId == 30152 && node.HierarchyState is { PositionInSet: > 0 } position) return position.PositionInSet; // UIA_PositionInSetPropertyId
            if (propertyId == 30153 && node.HierarchyState is { SetSize: > 0 } set) return set.SetSize; // UIA_SizeOfSetPropertyId
            if (propertyId == ValuePatternIdentifiers.ValueProperty.Id && node.ValueState is { } value) return value.Value;
            if (propertyId == ValuePatternIdentifiers.IsReadOnlyProperty.Id && node.ValueState is { } scalar) return scalar.IsReadOnly;
            if (propertyId == AutomationElementIdentifiers.IsOffscreenProperty.Id) return node.IsVirtual || node.IsOffscreen; // standard IsOffscreenBehavior
            if (propertyId == AutomationElementIdentifiers.IsPasswordProperty.Id) return _root.OnUi(() => Semantics.TryGetTextState(_id, out var state) && state.IsPassword);
            if (propertyId == TogglePatternIdentifiers.ToggleStateProperty.Id && node.IsCheckable) return ToggleState;
            if (propertyId == SelectionItemPatternIdentifiers.IsSelectedProperty.Id) return node.TableId > 0 || node.SelectionOwnerId > 0 ? node.IsSelected : node.IsChecked == true;
            if (propertyId == AutomationElementIdentifiers.IsEnabledProperty.Id) return node.IsEnabled;
            if (propertyId == 30135) return (int)node.LiveSetting; // UIA_LiveSettingPropertyId: Off 0, Polite 1, Assertive 2
            if (propertyId == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id) return node.IsFocusable;
            if (propertyId == AutomationElementIdentifiers.HasKeyboardFocusProperty.Id) return node.IsFocused;
            if (propertyId == AutomationElementIdentifiers.IsControlElementProperty.Id) return node.Automation?.IsControlElement ?? true;
            if (propertyId == AutomationElementIdentifiers.IsContentElementProperty.Id) return true;
            return null;
        }
        public IRawElementProviderFragment? Navigate(NavigateDirection direction)
        {
            if (!TryNode(out var node)) return null;
            if (direction == NavigateDirection.Parent)
                return node.ParentId == 0 ? _root : _root.Element(node.ParentId);
            var children = _root.Children(_id);
            if (direction == NavigateDirection.FirstChild && children.Count > 0)
                return _root.Element(children[0].Id);
            if (direction == NavigateDirection.LastChild && children.Count > 0)
                return _root.Element(children[children.Count - 1].Id);
            var siblings = _root.Children(node.ParentId);
            var index = siblings.ToList().FindIndex(sibling => sibling.Id == _id);
            if (direction == NavigateDirection.NextSibling && index >= 0 && index + 1 < siblings.Count)
                return _root.Element(siblings[index + 1].Id);
            if (direction == NavigateDirection.PreviousSibling && index > 0)
                return _root.Element(siblings[index - 1].Id);
            return null;
        }
        public int[] GetRuntimeId() => [AutomationInteropProvider.AppendRuntimeId, _id];
        public WpfRect BoundingRectangle => TryNode(out var node)
            ? _root.ScreenBounds(node.Bounds) : WpfRect.Empty;
        public IRawElementProviderSimple[] GetEmbeddedFragmentRoots() => Array.Empty<IRawElementProviderSimple>();
        public void SetFocus() => _root.OnUi(() => Semantics.Focus(_id));
        public ToggleState ToggleState => _root.OnUi(() => TryNode(out var node) ? node.IsChecked switch
        { true => ToggleState.On, false => ToggleState.Off, null => ToggleState.Indeterminate } : ToggleState.Off);
        public void Toggle() => _root.OnUi(() => Semantics.Invoke(_id));
        public bool IsSelected => _root.OnUi(() => TryNode(out var node) && (node.TableId > 0 || node.SelectionOwnerId > 0 ? node.IsSelected : node.IsChecked == true));
        public IRawElementProviderSimple? SelectionContainer => _root.OnUi(() => TryNode(out var node) && (node.SelectionOwnerId > 0 || node.TableId > 0) ? _root.Element(node.SelectionOwnerId > 0 ? node.SelectionOwnerId : node.TableId) : null);
        public void Select() => _root.OnUi(() => Semantics.Select(_id));
        public void AddToSelection() => _root.OnUi(() => TryNode(out var node) && (node.SelectionOwnerId > 0 || node.TableId > 0) ? Semantics.SelectItem(_id, true, true) : Semantics.Select(_id));
        public void RemoveFromSelection()
        { if (!_root.OnUi(() => Semantics.SelectItem(_id, false))) throw new InvalidOperationException("This item cannot be deselected."); }
        public int RowCount => TryNode(out var node) ? node.RowCount : 0;
        public int ColumnCount => TryNode(out var node) ? node.ColumnCount : 0;
        public int Row => TryNode(out var node) ? node.RowIndex : -1;
        public int Column => TryNode(out var node) ? node.ColumnIndex : -1;
        public int RowSpan => TryNode(out var node) ? node.RowSpan : 1;
        public int ColumnSpan => TryNode(out var node) ? node.ColumnSpan : 1;
        public IRawElementProviderSimple? ContainingGrid => SelectionContainer;
        public IRawElementProviderSimple GetItem(int row, int column) => _root.OnUi(() =>
        {
            var id = Semantics.GetTableCell(_id, row, column);
            return id > 0 ? _root.Element(id) : throw new ArgumentOutOfRangeException(nameof(row), "Cell is unavailable or hidden.");
        });
        public IRawElementProviderFragmentRoot FragmentRoot => _root;
        public void Invoke()
        {
            if (!_root.OnUi(() => Semantics.Invoke(_id)))
                throw new InvalidOperationException("Drawing action is unavailable.");
        }
        public bool IsReadOnly => _root.OnUi(() => Semantics.TryGetValueState(_id, out var scalar) ? scalar.IsReadOnly : Semantics.TryGetTableCellValue(_id, out _, out var readOnly) ? readOnly : !Semantics.TryGetTextState(_id, out var state) || state.IsReadOnly);
        public string Value => _root.OnUi(() => Semantics.TryGetValueState(_id, out var scalar) ? scalar.Value : Semantics.TryGetTableCellValue(_id, out var value, out _) ? value : Semantics.TryGetTextState(_id, out var state) ? state.Text : string.Empty);
        public void SetValue(string value)
        {
            if (!_root.OnUi(() => Semantics.TryGetValueState(_id, out _) ? Semantics.SetValue(_id, value) : Semantics.TryGetTableCellValue(_id, out _, out _) ? Semantics.SetTableCellValue(_id, value) : Semantics.SetText(_id, value)))
                throw new InvalidOperationException("Value is read-only, disabled or unavailable.");
        }
    }
}
